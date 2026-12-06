using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;
using UnityEngine.XR;

namespace ShipbreakerVR
{
    // The controller of the hand that holds the tool works it while the tools aim with that hand (VrAim), all on one hand,
    // as Marc asked. That is the right hand, unless the left one drew the tool; the left controller then works it like the
    // right one, with X for A and Y for B, and flying rests until it lets go (VrControls). The right stick stays with
    // turning. A hand that draws a tool, or takes the one the other hand holds, holds it from then on. The cutter and the
    // grapple can be held one in each hand (VrDualTools): each hand's buttons then work its own tool.
    //   grip at the body  draw a tool (VrToolBelt): right hip grapple, left hip demo charges, over the right shoulder
    //                   cutter, right side of the helmet scanner; the tool stays in the hand while the grip is held and
    //                   goes back to the belt when it is let go. Either hand can draw; reaching for the tool the other
    //                   hand holds takes it over.
    //   trigger         the tool's main action: cut, grapple (hold to keep hold), place or detonate a demo charge
    //   A / X           with the trigger held: throw what the grapple holds (hold to charge, release to throw);
    //                   otherwise interact (doors, switches, containers, airlock consoles), from either hand, also
    //                   one without a tool; the grip never does (it holds on, VrClimb)
    //   A / X on the cutter  switch the Splitsaw between horizontal and vertical cuts (CutterAltFire, the right mouse
    //                   button in the flat game) instead; the other hand's A or X still interacts
    //   B / Y           with the trigger held: reel in what the grapple holds, while the button is held
    //   B / Y tap       tool mode (cutter Stinger/Splitsaw, demo charge mode)
    //   B / Y on the grapple  grappling or placing tethers (VrTetherMode), however long it is held
    //   B / Y held      (not on the grapple) place a tether from where the hand points when the hold starts to where it
    //                   points on release; held while pointing at nothing: recall all tethers
    //   in the grapple's tether mode:
    //   trigger         place a tether, from where the hand points at the press to where it points at the release
    //   A / X tap       let go of the tether the hand points at (otherwise interact)
    //   A / X held      recall all tethers
    //   B / Y           back to grappling, however long it is held
    // The game polls its actions through LynxControlExtensions; those methods are small enough for Mono to inline, so the
    // calls in the tool classes are redirected (ToolInputPatch) to versions that add these presses to the real ones.
    internal static class VrToolInput
    {
        private enum Action { Fire, Throw, Interact, Angle, ToolMode, Tether, Recall, Retract, Grapple, Cutter, DemoCharge, Scanner, Holster }

        private const float LongPress = 0.4f;

        private static readonly AccessTools.FieldRef<InputHandlerGameplay, GameplayActions.GameplayActionSet> HandlerAction =
            AccessTools.FieldRefAccess<InputHandlerGameplay, GameplayActions.GameplayActionSet>("m_Action");
        private static readonly AccessTools.FieldRef<InputHandlerGameplay, UnityEngine.Events.UnityEvent> HandlerEvent =
            AccessTools.FieldRefAccess<InputHandlerGameplay, UnityEngine.Events.UnityEvent>("m_OnAction");

        private static readonly int Count = System.Enum.GetValues(typeof(Action)).Length;
        // Drawing and putting away (the select actions and Holster); the tool actions are per hand (Hand.Now).
        private static readonly bool[] now = new bool[Count];
        private static readonly bool[] before = new bool[Count];
        private static readonly Dictionary<LynxControls.ActionSetAndId, Action> Actions = new Dictionary<LynxControls.ActionSetAndId, Action>
        {
            { GameplayActions.GameplayActionSet.GrappleFire, Action.Fire },
            { GameplayActions.GameplayActionSet.CutterFire, Action.Fire },
            { GameplayActions.GameplayActionSet.DemoChargeFire, Action.Fire },
            { GameplayActions.GameplayActionSet.Throw, Action.Throw },
            { GameplayActions.GameplayActionSet.Interact, Action.Interact },
            { GameplayActions.GameplayActionSet.CutterAltFire, Action.Angle },
            { GameplayActions.GameplayActionSet.ToolMode, Action.ToolMode },
            { GameplayActions.GameplayActionSet.PlaceTether, Action.Tether },
            { GameplayActions.GameplayActionSet.RecallTethers, Action.Recall },
            { GameplayActions.GameplayActionSet.RetractionModifier, Action.Retract },
            { GameplayActions.GameplayActionSet.SelectGrapple, Action.Grapple },
            { GameplayActions.GameplayActionSet.SelectCutter, Action.Cutter },
            { GameplayActions.GameplayActionSet.SelectDemoCharge, Action.DemoCharge },
            { GameplayActions.GameplayActionSet.ActivateScanner, Action.Scanner },
            { GameplayActions.GameplayActionSet.UnequipCurrentEquipment, Action.Holster },
        };

        // One controller (VrInput) and what it does (VrHand): its grip pressed for drawing, and the tool actions its
        // buttons press for the tool it holds.
        private class Hand
        {
            public readonly VrHand Vr;
            public readonly VrInput.Hand Input;
            public bool GripPressed;
            public readonly bool[] Now = new bool[Count];
            public readonly bool[] Before = new bool[Count];
            // A decides at its press whether it throws (trigger held) or interacts, and keeps that until released.
            public bool ADown;
            public bool AThrows;
            // In the grapple's tether mode A works the tethers (decided at its press): the tether it points at, let go of
            // when a tap ends, and whether it was held long enough to recall them all.
            public bool ATethers;
            public Tether ATether;
            public float ADownAt;
            public bool ALong;
            public bool BDown;
            public float BDownAt;
            public bool BLong;
            public bool BTether;
            // B decides at its press whether it reels in (trigger held) or works as tap/hold, and keeps that until released.
            public bool BReels;
            // The trigger decides at its press whether it places a tether (the grapple's tether mode) and keeps that until
            // released, so switching the mode never turns a held grapple into a tether or back.
            public bool TriggerDown;
            public bool TriggerTethers;
            // Whether that press pointed at something; one that pointed at nothing places no tether.
            public bool TriggerAnchored;

            public Hand(VrHand vr)
            {
                Vr = vr;
                Input = vr.Input;
            }

            public XRNode Node => Input.Node;
            public VrToolBelt.Zone Zone => Vr.Zone;
            public string Name => Input.Name;
            public bool Trigger => Input.Trigger.Down;
            public bool GripDown => Input.Grip.Down;
        }

        private static readonly Hand LeftHand = new Hand(VrHand.Left);
        private static readonly Hand RightHand = new Hand(VrHand.Right);
        private static readonly Hand[] Hands = { LeftHand, RightHand };

        private static Hand Of(VrHand hand) => hand == null ? null : hand.IsLeft ? LeftHand : RightHand;

        private static int updatedFrame = -1;
        private static int holsterPulses;
        private static EquipmentController.Equipment lastEquipment;
        private static EquipmentController equipment;
        private static int logs;
        private static readonly MethodInfo SetEquipment = AccessTools.Method(typeof(EquipmentController), "SetEquipment");
        // Pulses of the unequip key before giving up, if the game keeps the tool (it may refuse while a tool is busy).
        private const int MaxHolsterPulses = 10;

        // Interact pressed for one frame, as A would (a lever turned all the way, VrLever).
        private static bool interactOnce;

        public static void PressInteract() => interactOnce = true;

        // Interact held down while set (a nacelle switch completed the game's way, VrNacelle.Finish).
        public static bool HoldInteract;

        // From VrFrame, once per frame, after VrInput and before VrAim places the aim camera on the tool hand.
        public static void Update()
        {
            if (updatedFrame == Time.frameCount) return;
            updatedFrame = Time.frameCount;
            System.Array.Copy(now, before, Count);
            System.Array.Clear(now, 0, Count);
            foreach (var each in Hands)
            {
                System.Array.Copy(each.Now, each.Before, Count);
                System.Array.Clear(each.Now, 0, Count);
            }
            VrDualTools.Check();
            VrTetherMode.Update();
            var active = VrHand.Update(FindEquipment() && !equipment.IsNothingEquipped ? equipment.CurrentEquipment : EquipmentController.Equipment.None);
            Read(LeftHand, active);
            Read(RightHand, active);
            if (!active)
            {
                LeftHand.ADown = LeftHand.BDown = RightHand.ADown = RightHand.BDown = false;
                LeftHand.TriggerDown = RightHand.TriggerDown = false;
                VrTetherMode.End(XRNode.LeftHand);
                VrTetherMode.End(XRNode.RightHand);
                VrToolBelt.Reset();
                chargesTo = null;
                return;
            }

            // Grip pressed at the belt draws that tool into the hand, or takes it over from the other hand. While the tools
            // are being fitted the other hand's grip moves the tool instead (VrToolFit).
            if (RightHand.GripPressed && !RightHand.Trigger && RightHand.Zone != VrToolBelt.Zone.None && !VrToolFit.Blocks(RightHand.Node)) Draw(RightHand, RightHand.Zone);
            if (LeftHand.GripPressed && !LeftHand.Trigger && LeftHand.Zone != VrToolBelt.Zone.None && !VrToolFit.Blocks(LeftHand.Node)) Draw(LeftHand, LeftHand.Zone);
            // The charges come into a hand that closed round one (TakeCharges), once the game lets the tool change.
            if (chargesTo != null)
            {
                if (!chargesTo.GripDown || Time.unscaledTime > chargesUntil) chargesTo = null;
                else if (Draw(chargesTo, VrToolBelt.Zone.DemoCharge, true)) chargesTo = null;
            }
            // Grip pressed right at the other hand's grip takes the tool out of that hand.
            foreach (var each in Hands)
                if (each.GripPressed && !each.Trigger && each.Zone == VrToolBelt.Zone.None && !VrToolFit.Blocks(each.Node)) HandOver(each);
            // The second hand letting go puts its tool away; the first one hands the game the second tool, if there is one.
            var second = Of(VrHand.SecondHand);
            if (second != null && !second.GripDown) VrDualTools.PutAway();
            var hidden = Of(VrHand.HiddenHand);
            if (hidden != null && !hidden.GripDown) VrDualTools.Forget();
            var tool = Of(VrHand.GameToolHand);
            // The demo charges held with both hands (VrToolSupport): the hand that had them opens. With the charges put on
            // by hand the charge leaves it as a thing of its own and the other hand holds it where it took hold
            // (VrChargeByHand.HandTo); else the other hand has the charges as the game's tool.
            var handedOver = false;
            if (!tool.GripDown && tool.Vr.Tool == EquipmentController.Equipment.DemoCharge
                && VrToolSupport.Supporter(tool.Input) is VrHand keeper && keeper.Input.Grip.Down)
            {
                if (chargeGripDown && VrChargeByHand.LetsGo(tool.Input, true))
                {
                    if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {tool.Name} hand lets go of the demo charge, the {keeper.Name} hand holds it");
                    VrChargeByHand.HandTo(keeper.Input);
                    handedOver = true;
                }
                else if (chargeLetGoAt < 0f)
                {
                    if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {tool.Name} hand lets go of the demo charges, the {keeper.Name} hand has them");
                    VrHand.TakeGameTool(keeper, EquipmentController.Equipment.DemoCharge);
                    holsterPulses = 0;
                    tool = Of(VrHand.GameToolHand);
                }
            }
            var lettingGo = ChargeLetGo(tool, handedOver);
            if (tool.GripPressed) holsterPulses = 0;
            else if (!tool.GripDown && !lettingGo) Holster();

            second = Of(VrHand.SecondHand);
            tool = Of(VrHand.GameToolHand);
            // An empty tool hand only interacts: the demo charges keep listening for their fire action after being put
            // away, and a trigger pulled with the empty hand took them out behind the game's back, leaving their red
            // placement marker stuck in the view (DemoChargeController.EquipDemoCharge).
            var empty = !FindEquipment() || equipment.IsNothingEquipped;
            foreach (var each in Hands)
            {
                if (each == second) Buttons(each, VrDualTools.Second);
                else if (each == tool && !empty) Buttons(each, equipment.CurrentEquipment);
                else if (each == tool) Interact(each);
                else Interact(each);
            }
            // A charge let go by opening the grip leaves the hand as with the trigger (ChargeLetGo).
            if (chargeFire)
            {
                chargeFire = false;
                tool.Now[(int)Action.Fire] = true;
            }
            // Interacting reaches the game from either hand: the game's interaction code reads the tool hand's actions.
            foreach (var each in Hands)
                if (each != tool && each.Now[(int)Action.Interact]) tool.Now[(int)Action.Interact] = true;
            // A lever held is used by turning it only (VrLever), not by A.
            var offered = VrClimb.HeldInteractable();
            if (VrLever.Holds || VrNacelle.Holds || VrLever.Turnable(offered) || VrNacelle.Is(offered)) tool.Now[(int)Action.Interact] = false;
            // A demo charge on a wall is taken off by the hand that holds it (VrChargeDisarm), not by the game's hand.
            if (VrChargeDisarm.Holds) tool.Now[(int)Action.Interact] = false;
            // A device stripped for its part is stripped by the hand that holds it (VrPullOff), not by its prompt's button.
            // Only while the device is what is offered: with a thing to collect in the other hand, the button is that
            // thing's (review, 2026-11-23: its prompt showed and A did nothing).
            if (VrPullOff.Extracting && offered != null && VrPullOff.Extractable(offered)) tool.Now[(int)Action.Interact] = false;
            if (HoldInteract) tool.Now[(int)Action.Interact] = true;
            if (interactOnce)
            {
                tool.Now[(int)Action.Interact] = true;
                interactOnce = false;
            }
            LogChanges();
            ReelWatch();
        }

        // The game switches the grapple's reeling in on and off only at the moment its action is pressed or released
        // (GrapplingHook.Update: mIsRetracting is set from the action's state at those two edges). A release it does
        // not get leaves the reel running: the rope goes on shortening and pulls ever harder (Raik, 2026-11-22: holding
        // a part and pulling himself to the station, a short press went on reeling and seemed to speed up). Why a
        // release should go missing is not found; so here the reel is stopped when the game still reels a tenth of a
        // second after neither the hand that works the grapple nor a key or gamepad holds the action, and the log says
        // how the hands stood, to find the cause.
        private static readonly AccessTools.FieldRef<GrapplingHook, bool> Reeling = AccessTools.FieldRefAccess<GrapplingHook, bool>("mIsRetracting");
        private const float ReelGrace = 0.1f;
        private static float reelLooseSince = -1f;
        private static int reelLogs;

        private static void ReelWatch()
        {
            var hook = GameRefs.Grapple;
            if (hook != null && !hook.IsRetracting) ReelStart(hook);
            if (hook == null || !hook.IsRetracting)
            {
                reelLooseSince = -1f;
                return;
            }
            var second = VrDualTools.Second == EquipmentController.Equipment.GrappleHook;
            var hand = Of(second ? VrHand.SecondHand : VrHand.GameToolHand);
            var held = hand != null && hand.Now[(int)Action.Retract];
            var keyed = LynxControls.Instance != null && LynxControls.Instance.GetInputIsPressed(GameplayActions.GameplayActionSet.RetractionModifier);
            if (held || keyed)
            {
                reelLooseSince = -1f;
                return;
            }
            if (reelLooseSince < 0f)
            {
                reelLooseSince = Time.unscaledTime;
                return;
            }
            if (Time.unscaledTime - reelLooseSince < ReelGrace) return;
            reelLooseSince = -1f;
            Reeling(hook) = false;
            if (reelLogs++ < 20)
                Plugin.Log.LogWarning($"Tool control: the grapple went on reeling in with its button released, stopped (grapple {(second ? "as the second tool" : "as the game's tool")} in the {(hand != null ? hand.Name : "no")} hand, "
                    + $"left hand {VrHand.Left.State}, right hand {VrHand.Right.State}, B {(hand != null && hand.Input.Secondary.Down ? "down" : "up")}, trigger {(hand != null && hand.Trigger ? "down" : "up")})");
        }

        // The other way round: a press the game did not get (it reads the edge only once the rope is fixed, so B pressed
        // as the rope still flew was lost, and B did nothing until pressed again; Raik, 2026-11-27): while the hand that
        // works the grapple holds its reel and the rope is fixed, the game reels.
        private static void ReelStart(GrapplingHook hook)
        {
            var rope = RopeOf(hook);
            if (rope == null || !rope.IsInitialized || rope.IsTraveling) return;
            var second = VrDualTools.Second == EquipmentController.Equipment.GrappleHook;
            var hand = Of(second ? VrHand.SecondHand : VrHand.GameToolHand);
            if (hand == null || !hand.Now[(int)Action.Retract]) return;
            Reeling(hook) = true;
            if (reelLogs++ < 20) Plugin.Log.LogInfo("Tool control: the grapple's reel held but not reeling (its press came before the rope was fixed), reeling now");
        }

        // The rope pulls as long as the reel is held, no longer (Raik, 2026-11-27: grappled to the station's wall, he
        // went on speeding up with the button let go, and at times pressed long for nothing). The game shortens the
        // rope's length while reeling (LaserRope.HandleRopeRetraction) and pulls with a spring whenever the ends are
        // farther apart than that (GetPositionForceInfo), by the whole way to the end: reeled faster than one moves, the
        // length runs ahead, and after letting go one is pulled on until within it again; pressed again, nothing pulls
        // until the length has come down below how far one is. So here the length is set to how far apart the ends are
        // when reeling stops (if shorter) and when it starts (if longer); what speed one has stays.
        // Also in the flat game, while the mod is loaded (Raik, 2026-11-27: VR off with F3, the fix stays): its own step
        // in VrFrame, which runs with VR off as well, and a key or gamepad that holds the reel starts it there too.
        internal static readonly AccessTools.FieldRef<GrapplingHook, LaserRope> RopeOf = AccessTools.FieldRefAccess<GrapplingHook, LaserRope>("m_GrapplingRope");
        internal static readonly AccessTools.FieldRef<LaserRope, float> RopeLength = AccessTools.FieldRefAccess<LaserRope, float>("mTotalLength");
        private const float ShortestRope = 0.5f;
        private static bool wasReeling;

        public static void ReelLength()
        {
            var hook = GameRefs.Grapple;
            var rope = hook != null ? RopeOf(hook) : null;
            var fixedRope = rope != null && rope.IsInitialized && !rope.IsTraveling
                && rope.StartAnchorData.Anchor != null && rope.EndAnchorData.Anchor != null;
            if (fixedRope && !hook.IsRetracting && LynxControls.Instance != null
                && LynxControls.Instance.GetInputIsPressed(GameplayActions.GameplayActionSet.RetractionModifier))
            {
                Reeling(hook) = true;
                if (reelLogs++ < 40) Plugin.Log.LogInfo($"Tool control: the grapple's reel key held but not reeling (its press came before the rope was fixed), reeling now ({(VrXr.IsRunning ? "VR" : "flat")})");
            }
            var reeling = fixedRope && hook.IsRetracting;
            if (fixedRope && reeling != wasReeling)
            {
                var apart = Vector3.Distance(rope.StartAnchorData.WorldAttachPoint, rope.EndAnchorData.WorldAttachPoint);
                var length = RopeLength(rope);
                var to = reeling ? Mathf.Min(length, Mathf.Max(ShortestRope, apart)) : Mathf.Max(length, apart);
                if (Mathf.Abs(to - length) > 0.01f)
                {
                    RopeLength(rope) = to;
                    if (reelLogs++ < 40)
                        Plugin.Log.LogInfo($"Tool control: the grapple {(reeling ? "starts" : "stops")} reeling, its rope {length:0.00} m long for ends {apart:0.00} m apart, set to {to:0.00} m (mass ratio {hook.GrappledMassRatio:0.00}, {(VrXr.IsRunning ? "VR" : "flat")})");
                }
            }
            wasReeling = reeling;
        }

        // The tool actions of one hand's buttons, for the tool it holds.
        private static void Buttons(Hand hand, EquipmentController.Equipment held)
        {
            var tethers = VrTetherMode.Applies(held);
            if (hand.Trigger && !hand.TriggerDown)
            {
                hand.TriggerTethers = tethers;
                hand.TriggerAnchored = false;
                if (tethers && VrAim.PointsAt(VrDualTools.Holds(hand.Node), out var hit))
                {
                    hand.TriggerAnchored = true;
                    VrTetherMode.Begin(hand.Node, hit);
                }
            }
            if (!hand.Trigger || !hand.TriggerTethers) VrTetherMode.End(hand.Node);
            hand.TriggerDown = hand.Trigger;
            // A trigger that places a tether neither grapples nor makes A throw or B reel in.
            var trigger = hand.Trigger && !hand.TriggerTethers;
            var now = hand.Now;
            now[(int)Action.Fire] = trigger;

            var a = hand.Input.Primary.Down;
            if (a && !hand.ADown)
            {
                hand.AThrows = trigger;
                hand.ADownAt = Time.unscaledTime;
                hand.ALong = false;
                // In the tether mode A works the tethers: a tap lets go of the one the hand points at, held it recalls
                // them all. Pointing at a tether it neither throws nor interacts.
                hand.ATether = tethers && !trigger ? VrAim.TetherAt(VrHand.SecondHand == hand.Vr) : null;
                hand.ATethers = tethers && !trigger;
            }
            if (hand.ATethers)
            {
                if (a && !hand.ALong && Time.unscaledTime - hand.ADownAt >= LongPress)
                {
                    hand.ALong = true;
                    // Recalling is a single press.
                    now[(int)Action.Recall] = true;
                }
                if (!a && hand.ADown && !hand.ALong && hand.ATether != null) VrTetherMode.LetGo(hand.ATether);
            }
            if (!a) hand.ATether = null;
            hand.ADown = a;
            // On the cutter A switches the cut's angle; there is nothing to throw, and the other hand interacts.
            if (held == EquipmentController.Equipment.CuttingTool) now[(int)Action.Angle] = a;
            else if (!(hand.ATethers && (hand.ATether != null || hand.ALong)))
            {
                // The grapple pushes with its throw action, held to charge, also at a control: those are for empty hands, and
                // PushPatch keeps them from stopping the push. It aims along the grapple, as its raycast uses the aim camera.
                var pushes = held == EquipmentController.Equipment.GrappleHook && !tethers;
                now[(int)Action.Interact] = a && !hand.AThrows && !pushes;
                now[(int)Action.Throw] = a && (hand.AThrows || pushes);
            }

            var b = hand.Input.Secondary.Down;
            // The demo charges and their detonator are drawn at places of their own (behind the back, at the hip), so
            // B no longer changes between them, nor works the tethers from here (Raik, 2026-11-18); in the left hand Y
            // brakes instead (VrControls).
            if (held == EquipmentController.Equipment.DemoCharge)
            {
                hand.BDown = b;
                hand.BLong = hand.BTether = hand.BReels = false;
                return;
            }
            if (b && !hand.BDown)
            {
                hand.BDownAt = Time.unscaledTime;
                hand.BLong = hand.BTether = false;
                hand.BReels = trigger;
            }
            now[(int)Action.Retract] = b && hand.BReels;
            if (hand.BReels)
            {
                hand.BDown = b;
                return;
            }
            // On the grapple B only switches between grappling and placing tethers, however long it is held: tethers are
            // placed and recalled in the tether mode, as Marc asked, so a slow tap never places or recalls one.
            var grapple = held == EquipmentController.Equipment.GrappleHook;
            if (b && !hand.BLong && !grapple && Time.unscaledTime - hand.BDownAt >= LongPress)
            {
                hand.BLong = true;
                hand.BTether = VrAim.PointsAtSomething(VrHand.SecondHand == hand.Vr);
                // Recalling is a single press.
                now[(int)Action.Recall] = !hand.BTether;
            }
            now[(int)Action.Tether] = (b && hand.BTether) || (hand.Trigger && hand.TriggerTethers && hand.TriggerAnchored);
            // A tap switches the mode when it ends, so a long press never does. The grapple switches the mod's own mode
            // (VrTetherMode), not while its trigger is held.
            var tap = !b && hand.BDown && !hand.BLong;
            if (grapple)
            {
                if (tap && !hand.Trigger) VrTetherMode.Toggle(hand.Input.Device);
            }
            else now[(int)Action.ToolMode] = tap;
            hand.BDown = b;
        }

        // A of an empty hand: interact (with the trigger held too, since there is nothing to throw).
        private static void Interact(Hand hand)
        {
            var a = hand.Input.Primary.Down;
            hand.AThrows = hand.ATethers = false;
            hand.ATether = null;
            hand.ADown = a;
            hand.BDown = hand.TriggerDown = false;
            VrTetherMode.End(hand.Node);
            hand.Now[(int)Action.Interact] = a;
        }

        // The grip pressed this frame, and the belt zone the hand is in (VrHand.Zone). VrInput follows the grip also while the tools do
        // not aim from the hand, so a grip held through such a moment (tracking lost) does not draw again afterwards.
        private static void Read(Hand hand, bool active)
        {
            hand.GripPressed = false;
            hand.Vr.Zone = VrToolBelt.Zone.None;
            if (!hand.Input.Valid) return;
            hand.GripPressed = active && hand.Input.Grip.Pressed;
            // No buzz while the trigger is held: the grip does not draw then (flying with the left hand, or firing).
            if (active) hand.Vr.Zone = VrToolBelt.Update(hand.Input, hand.Trigger);
        }

        // Raik, 2026-11-18: a hand that grips right at the grip of the cutter or the grapple in the other hand takes the
        // tool over; further along the tool it only takes hold of it as before (VrToolSupport). The grips are the two
        // controllers', HandOverReach apart at most, in real meters: two hands side by side on one grip.
        // Not the demo charges: they are held with both hands, and go over when the first hand lets go (VrToolSupport).
        private const float HandOverReach = 0.11f;
        private static int handOverMisses;

        private static void HandOver(Hand hand)
        {
            var other = hand == LeftHand ? RightHand : LeftHand;
            if (hand.Vr.State != HandState.Empty || !other.GripDown || !FindEquipment()) return;
            var second = VrDualTools.Second != EquipmentController.Equipment.None && VrHand.SecondHand == other.Vr;
            EquipmentController.Equipment held;
            if (second) held = VrDualTools.Second;
            else if (other.Vr == VrHand.GameToolHand && !equipment.IsNothingEquipped) held = equipment.CurrentEquipment;
            else return;
            if (held != EquipmentController.Equipment.CuttingTool && held != EquipmentController.Equipment.GrappleHook) return;
            if (!hand.Input.TryGetPosition(out var at) || !other.Input.TryGetPosition(out var grip)) return;
            var apart = (at - grip).magnitude;
            if (apart > HandOverReach)
            {
                if (apart < 0.5f && handOverMisses++ < 30)
                    Plugin.Log.LogInfo($"Tool control: {hand.Name} grip pressed {apart * 100f:0} cm from the grip of the {held} in the other hand: too far to take it over");
                return;
            }
            if (second) VrDualTools.TakeOver(hand.Node);
            else VrHand.TakeGameTool(hand.Vr, held);
            holsterPulses = 0;
            hand.Input.Buzz(0.4f, 0.05f);
            if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {hand.Name} hand takes the {held} out of the other hand, gripped {apart * 100f:0} cm from its grip");
        }

        // With the demo charges put on by hand (VrChargeByHand): the hand that holds them opens its grip away from their
        // place on the body. A charge leaves the hand as with the trigger, onto the wall or afloat, and only then the
        // charges are put away. True while that charge is still on its way out, at most ChargeOutTime.
        private const float ChargeOutTime = 0.5f;
        private static bool chargeGripDown;
        private static bool chargeFire;
        private static float chargeLetGoAt = -10f;

        private static bool ChargeLetGo(Hand tool, bool evenAtItsPlace)
        {
            var down = tool.GripDown;
            var was = chargeGripDown;
            chargeGripDown = down;
            if (down)
            {
                chargeLetGoAt = -10f;
                chargeFire = false;
                return false;
            }
            // With the charges placed the game's way and extended tool physics: one charge stays afloat where the hand
            // was, and the charges are put away at once.
            if (was && !evenAtItsPlace && VrChargeByHand.LetGoAfloat(tool.Input))
            {
                if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {tool.Name} hand lets a demo charge go afloat, at {VrToolBelt.ChargePlace(tool.Input)}");
                return false;
            }
            if (was && VrChargeByHand.LetsGo(tool.Input, evenAtItsPlace))
            {
                chargeLetGoAt = Time.unscaledTime;
                chargeFire = true;
                if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {tool.Name} hand lets a demo charge go, at {VrToolBelt.ChargePlace(tool.Input)}");
            }
            return Time.unscaledTime - chargeLetGoAt < ChargeOutTime && VrChargeByHand.OutAt < chargeLetGoAt;
        }

        // Grip pressed at a zone of the tool belt: that tool goes into this hand. Through the game's own selection keys
        // (EquipmentController.Update), which check whether the tool may change. A tool the other hand holds is not at
        // its place: the reach takes nothing (HeldByOther); one that is out but not held (let go, afloat) comes into
        // this hand. With the cutter or the grapple in the other hand, the other one of the two joins it in this hand
        // (VrDualTools).
        // asTool: the demo charges as the game's tool, also with the charges put on by hand. False if the game does not let
        // the tool change now.
        // Whether the game holds that tool back now. Its own EquipmentController.IsEquipmentBlocked also counts the tool
        // wheel (ToolMenu) being blocked, and the tutorial keeps the wheel blocked while it hands out the tools one by one,
        // but its select keys (EquipmentController.Update) only ask about the tool's own action. Raik (2026-11-26): after
        // Weaver says to take the grapple it could not be taken in VR, with F3 (flat) it could. So the hand asks as the
        // keys do.
        private static bool Blocked(EquipmentController.Equipment tool)
        {
            var blocker = ActionBlockerService.Instance;
            if (blocker == null) return false;
            GameplayActions.GameplayActionSet action;
            switch (tool)
            {
                case EquipmentController.Equipment.GrappleHook: action = GameplayActions.GameplayActionSet.SelectGrapple; break;
                case EquipmentController.Equipment.CuttingTool: action = GameplayActions.GameplayActionSet.SelectCutter; break;
                case EquipmentController.Equipment.DemoCharge: action = GameplayActions.GameplayActionSet.SelectDemoCharge; break;
                case EquipmentController.Equipment.Scanner: action = GameplayActions.GameplayActionSet.ActivateScanner; break;
                default: return false;
            }
            var blocked = blocker.IsActionBlocked(LynxControls.ActionSetAndId.FromEnum(action));
            if (blocked && blockedLogs++ < 20) Plugin.Log.LogInfo($"Tool control: the game holds the {tool} back now ({action} blocked)");
            return blocked;
        }

        private static int blockedLogs;

        private static bool Draw(Hand hand, VrToolBelt.Zone zone, bool asTool = false)
        {
            if (zone == VrToolBelt.Zone.Flashlight)
            {
                ToggleFlashlight(hand);
                return true;
            }
            if (!FindEquipment()) return false;
            var tool = zone == VrToolBelt.Zone.Grapple ? EquipmentController.Equipment.GrappleHook
                : zone == VrToolBelt.Zone.Cutter ? EquipmentController.Equipment.CuttingTool
                : zone == VrToolBelt.Zone.DemoCharge || zone == VrToolBelt.Zone.Detonator ? EquipmentController.Equipment.DemoCharge
                : EquipmentController.Equipment.Scanner;
            if (!equipment.CanEquip(tool) || Blocked(tool)) return false;
            // With the charges put on by hand, one comes out from behind the back as a thing of its own (VrChargeByHand).
            if (zone == VrToolBelt.Zone.DemoCharge && !asTool && VrChargeByHand.TakesOut(hand.Input)) return true;
            if (HeldByOther(hand, zone, tool))
            {
                if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {hand.Name} hand reaches for the {zone}'s place, but the other hand holds it: nothing taken");
                return true;
            }
            // The demo charges behind the back and their detonator at the hip are one tool of the game's, in two modes.
            if (tool == EquipmentController.Equipment.DemoCharge && !VrChargeByHand.Draws(zone == VrToolBelt.Zone.Detonator)) return true;
            if (VrDualTools.Second == tool)
            {
                VrDualTools.TakeOver(hand.Node);
                return true;
            }
            var current = equipment.IsNothingEquipped ? EquipmentController.Equipment.None : equipment.CurrentEquipment;
            var other = hand == LeftHand ? RightHand : LeftHand;
            var otherHolds = current != EquipmentController.Equipment.None && other.Vr == VrHand.GameToolHand && other.GripDown;
            if (VrDualTools.Second == EquipmentController.Equipment.None && otherHolds && VrDualTools.CanPair(current, tool))
            {
                // The demo charges stay the game's tool, the other tools join them.
                if (current == EquipmentController.Equipment.DemoCharge) VrDualTools.Add(equipment, tool, hand.Node);
                else
                {
                    VrDualTools.Draw(equipment, current, other.Node, tool);
                    VrHand.TakeGameTool(hand.Vr, tool);
                }
                holsterPulses = 0;
                return true;
            }
            // The scanner hides the other hand's tool until it is put away.
            if (tool == EquipmentController.Equipment.Scanner && otherHolds && VrDualTools.Second == EquipmentController.Equipment.None)
                VrDualTools.Suspend(current, other.Node);
            var taken = current == tool;
            if (!taken)
                now[(int)(zone == VrToolBelt.Zone.Grapple ? Action.Grapple
                    : zone == VrToolBelt.Zone.Cutter ? Action.Cutter
                    : zone == VrToolBelt.Zone.DemoCharge || zone == VrToolBelt.Zone.Detonator ? Action.DemoCharge
                    : Action.Scanner)] = true;
            if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {hand.Name} hand {(taken ? "takes" : "draws")} the {tool}");
            VrHand.TakeGameTool(hand.Vr, tool);
            holsterPulses = 0;
            return true;
        }

        // The tool that place gives is in the other hand, held there with its grip: the place is empty then (Raik,
        // 2026-11-22: reaching for the detonator's or the cutter's place with the other hand made the tool jump into
        // that hand; a tool goes from hand to hand by taking hold of the tool itself). Not the charges behind the
        // back: there is another one as long as there are any.
        private static bool HeldByOther(Hand hand, VrToolBelt.Zone zone, EquipmentController.Equipment tool)
        {
            if (zone == VrToolBelt.Zone.DemoCharge) return false;
            var other = hand == LeftHand ? RightHand : LeftHand;
            if (!other.GripDown) return false;
            if (VrDualTools.Second == tool) return VrDualTools.SecondNode == other.Node;
            if (equipment.IsNothingEquipped || equipment.CurrentEquipment != tool || other.Vr != VrHand.GameToolHand) return false;
            // The game's one tool for charges and detonator: only the detonator counts as its place's tool.
            return zone != VrToolBelt.Zone.Detonator || VrChargeByHand.DetonatorOut;
        }

        // With the charges placed the game's way (Sprengsatzplatzierung = Automatisch): a hand that closed round a demo
        // charge, taken out of the air or off a wall, has the charges as the game's tool from then on, with the preview
        // and the trigger (Raik, 2026-11-18: a charge taken off a wall worked as with Manuell, without the preview).
        // Drawn on the next Update, as a grip pressed behind the back draws them, while the grip stays closed; tried for
        // a second, as the game blocks the tools while its ring is up.
        private static Hand chargesTo;
        private static float chargesUntil;

        public static void TakeCharges(VrInput.Hand input)
        {
            chargesTo = input.IsLeft ? LeftHand : RightHand;
            chargesUntil = Time.unscaledTime + 1f;
        }

        // The flashlight has no code of its own to call: an InputHandlerGameplay on the player runs it when its action is
        // pressed. Pressing that action for the game would need a patch on every frame, so its event runs from here, and
        // only when the game does not block the action.
        private static void ToggleFlashlight(Hand hand)
        {
            var flashlight = GameplayActions.GameplayActionSet.ToggleFlashlight;
            if (ActionBlockerService.Instance.IsActionBlocked(flashlight)) return;
            var handlers = 0;
            foreach (var handler in Object.FindObjectsOfType<InputHandlerGameplay>())
            {
                if (HandlerAction(handler) != flashlight) continue;
                HandlerEvent(handler)?.Invoke();
                handlers++;
            }
            hand.Input.Buzz(0.5f, 0.06f);
            if (logs++ < 60) Plugin.Log.LogInfo($"Tool control: {hand.Name} hand switches the flashlight ({handlers} handler(s))");
        }

        // Grip let go by the hand that holds the tool: the hand stays empty, as Marc wanted, whatever put the tool there
        // (the belt, or the game at the start of a shift). Through the unequip key, which the game ignores for the scanner;
        // that one switches off through EquipmentController.SetEquipment(None), the way the game ends a scan without a
        // previous tool. Once the hand is empty the right hand is the tool hand again.
        private static void Holster()
        {
            if (!FindEquipment() || equipment.IsNothingEquipped)
            {
                holsterPulses = 0;
                VrHand.ResetGameTool();
                return;
            }
            var current = equipment.CurrentEquipment;
            if (current != lastEquipment) holsterPulses = 0;
            lastEquipment = current;
            if (holsterPulses >= MaxHolsterPulses || before[(int)Action.Holster] || !equipment.CanUnequipCurrentEquipment()) return;
            // The other hand still holds the second tool: it becomes the game's tool, and that hand the tool hand.
            if (VrDualTools.Second != EquipmentController.Equipment.None)
            {
                VrDualTools.Promote();
                holsterPulses = 0;
                return;
            }
            holsterPulses++;
            if (current == EquipmentController.Equipment.Scanner)
            {
                // The tool the scanner hid comes back into the hand that still holds it.
                if (VrDualTools.Resume(equipment))
                {
                    holsterPulses = 0;
                    return;
                }
                if (logs++ < 60) Plugin.Log.LogInfo("Tool control: scanner put away");
                SetEquipment.Invoke(equipment, new object[] { EquipmentController.Equipment.None });
            }
            else now[(int)Action.Holster] = true;
        }

        private static bool FindEquipment()
        {
            equipment = GameRefs.Equipment;
            return equipment != null;
        }

        private static void LogChanges()
        {
            if (logs >= 60) return;
            Log(now, before, "");
            Log(LeftHand.Now, LeftHand.Before, " (left)");
            Log(RightHand.Now, RightHand.Before, " (right)");
        }

        private static void Log(bool[] current, bool[] previous, string hand)
        {
            for (var i = 0; i < Count; i++)
            {
                if (current[i] == previous[i]) continue;
                logs++;
                Plugin.Log.LogInfo($"Tool control: {(Action)i} {(current[i] ? "pressed" : "released")}{hand}");
            }
        }

        // The presses for that action as the code of a tool family sees them (VrDualTools.Family): drawing and putting
        // away from both hands, the tool actions from the second hand for the second tool's family, from the tool hand
        // otherwise.
        private static bool Virtual(LynxControls.ActionSetAndId actionSetAndId, int family, out bool[] current, out bool[] previous, out int index)
        {
            current = previous = null;
            index = 0;
            if (!Actions.TryGetValue(actionSetAndId, out var action)) return false;
            index = (int)action;
            if (action >= Action.Grapple)
            {
                current = now;
                previous = before;
                return true;
            }
            var hand = Of(VrDualTools.Routes(family) ? VrHand.SecondHand : VrHand.GameToolHand);
            current = hand.Now;
            previous = hand.Before;
            return true;
        }

        // For VrTutorialControls: whether the controllers press that game action now, from either hand. The tutorial's
        // objectives read the game's actions themselves, which the controllers never press. Drawing any tool counts as
        // opening the tool wheel (ToolMenu), which VR does not have.
        internal static bool Presses(GameplayActions.GameplayActionSet action)
        {
            if (action == GameplayActions.GameplayActionSet.ToolMenu)
                return now[(int)Action.Grapple] || now[(int)Action.Cutter] || now[(int)Action.DemoCharge] || now[(int)Action.Scanner];
            if (!Actions.TryGetValue(action, out var mapped)) return false;
            var index = (int)mapped;
            return mapped >= Action.Grapple ? now[index] : LeftHand.Now[index] || RightHand.Now[index];
        }

        public static bool GetInputWasPressed(LynxControls controls, LynxControls.ActionSetAndId actionSetAndId, int family) =>
            controls.GetInputWasPressed(actionSetAndId) || (Virtual(actionSetAndId, family, out var n, out var b, out var i) && n[i] && !b[i]);

        public static bool GetInputIsPressed(LynxControls controls, LynxControls.ActionSetAndId actionSetAndId, int family) =>
            controls.GetInputIsPressed(actionSetAndId) || (Virtual(actionSetAndId, family, out var n, out _, out var i) && n[i]);

        public static bool GetInputIsHolding(LynxControls controls, LynxControls.ActionSetAndId actionSetAndId, int family) =>
            controls.GetInputIsHolding(actionSetAndId) || (Virtual(actionSetAndId, family, out var n, out var b, out var i) && n[i] && b[i]);

        public static bool GetInputWasReleased(LynxControls controls, LynxControls.ActionSetAndId actionSetAndId, int family) =>
            controls.GetInputWasReleased(actionSetAndId) || (Virtual(actionSetAndId, family, out var n, out var b, out var i) && !n[i] && b[i]);
    }

    // Redirects the input polls in the tool classes to VrToolInput (see there).
    [HarmonyPatch]
    internal static class ToolInputPatch
    {
        private static readonly Dictionary<MethodInfo, MethodInfo> Replacements = new[]
        {
            nameof(LynxControlExtensions.GetInputWasPressed), nameof(LynxControlExtensions.GetInputIsPressed),
            nameof(LynxControlExtensions.GetInputIsHolding), nameof(LynxControlExtensions.GetInputWasReleased),
        }.ToDictionary(
            name => AccessTools.Method(typeof(LynxControlExtensions), name, new[] { typeof(LynxControls), typeof(LynxControls.ActionSetAndId) }),
            name => AccessTools.Method(typeof(VrToolInput), name));

        private static IEnumerable<MethodBase> TargetMethods() =>
            GameTools.MethodsCalling(GameTools.Redirect.Input, "Tool control", Replacements.Keys);

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions, MethodBase original)
        {
            var replaced = 0;
            foreach (var instruction in instructions)
            {
                if (instruction.operand is MethodInfo called && Replacements.TryGetValue(called, out var replacement))
                {
                    // The replacements take the family of the code polling (VrDualTools) as a third argument.
                    foreach (var load in VrDualTools.LoadFamily(instruction, original)) yield return load;
                    instruction.operand = replacement;
                    replaced++;
                }
                yield return instruction;
            }
            PatchReport.Count("Tool control", original, replaced, "input poll(s)");
        }
    }
}

namespace ShipbreakerVR
{
    // The demo charges' placement marker goes by the game's own idea of the tool in hand, which can stay on them after
    // they were put away: the marker then stayed in the view. With another tool or none in the game's hand it goes.
    [HarmonyPatch]
    internal static class ChargeMarkerPatch
    {
        private static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("BBI.Unity.Game.DemoChargeController"), "Update");

        private static readonly AccessTools.FieldRef<DemoChargeController, StructurePart> Target =
            AccessTools.FieldRefAccess<DemoChargeController, StructurePart>("mPlacementTarget");
        private static readonly MethodInfo Clear = AccessTools.Method(typeof(DemoChargeController), "ClearPlacementData");

        private static void Postfix(DemoChargeController __instance)
        {
            if (!VrXr.IsRunning || Target(__instance) == null) return;
            var equipment = GameRefs.Equipment;
            if (equipment == null || (!equipment.IsNothingEquipped && equipment.CurrentEquipment == EquipmentController.Equipment.DemoCharge)) return;
            Clear.Invoke(__instance, null);
        }
    }
}

namespace ShipbreakerVR
{
    // The game's grapple does not push while a control is in view. Controls are for empty hands here, so to it there is none.
    [HarmonyPatch]
    internal static class PushPatch
    {
        private static readonly MethodInfo Current = AccessTools.PropertyGetter(typeof(InteractionController), nameof(InteractionController.CurrentInteractable));

        private static MethodBase TargetMethod() => AccessTools.Method(AccessTools.TypeByName("GrapplingHook"), "UpdateGrapplingHook");

        private static InteractableObject NoControl(InteractionController controller) => VrAim.Active ? null : controller.CurrentInteractable;

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            foreach (var instruction in instructions)
            {
                if (instruction.operand is MethodInfo called && called == Current)
                {
                    instruction.opcode = OpCodes.Call;
                    instruction.operand = AccessTools.Method(typeof(PushPatch), nameof(NoControl));
                }
                yield return instruction;
            }
        }
    }
}
