using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // Local test only, never part of a release (Raik, 2026-11-17): to look at the player's own body from outside.
    //  - A still copy of the player's model (the game's suit geo_suit and its arms geo_arms, as the player wears them)
    //    stands beside the kiosk on the MasterJack, its arms straight out (T pose).
    //  - A large mirror stands on the kiosk's other side, to watch the body move on oneself.
    // Nothing of Raik's own suit: that test is over, the game's own model is shown.
    internal static class VrMirrorLocal
    {
        static VrMirrorLocal()
        {
            VrSession.OnUnload("local mirror", Mannequin.Remove);
        }

        public static void Update()
        {
            if (!VrXr.IsRunning)
            {
                Mannequin.Remove();
                return;
            }
            Mannequin.Update();
        }

        // After the game has posed the player (end of VrFrame's late steps): the mirror's camera follows the head.
        public static void LateUpdate() => Mirror.Update();

        // The copy stands 1.2 m to the side of the kiosk ('PRF_Kiosk_MasterJack'), seen from where the player is when it
        // is placed, faces the player, its feet on the nearest thing a ray straight down finds there (the platform),
        // else level with the kiosk's foot. Hung on the kiosk, so it moves with it.
        private static class Mannequin
        {
            private const string KioskName = "PRF_Kiosk_MasterJack";
            private const string BodyName = "geo_suit";
            private const float Aside = 1.2f;
            private static GameObject placed;
            private static float nextTry;

            public static void Update()
            {
                if (placed != null || Time.unscaledTime < nextTry) return;
                nextTry = Time.unscaledTime + 2f;
                var head = VrCamera.Instance != null && VrCamera.Instance.Camera != null ? VrCamera.Instance.Camera.transform : null;
                if (head == null) return;
                SkinnedMeshRenderer body = null;
                foreach (var r in Object.FindObjectsOfType<SkinnedMeshRenderer>())
                    if (r.name == BodyName && r.sharedMesh != null)
                    {
                        body = r;
                        break;
                    }
                if (body == null) return;
                Transform kiosk = null;
                foreach (var t in Object.FindObjectsOfType<Transform>())
                    if (t.name.StartsWith(KioskName, System.StringComparison.Ordinal))
                    {
                        kiosk = t;
                        break;
                    }
                if (kiosk == null) return;
                var up = kiosk.up;
                var toPlayer = Vector3.ProjectOnPlane(head.position - kiosk.position, up);
                if (toPlayer.sqrMagnitude < 0.01f) toPlayer = Vector3.ProjectOnPlane(kiosk.forward, up);
                toPlayer.Normalize();
                var side = Vector3.Cross(up, toPlayer).normalized;
                var feet = kiosk.position + side * Aside + toPlayer * 0.3f;
                var floor = "nothing, level with the kiosk's foot";
                var nearest = float.MaxValue;
                foreach (var hit in Physics.RaycastAll(feet + up * 1.5f, -up, 4f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.distance >= nearest || hit.collider.GetComponentInParent<CharacterController>() != null) continue;
                    nearest = hit.distance;
                    feet = hit.point;
                    floor = $"'{VrUtil.Path(hit.collider.transform)}'";
                }
                try
                {
                    placed = new GameObject("ShipbreakerVR Local Mannequin") { layer = kiosk.gameObject.layer };
                    // geo_suit's mesh space: y up, +z its front, its soles 5.5 cm below zero.
                    placed.transform.SetPositionAndRotation(feet + up * 0.055f, Quaternion.LookRotation(toPlayer, up));
                    placed.transform.SetParent(kiosk, true);
                    var parts = Copy(placed.transform, body);
                    Plugin.Log.LogInfo($"Local mirror: mannequin beside '{VrUtil.Path(kiosk)}' at {feet}, feet on {floor}, facing the player; {parts}");
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning($"Local mirror: no mannequin ({e})");
                    if (placed != null) Object.Destroy(placed);
                    placed = null;
                    nextTry = float.MaxValue;
                    return;
                }
                Mirror.Place(kiosk, kiosk.position - side * Aside + toPlayer * 0.3f, up, head.position);
            }

            // The player's skinned parts beside geo_suit whose names start with "geo_" (geo_suit, geo_arms and whatever
            // else the game hangs there), each on stand-in bones at their place in the bind pose, shared by name. Each
            // arm's bones are turned about its shoulder so that shoulder to hand points straight out; the suit's
            // shoulders, on the same stand-ins, follow them as on the player.
            private static string Copy(Transform parent, SkinnedMeshRenderer body)
            {
                var sources = new List<SkinnedMeshRenderer>();
                var skipped = new List<string>();
                if (body.transform.parent != null)
                    foreach (var r in body.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    {
                        if (r.sharedMesh == null) continue;
                        if (r.name.StartsWith("geo_", System.StringComparison.Ordinal) && r.bones.Length == r.sharedMesh.bindposes.Length) sources.Add(r);
                        else skipped.Add(r.name);
                    }
                if (!sources.Contains(body)) sources.Add(body);
                var at = new Dictionary<string, Matrix4x4>();
                foreach (var r in sources)
                {
                    var binds = r.sharedMesh.bindposes;
                    for (var i = 0; i < r.bones.Length; i++)
                        if (r.bones[i] != null && !at.ContainsKey(r.bones[i].name)) at[r.bones[i].name] = binds[i].inverse;
                }
                Matrix4x4 Turn(string side, Vector3 outward)
                {
                    if (!at.TryGetValue($"rig_{side}_shoulder", out var s) || !at.TryGetValue($"rig_{side}_hand", out var h)) return Matrix4x4.identity;
                    Vector3 shoulder = s.GetColumn(3), hand = h.GetColumn(3);
                    var turn = Quaternion.FromToRotation(hand - shoulder, outward);
                    return Matrix4x4.Translate(shoulder) * Matrix4x4.Rotate(turn) * Matrix4x4.Translate(-shoulder);
                }
                var left = Turn("left", Vector3.left);
                var right = Turn("right", Vector3.right);
                var root = new GameObject("ShipbreakerVR Local Mannequin Bones") { layer = parent.gameObject.layer };
                root.transform.SetParent(parent, false);
                var standIns = new Dictionary<string, Transform>();
                Transform StandIn(string name, Matrix4x4 m)
                {
                    if (standIns.TryGetValue(name, out var known)) return known;
                    if (IsArm(name)) m = (name.Contains("_left_") ? left : right) * m;
                    var bone = new GameObject(name).transform;
                    bone.SetParent(root.transform, false);
                    bone.localPosition = m.GetColumn(3);
                    bone.localRotation = m.rotation;
                    bone.localScale = m.lossyScale;
                    standIns[name] = bone;
                    return bone;
                }
                var made = new List<string>();
                foreach (var r in sources)
                {
                    var binds = r.sharedMesh.bindposes;
                    var bones = new Transform[r.bones.Length];
                    for (var i = 0; i < bones.Length; i++)
                        bones[i] = StandIn(r.bones[i] != null ? r.bones[i].name : $"{r.name} bone {i}", binds[i].inverse);
                    var go = new GameObject(r.name) { layer = parent.gameObject.layer };
                    go.transform.SetParent(parent, false);
                    var copy = go.AddComponent<SkinnedMeshRenderer>();
                    copy.sharedMesh = r.sharedMesh;
                    copy.bones = bones;
                    copy.rootBone = root.transform;
                    copy.sharedMaterials = r.sharedMaterials;
                    copy.renderingLayerMask = r.renderingLayerMask;
                    copy.updateWhenOffscreen = true;
                    made.Add($"{r.name} ({r.sharedMesh.vertexCount} vertices, {bones.Length} bones, materials {string.Join(", ", System.Array.ConvertAll(r.sharedMaterials, m => m != null ? m.name : "-"))})");
                }
                return $"copied {string.Join("; ", made)}" + (skipped.Count > 0 ? $"; left out {string.Join(", ", skipped)}" : "");
            }

            // The arm's own chain: shoulder, upper arm, elbow, forearm, hand and fingers, their twist bones; not the
            // collarbone, which stays with the chest.
            private static bool IsArm(string name)
            {
                if (!name.Contains("_left_") && !name.Contains("_right_")) return false;
                if (name.Contains("collar")) return false;
                return name.Contains("shoulder") || name.Contains("elbow") || name.Contains("arm") || name.Contains("hand");
            }

            public static void Remove()
            {
                Mirror.Remove();
                if (placed != null) Object.Destroy(placed);
                placed = null;
                nextTry = 0f;
            }
        }

        // Raik 2026-11-17: a large mirror (1.5 m wide, 2.5 m high) on the kiosk's other side from the mannequin. A camera
        // of its own at the head's mirror image looks through the mirror's frame into the bay: its picture's edges are
        // the frame's (an off-centre frustum), its near plane the mirror's plane (what lies behind the mirror stays out).
        // One picture from between the eyes, so the mirror shows it flat like a screen. Drawn only while the head is in
        // front of it and within 12 m.
        private static class Mirror
        {
            private const float Width = 1.5f;
            private const float Height = 2.5f;
            private const float Range = 12f;
            private static GameObject placed;
            private static Transform surface;
            private static Camera camera;
            private static RenderTexture picture;
            private static Material look;

            public static void Place(Transform kiosk, Vector3 at, Vector3 up, Vector3 head)
            {
                Remove();
                try
                {
                    var foot = at;
                    var nearest = float.MaxValue;
                    foreach (var hit in Physics.RaycastAll(at + up * 1.5f, -up, 4f, ~0, QueryTriggerInteraction.Ignore))
                    {
                        if (hit.distance >= nearest || hit.collider.GetComponentInParent<CharacterController>() != null) continue;
                        nearest = hit.distance;
                        foot = hit.point;
                    }
                    var facing = Vector3.ProjectOnPlane(head - foot, up);
                    if (facing.sqrMagnitude < 0.01f) facing = Vector3.ProjectOnPlane(kiosk.forward, up);
                    facing.Normalize();
                    placed = new GameObject("ShipbreakerVR Local Mirror") { layer = kiosk.gameObject.layer };
                    placed.transform.SetPositionAndRotation(foot + up * (0.02f + Height / 2f), Quaternion.LookRotation(-facing, up));
                    placed.transform.SetParent(kiosk, true);
                    // Unity's quad shows its face against its +z, to the player; its picture's left and right swapped (the
                    // camera behind the mirror sees the bay the other way round)
                    var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                    Object.Destroy(quad.GetComponent<Collider>());
                    quad.name = "ShipbreakerVR Local Mirror Surface";
                    quad.layer = placed.layer;
                    quad.transform.SetParent(placed.transform, false);
                    quad.transform.localScale = new Vector3(Width, Height, 1f);
                    var filter = quad.GetComponent<MeshFilter>();
                    var mesh = Object.Instantiate(filter.sharedMesh);
                    mesh.hideFlags = HideFlags.HideAndDontSave;
                    var uv = mesh.uv;
                    for (var i = 0; i < uv.Length; i++) uv[i] = new Vector2(1f - uv[i].x, uv[i].y);
                    mesh.uv = uv;
                    filter.sharedMesh = mesh;
                    surface = quad.transform;
                    picture = new RenderTexture(900, 1500, 24, RenderTextureFormat.ARGBHalf) { name = "ShipbreakerVR local mirror" };
                    picture.Create();
                    var renderer = quad.GetComponent<MeshRenderer>();
                    string how;
                    renderer.sharedMaterial = look = Look(out how);
                    renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                    var eye = new GameObject("ShipbreakerVR Local Mirror Camera");
                    eye.transform.SetParent(placed.transform, false);
                    camera = eye.AddComponent<Camera>();
                    camera.targetTexture = picture;
                    camera.stereoTargetEye = StereoTargetEyeMask.None;
                    var hd = eye.AddComponent<HDAdditionalCameraData>();
                    hd.xrRendering = false;
                    hd.clearColorMode = HDAdditionalCameraData.ClearColorMode.Sky;
                    camera.enabled = false;
                    Plugin.Log.LogInfo($"Local mirror: {Width} x {Height} m beside '{VrUtil.Path(kiosk)}' at {foot}, facing {facing}; {how}");
                }
                catch (System.Exception e)
                {
                    Plugin.Log.LogWarning($"Local mirror: no mirror ({e})");
                    Remove();
                }
            }

            // Unlit, the picture as it is: a loaded HDRP/Unlit material copied if there is one (its variant is in the
            // build), else the shader itself, else UI/Default.
            private static Material Look(out string how)
            {
                foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
                {
                    if (m == null || m.shader == null || m.shader.name != "HDRP/Unlit") continue;
                    var copy = new Material(m) { name = "ShipbreakerVR local mirror", hideFlags = HideFlags.HideAndDontSave };
                    foreach (var k in copy.shaderKeywords) copy.DisableKeyword(k);
                    copy.SetTexture("_UnlitColorMap", picture);
                    copy.SetTextureScale("_UnlitColorMap", Vector2.one);
                    copy.SetTextureOffset("_UnlitColorMap", Vector2.zero);
                    copy.SetColor("_UnlitColor", Color.white);
                    how = $"HDRP/Unlit from '{m.name}'";
                    return copy;
                }
                var shader = Shader.Find("HDRP/Unlit");
                if (shader != null)
                {
                    var made = new Material(shader) { name = "ShipbreakerVR local mirror", hideFlags = HideFlags.HideAndDontSave };
                    made.SetTexture("_UnlitColorMap", picture);
                    made.SetColor("_UnlitColor", Color.white);
                    how = "HDRP/Unlit (no loaded material to copy)";
                    return made;
                }
                var ui = new Material(Shader.Find("UI/Default")) { name = "ShipbreakerVR local mirror", mainTexture = picture, hideFlags = HideFlags.HideAndDontSave };
                how = "UI/Default (no HDRP/Unlit)";
                return ui;
            }

            public static void Update()
            {
                if (camera == null || surface == null) return;
                var head = VrCamera.Instance != null && VrCamera.Instance.Camera != null ? VrCamera.Instance.Camera.transform : null;
                if (head == null) return;
                var centre = surface.position;
                var normal = -surface.forward;    // to the player
                var right = surface.right;
                var up = surface.up;
                var eye = head.position;
                var ahead = Vector3.Dot(eye - centre, normal);
                camera.enabled = ahead > 0.05f && ahead < Range;
                if (!camera.enabled) return;
                var mirrored = eye - 2f * ahead * normal;
                // behind the mirror, looking through it into the bay: its right is the mirror's left
                camera.transform.SetPositionAndRotation(mirrored, Quaternion.LookRotation(normal, up));
                var camRight = -right;
                var toCentre = centre - mirrored;
                var near = ahead;
                var l = Vector3.Dot(toCentre, camRight) - Width / 2f;
                var r = l + Width;
                var b = Vector3.Dot(toCentre, up) - Height / 2f;
                var t = b + Height;
                const float far = 500f;
                camera.nearClipPlane = near;
                camera.farClipPlane = far;
                camera.cullingMask = VrCamera.Instance.Camera.cullingMask;
                var p = new Matrix4x4();
                p[0, 0] = 2f * near / (r - l);
                p[0, 2] = (r + l) / (r - l);
                p[1, 1] = 2f * near / (t - b);
                p[1, 2] = (t + b) / (t - b);
                p[2, 2] = -(far + near) / (far - near);
                p[2, 3] = -2f * far * near / (far - near);
                p[3, 2] = -1f;
                camera.projectionMatrix = p;
            }

            public static void Remove()
            {
                if (camera != null) camera.targetTexture = null;
                if (placed != null) Object.Destroy(placed);
                if (picture != null) picture.Release();
                if (picture != null) Object.Destroy(picture);
                if (look != null) Object.Destroy(look);
                placed = null;
                surface = null;
                camera = null;
                picture = null;
                look = null;
            }
        }
    }
}
