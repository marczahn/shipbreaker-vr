using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using UnityEngine;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // Local test only, never part of the mod or a release: Raik's Meshy suit (2026-11-16, body and helmet apart) as the
    // player's body in a shift. It carries the LYNX logo, so it stays on Raik's computer until its rights are settled.
    //
    // Read from BepInEx\ShipbreakerVR-suit-local; without the files nothing happens:
    //   Anzug-Koerper.suit, Anzug-Helm.suit  fitted onto the game's body (geo_suit) in Blender: knees, crotch and
    //   Anzug-Visier.suit                    shoulders at its heights, its skin weights carried over, in its mesh space;
    //                                        the visor apart from the helmet's shell, for its own polished material
    //   Anzug-Farbe.png, Anzug-Normal.png    colour (the gaps between the islands filled) and normal map (4096, the
    //                                        ripstop fabric baked in on the cloth)
    //   Anzug-Maske.png                      mask map (metal, occlusion, smoothness), see Material
    // The body draws instead of geo_suit's visible part (geo_suit stays and only stops drawing, so the game keeps
    // switching it as before and the suit follows). The helmet hangs on the head bone and, for the player wearing it,
    // only casts its shadow (the camera sits inside it); in multiplayer others would see it follow the head.
    internal static class VrSuitLocal
    {
        static VrSuitLocal() => VrSession.OnUnload("local suit", Release);

        private static string Folder => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-suit-local");
        private const string BodyName = "geo_suit";

        private static bool failed;
        private static bool checkedFiles;
        private static Mesh bodyMesh;
        private static Mesh helmetMesh;
        private static Mesh visorMesh;
        private static Texture2D colour;
        private static Texture2D normal;
        private static Texture2D mask;
        private static Material material;
        private static Material visorMaterial;
        private static SkinnedMeshRenderer original;
        private static SkinnedMeshRenderer body;
        private static SkinnedMeshRenderer helmet;
        private static SkinnedMeshRenderer visor;
        private static float nextSearch;

        public static void Update()
        {
            if (!VrXr.IsRunning)
            {
                Undress();
                return;
            }
            if (failed) return;
            if (!checkedFiles)
            {
                checkedFiles = true;
                if (!File.Exists(Path.Combine(Folder, "Anzug-Koerper.suit")))
                {
                    failed = true;
                    return;
                }
            }
            if (body != null && original != null)
            {
                // The game shows and hides its body (geo_suit) itself; the suit does the same.
                original.forceRenderingOff = true;
                body.enabled = original.enabled;
                if (helmet != null) helmet.enabled = original.enabled;
                if (visor != null) visor.enabled = original.enabled;
                Mannequin.Update(original);
                Backpack.Update(original, Mannequin.Root);
                return;
            }
            if (Time.unscaledTime < nextSearch) return;
            nextSearch = Time.unscaledTime + 1f;
            foreach (var found in Object.FindObjectsOfType<SkinnedMeshRenderer>())
            {
                if (found.name != BodyName || found.sharedMesh == null) continue;
                try
                {
                    if (bodyMesh == null) Build(found);
                    Dress(found);
                }
                catch (System.Exception e)
                {
                    failed = true;
                    Undress();
                    Plugin.Log.LogWarning($"Local suit: {e}");
                }
                return;
            }
        }

        private static void Dress(SkinnedMeshRenderer found)
        {
            Undress();
            body = Part(found, "ShipbreakerVR Local Suit", bodyMesh, Material(found));
            body.shadowCastingMode = found.shadowCastingMode;
            if (helmetMesh != null)
            {
                helmet = Part(found, "ShipbreakerVR Local Suit Helmet", helmetMesh, Material(found));
                helmet.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            if (visorMesh != null)
            {
                visor = Part(found, "ShipbreakerVR Local Suit Visor", visorMesh, VisorMaterial(found));
                visor.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            found.forceRenderingOff = true;
            original = found;
            var join = ArmJoin.Join(found);
            Plugin.Log.LogInfo($"Local suit: dressed '{VrUtil.Path(found.transform)}' (enabled {found.enabled}, layer {found.gameObject.layer}); arms {join}");
        }

        // The game's arms (geo_arms) joined to the suit at its shoulder openings (Raik, 2026-11-16: the openings of arms
        // and suit were apart; the arm's ring should sit on the suit's opening, fixed there, and the arm stay free). The
        // arms and the body share their bones; the suit hangs at its shoulders on the collarbones only (see Build), and
        // the arm's top, from the opening inwards, hangs on the collarbone too: it stays on the opening while the arm
        // turns. Over the first Transition outwards it goes over smoothly into the arm's own weights, so that part of
        // the sleeve stretches and bends with the arm. The opening: the suit's outermost points beside the shoulder
        // joint (within 15 cm of it up and down, front and back), its plane across the arm. The arm's mesh is the
        // game's, read at run time (it is readable); a copy gets the new weights and two more bones, the collarbones,
        // after its own, so the hands' bone indices stay as they were. Put back as it was when the suit goes.
        private static class ArmJoin
        {
            private const float Transition = 0.10f;
            private const float Near = 0.15f;
            private const float Rim = 0.04f;

            private static SkinnedMeshRenderer arms;
            private static Mesh originalMesh;
            private static Transform[] originalBones;
            private static Mesh joined;

            public static string Join(SkinnedMeshRenderer found)
            {
                if (arms != null) return "already joined";
                SkinnedMeshRenderer source = null;
                if (found.transform.parent != null)
                    foreach (var r in found.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        if (r.name == "geo_arms" && r.sharedMesh != null)
                        {
                            source = r;
                            break;
                        }
                if (source == null) return "not joined: no geo_arms";
                var mesh = source.sharedMesh;
                if (!mesh.isReadable) return $"not joined: '{mesh.name}' is not readable";
                var armBones = source.bones;
                var binds = mesh.bindposes;
                if (armBones.Length != binds.Length) return $"not joined: {armBones.Length} bones, {binds.Length} bind poses";
                var bodyBones = found.bones;
                var bodyBinds = found.sharedMesh.bindposes;
                int Body(string name)
                {
                    for (var i = 0; i < bodyBones.Length && i < bodyBinds.Length; i++)
                        if (bodyBones[i] != null && bodyBones[i].name == name) return i;
                    return -1;
                }
                var bones = new List<Transform>(armBones);
                var poses = new List<Matrix4x4>(binds);
                var vertices = mesh.vertices;
                var weights = mesh.boneWeights;
                var suit = bodyMesh.vertices;
                var report = new List<string>();
                foreach (var (side, sign) in new[] { ("left", -1f), ("right", 1f) })
                {
                    int collar = Body($"rig_{side}_collarbone"), shoulder = Body($"rig_{side}_shoulder");
                    if (collar < 0 || shoulder < 0)
                    {
                        report.Add($"{side} without collarbone or shoulder");
                        continue;
                    }
                    Vector3 joint = bodyBinds[shoulder].inverse.GetColumn(3);
                    var outer = float.MinValue;
                    foreach (var v in suit)
                        if (Mathf.Abs(v.y - joint.y) < Near && Mathf.Abs(v.z - joint.z) < Near) outer = Mathf.Max(outer, sign * v.x);
                    if (outer == float.MinValue)
                    {
                        report.Add($"{side} finds no opening");
                        continue;
                    }
                    var centre = Vector3.zero;
                    var count = 0;
                    foreach (var v in suit)
                        if (Mathf.Abs(v.y - joint.y) < Near && Mathf.Abs(v.z - joint.z) < Near && sign * v.x > outer - Rim)
                        {
                            centre += v;
                            count++;
                        }
                    centre /= count;
                    var radius = 0f;
                    foreach (var v in suit)
                        if (Mathf.Abs(v.y - joint.y) < Near && Mathf.Abs(v.z - joint.z) < Near && sign * v.x > outer - Rim)
                            radius += new Vector2(v.y - centre.y, v.z - centre.z).magnitude / count;
                    var plane = sign * centre.x;
                    var index = bones.Count;
                    bones.Add(bodyBones[collar]);
                    poses.Add(bodyBinds[collar]);
                    int fixedOn = 0, blended = 0;
                    for (var i = 0; i < vertices.Length; i++)
                    {
                        if (sign * vertices[i].x <= 0f) continue;
                        var d = sign * vertices[i].x - plane;
                        var b = d <= 0f ? 1f : 1f - Mathf.SmoothStep(0f, 1f, d / Transition);
                        if (b <= 0.001f) continue;
                        weights[i] = Blend(weights[i], index, b);
                        if (b >= 0.999f) fixedOn++;
                        else blended++;
                    }
                    report.Add($"{side} opening at {centre} (radius {radius:0.000}, plane {plane:0.000}), {fixedOn} vertices fixed on the collarbone, {blended} going over within {Transition} m");
                }
                joined = Object.Instantiate(mesh);
                joined.name = mesh.name + " (ShipbreakerVR joined to the suit)";
                joined.hideFlags = HideFlags.HideAndDontSave;
                joined.boneWeights = weights;
                joined.bindposes = poses.ToArray();
                arms = source;
                originalMesh = mesh;
                originalBones = armBones;
                source.sharedMesh = joined;
                source.bones = bones.ToArray();
                return string.Join("; ", report);
            }

            // A share b of the vertex on the extra bone, the rest on its own bones; the four largest kept.
            private static BoneWeight Blend(BoneWeight w, int extra, float b)
            {
                var pairs = new List<(int, float)>
                {
                    (w.boneIndex0, w.weight0 * (1f - b)), (w.boneIndex1, w.weight1 * (1f - b)),
                    (w.boneIndex2, w.weight2 * (1f - b)), (w.boneIndex3, w.weight3 * (1f - b)), (extra, b),
                };
                pairs.Sort((x, y) => y.Item2.CompareTo(x.Item2));
                var sum = pairs[0].Item2 + pairs[1].Item2 + pairs[2].Item2 + pairs[3].Item2;
                if (sum <= 0f) sum = 1f;
                return new BoneWeight
                {
                    boneIndex0 = pairs[0].Item1, weight0 = pairs[0].Item2 / sum,
                    boneIndex1 = pairs[1].Item1, weight1 = pairs[1].Item2 / sum,
                    boneIndex2 = pairs[2].Item1, weight2 = pairs[2].Item2 / sum,
                    boneIndex3 = pairs[3].Item1, weight3 = pairs[3].Item2 / sum,
                };
            }

            public static void Unjoin()
            {
                if (arms != null)
                {
                    arms.sharedMesh = originalMesh;
                    arms.bones = originalBones;
                }
                if (joined != null) Object.Destroy(joined);
                arms = null;
                originalMesh = null;
                originalBones = null;
                joined = null;
            }
        }

        private static SkinnedMeshRenderer Part(SkinnedMeshRenderer found, string name, Mesh mesh, Material look)
        {
            var go = new GameObject(name) { layer = found.gameObject.layer };
            go.transform.SetParent(found.transform.parent, false);
            go.transform.localPosition = found.transform.localPosition;
            go.transform.localRotation = found.transform.localRotation;
            go.transform.localScale = found.transform.localScale;
            var renderer = go.AddComponent<SkinnedMeshRenderer>();
            renderer.sharedMesh = mesh;
            renderer.bones = found.bones;
            renderer.rootBone = found.rootBone;
            renderer.sharedMaterial = look;
            renderer.renderingLayerMask = found.renderingLayerMask;
            renderer.updateWhenOffscreen = true;
            renderer.enabled = found.enabled;
            return renderer;
        }

        // The keywords a template may have: plain opaque HDRP/Lit with maps on the first UV set, nothing else.
        private static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_MASKMAP", "_DISABLE_SSR", "_DISABLE_SSR_TRANSPARENT",
            "_DISABLE_DECALS", "_EMISSIVE_COLOR_MAP",
        };

        // The suit's material (Raik, 2026-11-16: textures blurred, belts melted into the cloth). The body's own material
        // (M_PlayerSuit001) has no normal or mask map, so its shader variant ignores them: the suit takes a copy of a
        // loaded HDRP/Lit material that uses normal and mask map, so that variant is in the game, and puts its own maps
        // in: colour, normal (the fabric baked in) and mask (metal, occlusion, smoothness). No material of the game uses
        // a detail map with HDRP/Lit (all bundles searched 2026-11-16), so that variant is not in the build and the fabric
        // went into the normal map. Without such a material the body's own one, its keywords switched on. The maps are
        // not compressed and filtered sharply at a slant.
        private static Material Material(SkinnedMeshRenderer found)
        {
            if (material != null) return material;
            colour = Image("Anzug-Farbe.png", false);
            normal = Image("Anzug-Normal.png", true);
            mask = Image("Anzug-Maske.png", true);
            var template = Template(out var candidates);
            var own = template == null;
            if (own) template = found.sharedMaterial;
            material = new Material(template) { name = "ShipbreakerVR local suit", hideFlags = HideFlags.HideAndDontSave };
            if (own)
                foreach (var keyword in new[] { "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_MASKMAP" })
                    material.EnableKeyword(keyword);
            Set(material, "_BaseColorMap", colour);
            Set(material, "_NormalMap", normal);
            Set(material, "_MaskMap", mask);
            if (material.HasProperty("_BaseColorMap"))
            {
                material.SetTextureScale("_BaseColorMap", Vector2.one);
                material.SetTextureOffset("_BaseColorMap", Vector2.zero);
            }
            foreach (var value in new[]
            {
                ("_NormalScale", 1f), ("_MetallicRemapMin", 0f), ("_MetallicRemapMax", 1f), ("_SmoothnessRemapMin", 0f),
                ("_SmoothnessRemapMax", 1f), ("_AORemapMin", 0f), ("_AORemapMax", 1f), ("_Metallic", 0f), ("_Smoothness", 0.5f),
                ("_UVBase", 0f), ("_EmissiveIntensity", 0f),
            })
                if (material.HasProperty(value.Item1)) material.SetFloat(value.Item1, value.Item2);
            if (material.HasProperty("_UVMappingMask")) material.SetVector("_UVMappingMask", new Vector4(1f, 0f, 0f, 0f));
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", Color.black);
            if (material.HasProperty("_EmissiveColorMap")) material.SetTexture("_EmissiveColorMap", null);
            Plugin.Log.LogInfo($"Local suit: material from '{template.name}' ({template.shader.name}, {(own ? "the body's own, keywords switched on" : $"one of {candidates} loaded with normal and mask map")}), keywords [{string.Join(" ", material.shaderKeywords)}], colour {Size(colour)}, normal {Size(normal)}, mask {Size(mask)}");
            return material;
        }

        // The visor (Raik, 2026-11-16: "matt", it should shine red-gold): a copy of the suit's material without maps
        // (white mask: metallic and smoothness are their remaps' upper ends), red-gold, mostly metal and polished. A
        // polished metal shows what it reflects; on the mannequin a reflection probe of its own gives it the bay.
        private static readonly Color VisorColour = new Color(1f, 0.56f, 0.24f);
        private const float VisorMetallic = 0.85f;
        private const float VisorSmoothness = 0.95f;

        private static Material VisorMaterial(SkinnedMeshRenderer found)
        {
            if (visorMaterial != null) return visorMaterial;
            visorMaterial = new Material(Material(found)) { name = "ShipbreakerVR local suit visor", hideFlags = HideFlags.HideAndDontSave };
            Set(visorMaterial, "_BaseColorMap", null);
            Set(visorMaterial, "_NormalMap", null);
            Set(visorMaterial, "_MaskMap", null);
            foreach (var value in new[]
            {
                ("_MetallicRemapMin", VisorMetallic), ("_MetallicRemapMax", VisorMetallic), ("_Metallic", VisorMetallic),
                ("_SmoothnessRemapMin", VisorSmoothness), ("_SmoothnessRemapMax", VisorSmoothness), ("_Smoothness", VisorSmoothness),
            })
                if (visorMaterial.HasProperty(value.Item1)) visorMaterial.SetFloat(value.Item1, value.Item2);
            if (visorMaterial.HasProperty("_BaseColor")) visorMaterial.SetColor("_BaseColor", VisorColour);
            Plugin.Log.LogInfo($"Local suit: visor material red-gold, metallic {VisorMetallic}, smoothness {VisorSmoothness}, keywords [{string.Join(" ", visorMaterial.shaderKeywords)}]");
            return visorMaterial;
        }

        // A loaded HDRP/Lit material that draws as the suit needs: opaque, one-sided, standard, maps on the first UV
        // set, normal and mask map, preferably with screen-space reflections (for the polished visor) and without an
        // emissive map; null when there is none.
        private static Material Template(out int candidates)
        {
            Material best = null;
            var bestScore = -1;
            candidates = 0;
            foreach (var m in Resources.FindObjectsOfTypeAll<Material>())
            {
                if (m == null || m.shader == null || m.shader.name != "HDRP/Lit") continue;
                var keywords = m.shaderKeywords;
                if (System.Array.IndexOf(keywords, "_NORMALMAP") < 0 || System.Array.IndexOf(keywords, "_MASKMAP") < 0
                    || System.Array.IndexOf(keywords, "_NORMALMAP_TANGENT_SPACE") < 0) continue;
                var plain = true;
                foreach (var k in keywords)
                    if (!Allowed.Contains(k)) plain = false;
                if (!plain || m.renderQueue >= 2450) continue;
                if (m.HasProperty("_SurfaceType") && m.GetFloat("_SurfaceType") > 0.5f) continue;
                if (m.HasProperty("_DoubleSidedEnable") && m.GetFloat("_DoubleSidedEnable") > 0.5f) continue;
                if (m.HasProperty("_MaterialID") && Mathf.Abs(m.GetFloat("_MaterialID") - 1f) > 0.01f) continue;
                candidates++;
                var score = System.Array.IndexOf(keywords, "_DISABLE_SSR") < 0 ? 2 : 0;
                if (System.Array.IndexOf(keywords, "_EMISSIVE_COLOR_MAP") < 0) score++;
                if (score > bestScore)
                {
                    best = m;
                    bestScore = score;
                }
            }
            return best;
        }

        private static void Set(Material m, string property, Texture texture)
        {
            if (m.HasProperty(property)) m.SetTexture(property, texture);
        }

        private static string Size(Texture2D t) => t == null ? "none" : $"{t.width}x{t.height}";

        private static Texture2D Image(string file, bool linear)
        {
            var path = Path.Combine(Folder, file);
            if (!File.Exists(path)) return null;
            var t = new Texture2D(2, 2, TextureFormat.RGBA32, true, linear) { name = "ShipbreakerVR local suit " + file, hideFlags = HideFlags.HideAndDontSave };
            if (!ImageConversion.LoadImage(t, File.ReadAllBytes(path), false))
            {
                Object.Destroy(t);
                return null;
            }
            t.wrapMode = TextureWrapMode.Clamp;
            t.filterMode = FilterMode.Trilinear;
            t.anisoLevel = 16;
            t.Apply(true, true);
            return t;
        }

        // Local look from outside (Raik, 2026-11-16): a still copy of the suit with its helmet, standing in its bind pose
        // beside the kiosk on the MasterJack ('PRF_Kiosk_MasterJack'), to see its shapes and textures. It stands 1.2 m to
        // the side of the kiosk, seen from where the player is when it is placed, faces the player, its feet on the
        // nearest thing a ray straight down finds there (the platform), else level with the kiosk's foot. Hung on the
        // kiosk, so it moves with it.
        private static class Mannequin
        {
            private const string KioskName = "PRF_Kiosk_MasterJack";
            private const float Aside = 1.2f;
            private static GameObject placed;
            public static Transform Root => placed != null ? placed.transform : null;
            private static float nextTry;
            private static HDAdditionalReflectionData probe;
            private static float probeAgainAt;

            public static void Update(SkinnedMeshRenderer found)
            {
                if (placed != null)
                {
                    // Once more when the bay has surely finished loading.
                    if (probe != null && probeAgainAt > 0f && Time.unscaledTime > probeAgainAt)
                    {
                        probeAgainAt = 0f;
                        probe.RequestRenderNextUpdate();
                    }
                    return;
                }
                if (Time.unscaledTime < nextTry) return;
                nextTry = Time.unscaledTime + 2f;
                var head = VrCamera.Instance != null && VrCamera.Instance.Camera != null ? VrCamera.Instance.Camera.transform : null;
                if (head == null) return;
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
                var from = feet + up * 1.5f;
                var nearest = float.MaxValue;
                foreach (var hit in Physics.RaycastAll(from, -up, 4f, ~0, QueryTriggerInteraction.Ignore))
                {
                    if (hit.distance >= nearest || hit.collider.GetComponentInParent<CharacterController>() != null) continue;
                    nearest = hit.distance;
                    feet = hit.point;
                    floor = $"'{VrUtil.Path(hit.collider.transform)}'";
                }
                placed = new GameObject("ShipbreakerVR Local Suit Mannequin") { layer = kiosk.gameObject.layer };
                // The suit's mesh space: y up, +z its front, its soles 5.5 cm below zero.
                placed.transform.SetPositionAndRotation(feet + up * 0.055f, Quaternion.LookRotation(toPlayer, up));
                placed.transform.SetParent(kiosk, true);
                Part(placed.transform, bodyMesh, found, Material(found));
                if (helmetMesh != null) Part(placed.transform, helmetMesh, found, Material(found));
                if (visorMesh != null) Part(placed.transform, visorMesh, found, VisorMaterial(found));
                var arms = Arms(placed.transform, found);
                var reflection = Probe(placed.transform);
                Plugin.Log.LogInfo($"Local suit: mannequin beside '{VrUtil.Path(kiosk)}' (kiosk at {kiosk.position}, up {up}) at {feet}, feet on {floor}, facing the player; {arms}; {reflection}");
            }

            // A reflection probe of the mannequin's own, 60 cm in front of its visor, rendered once on demand (and once
            // more after a few seconds): the polished visor and the metal show the bay around it instead of the dark of
            // space. Its influence, a box of 3 x 4 x 3 m, holds the whole mannequin.
            private static string Probe(Transform parent)
            {
                try
                {
                    var go = new GameObject("ShipbreakerVR Local Suit Mannequin Reflection") { layer = parent.gameObject.layer };
                    go.transform.SetParent(parent, false);
                    go.transform.localPosition = new Vector3(0f, 1.65f, 0.6f);
                    if (go.GetComponent<ReflectionProbe>() == null) go.AddComponent<ReflectionProbe>();
                    probe = go.GetComponent<HDAdditionalReflectionData>();
                    if (probe == null) probe = go.AddComponent<HDAdditionalReflectionData>();
                    probe.mode = ProbeSettings.Mode.Realtime;
                    probe.realtimeMode = ProbeSettings.RealtimeMode.OnDemand;
                    probe.influenceVolume.shape = InfluenceShape.Box;
                    probe.influenceVolume.boxSize = new Vector3(3f, 4f, 3f);
                    probe.RequestRenderNextUpdate();
                    probeAgainAt = Time.unscaledTime + 5f;
                    return "reflection probe in front of the visor, rendered on demand";
                }
                catch (System.Exception e)
                {
                    probe = null;
                    return $"no reflection probe ({e.Message})";
                }
            }

            // The game's own arms (geo_arms, the same mesh space as geo_suit) on the mannequin in a T pose (Raik,
            // 2026-11-16: to see how they meet the suit's shoulders). Each of their bones gets a stand-in at its place in
            // the bind pose; each arm's bones are turned about its shoulder so that shoulder to hand points straight out.
            private static string Arms(Transform parent, SkinnedMeshRenderer found)
            {
                SkinnedMeshRenderer source = null;
                if (found.transform.parent != null)
                    foreach (var r in found.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                        if (r.name == "geo_arms" && r.sharedMesh != null)
                        {
                            source = r;
                            break;
                        }
                if (source == null) return "no arms found (geo_arms)";
                var mesh = source.sharedMesh;
                var binds = mesh.bindposes;
                var bones = source.bones;
                if (bones.Length != binds.Length) return $"arms left out: {bones.Length} bones, {binds.Length} bind poses";
                var at = new Dictionary<string, Vector3>();
                for (var i = 0; i < bones.Length; i++)
                    if (bones[i] != null) at[bones[i].name] = binds[i].inverse.GetColumn(3);
                Matrix4x4 Turn(string side, Vector3 outward)
                {
                    if (!at.TryGetValue($"rig_{side}_shoulder", out var shoulder) || !at.TryGetValue($"rig_{side}_hand", out var hand)) return Matrix4x4.identity;
                    var turn = Quaternion.FromToRotation(hand - shoulder, outward);
                    return Matrix4x4.Translate(shoulder) * Matrix4x4.Rotate(turn) * Matrix4x4.Translate(-shoulder);
                }
                var left = Turn("left", Vector3.left);
                var right = Turn("right", Vector3.right);
                var root = new GameObject("ShipbreakerVR Local Suit Mannequin Arms") { layer = parent.gameObject.layer };
                root.transform.SetParent(parent, false);
                var standIns = new Transform[bones.Length];
                for (var i = 0; i < bones.Length; i++)
                {
                    var name = bones[i] != null ? bones[i].name : "bone " + i;
                    var m = binds[i].inverse;
                    // the arm's bones turn, the collarbones the arms are joined to stay (ArmJoin)
                    if (name.Contains("collarbone")) { }
                    else if (name.Contains("_left_")) m = left * m;
                    else if (name.Contains("_right_")) m = right * m;
                    var bone = new GameObject(name).transform;
                    bone.SetParent(root.transform, false);
                    bone.localPosition = m.GetColumn(3);
                    bone.localRotation = m.rotation;
                    bone.localScale = m.lossyScale;
                    standIns[i] = bone;
                }
                var skin = new GameObject("geo_arms") { layer = parent.gameObject.layer };
                skin.transform.SetParent(root.transform, false);
                var renderer = skin.AddComponent<SkinnedMeshRenderer>();
                renderer.sharedMesh = mesh;
                renderer.bones = standIns;
                renderer.rootBone = root.transform;
                renderer.sharedMaterials = source.sharedMaterials;
                renderer.renderingLayerMask = source.renderingLayerMask;
                renderer.updateWhenOffscreen = true;
                return $"arms from '{VrUtil.Path(source.transform)}' in a T pose, {bones.Length} bones, materials {string.Join(", ", System.Array.ConvertAll(source.sharedMaterials, m => m != null ? m.name + " (" + m.shader.name + ")" : "-"))}";
            }

            private static void Part(Transform parent, Mesh mesh, SkinnedMeshRenderer found, Material look)
            {
                var go = new GameObject(mesh.name) { layer = parent.gameObject.layer };
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = look;
                renderer.renderingLayerMask = found.renderingLayerMask;
            }

            public static void Remove()
            {
                if (placed != null) Object.Destroy(placed);
                placed = null;
                probe = null;
                probeAgainAt = 0f;
                nextTry = 0f;
            }
        }

        // The standard suit's backpack (Raik, 2026-11-16), the one on the suit in the Hab: its mesh and materials taken
        // from the game's prefab at run time (Addressables, the catalog has it on its own), never from a file of ours.
        // It hangs on the chest bone (rig_spine3) as on the Hab's suit: its centre 1.31 m up in the suit's mesh space
        // (the Hab's 1.34 m above the floor, our soles 5.5 cm below zero, the suit a little taller), its front 3 cm into
        // the suit's back, which is measured on the suit itself (the rearmost point within 12 cm of the middle, 25 cm
        // above and below the centre). On the player and on the mannequin.
        private static class Backpack
        {
            private const string Key = "Assets/Content/Art/Structures/Kitbash/Hab/Models/PRF_Shipbreaker_BodysuitMesh_Backpack.prefab";
            private const string BoneName = "rig_spine3";
            private const float CentreHeight = 1.31f;
            private const float IntoBack = 0.03f;
            // The mesh's side that lies on the back faces its -z (Raik's test 2026-11-16: it hung the wrong way round),
            // so it is turned half round about the vertical.
            private static readonly Quaternion Turn = Quaternion.Euler(0f, 180f, 0f);
            private static Matrix4x4 Placement => Matrix4x4.TRS(place, Turn, Vector3.one);

            private static UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<GameObject> handle;
            private static bool asked;
            private static bool failed;
            private static Mesh mesh;
            private static Material[] materials;
            private static Vector3 place;
            private static GameObject onPlayer;
            private static GameObject onMannequin;

            public static void Update(SkinnedMeshRenderer found, Transform mannequin)
            {
                if (failed) return;
                if (mesh == null && !Ready()) return;
                if (onPlayer == null) onPlayer = OnPlayer(found);
                if (mannequin != null && onMannequin == null)
                    onMannequin = Make(mannequin, Placement, found, "mannequin");
            }

            private static bool Ready()
            {
                if (!asked)
                {
                    asked = true;
                    try { handle = LoadByPath(Key); }
                    catch (System.Exception e) { return Fail($"not loaded ({e.Message})"); }
                }
                if (!handle.IsValid()) return Fail("has no load");
                if (!handle.IsDone) return false;
                if (handle.Status != UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationStatus.Succeeded || handle.Result == null)
                    return Fail($"did not load ({handle.Status}{(handle.OperationException != null ? ": " + handle.OperationException.Message : "")})");
                var filter = handle.Result.GetComponentInChildren<MeshFilter>(true);
                var renderer = filter != null ? filter.GetComponent<MeshRenderer>() : null;
                if (filter == null || filter.sharedMesh == null || renderer == null) return Fail("has no mesh");
                mesh = filter.sharedMesh;
                materials = renderer.sharedMaterials;
                var back = 0f;
                var any = false;
                foreach (var v in bodyMesh.vertices)
                    if (Mathf.Abs(v.x) < 0.12f && Mathf.Abs(v.y - CentreHeight) < 0.25f && (!any || v.z < back))
                    {
                        back = v.z;
                        any = true;
                    }
                if (!any) back = -0.2f;
                place = new Vector3(0f, CentreHeight, back + IntoBack - mesh.bounds.extents.z) - Turn * mesh.bounds.center;
                Plugin.Log.LogInfo($"Local suit: backpack '{mesh.name}' ({mesh.bounds.size}, materials {string.Join(", ", System.Array.ConvertAll(materials, m => m != null ? m.name + " (" + m.shader.name + ")" : "-"))}), the suit's back at z {back:0.000}, placed at {place}");
                return true;
            }

            private static bool Fail(string why)
            {
                failed = true;
                Plugin.Log.LogWarning($"Local suit: the backpack {why}");
                return false;
            }

            private static GameObject OnPlayer(SkinnedMeshRenderer found)
            {
                var bones = found.bones;
                var binds = found.sharedMesh.bindposes;
                for (var i = 0; i < bones.Length && i < binds.Length; i++)
                    if (bones[i] != null && bones[i].name == BoneName)
                        // the bind pose turns the mesh space into the bone's
                        return Make(bones[i], binds[i] * Placement, found, "player");
                Fail($"finds no bone '{BoneName}'");
                return null;
            }

            private static GameObject Make(Transform parent, Matrix4x4 local, SkinnedMeshRenderer found, string who)
            {
                var go = new GameObject("ShipbreakerVR Local Suit Backpack") { layer = parent.gameObject.layer };
                go.transform.SetParent(parent, false);
                go.transform.localPosition = local.GetColumn(3);
                go.transform.localRotation = local.rotation;
                go.transform.localScale = local.lossyScale;
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterials = materials;
                renderer.renderingLayerMask = found.renderingLayerMask;
                Plugin.Log.LogInfo($"Local suit: backpack on the {who} ('{VrUtil.Path(parent)}')");
                return go;
            }

            // The catalog keeps its assets under keys of their own, not their paths (as the radio found).
            private static UnityEngine.ResourceManagement.AsyncOperations.AsyncOperationHandle<GameObject> LoadByPath(string path)
            {
                foreach (var locator in UnityEngine.AddressableAssets.Addressables.ResourceLocators)
                    foreach (var key in locator.Keys)
                    {
                        if (!locator.Locate(key, typeof(GameObject), out var locations)) continue;
                        foreach (var location in locations)
                            if (location.InternalId == path) return UnityEngine.AddressableAssets.Addressables.LoadAssetAsync<GameObject>(location);
                    }
                throw new System.Exception("not in the catalog");
            }

            public static void Remove()
            {
                if (onPlayer != null) Object.Destroy(onPlayer);
                if (onMannequin != null) Object.Destroy(onMannequin);
                onPlayer = onMannequin = null;
            }

            public static void Release()
            {
                Remove();
                if (handle.IsValid()) UnityEngine.AddressableAssets.Addressables.Release(handle);
                handle = default;
                mesh = null;
                materials = null;
                asked = failed = false;
            }
        }

        private static void Undress()
        {
            Backpack.Remove();
            Mannequin.Remove();
            ArmJoin.Unjoin();
            if (original != null) original.forceRenderingOff = false;
            original = null;
            if (body != null) Object.Destroy(body.gameObject);
            if (helmet != null) Object.Destroy(helmet.gameObject);
            if (visor != null) Object.Destroy(visor.gameObject);
            body = helmet = visor = null;
        }

        private static void Build(SkinnedMeshRenderer target)
        {
            var names = new Dictionary<string, int>();
            var bones = target.bones;
            for (var i = 0; i < bones.Length; i++)
                if (bones[i] != null) names[bones[i].name] = i;
            var bindposes = target.sharedMesh.bindposes;
            bodyMesh = Read(Path.Combine(Folder, "Anzug-Koerper.suit"), names, bindposes);
            // The suit has no arms: what it carried over from geo_suit's arm bones (shoulder, twist, elbow) goes to the
            // collarbone of its side, so its shoulder openings stay put while the arms turn (ArmJoin).
            var toCollar = new Dictionary<int, int>();
            foreach (var side in new[] { "left", "right" })
                if (names.TryGetValue($"rig_{side}_collarbone", out var collar))
                    foreach (var bone in names)
                        if (bone.Key.StartsWith($"rig_{side}_") && (bone.Key.Contains("shoulder") || bone.Key.Contains("elbow")))
                            toCollar[bone.Value] = collar;
            var bodyWeights = bodyMesh.boneWeights;
            var remapped = 0;
            int Collar(int b)
            {
                if (!toCollar.TryGetValue(b, out var c)) return b;
                remapped++;
                return c;
            }
            for (var i = 0; i < bodyWeights.Length; i++)
            {
                var w = bodyWeights[i];
                w.boneIndex0 = Collar(w.boneIndex0);
                w.boneIndex1 = Collar(w.boneIndex1);
                w.boneIndex2 = Collar(w.boneIndex2);
                w.boneIndex3 = Collar(w.boneIndex3);
                bodyWeights[i] = w;
            }
            bodyMesh.boneWeights = bodyWeights;
            Plugin.Log.LogInfo($"Local suit: {remapped} arm-bone weights of the body moved to the collarbones");
            var helmetFile = Path.Combine(Folder, "Anzug-Helm.suit");
            if (File.Exists(helmetFile)) helmetMesh = Read(helmetFile, names, bindposes);
            var visorFile = Path.Combine(Folder, "Anzug-Visier.suit");
            if (File.Exists(visorFile)) visorMesh = Read(visorFile, names, bindposes);
            Plugin.Log.LogInfo($"Local suit: body {bodyMesh.vertexCount} vertices, helmet {(helmetMesh != null ? helmetMesh.vertexCount : 0)}, visor {(visorMesh != null ? visorMesh.vertexCount : 0)}, bounds {bodyMesh.bounds.min} to {bodyMesh.bounds.max}");
        }

        // A .suit file from tools of this test (Blender): a header line, "bones n" and their names, "verts n" and per
        // vertex position, normal, uv and four (bone, weight), "tris n" and the triangles; all in the body's mesh space.
        internal static Mesh Read(string path, Dictionary<string, int> boneIndex, Matrix4x4[] bindposes)
        {
            var lines = File.ReadAllLines(path);
            var at = 0;
            if (!lines[at++].StartsWith("SHIPBREAKERVR-SUIT 1")) throw new InvalidDataException($"{path}: not a suit file");
            float F(string s) => float.Parse(s, CultureInfo.InvariantCulture);
            int Count(string what)
            {
                var p = lines[at++].Split(' ');
                if (p[0] != what) throw new InvalidDataException($"{path}: '{what}' expected, '{p[0]}' found");
                return int.Parse(p[1], CultureInfo.InvariantCulture);
            }
            var boneCount = Count("bones");
            var map = new int[boneCount];
            for (var i = 0; i < boneCount; i++)
            {
                var name = lines[at++].Trim();
                if (!boneIndex.TryGetValue(name, out map[i])) throw new InvalidDataException($"{path}: the body has no bone '{name}'");
            }
            var n = Count("verts");
            var positions = new List<Vector3>(n);
            var normals = new List<Vector3>(n);
            var uvs = new List<Vector2>(n);
            var weights = new BoneWeight[n];
            for (var i = 0; i < n; i++)
            {
                var p = lines[at++].Split(' ');
                positions.Add(new Vector3(F(p[0]), F(p[1]), F(p[2])));
                normals.Add(new Vector3(F(p[3]), F(p[4]), F(p[5])));
                uvs.Add(new Vector2(F(p[6]), F(p[7])));
                weights[i] = new BoneWeight
                {
                    boneIndex0 = map[int.Parse(p[8])], weight0 = F(p[9]),
                    boneIndex1 = map[int.Parse(p[10])], weight1 = F(p[11]),
                    boneIndex2 = map[int.Parse(p[12])], weight2 = F(p[13]),
                    boneIndex3 = map[int.Parse(p[14])], weight3 = F(p[15]),
                };
            }
            var t = Count("tris");
            var triangles = new int[t * 3];
            for (var i = 0; i < t; i++)
            {
                var p = lines[at++].Split(' ');
                triangles[3 * i] = int.Parse(p[0]);
                triangles[3 * i + 1] = int.Parse(p[1]);
                triangles[3 * i + 2] = int.Parse(p[2]);
            }
            var mesh = new Mesh { name = "ShipbreakerVR local suit " + Path.GetFileNameWithoutExtension(path), hideFlags = HideFlags.HideAndDontSave };
            if (n > 65000) mesh.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
            mesh.SetVertices(positions);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.boneWeights = weights;
            mesh.bindposes = bindposes;
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }

        private static void Release()
        {
            Undress();
            Backpack.Release();
            foreach (var o in new Object[] { bodyMesh, helmetMesh, visorMesh, material, visorMaterial, colour, normal, mask })
                if (o != null) Object.Destroy(o);
            bodyMesh = helmetMesh = visorMesh = null;
            material = visorMaterial = null;
            colour = normal = mask = null;
            failed = checkedFiles = false;
        }
    }
}
