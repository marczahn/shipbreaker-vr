using System.Collections.Generic;
using BBI.Unity.Game;
using UnityEngine;

namespace ShipbreakerVR
{
    // The tools in the hands knock loose things aside (Raik, 2026-12-06), as the hands do (VrArmPush), but harder: a tool
    // is rigid and weighs ToolWeight (5 kg), not a soft glove, "plus the movement". With extended tool physics only, as
    // that is what lets the tools meet things at all (VrToolCollide).
    // A blow is reckoned as one of a body of the tool's mass (ToolWeight plus a share of the arm behind it, ArmMass) into
    // the thing at the speed the tool goes into it there, a little elastic (Bounce): the thing gets
    // (1 + Bounce) * M / (M + m) of that speed. A screw flies off faster than the tool went, a 100 kg fragment hardly moves.
    //   - Light things (up to LightMass): the tool goes through them as through nothing (VrToolCollide passes them), and
    //     each frame it is in one it pushes it on, the first frame with the bounce, after that without: what the tool
    //     goes on pushing goes along with it, the lighter the sooner.
    //   - Heavier things (up to Heaviest): the tool stops at them as at a wall, and gets one blow in as it comes to one.
    // The speed is the controller's way into the thing at the point the tool touches it, not the tool's own: held off at a
    // heavier thing the tool does not move, but the blow is the arm's. Swept along its way since the last frame in steps,
    // so a fast swing through a small part still meets it. What either hand holds, a tool afloat, the player's own body
    // and a part just let go (VrArmPush.Spares) are left alone. A buzz in the hand for each blow.
    internal static class VrToolPush
    {
        // In kg: the arm's share behind the tool, the lightest that stops the tool, the heaviest that is struck at all.
        private const float ArmMass = 3f;
        private const float LightMass = 25f;
        private const float Heaviest = 2000f;
        // How elastic a blow is (0: the thing goes with the tool, 1: it bounces off at twice the tool's speed for a
        // feather), and the slowest blow and the fastest thing, in m/s at world scale 1. Faster tool moves are a jump
        // of the tracking.
        private const float Bounce = 0.5f;
        private const float From = 0.3f;
        private const float MostSpeed = 10f;
        private const float Jump = 15f;
        // The tool's shape grown by this for finding what it touches, and the longest step of its sweep, in meters at
        // world scale 1; most steps a frame.
        private const float Margin = 0.015f;
        private const float StepLength = 0.03f;
        private const int MostSteps = 8;

        private sealed class Swing
        {
            public bool Known;
            public int Frame;
            public Vector3 At, Wanted;
            public Quaternion Turn, WantedTurn;
            public readonly HashSet<Rigidbody> Touched = new HashSet<Rigidbody>();
            public readonly HashSet<Rigidbody> TouchedNow = new HashSet<Rigidbody>();
        }

        private static readonly Swing[] Swings = { new Swing(), new Swing() };
        private static readonly Collider[] Found = new Collider[32];
        private static readonly HashSet<Rigidbody> Met = new HashSet<Rigidbody>();
        private static int logs;

        private static bool On => VrSettings.ToolPhysics != null && VrSettings.ToolPhysics.Value && VrXr.IsRunning;

        private static float ToolMass => (VrSettings.ToolWeight != null ? Mathf.Max(VrSettings.ToolWeight.Value, 0.5f) : 5f) + ArmMass;

        // Whether the tools go through that thing and knock it aside instead of stopping at it (VrToolCollide).
        public static bool Passes(Collider collider)
        {
            if (!On || collider == null) return false;
            var body = collider.attachedRigidbody;
            return body != null && !body.isKinematic && body.mass > 0f && body.mass <= LightMass && Pushable(body, VrToolCollide.Player());
        }

        private static bool Pushable(Rigidbody body, Rigidbody player) =>
            body != null && body != player && !body.isKinematic && body.mass > 0f && body.mass <= Heaviest
            && (player == null || !body.transform.IsChildOf(player.transform))
            && body != VrClimb.HeldBody(VrInput.Left) && body != VrClimb.HeldBody(VrInput.Right)
            && !VrLooseTools.Owns(body) && !VrArmPush.Spares(body);

        // From VrFrame, late, once the tools are placed.
        public static void LateUpdate()
        {
            var player = VrToolCollide.Player();
            var rig = VrCamera.Instance != null ? VrCamera.Instance.transform.parent : null;
            var dt = Time.deltaTime;
            for (var h = 0; h < 2; h++)
            {
                var swing = Swings[h];
                var hand = VrHand.Both[h];
                var tool = hand.Tool;
                if (!On || player == null || rig == null || dt <= 0f || !hand.HoldsTool
                    || (tool != EquipmentController.Equipment.CuttingTool && tool != EquipmentController.Equipment.GrappleHook)
                    || !VrToolCollide.TryGetPose(hand.Input, out var pivot, out var back, out var turn, out var wanted, out var boxes, out var length))
                {
                    swing.Known = false;
                    swing.Touched.Clear();
                    continue;
                }
                var at = pivot + back;
                if (swing.Known && swing.Frame == Time.frameCount - 1)
                    Strike(swing, hand, tool, player, rig, dt, at, turn, pivot, wanted, boxes, length);
                else swing.Touched.Clear();
                swing.Known = true;
                swing.Frame = Time.frameCount;
                swing.At = at;
                swing.Turn = turn;
                swing.Wanted = pivot;
                swing.WantedTurn = wanted;
            }
        }

        private static void Strike(Swing swing, VrHand hand, EquipmentController.Equipment tool, Rigidbody player, Transform rig, float dt,
            Vector3 at, Quaternion turn, Vector3 wantedAt, Quaternion wanted, VrToolCollide.Box[] boxes, float length)
        {
            var scale = VrCamera.WorldScale;
            // How far the tool went since the last frame, at its far end: the steps of the sweep.
            var reach = boxes != null && boxes.Length > 0 ? Far(boxes) : length;
            var travel = rig.TransformVector(at - swing.At).magnitude + Quaternion.Angle(swing.Turn, turn) * Mathf.Deg2Rad * reach;
            if (travel / dt > Jump * scale)
            {
                swing.Touched.Clear();
                return;
            }
            var steps = Mathf.Clamp(Mathf.CeilToInt(travel / (StepLength * scale)), 1, MostSteps);
            swing.TouchedNow.Clear();
            Met.Clear();
            var margin = Margin * scale;
            for (var s = 1; s <= steps; s++)
            {
                var f = (float)s / steps;
                var stepAt = rig.TransformPoint(Vector3.Lerp(swing.At, at, f));
                var stepTurn = rig.rotation * Quaternion.Slerp(swing.Turn, turn, f);
                if (boxes != null && boxes.Length > 0)
                {
                    foreach (var box in boxes)
                    {
                        var center = stepAt + stepTurn * box.Center;
                        var half = (box.Part != null ? box.Full : box.Half) + Vector3.one * margin;
                        var count = Physics.OverlapBoxNonAlloc(center, half, Found, stepTurn * box.Turn, ~0, QueryTriggerInteraction.Ignore);
                        Each(count, center, swing, hand, tool, player, rig, dt, at, turn, wantedAt, wanted);
                    }
                }
                else
                {
                    var forward = stepTurn * Vector3.forward;
                    var start = stepAt + forward * (VrToolCollide.ViewFromGrip * scale);
                    var end = stepAt + forward * Mathf.Max(length, VrToolCollide.ViewFromGrip * scale);
                    var count = Physics.OverlapCapsuleNonAlloc(start, end, VrToolCollide.ViewRadius * scale + margin, Found, ~0, QueryTriggerInteraction.Ignore);
                    Each(count, (start + end) * 0.5f, swing, hand, tool, player, rig, dt, at, turn, wantedAt, wanted);
                }
            }
            swing.Touched.Clear();
            swing.Touched.UnionWith(swing.TouchedNow);
        }

        // The farthest a box of the tool reaches from the grip.
        private static float Far(VrToolCollide.Box[] boxes)
        {
            var far = 0f;
            foreach (var box in boxes) far = Mathf.Max(far, box.Center.magnitude + box.Half.magnitude);
            return far;
        }

        private static void Each(int count, Vector3 center, Swing swing, VrHand hand, EquipmentController.Equipment tool, Rigidbody player, Transform rig,
            float dt, Vector3 at, Quaternion turn, Vector3 wantedAt, Quaternion wanted)
        {
            for (var i = 0; i < count; i++)
            {
                var collider = Found[i];
                var body = collider.attachedRigidbody;
                if (!Pushable(body, player) || !Met.Add(body)) continue;
                var light = body.mass <= LightMass;
                var first = !swing.Touched.Contains(body);
                swing.TouchedNow.Add(body);
                // A heavier thing gets one blow as the tool comes to it.
                if (!light && !first) continue;
                var contact = collider.ClosestPoint(center);
                // The controller's way at that point of the tool: the point taken onto the tool as it is, then where the
                // wanted pose had it last frame and has it now.
                var onTool = Quaternion.Inverse(turn) * (rig.InverseTransformPoint(contact) - at);
                var now = wantedAt + wanted * onTool;
                var before = swing.Wanted + swing.WantedTurn * onTool;
                var toolSpeed = rig.TransformVector(now - before) / dt;
                var into = toolSpeed - (body.GetPointVelocity(contact) - player.velocity);
                var speed = into.magnitude;
                if (speed < From * VrCamera.WorldScale) continue;
                var way = into / speed;
                var mass = ToolMass;
                var change = Mathf.Min((first ? 1f + Bounce : 1f) * mass / (mass + body.mass) * speed, MostSpeed * VrCamera.WorldScale);
                body.AddForceAtPosition(way * (change * body.mass), contact, ForceMode.Impulse);
                if (first) hand.Input.Buzz(Mathf.Lerp(0.2f, 0.9f, Mathf.InverseLerp(0.3f, 4f, speed / VrCamera.WorldScale)), 0.05f);
                if (first && logs++ < 60)
                    Plugin.Log.LogInfo($"Tool push: {hand.Name} {tool} {(light ? "knocks" : "strikes")} '{collider.name}' ('{body.name}' {body.mass:0.0} kg) at {speed / VrCamera.WorldScale:0.00} m/s, "
                        + $"{change / VrCamera.WorldScale:0.00} m/s more (as {mass:0} kg{(light ? ", the tool goes through it" : ", the tool stops at it")})");
            }
        }
    }
}