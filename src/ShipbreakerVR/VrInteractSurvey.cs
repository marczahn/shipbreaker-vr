using System.Collections.Generic;
using System.Reflection;
using System.Text;
using BBI.Unity.Game;
using HarmonyLib;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test tool only, never part of the mod or a release: what a door switch, a console or an air conditioner is
    // made of, for turning the door lever by hand and pressing lit buttons with the index finger (0.29). When a hand
    // takes hold of an interactable (VrClimb.HeldInteractable) it logs the interactable's own fields (type, HandTarget,
    // progress renderer and property, interaction time, ...), the parts around it with their renderers and anything that
    // animates them, and then, while held and used, every half second which parts turned or moved since taking hold:
    // their angle and axis in their own axes. So the log shows which part is the lever, about which axis it turns, how far,
    // and whether it moves with the interaction's progress.
    internal static class VrInteractSurvey
    {
        private const float Every = 0.5f;
        private const int MostParts = 80;
        private const int MostSurveys = 20;
        private const int MostLines = 2000;
        // The shader property the game animates an interactable by (InteractableObject.m_ProgressPropertyName, the airlock
        // lever's "_Animation"): its value on each renderer is logged while held.
        private static readonly Dictionary<Renderer, float> shaderValues = new Dictionary<Renderer, float>();
        private static readonly List<Renderer> animated = new List<Renderer>();
        private static string property;

        private static InteractableObject current;
        private static readonly List<Transform> parts = new List<Transform>();
        private static readonly Dictionary<Transform, Quaternion> startTurn = new Dictionary<Transform, Quaternion>();
        private static readonly Dictionary<Transform, Vector3> startPlace = new Dictionary<Transform, Vector3>();
        private static readonly Dictionary<Transform, float> reported = new Dictionary<Transform, float>();
        private static float nextLog;
        private static int surveys;
        private static int lines;

        // From VrFrame, once per frame.
        public static void Update()
        {
            if (!VrXr.IsRunning || surveys > MostSurveys || lines > MostLines) return;
            var held = VrClimb.HeldInteractable();
            if (held != current)
            {
                if (current != null) Log($"Survey: let go of '{current.name}'; {State(current)}");
                current = held;
                if (held != null) Begin(held);
                return;
            }
            if (current == null || Time.unscaledTime < nextLog) return;
            nextLog = Time.unscaledTime + Every;
            Changes();
        }

        private static void Begin(InteractableObject held)
        {
            surveys++;
            parts.Clear();
            startTurn.Clear();
            startPlace.Clear();
            reported.Clear();
            nextLog = Time.unscaledTime + Every;
            // The interactable's own part (its StructurePart, the switch's housing) and what is under it; not further up,
            // which was the whole ship.
            var root = held.transform.parent != null ? held.transform.parent : held.transform;
            property = AccessTools.Field(typeof(InteractableObject), "m_ProgressPropertyName")?.GetValue(held) as string;
            animated.Clear();
            shaderValues.Clear();
            Collect(root);
            var text = new StringBuilder($"Survey: holds '{held.name}' ({held.GetType().FullName}) at {VrUtil.Path(held.transform)}, {parts.Count} part(s) under '{root.name}'");
            text.Append("\n  fields:");
            foreach (var field in Fields(held.GetType()))
                text.Append($"\n    {field.Name} = {Describe(field.GetValue(held))}");
            // The asset: how long it takes, how long until it can be used again.
            var asset = AccessTools.Field(typeof(InteractableObject), "m_Asset")?.GetValue(held) as Object;
            if (asset != null)
            {
                text.Append($"\n  asset '{asset.name}' ({asset.GetType().Name}):");
                for (var t = asset.GetType(); t != null && t != typeof(ScriptableObject); t = t.BaseType)
                    foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                        text.Append($"\n    {field.Name} = {Describe(field.GetValue(asset))}");
            }
            text.Append("\n  parts:");
            foreach (var part in parts)
            {
                var extras = new List<string>();
                foreach (var component in part.GetComponents<Component>())
                {
                    if (component == null || component is Transform) continue;
                    var type = component.GetType().Name;
                    if (component is Renderer renderer)
                    {
                        type += renderer.enabled ? "" : " (off)";
                        if (!string.IsNullOrEmpty(property) && renderer.sharedMaterial != null && renderer.sharedMaterial.HasProperty(property))
                        {
                            animated.Add(renderer);
                            shaderValues[renderer] = ShaderValue(renderer);
                            type += $" {property} {shaderValues[renderer]:0.###} in '{renderer.sharedMaterial.name}' ({renderer.sharedMaterial.shader.name})";
                        }
                    }
                    if (component is Collider collider) type += collider.isTrigger ? " (trigger)" : "";
                    extras.Add(type);
                }
                text.Append($"\n    {Depth(part, root)}{part.name}: local {Vector(part.localPosition)} {Vector(part.localEulerAngles)}{(extras.Count > 0 ? " [" + string.Join(", ", extras) + "]" : "")}");
            }
            Log(text.ToString());
            Clips(root);
        }

        // The game's animations of the switch, sampled (AnimationClip.SampleAnimation) at Samples times each: which part
        // turns and moves how over the animation, as its pose against the start. The poses are put back after.
        private const int Samples = 12;

        private static void Clips(Transform root)
        {
            var animator = root.GetComponentInParent<Animator>();
            if (animator == null) animator = root.GetComponentInChildren<Animator>();
            if (animator == null || animator.runtimeAnimatorController == null) return;
            var all = new List<Transform>(animator.GetComponentsInChildren<Transform>(true));
            var place = new List<Vector3>();
            var turn = new List<Quaternion>();
            foreach (var t in all)
            {
                place.Add(t.localPosition);
                turn.Add(t.localRotation);
            }
            var text = new StringBuilder($"Survey: animations of '{animator.name}' ({all.Count} parts)");
            foreach (var clip in animator.runtimeAnimatorController.animationClips)
            {
                if (clip == null) continue;
                text.Append($"\n  clip '{clip.name}' {clip.length:0.###} s, loop {clip.isLooping}");
                clip.SampleAnimation(animator.gameObject, 0f);
                var startPlaces = new List<Vector3>();
                var startTurns = new List<Quaternion>();
                foreach (var t in all)
                {
                    startPlaces.Add(t.localPosition);
                    startTurns.Add(t.localRotation);
                }
                for (var i = 0; i <= Samples; i++)
                {
                    var time = clip.length * i / Samples;
                    clip.SampleAnimation(animator.gameObject, time);
                    for (var k = 0; k < all.Count; k++)
                    {
                        var t = all[k];
                        var moved = t.localPosition - startPlaces[k];
                        var turned = Quaternion.Inverse(startTurns[k]) * t.localRotation;
                        turned.ToAngleAxis(out var angle, out var axis);
                        if (angle > 180f) angle -= 360f;
                        if (Mathf.Abs(angle) < 0.5f && moved.magnitude < 0.001f) continue;
                        text.Append($"\n    {time:0.00} s '{t.name}' turned {angle:0.0} deg about {Vector(axis)}, moved {Vector(moved * 100f)} cm (own parent's axes), at {Vector(t.localPosition)} {Vector(t.localEulerAngles)}");
                    }
                }
            }
            for (var k = 0; k < all.Count; k++)
            {
                all[k].localPosition = place[k];
                all[k].localRotation = turn[k];
            }
            Log(text.ToString());
        }

        // Every part that turned or moved since taking hold, once more each time it went on by 10 degrees or 2 cm.
        private static void Changes()
        {
            var text = new StringBuilder();
            foreach (var part in parts)
            {
                if (part == null) continue;
                var turn = Quaternion.Inverse(startTurn[part]) * part.localRotation;
                turn.ToAngleAxis(out var angle, out var axis);
                if (angle > 180f) { angle = 360f - angle; axis = -axis; }
                var moved = (part.localPosition - startPlace[part]).magnitude;
                var amount = angle + moved * 500f;
                if (angle < 2f && moved < 0.01f) continue;
                if (reported.TryGetValue(part, out var before) && amount - before < 10f) continue;
                reported[part] = amount;
                text.Append($"\n    '{part.name}' turned {angle:0}° about {Vector(axis)} (its own axes), moved {moved * 100f:0.0} cm");
            }
            foreach (var renderer in animated)
            {
                if (renderer == null) continue;
                var value = ShaderValue(renderer);
                if (Mathf.Abs(value - shaderValues[renderer]) < 0.01f) continue;
                shaderValues[renderer] = value;
                text.Append($"\n    '{renderer.name}' {property} now {value:0.###}");
            }
            if (text.Length > 0) Log($"Survey: '{current.name}' while held; {State(current)}{text}");
        }

        // The shader property as the renderer shows it: its property block if the game set one, else its material.
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();

        private static float ShaderValue(Renderer renderer)
        {
            renderer.GetPropertyBlock(Block);
            return !Block.isEmpty ? Block.GetFloat(property) : renderer.sharedMaterial.GetFloat(property);
        }

        private static string State(InteractableObject held)
        {
            var text = new StringBuilder($"time {Time.time:0.00}, ");
            foreach (var name in new[] { "IsPressed", "IsInteracting", "HasStartedProgress", "mCurrentInteractionTime", "mLastCompletionTime" })
            {
                var field = AccessTools.Field(typeof(InteractableObject), name);
                if (field != null) text.Append($"{name} {Describe(field.GetValue(held))}, ");
            }
            return text.ToString().TrimEnd(',', ' ');
        }

        private static void Collect(Transform root)
        {
            var queue = new Queue<Transform>();
            queue.Enqueue(root);
            while (queue.Count > 0 && parts.Count < MostParts)
            {
                var part = queue.Dequeue();
                parts.Add(part);
                startTurn[part] = part.localRotation;
                startPlace[part] = part.localPosition;
                foreach (Transform child in part) queue.Enqueue(child);
            }
        }

        private static IEnumerable<FieldInfo> Fields(System.Type type)
        {
            for (var t = type; t != null && t != typeof(MonoBehaviour); t = t.BaseType)
                foreach (var field in t.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly))
                    yield return field;
        }

        private static string Describe(object value)
        {
            if (value == null) return "null";
            if (value is Object unity) return unity == null ? "null (destroyed)" : $"'{unity.name}' ({unity.GetType().Name})";
            if (value is float f) return f.ToString("0.###");
            if (value is System.Collections.ICollection list) return $"{value.GetType().Name} x{list.Count}";
            // A struct or a plain class of the game (the asset's m_Data): its fields, one level deep.
            var type = value.GetType();
            if ((type.IsValueType && !type.IsPrimitive && !type.IsEnum && type.Namespace != "UnityEngine") || (type.IsClass && type.Namespace != null && type.Namespace.StartsWith("BBI") && !(value is System.Delegate)))
            {
                var parts = new List<string>();
                foreach (var field in type.GetFields(BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
                {
                    var inner = field.GetValue(value);
                    parts.Add($"{field.Name}={(inner is Object o ? (o == null ? "null" : o.name) : inner is float f2 ? f2.ToString("0.###") : inner?.ToString() ?? "null")}");
                }
                if (parts.Count > 0) return "{ " + string.Join(", ", parts) + " }";
            }
            return value.ToString();
        }

        private static string Vector(Vector3 v) => $"({v.x:0.###}, {v.y:0.###}, {v.z:0.###})";

        private static string Depth(Transform part, Transform root)
        {
            var depth = 0;
            for (var t = part; t != null && t != root; t = t.parent) depth++;
            return new string(' ', depth * 2);
        }

        private static void Log(string text)
        {
            lines += text.Split('\n').Length;
            Plugin.Log.LogInfo(text);
        }
    }
}
