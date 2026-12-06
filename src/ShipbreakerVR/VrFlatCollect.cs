using BBI.Unity.Game;
using UnityEngine;

namespace ShipbreakerVR
{
    // With VR off (F3) the mod's own things to collect stay in the ships (Raik, 2026-12-04): the radio, and an AI node
    // once the grapple has taken it off its wall. In VR a hand takes them and puts them over the shoulder; without
    // hands they get the game's prompt (VrStowPrompt, the game's own widget) while the view's middle is on one within
    // reach, and the game's interact button collects it, with the left hand's grab (VrHands.FlatGrab).
    // Not while the game shows a prompt of its own: its button is the game's then.
    internal static class VrFlatCollect
    {
        // As far as the game's hand reaches for things, and how far beside the view's middle a thing may be.
        private const float Reach = 3f;
        private const float Beside = 0.12f;

        private static readonly RaycastHit[] Hits = new RaycastHit[16];
        private static int logs;

        // From VrFrame, once a frame, before the prompt.
        public static void Update()
        {
            if (VrXr.IsRunning || GameSession.CurrentGameState != GameSession.GameState.Gameplay) return;
            var camera = LynxCameraController.MainCamera;
            if (camera == null || !camera.isActiveAndEnabled || VrStowPrompt.GameHasPrompt) return;
            var body = Aimed(camera.transform);
            if (body == null) return;
            var radio = VrRadio.Floating == body;
            if (!radio && !VrAiNode.Loose(body)) return;
            VrStowPrompt.Offer(radio ? VrOptions.L("Radio", "Radio") : VrOptions.L("AI node", "KI-Knoten"));
            if (LynxControls.Instance == null || !LynxControls.Instance.GetInputWasPressed(GameplayActions.GameplayActionSet.Interact)) return;
            if (logs++ < 20) Plugin.Log.LogInfo($"Flat collect: '{body.name}' taken with the game's interact button");
            VrHands.FlatGrab();
            if (radio) VrRadio.Collect();
            else VrAiNode.Collect(body);
        }

        // The nearest thing in the view's middle that is not the player.
        private static Rigidbody Aimed(Transform view)
        {
            var equipment = GameRefs.Equipment;
            var player = equipment != null ? equipment.transform.root : null;
            var count = Physics.SphereCastNonAlloc(view.position, Beside, view.forward, Hits, Reach, ~0, QueryTriggerInteraction.Ignore);
            Rigidbody nearest = null;
            var at = float.MaxValue;
            var blocked = float.MaxValue;
            for (var i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.collider == null || (player != null && hit.collider.transform.root == player)) continue;
                var body = hit.collider.attachedRigidbody;
                if (body == null)
                {
                    if (hit.distance < blocked) blocked = hit.distance;
                    continue;
                }
                if (hit.distance < at)
                {
                    at = hit.distance;
                    nearest = body;
                }
            }
            return at < blocked ? nearest : null;
        }
    }
}
