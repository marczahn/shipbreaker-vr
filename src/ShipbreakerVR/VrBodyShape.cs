using UnityEngine;

namespace ShipbreakerVR
{
    // The body's shape for the physics, beside the game's one sphere (VrHitbox), Raik, 2026-12-05:
    //   - The head. The sphere sits where the game has the head; the real head leans out of it with every move of the
    //     headset, and so "very often one comes to a surface with the head and looks through it, sliding a little too
    //     far". A ball of HeadRadius goes with the headset itself, always while VR runs: what the head leans into
    //     pushes the body back, as the sphere does, and the eyes stay that far from it. No larger than it has to be
    //     (the view's near plane is 5 cm), so one still comes close to everything.
    //   - The chest, with extended body physics only: a slim shape from below the shoulders down to the hip, no
    //     wider than the chest itself (TorsoRadius), hanging below the headset along the playspace's up. For the
    //     feel of a body, and so that one no longer fits through every small hole the head alone passes. No legs
    //     (later), and the arms stay as they are.
    // Both are capsules on children of the player's body (not spheres: VrHitbox and VrClimb look for the body's one
    // sphere among its children), on that sphere's layer, placed where the headset is against the body each frame the
    // rig is placed (Place), so they go with the body through the physics steps in between. The body's centre of mass
    // and its inertia are kept as they were: shapes added to a body would move them.
    internal static class VrBodyShape
    {
        static VrBodyShape() => VrSession.OnUnload("body shape", Remove);

        // In meters at world scale 1.
        private const float HeadRadius = 0.13f;
        private const float TorsoRadius = 0.15f;
        // From the eyes down to where the chest's shape begins and ends (the hip).
        private const float TorsoTop = 0.2f;
        private const float TorsoBottom = 0.72f;

        private static Rigidbody body;
        private static GameObject head;
        private static GameObject torso;
        private static CapsuleCollider headShape;
        private static CapsuleCollider torsoShape;
        private static int logs;

        // From VrFrame once the rig is placed: where the headset is against the body now.
        public static void Place()
        {
            var vr = VrCamera.Instance;
            var rig = vr != null ? vr.transform.parent : null;
            var player = VrXr.IsRunning && rig != null ? VrToolCollide.Player() : null;
            if (player == null || !player.gameObject.activeInHierarchy)
            {
                Remove();
                return;
            }
            if (player != body || head == null) Build(player);
            if (head == null) return;
            var scale = VrCamera.WorldScale;
            var eyes = vr.transform.position;
            head.transform.position = eyes;
            headShape.radius = HeadRadius * scale;
            headShape.height = 2f * HeadRadius * scale;
            var chest = VrRecoil.On;
            if (torso.activeSelf != chest)
            {
                torso.SetActive(chest);
                if (logs++ < 20) Plugin.Log.LogInfo($"Body shape: the chest's shape is {(chest ? "on (extended body physics)" : "off")}");
            }
            if (!chest) return;
            // With body tracking (VrBodyTracking): along the spine as it is bent.
            torso.transform.SetPositionAndRotation(eyes - VrTorso.LeanWorld * rig.up * ((TorsoTop + TorsoBottom) * 0.5f * scale), VrTorso.LeanWorld * rig.rotation);
            torsoShape.radius = TorsoRadius * scale;
            torsoShape.height = (TorsoBottom - TorsoTop) * scale;
        }

        private static void Build(Rigidbody player)
        {
            Remove();
            body = player;
            // On the layer of the body's own solid sphere, so they meet what it meets.
            var layer = player.gameObject.layer;
            foreach (var sphere in player.GetComponentsInChildren<SphereCollider>(true))
                if (!sphere.isTrigger) layer = sphere.gameObject.layer;
            var middle = player.centerOfMass;
            var inertia = player.inertiaTensor;
            var turned = player.inertiaTensorRotation;
            head = Shape("ShipbreakerVR head shape", player.transform, layer, out headShape);
            torso = Shape("ShipbreakerVR chest shape", player.transform, layer, out torsoShape);
            torso.SetActive(false);
            player.centerOfMass = middle;
            player.inertiaTensor = inertia;
            player.inertiaTensorRotation = turned;
            Plugin.Log.LogInfo($"Body shape: a head of {HeadRadius * 100f:0} cm with the headset, a chest of {TorsoRadius * 200f:0} cm across from {TorsoTop * 100f:0} to {TorsoBottom * 100f:0} cm below the eyes (with extended body physics), on layer {LayerMask.LayerToName(layer)}");
        }

        private static GameObject Shape(string name, Transform parent, int layer, out CapsuleCollider shape)
        {
            var made = new GameObject(name) { layer = layer };
            made.transform.SetParent(parent, false);
            shape = made.AddComponent<CapsuleCollider>();
            shape.direction = 1;
            return made;
        }

        private static void Remove()
        {
            if (head != null) Object.Destroy(head);
            if (torso != null) Object.Destroy(torso);
            head = torso = null;
            headShape = torsoShape = null;
            body = null;
        }
    }
}
