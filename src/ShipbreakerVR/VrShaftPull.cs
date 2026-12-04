using System.Collections.Generic;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // The processor's and the furnace's pull reaches the whole shaft, up to its walls (Raik, 2026-11-29: parts at the
    // shaft's wall stayed there). The game pulls with three boxes in a row per machine (ForceVolume, Flow_Right_Gentle,
    // _Moderate and _Heavy_<machine>), 18 by 18 m across in the bay, along the shaft's axis only and up to about 0.6 m/s;
    // what lies beside the boxes, at the walls of the shaft's mouth, gets no pull at all. Here, for each machine, the
    // shaft is measured once with rays from its axis outwards, in slices from the end of the Moderate box out to the
    // mouth, and the parts in it get
    //   - outside the game's boxes, a pull along the axis like the game's (Axial, up to MaxAxial),
    //   - farther than Inner from the axis, a pull towards it (Radial, up to MaxRadial), which brings parts off the wall
    //     into the game's flow.
    // With VrSettings.ShaftPullTools (Raik, 2026-12-04) the player's own tools afloat on their lines are pulled too, and
    // by the line the player after them; without it they are left alone.
    // Only loose parts: not the player (layer Gameplay_Player, the player's hierarchy), nothing a hand holds, nothing
    // kinematic or heavier than the game's limit, nothing on a layer the game's pull leaves alone. The game's boxes, its
    // forces and its deadly triggers stay as they are; with the setting off or VR not running, nothing is added.
    internal static class VrShaftPull
    {
        // The game's field is looked up here, guarded: should an update of the game rename it, the pull of the mod is
        // off with one line in the log, and the patch on the game's own pull keeps doing nothing but passing on.
        static VrShaftPull()
        {
            VrSession.OnUnload("shaft pull", Forget);
            try
            {
                Layers = AccessTools.FieldRefAccess<ForceVolume, LayerMask>("m_AffectedLayers");
            }
            catch (System.Exception e)
            {
                broken = true;
                Plugin.Log.LogWarning($"Shaft pull: off, the game's pull boxes are not as expected: {e.Message}");
            }
        }

        private const float Axial = 2.5f;
        private const float MaxAxial = 0.8f;
        private const float Radial = 2f;
        private const float MaxRadial = 0.6f;
        private const float Inner = 7f;
        // Beyond the game's boxes, the shaft is followed outwards this far at most, while walls enclose the slice.
        private const float Outward = 15f;
        private const float Slice = 2f;
        private const float Reach = 40f;
        private const float MaxRadius = 30f;
        private const float Margin = 1.5f;
        // A slice is in the shaft when this many of the eight rays meet a wall within Reach.
        private const int Enclosed = 6;
        private const float Every = 0.25f;
        // The game's m_AffectedMassRange on all of these boxes.
        private const float MaxMass = 17500f;
        // The player's own tools afloat (VrSettings.ShaftPullTools): pulled anywhere in the shaft, also inside the game's
        // boxes (their layer is not one the game's pull takes), harder and faster than parts, so the line to the hip
        // comes taut and draws the player after them.
        private const float ToolAxial = 6f;
        private const float ToolMaxAxial = 2f;

        private static readonly AccessTools.FieldRef<ForceVolume, LayerMask> Layers;
        private static readonly bool broken;
        private static bool noneLogged;
        private static readonly List<string> Gone = new List<string>();
        private static readonly float[] Walls = new float[8];

        private sealed class Machine
        {
            public string Name;
            public ForceVolume Gentle, Moderate, Heavy;
            public BoxCollider[] Boxes;
            public bool Measured;
            public Vector3 End;       // the middle of the Moderate box's inner face, where the deadly trigger begins
            public Vector3 Flow;      // into the machine
            public Vector3 Across, Up;
            public float Length;      // from End out to the mouth
            public float[] Radius;    // per slice from End outwards
            public float MaxR;
            public int Mask;
            public readonly List<Rigidbody> Bodies = new List<Rigidbody>();
        }

        private static readonly HashSet<ForceVolume> Seen = new HashSet<ForceVolume>();
        private static readonly Dictionary<string, Machine> Machines = new Dictionary<string, Machine>();
        private static readonly Collider[] Found = new Collider[512];
        private static readonly RaycastHit[] Hits = new RaycastHit[32];
        private static readonly HashSet<Rigidbody> Unique = new HashSet<Rigidbody>();
        private static bool dirty;
        private static float nextLook;
        private static int playerLayer = -2;
        private static int logs;
        private static int toolLogs;
        private static readonly List<Rigidbody> ToolBodies = new List<Rigidbody>();

        private static int PlayerMask => playerLayer >= 0 ? 1 << playerLayer : 0;

        // From the patch on ForceVolume.FixedUpdate, which runs only while the volume is active and enabled.
        public static void Saw(ForceVolume volume)
        {
            if (broken) return;
            if (Seen.Add(volume)) dirty = true;
        }

        // From VrFrame, each physics step.
        public static void FixedUpdate()
        {
            if (broken || !VrXr.IsRunning || !VrSettings.ShaftPull.Value) return;
            if (dirty) Sort();
            if (Machines.Count == 0) return;
            if (playerLayer == -2) playerLayer = LayerMask.NameToLayer("Gameplay_Player");
            var look = Time.unscaledTime >= nextLook;
            if (look) nextLook = Time.unscaledTime + Every;
            var left = VrClimb.HeldBody(VrInput.Left);
            var right = VrClimb.HeldBody(VrInput.Right);
            var equipment = GameRefs.Equipment;
            var player = equipment != null ? equipment.transform.root : null;
            ToolBodies.Clear();
            if (VrSettings.ShaftPullTools.Value) VrLooseTools.Afloat(ToolBodies);
            foreach (var machine in Machines.Values)
            {
                if (machine.Gentle == null || machine.Moderate == null || !machine.Moderate.isActiveAndEnabled) continue;
                if (!machine.Measured) Measure(machine);
                if (machine.Length <= 0f) continue;
                if (look) Gather(machine, player);
                foreach (var body in machine.Bodies)
                    if (body != null && body != left && body != right) Pull(machine, body, Axial, MaxAxial, false);
                foreach (var body in ToolBodies)
                    if (body != left && body != right) Pull(machine, body, ToolAxial, ToolMaxAxial, true);
            }
        }

        // The game's boxes by machine: Flow_Right_<Gentle|Moderate|Heavy>_<Furnace|Processor> under the same bay.
        private static void Sort()
        {
            dirty = false;
            foreach (var volume in Seen)
            {
                if (volume == null) continue;
                var name = volume.name;
                if (!name.StartsWith("Flow_Right_")) continue;
                var parts = name.Split('_');
                if (parts.Length < 4) continue;
                var parent = volume.transform.parent;
                var key = (parent != null ? parent.GetInstanceID().ToString() : "") + "/" + parts[3];
                if (!Machines.TryGetValue(key, out var machine))
                    Machines[key] = machine = new Machine { Name = (parent != null ? parent.name + "/" : "") + parts[3] };
                if (parts[2] == "Gentle") machine.Gentle = volume;
                else if (parts[2] == "Moderate") machine.Moderate = volume;
                else if (parts[2] == "Heavy") machine.Heavy = volume;
                else continue;
                machine.Measured = false;
            }
            Seen.RemoveWhere(v => v == null);
            // Machines of a bay that is gone (an earlier shift).
            Gone.Clear();
            foreach (var pair in Machines)
                if (pair.Value.Gentle == null && pair.Value.Moderate == null) Gone.Add(pair.Key);
            foreach (var key in Gone) Machines.Remove(key);
            // The game's boxes are found by their names: said once should none of the volumes seen be one of them.
            if (Machines.Count == 0 && Seen.Count > 0 && !noneLogged)
            {
                noneLogged = true;
                Plugin.Log.LogInfo($"Shaft pull: none of the {Seen.Count} force volume(s) seen so far is a machine's pull box (Flow_Right_<strength>_<machine>), nothing is added");
            }
        }

        // The shaft's axis from the game's boxes, then its width slice by slice.
        private static void Measure(Machine machine)
        {
            machine.Measured = true;
            machine.Length = 0f;
            var gentle = machine.Gentle.GetComponent<BoxCollider>();
            var moderate = machine.Moderate.GetComponent<BoxCollider>();
            if (gentle == null || moderate == null) return;
            var heavy = machine.Heavy != null ? machine.Heavy.GetComponent<BoxCollider>() : null;
            machine.Boxes = heavy != null ? new[] { gentle, moderate, heavy } : new[] { gentle, moderate };
            var t = moderate.transform;
            machine.Flow = t.TransformDirection(Vector3.back).normalized;
            machine.Across = t.right;
            machine.Up = t.up;
            machine.End = t.TransformPoint(moderate.center + new Vector3(0f, 0f, -moderate.size.z / 2f));
            var gentleOuter = gentle.transform.TransformPoint(gentle.center + new Vector3(0f, 0f, gentle.size.z / 2f));
            var inGame = Vector3.Dot(machine.End - gentleOuter, machine.Flow);
            var halfGame = Mathf.Min(gentle.size.x * gentle.transform.lossyScale.x, gentle.size.y * gentle.transform.lossyScale.y) / 2f;
            machine.Mask = (Layers(machine.Gentle).value | Layers(machine.Moderate).value) & ~PlayerMask;
            var slices = new List<float>();
            var walls = new List<string>();
            for (var s = 0f; s <= inGame + Outward; s += Slice)
            {
                var centre = machine.End - machine.Flow * s;
                var hit = 0;
                var widest = 0f;
                for (var k = 0; k < 8; k++)
                {
                    var angle = k * Mathf.PI / 4f;
                    var dir = machine.Across * Mathf.Cos(angle) + machine.Up * Mathf.Sin(angle);
                    var d = Wall(centre, dir);
                    if (d >= Reach) continue;
                    Walls[hit++] = d;
                    widest = Mathf.Max(widest, d);
                }
                if (s > inGame && hit < Enclosed) break;
                // The slice is as wide as the sixth nearest wall, which in a square shaft is its corners. Not the
                // farthest: at the mouth a ray or two pass the shaft's rim and meet a wall of the bay 20 to 30 m away,
                // and parts floating beside the mouth were drawn in from there (code review, 2026-11-29).
                var radius = halfGame;
                if (hit >= Enclosed)
                {
                    System.Array.Sort(Walls, 0, hit);
                    radius = Mathf.Clamp(Walls[Enclosed - 1], halfGame, MaxRadius);
                }
                slices.Add(radius);
                walls.Add($"{s:0}m:{hit}/8,{radius:0.0},{widest:0.0}");
            }
            machine.Radius = slices.ToArray();
            machine.Length = slices.Count * Slice;
            machine.MaxR = 0f;
            foreach (var r in slices) machine.MaxR = Mathf.Max(machine.MaxR, r);
            Plugin.Log.LogInfo($"Shaft pull: {machine.Name}: game's boxes {inGame:0.0} m deep, {halfGame * 2f:0.0} m across; shaft {machine.Length:0} m from the end, "
                + $"up to {machine.MaxR:0.0} m from the axis; slices (depth: rays on a wall, width taken, farthest wall){string.Join(" ", walls)}");
        }

        // How far the nearest fixed thing is from the shaft's axis that way; loose parts in the shaft do not count.
        private static float Wall(Vector3 from, Vector3 dir)
        {
            var count = Physics.RaycastNonAlloc(from, dir, Hits, Reach, ~PlayerMask, QueryTriggerInteraction.Ignore);
            var nearest = Reach;
            for (var i = 0; i < count; i++)
            {
                var body = Hits[i].collider.attachedRigidbody;
                if (body != null && !body.isKinematic) continue;
                if (Hits[i].distance < nearest) nearest = Hits[i].distance;
            }
            return nearest;
        }

        // The loose parts in the shaft, a few times a second.
        private static void Gather(Machine machine, Transform player)
        {
            machine.Bodies.Clear();
            Unique.Clear();
            var half = machine.Length / 2f;
            var centre = machine.End - machine.Flow * half;
            var rotation = Quaternion.LookRotation(machine.Flow, machine.Up);
            var extents = new Vector3(machine.MaxR + Margin, machine.MaxR + Margin, half);
            var count = Physics.OverlapBoxNonAlloc(centre, extents, Found, rotation, machine.Mask, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var body = Found[i].attachedRigidbody;
                if (body == null || body.isKinematic || body.mass > MaxMass || !Unique.Add(body)) continue;
                if (body.gameObject.layer == playerLayer || (player != null && body.transform.root == player)) continue;
                // Nor the player's own tools afloat on their lines, which would draw the player in by the line: those
                // only with their own option (ToolBodies).
                if (VrLooseTools.Owns(body)) continue;
                machine.Bodies.Add(body);
            }
        }

        // tool: one of the player's own tools afloat, pulled along the axis inside the game's boxes as well.
        private static void Pull(Machine machine, Rigidbody body, float axial, float maxAxial, bool tool)
        {
            var p = body.worldCenterOfMass;
            var offset = p - machine.End;
            var s = -Vector3.Dot(offset, machine.Flow);
            if (s < 0f || s >= machine.Length) return;
            var lateral = offset + machine.Flow * s;
            var r = lateral.magnitude;
            if (r > machine.Radius[Mathf.Min((int)(s / Slice), machine.Radius.Length - 1)] + Margin) return;
            var velocity = body.velocity;
            var push = Vector3.zero;
            if ((tool || !InGameBox(machine, p)) && Vector3.Dot(velocity, machine.Flow) < maxAxial) push += machine.Flow * axial;
            if (r > Inner)
            {
                var inward = -lateral / r;
                if (Vector3.Dot(velocity, inward) < MaxRadial) push += inward * Radial;
            }
            if (push == Vector3.zero) return;
            body.AddForce(push, ForceMode.Acceleration);
            if (tool)
            {
                if (toolLogs++ < 10)
                    Plugin.Log.LogInfo($"Shaft pull: {machine.Name}: the player's tool '{body.name}' ({body.mass:0} kg) {s:0.0} m before the end, {r:0.0} m off the axis, pulled in");
                return;
            }
            if (logs++ < 20)
                Plugin.Log.LogInfo($"Shaft pull: {machine.Name}: '{body.name}' ({body.mass:0} kg) {s:0.0} m before the end, {r:0.0} m off the axis, pulled {(r > Inner ? "in and towards the axis" : "in")}");
        }

        private static bool InGameBox(Machine machine, Vector3 p)
        {
            foreach (var box in machine.Boxes)
            {
                if (box == null) continue;
                var local = box.transform.InverseTransformPoint(p) - box.center;
                var half = box.size / 2f;
                if (Mathf.Abs(local.x) <= half.x && Mathf.Abs(local.y) <= half.y && Mathf.Abs(local.z) <= half.z) return true;
            }
            return false;
        }

        private static void Forget()
        {
            Seen.Clear();
            Machines.Clear();
            dirty = false;
        }
    }

    // Each of the game's pull boxes makes itself known on its first physics step: no search of the scene.
    [HarmonyPatch(typeof(ForceVolume), "FixedUpdate")]
    internal static class ShaftPullPatch
    {
        private static void Prefix(ForceVolume __instance) => VrShaftPull.Saw(__instance);
    }
}
