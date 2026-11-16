using System.Collections.Generic;
using System.Globalization;
using System.IO;
using BepInEx;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local test only, never part of the mod or a release: Raik's Meshy suit (2026-11-16, body and helmet apart) as the
    // player's body in a shift. It carries the LYNX logo, so it stays on Raik's computer until its rights are settled.
    //
    // Read from BepInEx\ShipbreakerVR-suit-local; without the files nothing happens:
    //   Anzug-Koerper.suit, Anzug-Helm.suit  fitted onto the game's body (geo_suit) in Blender: knees, crotch and
    //                                        shoulders at its heights, its skin weights carried over, in its mesh space
    //   Anzug-Farbe.png, Anzug-Normal.png    colour (the visor red-gold, the gaps between the islands filled) and normal map
    //   Anzug-Maske.png, Anzug-Stoff.png     mask map (metal, fabric, smoothness) and the tiling fabric, see Material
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
        private static Texture2D colour;
        private static Texture2D normal;
        private static Texture2D mask;
        private static Texture2D detail;
        private static Material material;
        private static SkinnedMeshRenderer original;
        private static SkinnedMeshRenderer body;
        private static SkinnedMeshRenderer helmet;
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
                Mannequin.Update(original);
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
            body = Part(found, "ShipbreakerVR Local Suit", bodyMesh);
            body.shadowCastingMode = found.shadowCastingMode;
            if (helmetMesh != null)
            {
                helmet = Part(found, "ShipbreakerVR Local Suit Helmet", helmetMesh);
                helmet.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
            }
            found.forceRenderingOff = true;
            original = found;
            Plugin.Log.LogInfo($"Local suit: dressed '{VrUtil.Path(found.transform)}' (enabled {found.enabled}, layer {found.gameObject.layer})");
        }

        private static SkinnedMeshRenderer Part(SkinnedMeshRenderer found, string name, Mesh mesh)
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
            renderer.sharedMaterial = Material(found);
            renderer.renderingLayerMask = found.renderingLayerMask;
            renderer.updateWhenOffscreen = true;
            renderer.enabled = found.enabled;
            return renderer;
        }

        // How often the fabric (Anzug-Stoff.png, about 4 cm of ripstop) repeats across the texture: one unit of the
        // atlas covers about 2.2 m of the suit.
        private const float FabricTiling = 55f;

        // The keywords a template may have: plain opaque HDRP/Lit with maps on the first UV set, nothing else.
        private static readonly HashSet<string> Allowed = new HashSet<string>
        {
            "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_MASKMAP", "_DETAIL_MAP", "_DISABLE_SSR", "_DISABLE_SSR_TRANSPARENT",
            "_DISABLE_DECALS", "_EMISSIVE_COLOR_MAP",
        };

        // The suit's material (Raik, 2026-11-16: textures blurred, belts melted into the cloth). The body's own material
        // (M_PlayerSuit001) has no normal, mask or detail map, so its shader variant ignores them: the suit takes a copy
        // of a loaded HDRP/Lit material that uses normal and mask map, with a detail map if one does, so that variant is
        // in the game, and puts its own maps in: colour, normal, mask (metal, occlusion, fabric, smoothness; the visor
        // polished) and the tiling fabric as detail. Without such a material the body's own one, its keywords switched
        // on. The maps are not compressed and filtered sharply at a slant.
        private static Material Material(SkinnedMeshRenderer found)
        {
            if (material != null) return material;
            colour = Image("Anzug-Farbe.png", false);
            normal = Image("Anzug-Normal.png", true);
            mask = Image("Anzug-Maske.png", true);
            detail = Image("Anzug-Stoff.png", true);
            var template = Template(out var candidates);
            var own = template == null;
            if (own) template = found.sharedMaterial;
            material = new Material(template) { name = "ShipbreakerVR local suit", hideFlags = HideFlags.HideAndDontSave };
            if (own)
                foreach (var keyword in new[] { "_NORMALMAP", "_NORMALMAP_TANGENT_SPACE", "_MASKMAP", "_DETAIL_MAP" })
                    material.EnableKeyword(keyword);
            var hasDetail = material.IsKeywordEnabled("_DETAIL_MAP");
            Set(material, "_BaseColorMap", colour);
            Set(material, "_NormalMap", normal);
            Set(material, "_MaskMap", mask);
            Set(material, "_DetailMap", hasDetail ? detail : null);
            if (material.HasProperty("_BaseColorMap"))
            {
                material.SetTextureScale("_BaseColorMap", Vector2.one);
                material.SetTextureOffset("_BaseColorMap", Vector2.zero);
            }
            if (material.HasProperty("_DetailMap")) material.SetTextureScale("_DetailMap", Vector2.one * FabricTiling);
            foreach (var value in new[]
            {
                ("_NormalScale", 1f), ("_MetallicRemapMin", 0f), ("_MetallicRemapMax", 1f), ("_SmoothnessRemapMin", 0f),
                ("_SmoothnessRemapMax", 1f), ("_AORemapMin", 0f), ("_AORemapMax", 1f), ("_Metallic", 0f), ("_Smoothness", 0.5f),
                ("_DetailAlbedoScale", 1f), ("_DetailNormalScale", 1f), ("_DetailSmoothnessScale", 1f), ("_UVBase", 0f),
                ("_UVDetail", 0f), ("_LinkDetailsWithBase", 1f), ("_EmissiveIntensity", 0f),
            })
                if (material.HasProperty(value.Item1)) material.SetFloat(value.Item1, value.Item2);
            foreach (var mapping in new[] { "_UVMappingMask", "_UVDetailsMappingMask" })
                if (material.HasProperty(mapping)) material.SetVector(mapping, new Vector4(1f, 0f, 0f, 0f));
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", Color.black);
            if (material.HasProperty("_EmissiveColorMap")) material.SetTexture("_EmissiveColorMap", null);
            Plugin.Log.LogInfo($"Local suit: material from '{template.name}' ({template.shader.name}, {(own ? "the body's own, keywords switched on" : $"one of {candidates} loaded with normal and mask map")}), keywords [{string.Join(" ", material.shaderKeywords)}], detail {(hasDetail ? "fabric" : "none")}, colour {Size(colour)}, normal {Size(normal)}, mask {Size(mask)}, fabric {Size(detail)}");
            return material;
        }

        // A loaded HDRP/Lit material that draws as the suit needs: opaque, one-sided, standard, maps on the first UV
        // set, normal and mask map, preferably a detail map; null when there is none.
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
                var score = System.Array.IndexOf(keywords, "_DETAIL_MAP") >= 0 ? 2 : 0;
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
            t.wrapMode = file.Contains("Stoff") ? TextureWrapMode.Repeat : TextureWrapMode.Clamp;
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
            private static float nextTry;

            public static void Update(SkinnedMeshRenderer found)
            {
                if (placed != null || Time.unscaledTime < nextTry) return;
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
                Part(placed.transform, bodyMesh, found);
                if (helmetMesh != null) Part(placed.transform, helmetMesh, found);
                var arms = Arms(placed.transform, found);
                Plugin.Log.LogInfo($"Local suit: mannequin beside '{VrUtil.Path(kiosk)}' (kiosk at {kiosk.position}, up {up}) at {feet}, feet on {floor}, facing the player; {arms}");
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

            private static void Part(Transform parent, Mesh mesh, SkinnedMeshRenderer found)
            {
                var go = new GameObject(mesh.name) { layer = parent.gameObject.layer };
                go.transform.SetParent(parent, false);
                go.AddComponent<MeshFilter>().sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = Material(found);
                renderer.renderingLayerMask = found.renderingLayerMask;
            }

            public static void Remove()
            {
                if (placed != null) Object.Destroy(placed);
                placed = null;
                nextTry = 0f;
            }
        }

        private static void Undress()
        {
            Mannequin.Remove();
            if (original != null) original.forceRenderingOff = false;
            original = null;
            if (body != null) Object.Destroy(body.gameObject);
            if (helmet != null) Object.Destroy(helmet.gameObject);
            body = helmet = null;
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
            Plugin.Log.LogInfo($"Local suit: body {bodyMesh.vertexCount} vertices, helmet {(helmetMesh != null ? helmetMesh.vertexCount : 0)}, bounds {bodyMesh.bounds.min} to {bodyMesh.bounds.max}");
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
            foreach (var o in new Object[] { bodyMesh, helmetMesh, material, colour, normal, mask, detail })
                if (o != null) Object.Destroy(o);
            bodyMesh = helmetMesh = null;
            material = null;
            colour = normal = mask = detail = null;
            failed = checkedFiles = false;
        }
    }
}
