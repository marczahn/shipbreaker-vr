using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BBI.Unity.Game;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace ShipbreakerVR
{
    // Trailer shoot only (branch claude/dreh-build): a copy of the ship in the bay for the flyby (Dreh/VorbeiflugSchiff =
    // Werft; Raik, 2026-11-26: the Station Hopper in its light paint, as it is in the yard, more important than the
    // background ships). Only what is drawn, nothing else: no colliders, entities or scripts.
    // Made a while after the shift starts (Dreh/VorbeiflugWerftWarten seconds after the ship is there and painted), while
    // the ship is still whole, since in the end scene it is half taken apart; again for every new ship (a new ShipRoot,
    // also after the shift's restart). What is copied: every drawn MeshRenderer under the ship's ShipRoot, its mesh,
    // materials and property block. The paint needs nothing more: the game sets it as global shader values plus, per
    // renderer, the matrix it was painted at (_LocalToSpawnWS, in the property block), so the copy shows the same paint
    // wherever it flies, also a paint changed later with Ctrl+PageUp.
    // To keep the draw calls down (Raik is near the limit at 72 Hz): parts smaller than Dreh/VorbeiflugWerftKlein metres
    // are left out, of each LODGroup only level Dreh/VorbeiflugWerftLod, and readable meshes with one material are joined
    // per material (their paint matrix taken over so the paint still fits), a few each frame (2 ms) so nothing stutters.
    // The copy casts no shadows (far off, and every shadow caster is one more draw call).
    internal static class VrTrailerYardShip
    {
        static VrTrailerYardShip()
        {
            VrSession.OnUnload("trailer yard ship", () => Forget("unload"));
        }

        private sealed class Part
        {
            public Mesh Mesh;
            public Material[] Materials;
            public Matrix4x4 Local;
            public MeshRenderer Source;
            public int Layer;
        }

        private static readonly int SpawnMatrix = Shader.PropertyToID("_LocalToSpawnWS");
        private static readonly Queue<List<Part>> Pending = new Queue<List<Part>>();
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static GameObject copy;
        private static int shipId, renderers, joinedFrom;
        private static float seenAt = -1f, nextLook;
        private static Bounds bounds;
        private static string shipName = "";
        private static Matrix4x4 rootToWorld;

        public static bool Ready => copy != null && Pending.Count == 0;
        public static GameObject Copy => copy;
        public static Bounds Bounds => bounds;
        public static string Name => shipName;
        public static int Renderers => renderers;

        private static float Setting(BepInEx.Configuration.ConfigEntry<float> entry, float fallback) => entry != null ? entry.Value : fallback;

        // From VrTrailerFlyby.Update while the shoot tools are on.
        public static void Update()
        {
            if (Pending.Count > 0)
            {
                Join();
                return;
            }
            if (VrSettings.TrailerFlybyShip == null || VrSettings.TrailerFlybyShip.Value != VrSettings.FlybyShip.Werft) return;
            if (Time.unscaledTime < nextLook) return;
            nextLook = Time.unscaledTime + 1f;
            var ship = VrTrailerSkin.CurrentShip(true);
            if (ship == null) return;
            var id = ship.GetInstanceID();
            if (id == shipId && copy != null) return;
            if (id != shipId)
            {
                if (copy != null) Forget("a new ship in the bay");
                shipId = id;
                seenAt = Time.unscaledTime;
                return;
            }
            if (Time.unscaledTime - seenAt < Setting(VrSettings.TrailerFlybyYardWait, 8f)) return;
            Capture(ship);
        }

        public static void Forget(string why)
        {
            if (copy != null)
            {
                foreach (var f in copy.GetComponentsInChildren<MeshFilter>(true))
                    if (f.sharedMesh != null && f.sharedMesh.name.StartsWith("ShipbreakerVR", StringComparison.Ordinal)) Object.Destroy(f.sharedMesh);
                Object.Destroy(copy);
                Plugin.Log.LogInfo($"Trailer yard ship: copy of {shipName} dropped ({why})");
            }
            copy = null;
            Pending.Clear();
            shipId = 0;
            seenAt = -1f;
            renderers = joinedFrom = 0;
        }

        private static void Capture(ShipRoot ship)
        {
            var clock = Stopwatch.StartNew();
            var root = ship.transform;
            rootToWorld = root.localToWorldMatrix;
            var worldToRoot = root.worldToLocalMatrix;
            var small = Setting(VrSettings.TrailerFlybyYardSmall, 1f);
            var lodLevel = Mathf.RoundToInt(Setting(VrSettings.TrailerFlybyYardLod, 1f));
            var skip = new HashSet<Renderer>();
            foreach (var group in root.GetComponentsInChildren<LODGroup>())
            {
                var lods = group.GetLODs();
                if (lods.Length < 2) continue;
                var keep = Mathf.Clamp(lodLevel, 0, lods.Length - 1);
                for (var i = 0; i < lods.Length; i++)
                    if (i != keep)
                        foreach (var r in lods[i].renderers)
                            if (r != null) skip.Add(r);
            }
            int all = 0, tooSmall = 0, otherLod = 0, unpainted = 0;
            var parts = new List<Part>();
            var size = new Bounds();
            var first = true;
            foreach (var filter in root.GetComponentsInChildren<MeshFilter>())
            {
                var renderer = filter.GetComponent<MeshRenderer>();
                if (renderer == null || !renderer.enabled || filter.sharedMesh == null) continue;
                all++;
                if (skip.Contains(renderer))
                {
                    otherLod++;
                    continue;
                }
                var extent = renderer.bounds.size;
                if (Mathf.Max(extent.x, Mathf.Max(extent.y, extent.z)) < small)
                {
                    tooSmall++;
                    continue;
                }
                if (!renderer.HasPropertyBlock()) unpainted++;
                var local = worldToRoot * filter.transform.localToWorldMatrix;
                parts.Add(new Part { Mesh = filter.sharedMesh, Materials = renderer.sharedMaterials, Local = local, Source = renderer, Layer = filter.gameObject.layer });
                var b = Transform(filter.sharedMesh.bounds, local);
                if (first) size = b;
                else size.Encapsulate(b);
                first = false;
            }
            // Not painted yet (the game paints 40 renderers a frame): a little later.
            if (parts.Count == 0 || unpainted > parts.Count / 10)
            {
                Plugin.Log.LogInfo($"Trailer yard ship: {ship.SourceShipPreview?.ShipName ?? ship.name} not ready ({parts.Count} parts, {unpainted} not painted yet), again in 2 s");
                seenAt = Time.unscaledTime - Setting(VrSettings.TrailerFlybyYardWait, 8f) + 2f;
                return;
            }
            shipName = ship.SourceShipPreview?.ShipName ?? ship.name;
            bounds = size;
            copy = new GameObject("ShipbreakerVR Trailer Yard Ship");
            copy.SetActive(false);
            // Joined: readable, one material, one submesh; by material and vertex layout.
            var groups = new Dictionary<string, List<Part>>();
            var alone = 0;
            foreach (var part in parts)
            {
                if (part.Mesh.isReadable && part.Mesh.subMeshCount == 1 && part.Materials.Length == 1 && part.Materials[0] != null)
                {
                    var key = $"{part.Materials[0].GetInstanceID()}|{part.Layer}|{string.Join(",", part.Mesh.GetVertexAttributes().Select(a => $"{a.attribute}{a.dimension}{a.format}{a.stream}"))}";
                    if (!groups.TryGetValue(key, out var list)) groups[key] = list = new List<Part>();
                    list.Add(part);
                }
                else
                {
                    Alone(part);
                    alone++;
                }
            }
            joinedFrom = 0;
            foreach (var list in groups.Values)
            {
                if (list.Count == 1)
                {
                    Alone(list[0]);
                    alone++;
                    continue;
                }
                // In pieces of up to 64 meshes and 300k vertices, each joined in one go.
                var piece = new List<Part>();
                var vertices = 0;
                foreach (var part in list)
                {
                    if (piece.Count > 0 && (piece.Count >= 64 || vertices + part.Mesh.vertexCount > 300000))
                    {
                        Pending.Enqueue(piece);
                        piece = new List<Part>();
                        vertices = 0;
                    }
                    piece.Add(part);
                    vertices += part.Mesh.vertexCount;
                }
                if (piece.Count > 0) Pending.Enqueue(piece);
                joinedFrom += list.Count;
            }
            renderers = alone;
            Plugin.Log.LogInfo($"Trailer yard ship: copy of {shipName} begun in {clock.Elapsed.TotalMilliseconds:0} ms: {all} drawn parts, {otherLod} of other LOD levels and {tooSmall} under {small:0.0} m left out; "
                + $"{alone} copied alone, {joinedFrom} to be joined in {Pending.Count} meshes ({groups.Count} materials); size {bounds.size} m, centre {bounds.center} in the ship's axes");
        }

        private static void Alone(Part part)
        {
            var go = new GameObject(part.Mesh.name);
            go.layer = part.Layer;
            go.transform.SetParent(copy.transform, false);
            go.transform.localPosition = part.Local.GetColumn(3);
            go.transform.localRotation = part.Local.rotation;
            go.transform.localScale = part.Local.lossyScale;
            go.AddComponent<MeshFilter>().sharedMesh = part.Mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = part.Materials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            if (part.Source != null && part.Source.HasPropertyBlock())
            {
                Block.Clear();
                part.Source.GetPropertyBlock(Block);
                renderer.SetPropertyBlock(Block);
            }
        }

        // A few pieces each frame, up to 2 ms.
        private static void Join()
        {
            var clock = Stopwatch.StartNew();
            while (Pending.Count > 0 && clock.Elapsed.TotalMilliseconds < 2.0)
            {
                var piece = Pending.Dequeue();
                if (copy == null) return;
                try
                {
                    var instances = piece.Select(p => new CombineInstance { mesh = p.Mesh, transform = p.Local, subMeshIndex = 0 }).ToArray();
                    var mesh = new Mesh { name = $"ShipbreakerVR yard {piece[0].Materials[0].name}", indexFormat = IndexFormat.UInt32 };
                    mesh.CombineMeshes(instances, true, true, false);
                    mesh.UploadMeshData(true);
                    var go = new GameObject(mesh.name);
                    go.layer = piece[0].Layer;
                    go.transform.SetParent(copy.transform, false);
                    go.AddComponent<MeshFilter>().sharedMesh = mesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = piece[0].Materials[0];
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    // The paint: its matrix for the joined mesh, whose points are in the ship's axes, from the first part
                    // (the ship has not moved apart since it was painted, so it is the same for all).
                    var source = piece[0].Source;
                    Block.Clear();
                    if (source != null && source.HasPropertyBlock())
                    {
                        source.GetPropertyBlock(Block);
                        var painted = Block.GetMatrix(SpawnMatrix);
                        if (Mathf.Abs(painted.determinant) > 1e-9f)
                            Block.SetMatrix(SpawnMatrix, painted * (rootToWorld * piece[0].Local).inverse * rootToWorld);
                    }
                    renderer.SetPropertyBlock(Block);
                    renderers++;
                }
                catch (Exception e)
                {
                    Plugin.Log.LogWarning($"Trailer yard ship: joining {piece.Count} meshes failed ({e.Message}), copied alone");
                    foreach (var part in piece) Alone(part);
                    renderers += piece.Count;
                }
            }
            if (Pending.Count == 0 && copy != null)
                Plugin.Log.LogInfo($"Trailer yard ship: copy of {shipName} ready, {renderers} renderers ({joinedFrom} parts joined)");
        }

        private static Bounds Transform(Bounds b, Matrix4x4 m)
        {
            var center = m.MultiplyPoint3x4(b.center);
            var e = b.extents;
            var x = m.MultiplyVector(new Vector3(e.x, 0f, 0f));
            var y = m.MultiplyVector(new Vector3(0f, e.y, 0f));
            var z = m.MultiplyVector(new Vector3(0f, 0f, e.z));
            var extents = new Vector3(
                Mathf.Abs(x.x) + Mathf.Abs(y.x) + Mathf.Abs(z.x),
                Mathf.Abs(x.y) + Mathf.Abs(y.y) + Mathf.Abs(z.y),
                Mathf.Abs(x.z) + Mathf.Abs(y.z) + Mathf.Abs(z.z));
            return new Bounds(center, extents * 2f);
        }
    }
}
