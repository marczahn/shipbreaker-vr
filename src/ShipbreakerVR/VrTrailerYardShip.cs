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
    // Where the ship is: the game builds it under its ShipRoot, then (ShipSpawnCleanUpSystem) takes its StructureGroups
    // out to the scene's top and destroys the rest; so the parts are the StructureGroups near the ShipRoot (and what is
    // still under it). In the first test (cf030e5) only the ShipRoot was searched: nothing found, nothing flew.
    // Made a while after the shift starts (Dreh/VorbeiflugWerftWarten seconds after the ship is there and painted), while
    // the ship is still whole, since in the end scene it is half taken apart; again for every new ship (a new ShipRoot,
    // also after the shift's restart). What is copied: every drawn MeshRenderer, its mesh, materials and property block.
    // The paint needs nothing more: the game sets it as global shader values plus, per renderer, the matrix it was
    // painted at (_LocalToSpawnWS, in the property block), so the copy shows the same paint wherever it flies.
    // Only the outer hull (Dreh/VorbeiflugWerftNurHuelle, Raik's first idea): rays from all round (64 directions, 20 x 20
    // each, a few each frame) at the ship's colliders; a piece (the nearest EntityBlueprintComponent above a renderer, else
    // its top object in its StructureGroup) is kept only if a ray hits it first. All counts logged.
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
            public int Layer, Owner;
        }

        private const int Directions = 64, Grid = 20;
        private static readonly int SpawnMatrix = Shader.PropertyToID("_LocalToSpawnWS");
        private static readonly Queue<List<Part>> Pending = new Queue<List<Part>>();
        private static readonly MaterialPropertyBlock Block = new MaterialPropertyBlock();
        private static readonly HashSet<int> HitOwners = new HashSet<int>();
        private static readonly Dictionary<int, int> OwnerOfCollider = new Dictionary<int, int>();
        private static GameObject copy;
        private static int shipId, renderers, joinedFrom, ray, rays, hits, tries;
        private static float seenAt = -1f, nextLook;
        private static Bounds bounds, world;
        private static string shipName = "", summary = "";
        private static Matrix4x4 rootToWorld;
        private static List<Part> probing;

        public static bool Ready => copy != null && Pending.Count == 0 && probing == null;
        public static GameObject Copy => copy;
        public static Bounds Bounds => bounds;
        public static string Name => shipName;
        public static int Renderers => renderers;

        private static float Setting(BepInEx.Configuration.ConfigEntry<float> entry, float fallback) => entry != null ? entry.Value : fallback;

        // From VrTrailerFlyby.Update while the shoot tools are on.
        public static void Update()
        {
            if (probing != null)
            {
                Probe();
                return;
            }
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
                tries = 0;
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
            probing = null;
            Pending.Clear();
            shipId = 0;
            seenAt = -1f;
            renderers = joinedFrom = 0;
        }

        // The ship's pieces: its StructureGroups (taken out to the scene's top by the game) near its ShipRoot, and the root.
        private static List<Transform> Pieces(ShipRoot ship)
        {
            var list = new List<Transform> { ship.transform };
            var at = ship.transform.position;
            foreach (var group in Object.FindObjectsOfType<StructureGroup>())
                if (group != null && group.transform.parent == null && (group.transform.position - at).sqrMagnitude < 800f * 800f) list.Add(group.transform);
            return list;
        }

        private static int OwnerOf(Transform t)
        {
            var blueprint = t.GetComponentInParent<EntityBlueprintComponent>();
            if (blueprint != null) return blueprint.GetInstanceID();
            var top = t;
            while (top.parent != null && top.parent.GetComponent<StructureGroup>() == null) top = top.parent;
            return top.GetInstanceID();
        }

        private static void Capture(ShipRoot ship)
        {
            var clock = Stopwatch.StartNew();
            var root = ship.transform;
            rootToWorld = root.localToWorldMatrix;
            var worldToRoot = root.worldToLocalMatrix;
            var small = Setting(VrSettings.TrailerFlybyYardSmall, 1f);
            var lodLevel = Mathf.RoundToInt(Setting(VrSettings.TrailerFlybyYardLod, 1f));
            var pieces = Pieces(ship);
            var skip = new HashSet<Renderer>();
            foreach (var piece in pieces)
                foreach (var group in piece.GetComponentsInChildren<LODGroup>())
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
            foreach (var piece in pieces)
                foreach (var filter in piece.GetComponentsInChildren<MeshFilter>())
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
                    parts.Add(new Part { Mesh = filter.sharedMesh, Materials = renderer.sharedMaterials, Local = local, Source = renderer, Layer = filter.gameObject.layer, Owner = OwnerOf(filter.transform) });
                    if (first) world = renderer.bounds;
                    else world.Encapsulate(renderer.bounds);
                    var b = Transform(filter.sharedMesh.bounds, local);
                    if (first) size = b;
                    else size.Encapsulate(b);
                    first = false;
                }
            var name = ship.SourceShipPreview?.ShipName ?? ship.name;
            // Not painted yet (the game paints 40 renderers a frame): a little later; after five tries as it is.
            if (parts.Count == 0 || (unpainted > parts.Count / 10 && tries < 5))
            {
                tries++;
                Plugin.Log.LogInfo($"Trailer yard ship: {name} not ready ({pieces.Count - 1} structure groups, {parts.Count} parts, {unpainted} not painted yet), again in 2 s");
                seenAt = Time.unscaledTime - Setting(VrSettings.TrailerFlybyYardWait, 8f) + 2f;
                return;
            }
            shipName = name;
            bounds = size;
            summary = $"{pieces.Count - 1} structure groups, {all} drawn parts, {otherLod} of other LOD levels and {tooSmall} under {small:0.0} m left out";
            Plugin.Log.LogInfo($"Trailer yard ship: {shipName}: {summary}, {parts.Count} left, {parts.Select(p => p.Owner).Distinct().Count()} pieces, in {clock.Elapsed.TotalMilliseconds:0} ms; size {bounds.size} m");
            LogLookAlikes();
            if (VrSettings.TrailerFlybyYardHullOnly == null || VrSettings.TrailerFlybyYardHullOnly.Value)
            {
                probing = parts;
                ray = rays = hits = 0;
                HitOwners.Clear();
                OwnerOfCollider.Clear();
                return;
            }
            Build(parts);
        }

        // Rays from all round at the ship: which pieces are seen from outside. A few each frame, up to 2 ms.
        private static void Probe()
        {
            var clock = Stopwatch.StartNew();
            var centre = world.center;
            var radius = world.extents.magnitude + 5f;
            const int perDirection = Grid * Grid;
            while (ray < Directions * perDirection && clock.Elapsed.TotalMilliseconds < 2.0)
            {
                var d = ray / perDirection;
                var cell = ray % perDirection;
                ray++;
                // Fibonacci sphere.
                var y = 1f - 2f * (d + 0.5f) / Directions;
                var r = Mathf.Sqrt(Mathf.Max(0f, 1f - y * y));
                var phi = d * 2.39996323f;
                var direction = -new Vector3(r * Mathf.Cos(phi), y, r * Mathf.Sin(phi));
                var side = Vector3.Cross(direction, Mathf.Abs(direction.y) < 0.9f ? Vector3.up : Vector3.right).normalized;
                var up = Vector3.Cross(side, direction);
                var u = ((cell % Grid) + 0.5f) / Grid * 2f - 1f;
                var v = ((cell / Grid) + 0.5f) / Grid * 2f - 1f;
                var origin = centre - direction * radius + (side * u + up * v) * radius;
                rays++;
                if (!Physics.Raycast(origin, direction, out var hit, radius * 2f, ~0, QueryTriggerInteraction.Ignore)) continue;
                hits++;
                var key = hit.collider.GetInstanceID();
                if (!OwnerOfCollider.TryGetValue(key, out var owner)) OwnerOfCollider[key] = owner = OwnerOf(hit.collider.transform);
                HitOwners.Add(owner);
            }
            if (ray < Directions * perDirection) return;
            var parts = probing;
            probing = null;
            var kept = parts.Where(p => HitOwners.Contains(p.Owner)).ToList();
            Plugin.Log.LogInfo($"Trailer yard ship: outer hull of {shipName}: {rays} rays, {hits} hits, {HitOwners.Count} pieces seen from outside; {kept.Count} of {parts.Count} parts kept ({parts.Select(p => p.Owner).Distinct().Count()} pieces)");
            if (kept.Count == 0)
            {
                Plugin.Log.LogWarning("Trailer yard ship: no part seen from outside (no colliders hit?), the whole ship copied");
                kept = parts;
            }
            Build(kept);
        }

        private static void Build(List<Part> parts)
        {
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
            Plugin.Log.LogInfo($"Trailer yard ship: copy of {shipName} begun: {alone} copied alone, {joinedFrom} to be joined in {Pending.Count} meshes ({groups.Count} materials)");
            if (Pending.Count == 0) Plugin.Log.LogInfo($"Trailer yard ship: copy of {shipName} ready, {renderers} renderers");
        }

        // Once per capture: other ship-like meshes in the scene (for Raik's second idea, a simple ship of the small yards).
        private static void LogLookAlikes()
        {
            try
            {
                var names = Object.FindObjectsOfType<MeshFilter>()
                    .Where(f => f.sharedMesh != null && f.GetComponentInParent<StructureGroup>() == null)
                    .Select(f => f.sharedMesh.name)
                    .Where(n => n.IndexOf("Ship", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Mackerel", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Gecko", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Proxy", StringComparison.OrdinalIgnoreCase) >= 0
                        || n.IndexOf("Background", StringComparison.OrdinalIgnoreCase) >= 0 || n.IndexOf("Hull", StringComparison.OrdinalIgnoreCase) >= 0)
                    .GroupBy(n => n).OrderByDescending(g => g.Count()).Take(40).Select(g => $"{g.Key} x{g.Count()}");
                Plugin.Log.LogInfo($"Trailer yard ship: ship-like meshes elsewhere in the scene: {string.Join(", ", names)}");
            }
            catch (Exception e)
            {
                Plugin.Log.LogInfo($"Trailer yard ship: look-alikes not listed ({e.Message})");
            }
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
