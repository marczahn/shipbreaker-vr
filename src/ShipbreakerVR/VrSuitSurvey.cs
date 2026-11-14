using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using BBI.Unity.Game;
using BepInEx;
using UnityEngine;

namespace ShipbreakerVR
{
    // Local measuring tool, not part of the mod: once in the Hab it writes where the hanging suit's parts are and how
    // large, once in a shift the player body's bones, bind pose and current pose, to BepInEx\ShipbreakerVR-suit-survey.txt.
    // That is what dressing the body in the Hab's suit needs to know first.
    internal static class VrSuitSurvey
    {
        private static readonly string[] SuitParts =
            { "PRF_Shipbreaker_BodysuitMesh_HabVersion", "PRF_Shipbreaker_BodysuitMesh_Backpack", "PRF_Bodysuit_BodysuitMesh_Helmet" };
        private static readonly string[] BodyParts = { "geo_suit", "geo_arms" };
        private const float ShiftDelay = 5f;

        private static bool habDone;
        private static bool shiftDone;
        private static float shiftSince = -1f;

        private static string File => Path.Combine(Paths.BepInExRootPath, "ShipbreakerVR-suit-survey.txt");

        public static void Update()
        {
            var vr = VrCamera.Instance;
            if (vr == null || !VrXr.IsRunning) return;
            if (vr.FollowsHab)
            {
                shiftSince = -1f;
                if (!habDone) habDone = Hab();
                return;
            }
            if (shiftDone || GameSession.CurrentGameState != GameSession.GameState.Gameplay) return;
            if (shiftSince < 0f) shiftSince = Time.unscaledTime;
            if (Time.unscaledTime - shiftSince > ShiftDelay) shiftDone = Shift();
        }

        private static bool Hab()
        {
            var room = VrHab.Room;
            if (room == null || !VrHab.TryRoomFloor(out var floor)) return false;
            var text = new StringBuilder();
            text.AppendLine($"== Hab {System.DateTime.Now}, room '{VrUtil.Path(room)}' scale {V(room.lossyScale)}, floor {floor:0.000}");
            var found = 0;
            foreach (var root in room.root.GetComponentsInChildren<Transform>(true).Where(t => System.Array.IndexOf(SuitParts, t.name) >= 0))
            {
                found++;
                text.AppendLine($"Prefab '{VrUtil.Path(root)}' active {root.gameObject.activeInHierarchy}, in the room at {V(room.InverseTransformPoint(root.position))}, rotation {V((Quaternion.Inverse(room.rotation) * root.rotation).eulerAngles)}, lossy scale {V(root.lossyScale)}");
                foreach (var renderer in root.GetComponentsInChildren<MeshRenderer>(true))
                {
                    var filter = renderer.GetComponent<MeshFilter>();
                    var mesh = filter != null ? filter.sharedMesh : null;
                    var t = renderer.transform;
                    text.AppendLine($"  '{renderer.name}' mesh '{(mesh != null ? mesh.name : "-")}' {(mesh != null ? mesh.vertexCount : 0)} verts, readable {(mesh != null && mesh.isReadable)}, static batch {renderer.isPartOfStaticBatch}");
                    text.AppendLine($"    in the room at {V(room.InverseTransformPoint(t.position))}, rotation {V((Quaternion.Inverse(room.rotation) * t.rotation).eulerAngles)}, lossy scale {V(t.lossyScale)}");
                    if (mesh != null) text.AppendLine($"    mesh bounds center {V(mesh.bounds.center)} size {V(mesh.bounds.size)}; world size {V(renderer.bounds.size)}");
                    text.AppendLine($"    materials {Materials(renderer)}");
                }
            }
            if (found == 0) text.AppendLine("No suit found in the Hab.");
            System.IO.File.AppendAllText(File, text.ToString());
            Plugin.Log.LogInfo($"Suit survey: {found} suit part(s) in the Hab written to {File}");
            return true;
        }

        private static bool Shift()
        {
            var bodies = Object.FindObjectsOfType<SkinnedMeshRenderer>().Where(r => System.Array.IndexOf(BodyParts, r.name) >= 0).ToList();
            if (bodies.Count == 0) return false;
            var text = new StringBuilder();
            text.AppendLine($"== Shift {System.DateTime.Now}");
            foreach (var body in bodies)
            {
                var mesh = body.sharedMesh;
                var t = body.transform;
                var root = body.rootBone;
                text.AppendLine($"Body '{VrUtil.Path(t)}' mesh '{(mesh != null ? mesh.name : "-")}' {(mesh != null ? mesh.vertexCount : 0)} verts, readable {(mesh != null && mesh.isReadable)}, root bone '{(root != null ? root.name : "-")}', lossy scale {V(t.lossyScale)}, enabled {body.enabled}, active {body.gameObject.activeInHierarchy}");
                text.AppendLine($"  materials {Materials(body)}");
                if (mesh != null) text.AppendLine($"  mesh bounds center {V(mesh.bounds.center)} size {V(mesh.bounds.size)}");
                var bones = body.bones;
                var binds = mesh != null ? mesh.bindposes : new Matrix4x4[0];
                var pelvis = root != null ? root : t;
                for (var i = 0; i < bones.Length; i++)
                {
                    var bone = bones[i];
                    if (bone == null) continue;
                    var bind = i < binds.Length ? (Vector3)binds[i].inverse.GetColumn(3) : Vector3.zero;
                    text.AppendLine($"  bone {i} '{bone.name}' parent '{(bone.parent != null ? bone.parent.name : "-")}': now at {V(pelvis.InverseTransformPoint(bone.position))} from '{pelvis.name}', world {V(bone.position)}; bind pose at {V(bind)} in the mesh");
                }
                if (mesh != null && mesh.isReadable)
                {
                    var baked = new Mesh();
                    body.BakeMesh(baked);
                    text.AppendLine($"  baked now: bounds center {V(baked.bounds.center)} size {V(baked.bounds.size)}");
                    Object.Destroy(baked);
                }
            }
            System.IO.File.AppendAllText(File, text.ToString());
            Plugin.Log.LogInfo($"Suit survey: {bodies.Count} body part(s) in the shift written to {File}");
            return true;
        }

        private static string Materials(Renderer renderer)
        {
            var names = new StringBuilder();
            foreach (var material in renderer.sharedMaterials)
                names.Append(names.Length > 0 ? ", " : "").Append(ReferenceEquals(material, null) ? "-" : $"{material.name} ({material.shader.name})");
            return names.ToString();
        }

        private static string V(Vector3 v) =>
            string.Format(CultureInfo.InvariantCulture, "({0:0.000}, {1:0.000}, {2:0.000})", v.x, v.y, v.z);
    }
}
