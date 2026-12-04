using System.Collections.Generic;
using BBI.Unity.Game;
using Carbon.Core.Unity;
using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // The game's helmet is attached to the body. In VR the head moves inside it and looks out of it.
    // Mode "Kopf" (head): the helmet follows the VR head, with the same pose relative to the head as to the game camera in-game.
    // Mode "Aus" (off): the helmet's frame is hidden (light and warning lamp remain). Mode "Spiel" (game): change nothing.
    // Raik, 2026-12-04: damage to the glass must show with the frame hidden too. The game spawns its cracks as
    // children of the helmet's model (PlayerFXActionVitalityCountHelmetVFX: FXElements under
    // HelmetObjectContainer.MeshGameObject), so switching that object off took them along. Now the model stays on and
    // only the renderer of the model itself is switched off, not those below it; and hidden, the helmet follows the head
    // as in "Kopf", so the cracks stay in front of the face (the lamp comes along, as it does in "Kopf").
    // The game's cracks themselves show or not by VrSettings.GlassCracks (VrVisorGlass draws the mod's own).
    internal class VrHelmet : MonoBehaviour
    {
        public enum Mode { Kopf, Aus, Spiel }

        private static VrHelmet current;

        // Whether the player wears the helmet in the VR view now: in a shift, the game's helmet model switched on.
        public static bool Worn
        {
            get
            {
                if (current == null || current.controller == null || !current.InSuit) return false;
                var helmet = current.controller.CurrentHelment;
                return helmet != null && helmet.MeshGameObject != null && helmet.MeshGameObject.activeInHierarchy;
            }
        }

        // Another number for every helmet the game makes (one per shift): what is random about the glass changes with it.
        public static int Shift => current != null && current.controller != null ? current.controller.GetInstanceID() : 0;

        private static readonly AccessTools.FieldRef<HelmetController, GameObject> ContainerRef =
            AccessTools.FieldRefAccess<HelmetController, GameObject>("m_HelmetContainer");

        private VrCamera vr;
        private HelmetController controller;
        private Transform container;
        private Vector3 relativePosition;
        private Quaternion relativeRotation;
        private Vector3 originalLocalPosition;
        private Quaternion originalLocalRotation;
        private Vector3 originalLocalScale;
        private bool moved;
        private float nextSearch;
        // The helmet model whose renderers are sorted below, the frame's own ones, and those switched off here, to
        // switch on again.
        private GameObject sortedMesh;
        private readonly List<Renderer> frame = new List<Renderer>();
        private readonly List<Renderer> hiddenFrame = new List<Renderer>();
        private readonly List<Renderer> hiddenCracks = new List<Renderer>();
        private float nextCracks;
        private static int logs;

        public static VrHelmet Attach(VrCamera vr)
        {
            var helmet = vr.gameObject.AddComponent<VrHelmet>();
            helmet.vr = vr;
            current = helmet;
            return helmet;
        }

        private void OnEnable() => RenderPipelineManager.beginCameraRendering += OnBeginCamera;

        private void OnDisable() => RenderPipelineManager.beginCameraRendering -= OnBeginCamera;

        // Unloading (ScriptEngine reload): the helmet goes back onto the body and shows again.
        private void OnDestroy()
        {
            if (current == this) current = null;
            Unsort();
            if (!moved || container == null) return;
            container.localPosition = originalLocalPosition;
            container.localRotation = originalLocalRotation;
            container.localScale = originalLocalScale;
        }

        // From VrCamera.LateUpdate, after the rig and the UI.
        public void Late()
        {
            if (controller == null)
            {
                container = null;
                if (Time.unscaledTime < nextSearch) return;
                nextSearch = Time.unscaledTime + 2f;
                controller = FindObjectOfType<HelmetController>();
                if (controller == null) return;
                var go = ContainerRef(controller);
                if (go == null) return;
                container = go.transform;
                originalLocalPosition = container.localPosition;
                originalLocalRotation = container.localRotation;
                originalLocalScale = container.localScale;
                moved = false;
                var cam = LynxCameraController.MainCameraTransform;
                if (cam == null) return;
                // Remember the helmet pose relative to the game camera while the game still positions it itself.
                relativePosition = cam.InverseTransformPoint(container.position);
                relativeRotation = Quaternion.Inverse(cam.rotation) * container.rotation;
                Plugin.Log.LogInfo($"Helmet found: '{VrUtil.Path(container)}', relative to camera {relativePosition} / {relativeRotation.eulerAngles}");
            }

            var mode = CurrentMode;
            Show(mode != Mode.Aus, !InSuit || VrVisorGlass.ShowsGameCracks);
            if (mode != Mode.Spiel) Follow();
            else if (moved && container != null)
            {
                moved = false;
                container.localPosition = originalLocalPosition;
                container.localRotation = originalLocalRotation;
                container.localScale = originalLocalScale;
            }
        }

        // Once more right before the VR camera renders, so the helmet has the latest head pose.
        private void OnBeginCamera(ScriptableRenderContext context, Camera camera)
        {
            if (vr != null && camera == vr.Camera && CurrentMode != Mode.Spiel) Follow();
        }

        // Only while the VR camera is the player's: in the Hab the helmet would otherwise come along from the bay
        // and hang around the head in the player's quarters.
        private bool InSuit => VrXr.IsRunning && vr != null && vr.GameCamera != null && vr.GameCamera == LynxCameraController.MainCamera;

        // In the suit the frame follows the head or is hidden (VrSettings.HelmetShown); out of it, and with VR off, the
        // helmet is the game's.
        private Mode CurrentMode => InSuit ? (VrSettings.HelmetShown.Value ? Mode.Kopf : Mode.Aus) : Mode.Spiel;

        private void Follow()
        {
            if (container == null) return;
            var head = vr.transform;
            moved = true;
            // TransformPoint already includes the world scale; the helmet itself grows with it so it stays the same size around the head.
            // The head offset (Kopfhoehe/KopfSeitlich) moves only the eyes, inside the helmet; the helmet stays where the game's head is.
            container.SetPositionAndRotation(head.TransformPoint(relativePosition) - vr.WorldHeadOffset, head.rotation * relativeRotation);
            container.localScale = originalLocalScale * VrCamera.WorldScale;
        }

        // Checked every frame: a new shift brings a new helmet. The frame is the model's own renderer
        // ('Helmet_visor_shell'); everything below it is the game's damaged glass: parts of the model (the cracked
        // glass 'polySurface3', crack sprites, 'FX_Helmet') and the effects the game hangs onto it (FXElements), by
        // the log of 2026-12-04. Those are looked for now and then, as the game spawns them when it likes.
        private void Show(bool frameShown, bool cracksShown)
        {
            var mesh = controller != null && controller.CurrentHelment != null ? controller.CurrentHelment.MeshGameObject : null;
            if (mesh != sortedMesh)
            {
                Unsort();
                sortedMesh = mesh;
                if (mesh != null)
                {
                    foreach (var renderer in mesh.GetComponentsInChildren<Renderer>(true))
                        if (renderer.gameObject == mesh) frame.Add(renderer);
                    LogModel(mesh);
                }
            }
            if (mesh == null) return;

            if (frameShown) SwitchOn(hiddenFrame);
            else
                foreach (var renderer in frame)
                    if (renderer != null && renderer.enabled)
                    {
                        renderer.enabled = false;
                        hiddenFrame.Add(renderer);
                    }

            if (cracksShown) SwitchOn(hiddenCracks);
            else if (Time.unscaledTime >= nextCracks)
            {
                nextCracks = Time.unscaledTime + 0.25f;
                foreach (var renderer in mesh.GetComponentsInChildren<Renderer>(true))
                    if (renderer.gameObject != mesh && renderer.enabled)
                    {
                        renderer.enabled = false;
                        hiddenCracks.Add(renderer);
                        if (logs++ < 20) Plugin.Log.LogInfo($"Helmet: the game's '{renderer.name}' on the glass is not shown ({renderer.GetType().Name})");
                    }
            }
        }

        private static void SwitchOn(List<Renderer> hidden)
        {
            foreach (var renderer in hidden)
                if (renderer != null) renderer.enabled = true;
            hidden.Clear();
        }

        private void Unsort()
        {
            SwitchOn(hiddenFrame);
            SwitchOn(hiddenCracks);
            frame.Clear();
            sortedMesh = null;
        }

        // What the helmet's model is made of, once per helmet: which renderers are its frame and which effects hang
        // on it, to tell from the log how the game builds its glass.
        private void LogModel(GameObject mesh)
        {
            if (logs >= 20) return;
            logs++;
            var parts = new System.Text.StringBuilder();
            foreach (var renderer in frame)
            {
                if (renderer == null) continue;
                var material = renderer.sharedMaterial;
                parts.Append($" '{renderer.name}' ({renderer.GetType().Name}, {(material != null ? material.name + " / " + material.shader.name : "no material")})");
            }
            var effects = mesh.GetComponentsInChildren<FXElement>(true);
            Plugin.Log.LogInfo($"Helmet model '{mesh.name}': {frame.Count} renderer(s) of its own:{parts}; {effects.Length} effect(s) of the game on it"
                + (effects.Length > 0 ? " ('" + effects[0].name + "', ...)" : ""));
        }

    }
}
