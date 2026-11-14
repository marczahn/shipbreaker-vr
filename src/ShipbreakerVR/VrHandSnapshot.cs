using System;
using System.IO;
using System.Text;
using BepInEx;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release: Y and A together save what the headset shows and how each
    // finger joint of the game's hands is bent, to hold next to Raik's photos of his own hands. As F8 does (VrDiagnostics),
    // but reachable in the headset. Into BepInEx\ShipbreakerVR-Hands: <stamp>-window.png (the game window, the headset's
    // mirror), the UI and eye images where there are some, and <stamp>-hands.txt. Both controllers buzz once.
    // Pressing them also does what Y and A do anyway (the tool mode, interact).
    internal static class VrHandSnapshot
    {
        private static string Folder => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-Hands");

        private static readonly string[] Fingers = { "Thumb", "Index", "Middle", "Ring", "Little" };
        private static readonly string[] Joints = { "Proximal", "Intermediate", "Distal" };

        public static void Update()
        {
            if (!VrXr.IsRunning) return;
            var y = VrInput.Left.Secondary;
            var a = VrInput.Right.Primary;
            if (!(y.Down && a.Down && (y.Pressed || a.Pressed))) return;
            var stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss");
            try
            {
                Directory.CreateDirectory(Folder);
                var file = Path.Combine(Folder, $"{stamp}-hands.txt");
                File.WriteAllText(file, Describe());
                VrDiagnostics.SaveImages(VrUi.Instance, Folder, stamp);
                Plugin.Log.LogInfo($"Hand snapshot saved: {file}");
                VrDebrisSurvey.Survey();
                VrInput.Left.Buzz(0.6f, 0.1f);
                VrInput.Right.Buzz(0.6f, 0.1f);
            }
            catch (Exception e)
            {
                Plugin.Log.LogWarning($"Hand snapshot not saved: {e.Message}");
            }
        }

        // Each finger joint: how far it bends from the bone before it (0 straight), and the angle of its bone to the palm's
        // plane (negative towards where the palm faces). The palm faces from the back of the hand: across index to little
        // and along wrist to middle.
        private static string Describe()
        {
            var text = new StringBuilder();
            text.AppendLine($"ShipbreakerVR hand snapshot {DateTime.Now:yyyy-MM-dd HH:mm:ss}");
            var grab = GameRefs.Grab;
            Animator animator = null;
            if (grab != null)
                foreach (var each in grab.GetComponentsInChildren<Animator>(true))
                    if (each != null && each.isHuman) animator = each;
            if (animator == null) return text.AppendLine("no player animator").ToString();
            // The body against the eye (Raik: after rolling at a wall the right arm looked long, the elbow out): where the
            // shoulders sit in the eye's axes, how the chest is turned against the eye, and per arm how far the elbow
            // stands out of the line shoulder to hand, in the chest's axes.
            var eye = VrCamera.Instance != null ? VrCamera.Instance.transform : null;
            var chest = Bone(animator, "UpperChest") ?? Bone(animator, "Chest");
            if (eye != null && chest != null)
            {
                var toChest = Quaternion.Inverse(eye.rotation) * chest.rotation;
                var e = toChest.eulerAngles;
                text.AppendLine($"Chest against the eye: {Signed(e.x):0}° pitch, {Signed(e.y):0}° heading, {Signed(e.z):0}° roll; torso correction {Quaternion.Angle(VrTorso.Correction, Quaternion.identity):0}°");
                foreach (var side in new[] { "Left", "Right" })
                {
                    var shoulder = Bone(animator, side + "UpperArm");
                    var elbow = Bone(animator, side + "LowerArm");
                    var wristBone = Bone(animator, side + "Hand");
                    if (shoulder == null || elbow == null || wristBone == null) continue;
                    var at = eye.InverseTransformPoint(shoulder.position);
                    var line = wristBone.position - shoulder.position;
                    var foot = shoulder.position + Vector3.Project(elbow.position - shoulder.position, line);
                    var outward = Quaternion.Inverse(chest.rotation) * (elbow.position - foot);
                    text.AppendLine($"{side} shoulder at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}) m from the eye, hand {line.magnitude:0.00} m from it; "
                        + $"elbow {outward.magnitude * 100f:0} cm off the line, ({outward.x * 100f:0}, {outward.y * 100f:0}, {outward.z * 100f:0}) cm in the chest's axes");
                }
            }
            // Where the cutter's and the grapple's models are and whether they show (Raik: the cutter at rest shows near the
            // feet while another tool is in the hand; it should hang on the back).
            if (eye != null && GameRefs.Grab != null)
            {
                var root = GameRefs.Grab.transform.root;
                foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
                {
                    var path = VrUtil.Path(renderer.transform);
                    if (path.IndexOf("Cutting", System.StringComparison.OrdinalIgnoreCase) < 0 && path.IndexOf("Grapple", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var at = eye.InverseTransformPoint(renderer.bounds.center);
                    text.AppendLine($"Tool part {(renderer.enabled && renderer.gameObject.activeInHierarchy ? "shown" : "hidden")} at ({at.x:0.00}, {at.y:0.00}, {at.z:0.00}) m from the eye: {path}");
                }
            }
            foreach (var left in new[] { true, false })
            {
                var side = left ? "Left" : "Right";
                var hand = Bone(animator, side + "Hand");
                var index = Bone(animator, side + "IndexProximal");
                var middle = Bone(animator, side + "MiddleProximal");
                var little = Bone(animator, side + "LittleProximal");
                text.AppendLine();
                text.AppendLine($"{side} hand ({VrUtil.Path(hand)})");
                if (hand == null || index == null || middle == null || little == null)
                {
                    text.AppendLine("  bones missing");
                    continue;
                }
                // The arm: each bone's length to the next and its scale, to compare the two arms (Raik: the right one
                // stays bent where the left one is straight).
                var upperArm = Bone(animator, side + "UpperArm");
                var lowerArm = Bone(animator, side + "LowerArm");
                if (upperArm != null && lowerArm != null)
                {
                    text.AppendLine($"  arm: upper {Vector3.Distance(upperArm.position, lowerArm.position):0.000} m, lower {Vector3.Distance(lowerArm.position, hand.position):0.000} m, "
                        + $"elbow bent {180f - Vector3.Angle(upperArm.position - lowerArm.position, hand.position - lowerArm.position):0}°");
                    for (var t = hand; t != null && t != animator.transform; t = t.parent)
                    {
                        if (t.localScale == Vector3.one && t != upperArm && t != lowerArm && t != hand) continue;
                        text.AppendLine($"    {t.name}: local scale {t.localScale.x:0.000} {t.localScale.y:0.000} {t.localScale.z:0.000}, world {t.lossyScale.x:0.000}");
                    }
                }
                var knuckles = (middle.position - hand.position).normalized;
                var thumbSide = (index.position - little.position).normalized;
                // As VrHands.Frame: the palm to the left of the right hand, to the right of the left one.
                var palm = Vector3.Cross(thumbSide, knuckles).normalized * (left ? 1f : -1f);
                foreach (var finger in Fingers)
                {
                    var line = new StringBuilder($"  {finger,-7}");
                    var before = hand;
                    for (var j = 0; j < Joints.Length; j++)
                    {
                        var joint = Bone(animator, side + finger + Joints[j]);
                        if (joint == null) continue;
                        var next = j + 1 < Joints.Length ? Bone(animator, side + finger + Joints[j + 1]) : null;
                        if (next == null && joint.childCount > 0) next = joint.GetChild(0);
                        if (next == null) continue;
                        var bone = next.position - joint.position;
                        var bend = Vector3.Angle(joint.position - before.position, bone);
                        var plane = Vector3.Angle(bone, palm) - 90f;
                        line.Append($"  {joint.name}: bend {bend:0}°, to palm plane {plane:0}°");
                        before = joint;
                    }
                    text.AppendLine(line.ToString());
                }
            }
            return text.ToString();
        }

        private static float Signed(float angle) => angle > 180f ? angle - 360f : angle;

        private static Transform Bone(Animator animator, string name) =>
            Enum.TryParse<HumanBodyBones>(name, out var bone) ? animator.GetBoneTransform(bone) : null;
    }
}
