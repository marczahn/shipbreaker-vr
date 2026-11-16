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
        static VrSuitLocal()
        {
            VrSession.OnUnload("local suit", Release);
            // Switched in the VR options (Graphics): the suit is built again from the other folder.
            if (VrSettings.SuitQuality != null) VrSettings.SuitQuality.SettingChanged += (_, __) => Release();
        }

        // Raik 2026-11-16: two suits to choose from in the VR options, the low-poly one (Neuer Anzug 2, 33,000 triangles,
        // 2K colour) and the high-quality one (Neuer Anzug 3, 51,000 triangles, 4K colour), each in its own folder; the
        // folder itself when the chosen one is missing.
        public enum Quality { Gering, Hoch }

        private static string Folder
        {
            get
            {
                var root = Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-suit-local");
                var chosen = Path.Combine(root, VrSettings.SuitQuality != null ? VrSettings.SuitQuality.Value.ToString() : Quality.Hoch.ToString());
                return File.Exists(Path.Combine(chosen, "Anzug-Koerper.suit")) ? chosen : root;
            }
        }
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
                Cuffs.Update(original, Mannequin.Root);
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
            Plugin.Log.LogInfo($"Local suit: dressed '{VrUtil.Path(found.transform)}' (enabled {found.enabled}, layer {found.gameObject.layer})");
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
            // How each arm's bones are turned for the T pose (about its shoulder), for the cuffs; identity without arms.
            public static Matrix4x4 TurnLeft = Matrix4x4.identity;
            public static Matrix4x4 TurnRight = Matrix4x4.identity;

            private static string Arms(Transform parent, SkinnedMeshRenderer found)
            {
                var source = FindArms(found);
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
                var left = TurnLeft = Turn("left", Vector3.left);
                var right = TurnRight = Turn("right", Vector3.right);
                var root = new GameObject("ShipbreakerVR Local Suit Mannequin Arms") { layer = parent.gameObject.layer };
                root.transform.SetParent(parent, false);
                var standIns = new Transform[bones.Length];
                for (var i = 0; i < bones.Length; i++)
                {
                    var name = bones[i] != null ? bones[i].name : "bone " + i;
                    var m = binds[i].inverse;
                    if (name.Contains("_left_")) m = left * m;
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
                TurnLeft = TurnRight = Matrix4x4.identity;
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

        // The game's arms (geo_arms), beside geo_suit and on the same bones.
        private static SkinnedMeshRenderer FindArms(SkinnedMeshRenderer found)
        {
            if (found.transform.parent != null)
                foreach (var r in found.transform.parent.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                    if (r.name == "geo_arms" && r.sharedMesh != null) return r;
            return null;
        }

        // A copy of the suit's material without maps, in one colour (the white mask leaves metallic and smoothness to
        // their remaps).
        private static Material Plain(SkinnedMeshRenderer found, string name, Color colour, float metallic, float smoothness)
        {
            var m = new Material(Material(found)) { name = name, hideFlags = HideFlags.HideAndDontSave };
            Set(m, "_BaseColorMap", null);
            Set(m, "_NormalMap", null);
            Set(m, "_MaskMap", null);
            foreach (var value in new[]
            {
                ("_MetallicRemapMin", metallic), ("_MetallicRemapMax", metallic), ("_Metallic", metallic),
                ("_SmoothnessRemapMin", smoothness), ("_SmoothnessRemapMax", smoothness), ("_Smoothness", smoothness),
            })
                if (m.HasProperty(value.Item1)) m.SetFloat(value.Item1, value.Item2);
            if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", colour);
            return m;
        }

        // Raik 2026-11-16: joining the game's arms to the suit's shoulder openings bent them too much; instead a cuff ring
        // where each arm leaves the suit, to cover the seam (to be tested against a sleeve of the suit's own). Made at run
        // time from both meshes, no file:
        //  - The upper arm's axis runs from rig_<side>_shoulder to rig_<side>_elbow (bind pose). Around it, in 16 sectors and
        //    1 cm steps, the arm's radius (geo_arms).
        //  - The seam per sector: the furthest point along the axis at which the suit's surface still lies on the arm or
        //    up to 5 cm outside it. The suit's opening is slanted (under the armpit about 18 cm further out than on top of
        //    the shoulder), so a slanted plane (a + b cos + c sin) is fitted, half measured and half fitted, smoothed;
        //    sectors without any suit there take the plane.
        //  - The ring follows the seam all round: from 1.2 cm inside the suit to 4 cm along the arm, 6 mm off the arm,
        //    1.2 cm thick, a metal lip at each end and a dark band between them.
        //  - It is rigid, one set of weights for the whole ring: half the arm's at the ring, half the suit's at the seam
        //    (FollowArm), so it gives way between both when the arm swings instead of bending.
        // On the mannequin it stands where those weights put it with the arms in their T pose.
        private static class Cuffs
        {
            private const int Sectors = 16;
            private const float T0 = -0.06f;
            private const float Dt = 0.01f;
            private const int Nt = 40;
            private const int Around = 48;
            private const float Under = 0.012f;
            private const float Over = 0.04f;
            private const float Clear = 0.006f;
            private const float Thick = 0.012f;
            private const float Lip = 0.01f;
            private const float Bevel = 0.004f;
            private const float FollowArm = 0.5f;
            private static readonly Color MetalColour = new Color(0.5f, 0.51f, 0.53f);
            private static readonly Color BandColour = new Color(0.12f, 0.12f, 0.13f);

            private sealed class Side
            {
                public string Name;
                public Mesh Mesh;
                public float ArmShare;
            }

            private static Side[] sides;
            private static bool failed;
            private static Material metal;
            private static Material band;
            private static readonly List<SkinnedMeshRenderer> onPlayer = new List<SkinnedMeshRenderer>();
            private static GameObject onMannequin;
            private static readonly List<Mesh> mannequinMeshes = new List<Mesh>();

            public static void Update(SkinnedMeshRenderer found, Transform mannequin)
            {
                if (failed) return;
                if (sides == null && !Build(found)) return;
                if (onPlayer.Count == 0)
                    foreach (var side in sides)
                    {
                        var r = Part(found, "ShipbreakerVR Local Suit Cuff " + side.Name, side.Mesh, metal);
                        r.sharedMaterials = new[] { metal, band };
                        r.shadowCastingMode = found.shadowCastingMode;
                        onPlayer.Add(r);
                    }
                foreach (var r in onPlayer)
                    if (r != null) r.enabled = found.enabled;
                if (mannequin != null && onMannequin == null) onMannequin = OnMannequin(mannequin, found);
            }

            private static bool Fail(string why)
            {
                failed = true;
                Plugin.Log.LogWarning($"Local suit: no cuffs, {why}");
                return false;
            }

            private static bool Build(SkinnedMeshRenderer found)
            {
                try
                {
                    var arms = FindArms(found);
                    if (arms == null) return Fail("no arms found (geo_arms)");
                    if (!arms.sharedMesh.isReadable) return Fail("the arms' mesh cannot be read");
                    var bones = found.bones;
                    var binds = found.sharedMesh.bindposes;
                    var index = new Dictionary<string, int>();
                    for (var i = 0; i < bones.Length; i++)
                        if (bones[i] != null) index[bones[i].name] = i;
                    var armBones = arms.bones;
                    var armNames = new HashSet<string>();
                    var armToBody = new int[armBones.Length];
                    for (var i = 0; i < armBones.Length; i++)
                    {
                        armToBody[i] = armBones[i] != null && index.TryGetValue(armBones[i].name, out var b) ? b : -1;
                        if (armBones[i] != null) armNames.Add(armBones[i].name);
                    }
                    var armVerts = arms.sharedMesh.vertices;
                    var armWeights = arms.sharedMesh.boneWeights;
                    var suitVerts = bodyMesh.vertices;
                    var suitWeights = bodyMesh.boneWeights;
                    var made = new List<Side>();
                    foreach (var name in new[] { "left", "right" })
                    {
                        var side = Make(name, index, bones, binds, armVerts, armWeights, armToBody, armNames, suitVerts, suitWeights, out var log);
                        if (side != null) made.Add(side);
                        Plugin.Log.LogInfo($"Local suit: cuff {name}: {log}");
                    }
                    if (made.Count == 0) return Fail("no side could be measured");
                    sides = made.ToArray();
                    metal = Plain(found, "ShipbreakerVR local suit cuff metal", MetalColour, 0.8f, 0.5f);
                    band = Plain(found, "ShipbreakerVR local suit cuff band", BandColour, 0f, 0.3f);
                    return true;
                }
                catch (System.Exception e)
                {
                    return Fail(e.ToString());
                }
            }

            private static void Polar(Vector3 d, Vector3 axis, Vector3 u, Vector3 w, out float t, out float r, out int sector)
            {
                t = Vector3.Dot(d, axis);
                var q = d - axis * t;
                r = q.magnitude;
                var angle = Mathf.Atan2(Vector3.Dot(q, w), Vector3.Dot(q, u));
                if (angle < 0f) angle += 2f * Mathf.PI;
                sector = Mathf.Clamp((int)(angle / (2f * Mathf.PI) * Sectors), 0, Sectors - 1);
            }

            private static float AtAngle(float[] values, float angle)
            {
                var x = angle / (2f * Mathf.PI) * Sectors - 0.5f;
                var j = Mathf.FloorToInt(x);
                var f = x - j;
                return Mathf.Lerp(values[((j % Sectors) + Sectors) % Sectors], values[(((j + 1) % Sectors) + Sectors) % Sectors], f);
            }

            private static Side Make(string name, Dictionary<string, int> index, Transform[] bones, Matrix4x4[] binds,
                Vector3[] armVerts, BoneWeight[] armWeights, int[] armToBody, HashSet<string> armNames,
                Vector3[] suitVerts, BoneWeight[] suitWeights, out string log)
            {
                if (!index.TryGetValue($"rig_{name}_shoulder", out var si) || !index.TryGetValue($"rig_{name}_elbow", out var ei))
                {
                    log = "the body has no shoulder or elbow bone";
                    return null;
                }
                Vector3 shoulder = binds[si].inverse.GetColumn(3);
                Vector3 elbow = binds[ei].inverse.GetColumn(3);
                var axis = (elbow - shoulder).normalized;
                var u = Vector3.Cross(axis, Vector3.forward);
                if (u.sqrMagnitude < 1e-4f) u = Vector3.Cross(axis, Vector3.up);
                u.Normalize();
                var w = Vector3.Cross(axis, u);
                var sign = name == "left" ? -1f : 1f;

                // the arm's radius per step along the axis and sector
                var arm = new float[Nt, Sectors];
                var widest = 0f;
                foreach (var v in armVerts)
                {
                    if (v.x * sign < 0.05f) continue;
                    Polar(v - shoulder, axis, u, w, out var t, out var r, out var j);
                    var k = Mathf.FloorToInt((t - T0) / Dt);
                    if (k < 0 || k >= Nt) continue;
                    arm[k, j] = Mathf.Max(arm[k, j], r);
                    widest = Mathf.Max(widest, r);
                }
                if (widest <= 0f)
                {
                    log = "no arm vertices near the shoulder";
                    return null;
                }
                for (var round = 0; round < 4; round++)
                    for (var k = 0; k < Nt; k++)
                        for (var j = 0; j < Sectors; j++)
                            if (arm[k, j] <= 0f) arm[k, j] = Mathf.Max(arm[k, (j + Sectors - 1) % Sectors], arm[k, (j + 1) % Sectors]);

                // the seam per sector
                var seam = new float[Sectors];
                var has = new bool[Sectors];
                foreach (var v in suitVerts)
                {
                    if (v.x * sign < 0.05f) continue;
                    Polar(v - shoulder, axis, u, w, out var t, out var r, out var j);
                    var k = Mathf.FloorToInt((t - T0) / Dt);
                    if (k < 0 || k >= Nt || arm[k, j] <= 0f) continue;
                    if (r < arm[k, j] - 0.005f || r > arm[k, j] + 0.05f) continue;
                    if (!has[j] || t > seam[j])
                    {
                        seam[j] = t;
                        has[j] = true;
                    }
                }
                // a slanted plane through the measured sectors: t = a + b cos + c sin (least squares)
                var m = new double[3, 3];
                var rhs = new double[3];
                var measured = 0;
                for (var j = 0; j < Sectors; j++)
                {
                    if (!has[j]) continue;
                    measured++;
                    var angle = (j + 0.5) / Sectors * 2.0 * System.Math.PI;
                    var basis = new[] { 1.0, System.Math.Cos(angle), System.Math.Sin(angle) };
                    for (var a = 0; a < 3; a++)
                    {
                        rhs[a] += basis[a] * seam[j];
                        for (var b = 0; b < 3; b++) m[a, b] += basis[a] * basis[b];
                    }
                }
                if (measured < 3)
                {
                    log = $"the suit meets the arm in only {measured} of {Sectors} sectors";
                    return null;
                }
                var plane = Solve(m, rhs);
                var raw = new float[Sectors];
                for (var j = 0; j < Sectors; j++)
                {
                    var angle = (j + 0.5) / Sectors * 2.0 * System.Math.PI;
                    var fitted = (float)(plane[0] + plane[1] * System.Math.Cos(angle) + plane[2] * System.Math.Sin(angle));
                    raw[j] = has[j] ? 0.5f * (seam[j] + fitted) : fitted;
                }
                var line = new float[Sectors];
                for (var j = 0; j < Sectors; j++)
                    line[j] = Mathf.Clamp(0.25f * raw[(j + Sectors - 1) % Sectors] + 0.5f * raw[j] + 0.25f * raw[(j + 1) % Sectors], T0 + Under, T0 + Nt * Dt - Over);

                // the ring's inner radius per sector: the arm's widest within the ring's length, neighbours included
                var rawRadius = new float[Sectors];
                for (var j = 0; j < Sectors; j++)
                {
                    var from = Mathf.FloorToInt((line[j] - Under - T0) / Dt);
                    var to = Mathf.FloorToInt((line[j] + Over - T0) / Dt);
                    var r = 0f;
                    for (var k = Mathf.Max(0, from); k <= Mathf.Min(Nt - 1, to); k++)
                        r = Mathf.Max(r, Mathf.Max(arm[k, j], Mathf.Max(arm[k, (j + Sectors - 1) % Sectors], arm[k, (j + 1) % Sectors])));
                    rawRadius[j] = r > 0f ? r : widest;
                }
                var radius = new float[Sectors];
                for (var j = 0; j < Sectors; j++)
                    radius[j] = 0.25f * rawRadius[(j + Sectors - 1) % Sectors] + 0.5f * rawRadius[j] + 0.25f * rawRadius[(j + 1) % Sectors] + Clear;

                // one set of weights: half the arm's within the ring, half the suit's at the seam
                var fromArm = new Dictionary<int, float>();
                var fromSuit = new Dictionary<int, float>();
                void Add(Dictionary<int, float> to, int bone, float weight)
                {
                    if (bone < 0 || weight <= 0f) return;
                    to.TryGetValue(bone, out var before);
                    to[bone] = before + weight;
                }
                for (var i = 0; i < armVerts.Length; i++)
                {
                    var v = armVerts[i];
                    if (v.x * sign < 0.05f) continue;
                    Polar(v - shoulder, axis, u, w, out var t, out _, out var j);
                    if (t < line[j] - Under || t > line[j] + Over) continue;
                    var bw = armWeights[i];
                    Add(fromArm, armToBody[bw.boneIndex0], bw.weight0);
                    Add(fromArm, armToBody[bw.boneIndex1], bw.weight1);
                    Add(fromArm, armToBody[bw.boneIndex2], bw.weight2);
                    Add(fromArm, armToBody[bw.boneIndex3], bw.weight3);
                }
                for (var i = 0; i < suitVerts.Length; i++)
                {
                    var v = suitVerts[i];
                    if (v.x * sign < 0.05f) continue;
                    Polar(v - shoulder, axis, u, w, out var t, out var r, out var j);
                    var k = Mathf.FloorToInt((t - T0) / Dt);
                    if (k < 0 || k >= Nt || r < arm[k, j] - 0.005f || r > arm[k, j] + 0.05f) continue;
                    if (t < line[j] - 0.03f || t > line[j] + 0.005f) continue;
                    var bw = suitWeights[i];
                    Add(fromSuit, bw.boneIndex0, bw.weight0);
                    Add(fromSuit, bw.boneIndex1, bw.weight1);
                    Add(fromSuit, bw.boneIndex2, bw.weight2);
                    Add(fromSuit, bw.boneIndex3, bw.weight3);
                }
                var armShare = fromSuit.Count == 0 ? 1f : fromArm.Count == 0 ? 0f : FollowArm;
                var total = new Dictionary<int, float>();
                float Sum(Dictionary<int, float> d)
                {
                    var s = 0f;
                    foreach (var x in d.Values) s += x;
                    return s;
                }
                var armSum = Sum(fromArm);
                var suitSum = Sum(fromSuit);
                foreach (var x in fromArm) Add(total, x.Key, armShare * x.Value / armSum);
                foreach (var x in fromSuit) Add(total, x.Key, (1f - armShare) * x.Value / suitSum);
                if (total.Count == 0)
                {
                    log = "neither arm nor suit has weights at the seam";
                    return null;
                }
                var top = new List<KeyValuePair<int, float>>(total);
                top.Sort((p, q) => q.Value.CompareTo(p.Value));
                if (top.Count > 4) top.RemoveRange(4, top.Count - 4);
                var kept = 0f;
                foreach (var x in top) kept += x.Value;
                var weight = new BoneWeight();
                var ofArmBones = 0f;
                for (var i = 0; i < top.Count; i++)
                {
                    var bone = top[i].Key;
                    var value = top[i].Value / kept;
                    if (bones[bone] != null && armNames.Contains(bones[bone].name)) ofArmBones += value;
                    switch (i)
                    {
                        case 0: weight.boneIndex0 = bone; weight.weight0 = value; break;
                        case 1: weight.boneIndex1 = bone; weight.weight1 = value; break;
                        case 2: weight.boneIndex2 = bone; weight.weight2 = value; break;
                        default: weight.boneIndex3 = bone; weight.weight3 = value; break;
                    }
                }

                var mesh = Ring($"ShipbreakerVR local suit cuff {name}", shoulder, axis, u, w, line, radius);
                var weights = new BoneWeight[mesh.vertexCount];
                for (var i = 0; i < weights.Length; i++) weights[i] = weight;
                mesh.boneWeights = weights;
                mesh.bindposes = binds;
                mesh.RecalculateBounds();
                float Min(float[] a) { var x = a[0]; foreach (var y in a) x = Mathf.Min(x, y); return x; }
                float Max(float[] a) { var x = a[0]; foreach (var y in a) x = Mathf.Max(x, y); return x; }
                var names = new List<string>();
                foreach (var x in top) names.Add($"{(bones[x.Key] != null ? bones[x.Key].name : "bone " + x.Key)} {x.Value / kept:0.00}");
                log = $"suit on the arm in {measured} of {Sectors} sectors, seam {Min(line):0.000} to {Max(line):0.000} m along the upper arm (plane {plane[0]:0.000} {plane[1]:0.000} {plane[2]:0.000}), radius {Min(radius):0.000} to {Max(radius):0.000}, weights {string.Join(", ", names)} (arm {ofArmBones:0.00})";
                return new Side { Name = name, Mesh = mesh, ArmShare = ofArmBones };
            }

            // 3 x 3 by Cramer's rule.
            private static double[] Solve(double[,] m, double[] r)
            {
                double Det(double[,] a) =>
                    a[0, 0] * (a[1, 1] * a[2, 2] - a[1, 2] * a[2, 1]) - a[0, 1] * (a[1, 0] * a[2, 2] - a[1, 2] * a[2, 0]) + a[0, 2] * (a[1, 0] * a[2, 1] - a[1, 1] * a[2, 0]);
                var d = Det(m);
                var x = new double[3];
                if (System.Math.Abs(d) < 1e-12)
                {
                    x[0] = r[0] / System.Math.Max(m[0, 0], 1.0);
                    return x;
                }
                for (var c = 0; c < 3; c++)
                {
                    var a = (double[,])m.Clone();
                    for (var row = 0; row < 3; row++) a[row, c] = r[row];
                    x[c] = Det(a) / d;
                }
                return x;
            }

            // The ring, swept round the axis: per angle its start 1.2 cm inside the seam, its end 4 cm beyond; the profile
            // a closed loop (inner face, end, lip, bevel, band, bevel, lip, end). Each profile edge has its own vertices,
            // so the edges stay sharp and the faces round. Submesh 0 metal, 1 the band.
            private static Mesh Ring(string name, Vector3 shoulder, Vector3 axis, Vector3 u, Vector3 w, float[] line, float[] radius)
            {
                var profile = new System.Func<float, float, Vector2>[]
                {
                    (s, r) => new Vector2(s, r),                                          // start, inner
                    (s, r) => new Vector2(s, r + Thick),                                  // start, outer
                    (s, r) => new Vector2(s + Lip, r + Thick),                            // lip
                    (s, r) => new Vector2(s + Lip + Bevel, r + Thick - Bevel),            // into the band
                    (s, r) => new Vector2(s + Under + Over - Lip - Bevel, r + Thick - Bevel), // band
                    (s, r) => new Vector2(s + Under + Over - Lip, r + Thick),             // out of the band
                    (s, r) => new Vector2(s + Under + Over, r + Thick),                   // end, outer
                    (s, r) => new Vector2(s + Under + Over, r),                           // end, inner
                };
                const int bandEdge = 3;
                var points = profile.Length;
                var vertices = new List<Vector3>(points * 2 * Around);
                var directions = new Vector3[Around];
                for (var g = 0; g < points; g++)
                    for (var end = 0; end < 2; end++)
                    {
                        var p = profile[(g + end) % points];
                        for (var i = 0; i < Around; i++)
                        {
                            var angle = 2f * Mathf.PI * i / Around;
                            var out_ = Mathf.Cos(angle) * u + Mathf.Sin(angle) * w;
                            directions[i] = out_;
                            var at = p(AtAngle(line, angle) - Under, AtAngle(radius, angle));
                            vertices.Add(shoulder + axis * at.x + out_ * at.y);
                        }
                    }
                var metalTris = new List<int>();
                var bandTris = new List<int>();
                for (var g = 0; g < points; g++)
                {
                    var tris = g == bandEdge ? bandTris : metalTris;
                    var a0 = (g * 2) * Around;
                    var b0 = (g * 2 + 1) * Around;
                    for (var i = 0; i < Around; i++)
                    {
                        var i2 = (i + 1) % Around;
                        tris.Add(a0 + i); tris.Add(b0 + i); tris.Add(b0 + i2);
                        tris.Add(a0 + i); tris.Add(b0 + i2); tris.Add(a0 + i2);
                    }
                }
                var mesh = new Mesh { name = name, hideFlags = HideFlags.HideAndDontSave };
                mesh.SetVertices(vertices);
                mesh.SetUVs(0, new List<Vector2>(new Vector2[vertices.Count]));
                mesh.subMeshCount = 2;
                mesh.SetTriangles(metalTris, 0);
                mesh.SetTriangles(bandTris, 1);
                mesh.RecalculateNormals();
                // the lip's top (edge 2) must face outwards; else the winding is the other way round
                if (Vector3.Dot(mesh.normals[2 * 2 * Around], directions[0]) < 0f)
                {
                    foreach (var tris in new[] { metalTris, bandTris })
                        for (var i = 0; i < tris.Count; i += 3)
                        {
                            var x = tris[i + 1];
                            tris[i + 1] = tris[i + 2];
                            tris[i + 2] = x;
                        }
                    mesh.SetTriangles(metalTris, 0);
                    mesh.SetTriangles(bandTris, 1);
                    mesh.RecalculateNormals();
                }
                mesh.RecalculateTangents();
                return mesh;
            }

            // On the mannequin the ring stands where its weights put it: the arm's bones turned for the T pose, the
            // others not, blended as skinning does.
            private static GameObject OnMannequin(Transform parent, SkinnedMeshRenderer found)
            {
                var root = new GameObject("ShipbreakerVR Local Suit Mannequin Cuffs") { layer = parent.gameObject.layer };
                root.transform.SetParent(parent, false);
                foreach (var side in sides)
                {
                    var turn = side.Name == "left" ? Mannequin.TurnLeft : Mannequin.TurnRight;
                    var blend = new Matrix4x4();
                    for (var i = 0; i < 16; i++) blend[i] = Mathf.Lerp(Matrix4x4.identity[i], turn[i], side.ArmShare);
                    var copy = Object.Instantiate(side.Mesh);
                    copy.hideFlags = HideFlags.HideAndDontSave;
                    var vertices = copy.vertices;
                    for (var i = 0; i < vertices.Length; i++) vertices[i] = blend.MultiplyPoint3x4(vertices[i]);
                    copy.vertices = vertices;
                    copy.RecalculateNormals();
                    copy.RecalculateBounds();
                    mannequinMeshes.Add(copy);
                    var go = new GameObject("Cuff " + side.Name) { layer = parent.gameObject.layer };
                    go.transform.SetParent(root.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = copy;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterials = new[] { metal, band };
                    renderer.renderingLayerMask = found.renderingLayerMask;
                }
                return root;
            }

            public static void Remove()
            {
                foreach (var r in onPlayer)
                    if (r != null) Object.Destroy(r.gameObject);
                onPlayer.Clear();
                if (onMannequin != null) Object.Destroy(onMannequin);
                onMannequin = null;
                foreach (var m in mannequinMeshes)
                    if (m != null) Object.Destroy(m);
                mannequinMeshes.Clear();
            }

            public static void Release()
            {
                Remove();
                if (sides != null)
                    foreach (var side in sides)
                        if (side.Mesh != null) Object.Destroy(side.Mesh);
                if (metal != null) Object.Destroy(metal);
                if (band != null) Object.Destroy(band);
                sides = null;
                metal = band = null;
                failed = false;
            }
        }

        private static void Undress()
        {
            Cuffs.Remove();
            Backpack.Remove();
            Mannequin.Remove();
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
            var helmetFile = Path.Combine(Folder, "Anzug-Helm.suit");
            if (File.Exists(helmetFile)) helmetMesh = Read(helmetFile, names, bindposes);
            var visorFile = Path.Combine(Folder, "Anzug-Visier.suit");
            if (File.Exists(visorFile)) visorMesh = Read(visorFile, names, bindposes);
            Plugin.Log.LogInfo($"Local suit: from '{Path.GetFileName(Folder)}', body {bodyMesh.vertexCount} vertices, helmet {(helmetMesh != null ? helmetMesh.vertexCount : 0)}, visor {(visorMesh != null ? visorMesh.vertexCount : 0)}, bounds {bodyMesh.bounds.min} to {bodyMesh.bounds.max}");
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
            Cuffs.Release();
            foreach (var o in new Object[] { bodyMesh, helmetMesh, visorMesh, material, visorMaterial, colour, normal, mask })
                if (o != null) Object.Destroy(o);
            bodyMesh = helmetMesh = visorMesh = null;
            material = visorMaterial = null;
            colour = normal = mask = null;
            failed = checkedFiles = false;
        }
    }
}
