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
    //   Anzug-Farbe.png, Anzug-Normal.png    colour and normal map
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

        // The body's own suit material (HDRP/Lit) with its keywords as they are, so the same shader variant draws: the
        // suit's colour and normal map in place of the body's, and a plain mask map in place of its own (not metallic,
        // no occlusion, no detail, a little smooth), which belongs to the body's layout.
        private static Material Material(SkinnedMeshRenderer found)
        {
            if (material != null) return material;
            var template = found.sharedMaterial;
            colour = Image("Anzug-Farbe.png", false);
            normal = Image("Anzug-Normal.png", true);
            mask = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { name = "ShipbreakerVR local suit mask", hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color[16];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color(0f, 1f, 0f, 0.35f);
            mask.SetPixels(pixels);
            mask.Apply(false, true);
            material = new Material(template) { name = "ShipbreakerVR local suit", hideFlags = HideFlags.HideAndDontSave };
            Set(material, "_BaseColorMap", colour);
            if (material.HasProperty("_BaseColor")) material.SetColor("_BaseColor", Color.white);
            if (normal != null)
            {
                Set(material, "_NormalMap", normal);
                if (material.HasProperty("_NormalScale")) material.SetFloat("_NormalScale", 1f);
            }
            Set(material, "_MaskMap", mask);
            foreach (var range in new[] { ("_MetallicRemapMin", 0f), ("_MetallicRemapMax", 1f), ("_SmoothnessRemapMin", 0f), ("_SmoothnessRemapMax", 1f), ("_AORemapMin", 0f), ("_AORemapMax", 1f) })
                if (material.HasProperty(range.Item1)) material.SetFloat(range.Item1, range.Item2);
            if (material.HasProperty("_Metallic")) material.SetFloat("_Metallic", 0f);
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", 0.35f);
            if (material.HasProperty("_EmissiveColor")) material.SetColor("_EmissiveColor", Color.black);
            Plugin.Log.LogInfo($"Local suit: material from '{template.name}' ({template.shader.name}), keywords [{string.Join(" ", template.shaderKeywords)}], colour {Size(colour)}, normal {Size(normal)}");
            return material;
        }

        private static void Set(Material m, string property, Texture texture)
        {
            if (texture != null && m.HasProperty(property)) m.SetTexture(property, texture);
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
            t.Compress(true);
            t.Apply(false, true);
            return t;
        }

        private static void Undress()
        {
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
            foreach (var o in new Object[] { bodyMesh, helmetMesh, material, colour, normal, mask })
                if (o != null) Object.Destroy(o);
            bodyMesh = helmetMesh = null;
            material = null;
            colour = normal = mask = null;
            failed = checkedFiles = false;
        }
    }
}
