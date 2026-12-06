using System.IO;
using UnityEngine;
using UnityEngine.UI;

namespace ShipbreakerVR
{
    // "VR MOD" under the game's title in the main menu, as in the mod's videos (Raik, 2026-12-04), while VR runs.
    // The title is the image 'Canvas - FrontEnd/View - Logos/Logo' (455 x 100 at the left, its lower edge just above
    // the menu's buttons; read from the game's data). The lettering is a child of it, centred under the picture the
    // image draws, and the title moves up by as much as the lettering needs to stay clear of the buttons. With VR off
    // the lettering is hidden and the title is back where the game put it.
    // The picture is the mod's own: cut from the title card of Raik's videos (Rajdhani Bold, yellow), built into the
    // DLL. The game's logo is not touched and not shipped.
    internal static class VrMenuTitle
    {
        static VrMenuTitle() => VrSession.OnUnload("menu title", Remove);

        private const string Name = "ShipbreakerVR VR MOD";
        private const string Picture = "Menu/VrMod.png";
        // The lettering's width against the title's, and the gap between them against the title's height: as on the
        // title card of the videos.
        private const float Width = 0.45f;
        private const float Gap = 0.14f;
        // How far the lettering stays above the lower edge of the title's rectangle (the buttons begin there), in the
        // canvas's units.
        private const float Margin = 12f;
        // How long after a change of scenes the title is looked for, in seconds (as VrOptionsMenu).
        private const float SearchFor = 20f;

        private static RectTransform logo;
        private static GameObject label;
        private static Texture2D texture;
        private static Sprite sprite;
        private static float lift;
        private static bool raised;
        private static bool broken;
        private static int lastScenes = int.MinValue;
        private static float searchUntil;
        private static float nextSearch;

        // From VrFrame, once per frame.
        public static void Update()
        {
            var show = VrXr.IsRunning;
            if (label == null)
            {
                // The title went with its scene, and the lettering with it.
                raised = false;
                logo = null;
                if (!show || broken || !Searching()) return;
                logo = Find();
                if (logo == null) return;
                Build();
                if (label == null) return;
            }
            if (label.activeSelf != show) Show(show);
        }

        private static bool Searching()
        {
            var scenes = UnityEngine.SceneManagement.SceneManager.sceneCount * 31 + UnityEngine.SceneManagement.SceneManager.GetActiveScene().handle;
            if (scenes != lastScenes)
            {
                lastScenes = scenes;
                searchUntil = Time.unscaledTime + SearchFor;
            }
            if (Time.unscaledTime < nextSearch || Time.unscaledTime > searchUntil) return false;
            nextSearch = Time.unscaledTime + 2f;
            return true;
        }

        private static RectTransform Find()
        {
            foreach (var canvas in Resources.FindObjectsOfTypeAll<Canvas>())
            {
                if (canvas.name != "View - Logos" || !canvas.gameObject.scene.IsValid()) continue;
                var found = canvas.transform.Find("Logo") as RectTransform;
                if (found != null) return found;
            }
            return null;
        }

        private static void Build()
        {
            if (sprite == null && !Load())
            {
                broken = true;
                return;
            }
            // What the image draws of its rectangle: with its aspect kept, the picture is placed by the pivot.
            var rect = logo.rect;
            var drawn = rect;
            var image = logo.GetComponent<Image>();
            if (image != null && image.preserveAspect && image.sprite != null && image.sprite.rect.height > 0f && rect.height > 0f)
            {
                var aspect = image.sprite.rect.width / image.sprite.rect.height;
                var size = MenuTitle.Fit(rect.width, rect.height, aspect);
                drawn = new Rect(rect.x + (rect.width - size.x) * logo.pivot.x, rect.y + (rect.height - size.y) * logo.pivot.y, size.x, size.y);
            }
            var width = drawn.width * Width;
            var height = width * texture.height / texture.width;
            var top = drawn.yMin - drawn.height * Gap;
            lift = MenuTitle.Lift(top - height, rect.yMin, Margin);

            label = new GameObject(Name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            label.layer = logo.gameObject.layer;
            var place = (RectTransform)label.transform;
            place.SetParent(logo, false);
            place.anchorMin = place.anchorMax = Vector2.zero;
            place.pivot = new Vector2(0.5f, 1f);
            place.sizeDelta = new Vector2(width, height);
            // Anchored at the lower left corner of the title's rectangle.
            place.anchoredPosition = new Vector2(drawn.center.x - rect.x, top - rect.y);
            var picture = label.GetComponent<Image>();
            picture.sprite = sprite;
            picture.raycastTarget = false;
            if (image != null) picture.material = image.material;
            label.SetActive(false);
            Plugin.Log.LogInfo($"Menu title, 'VR MOD' under '{VrUtil.Path(logo)}': title {rect.width:0}x{rect.height:0}, drawn {drawn.width:0}x{drawn.height:0}" +
                $"{(image != null && image.sprite != null ? $" ('{image.sprite.name}', aspect kept: {image.preserveAspect})" : "")}, lettering {width:0}x{height:0}, title up by {lift:0}");
        }

        private static void Show(bool show)
        {
            label.SetActive(show);
            if (raised == show || logo == null) return;
            raised = show;
            logo.anchoredPosition += new Vector2(0f, show ? lift : -lift);
        }

        private static bool Load()
        {
            try
            {
                using (var stream = typeof(VrMenuTitle).Assembly.GetManifestResourceStream(Picture))
                {
                    if (stream == null) throw new FileNotFoundException(Picture);
                    var bytes = new byte[stream.Length];
                    var read = 0;
                    while (read < bytes.Length)
                    {
                        var n = stream.Read(bytes, read, bytes.Length - read);
                        if (n <= 0) break;
                        read += n;
                    }
                    texture = new Texture2D(2, 2, TextureFormat.RGBA32, true) { name = Name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear };
                    if (!ImageConversion.LoadImage(texture, bytes, true)) throw new InvalidDataException(Picture);
                }
                sprite = Sprite.Create(texture, new Rect(0f, 0f, texture.width, texture.height), new Vector2(0.5f, 0.5f), 100f);
                sprite.name = Name;
                return true;
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"Menu title, the picture could not be read: {e.Message}");
                if (texture != null) Object.Destroy(texture);
                texture = null;
                return false;
            }
        }

        private static void Remove()
        {
            if (label != null)
            {
                Show(false);
                Object.Destroy(label);
            }
            if (sprite != null) Object.Destroy(sprite);
            if (texture != null) Object.Destroy(texture);
            label = null;
            sprite = null;
            texture = null;
            logo = null;
            raised = false;
        }
    }

    // The arithmetic of VrMenuTitle, without the engine (tested).
    internal static class MenuTitle
    {
        // The size of a picture of that aspect (width by height) fitted into a rectangle.
        public static (float x, float y) Fit(float width, float height, float aspect)
        {
            if (aspect <= 0f || height <= 0f) return (width, height);
            return width / height > aspect ? (height * aspect, height) : (width, width / aspect);
        }

        // How far the title has to move up so the lettering's lower edge stays the margin above the floor.
        public static float Lift(float bottom, float floor, float margin)
        {
            var need = floor + margin - bottom;
            return need > 0f ? need : 0f;
        }
    }
}
