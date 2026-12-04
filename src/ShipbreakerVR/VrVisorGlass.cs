using System.Collections.Generic;
using BBI.Unity.Game;
using Unity.Entities;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.HighDefinition;

namespace ShipbreakerVR
{
    // The helmet's glass in front of the face (Raik, 2026-12-04): with the helmet's frame shown or hidden, one should
    // see that there is glass, and see when it is damaged.
    // - A pane, a part of a sphere around the head (VisorGlass), drawn in our UI pass under the visor display, after
    //   the game's image is done, so nothing of the game's lighting or post-processing is touched.
    // - Dust: very fine specks made at run time (no file), laid over the pane several times so each is about a point
    //   of the headset's picture. Next to nothing of it in the shade; around where the sun is seen through the pane
    //   it lights up (VisorGlass.Lit), when the sun is not hidden by something (a ray from the head).
    // - The sun's reflection (Parts): a wide veil of light over the glass, the sun's star with its rays, a streak,
    //   a halo in three colors and six-sided reflections across the middle of the view. Pictures made at run time,
    //   each on a patch bent onto the pane.
    // - Each eye has its own: the eyes sit off the pane's middle, and with the pane as near as a visor (8 cm) the sun
    //   is seen through a different place of it by each (VisorGlass.SunPoint). So the dust's light is written into a
    //   pane of its own for each eye, and the reflection's parts are placed for the eye drawn.
    // - Damage: the player's SuitComponent (the suit's points) against its most and the game's
    //   SuitInformation.DangerPipCount. A crack for every point lost, each at its own place for the shift; below the
    //   danger count, where the suit loses its air, the newest cracks have a hole. Where the glass has a hole there is
    //   no glass: the pane is clear there (its corners inside a hole are see-through), and the sun seen through a
    //   hole has no reflection (Raik: "the pane has a hole in fact"). The suit patched, the newest cracks go again.
    // Since 2026-12-04 the light is added to the picture where the engine's flare shader is there and does it
    // (VrVisorGlassLight.cs, the other part of this class); what is drawn here with UI/Default is then only the
    // cracks' lines, and all of it when that shader is missing.
    // VrSettings.VisorGlassOn switches all of it on or off, VrSettings.VisorGlass is the strength of dust and
    // reflection. VrSettings.GlassCracks: the mod's cracks, the game's own (on the helmet's model, VrHelmet) or both.
    internal static partial class VrVisorGlass
    {
        static VrVisorGlass() => VrSession.OnUnload("visor glass", Release);

        public enum Cracks { Eigene, Spiel, Beide }

        private const int DustSize = 1024;
        // How often the dust's picture lies across the pane, each way.
        private const float DustTiles = 3f;
        private const int Columns = 84;
        private const int Rows = 70;
        // The dust's alpha at full strength: in the shade, and added where the sun is seen through the pane.
        private const float DustShade = 0.05f;
        private const float DustSun = 1f;
        // The cracks catch the light too.
        private const float CrackShade = 0.7f;
        private const float CrackSun = 0.6f;
        // How fast the sun's light on the glass comes and goes as something moves in front of the sun (per second).
        private const float SunFade = 6f;
        private const float SunReach = 600f;
        // The sun still reaches the glass from a little behind the side (the cosine of its angle to the view).
        private const float SunFromBeside = -0.3f;
        private const float StateEvery = 0.25f;

        private enum Picture { Glow, Star, Ring, Hexagon }

        // A part of the sun's reflection: its picture, where it lies (1: on the sun, else across the middle of the
        // view from it, by that share), its width and height in pane distances, its color and strength.
        private struct Part
        {
            public Picture Picture;
            public float Share;
            public float Width;
            public float Height;
            public Color Color;
        }

        private static Part Of(Picture picture, float share, float width, float height, float r, float g, float b, float a) =>
            new Part { Picture = picture, Share = share, Width = width, Height = height, Color = new Color(r, g, b, a) };

        private static readonly Part[] Parts =
        {
            // Raik, 2026-12-04, second look: the light over the whole glass was far too strong, "as through opal
            // glass"; one should see the sun well. So no wide veil any more, only a small glow close around the sun.
            Of(Picture.Glow, -1f, 0.45f, 0.45f, 1f, 0.96f, 0.88f, 0.14f),
            // The halo, its colors apart a little.
            Of(Picture.Ring, -1f, 0.55f, 0.55f, 1f, 0.45f, 0.35f, 0.03f),
            Of(Picture.Ring, -1f, 0.57f, 0.57f, 0.5f, 1f, 0.5f, 0.027f),
            Of(Picture.Ring, -1f, 0.59f, 0.59f, 0.4f, 0.55f, 1f, 0.03f),
            // The streak and the star.
            Of(Picture.Glow, -1f, 1.8f, 0.02f, 0.8f, 0.9f, 1f, 0.22f),
            Of(Picture.Star, -1f, 0.8f, 0.8f, 1f, 0.98f, 0.94f, 0.6f),
            // Reflections across the middle of the view.
            Of(Picture.Hexagon, 0.25f, 0.09f, 0.09f, 0.55f, 0.8f, 1f, 0.12f),
            Of(Picture.Glow, 0.45f, 0.05f, 0.05f, 1f, 0.9f, 0.7f, 0.2f),
            Of(Picture.Hexagon, 0.65f, 0.2f, 0.2f, 1f, 0.7f, 0.45f, 0.07f),
            Of(Picture.Ring, 0.95f, 0.3f, 0.3f, 0.6f, 1f, 0.75f, 0.08f),
            Of(Picture.Hexagon, 1.3f, 0.13f, 0.13f, 0.75f, 0.6f, 1f, 0.1f),
            Of(Picture.Glow, 1.7f, 0.3f, 0.3f, 0.5f, 0.75f, 1f, 0.04f),
        };

        // A pane for each eye: the same shape, the dust's light written into its corners for that eye.
        private static readonly Mesh[] Panes = new Mesh[2];
        private static Vector3[] corners;
        private static float[] glass;
        private static Color[] colors;
        // A patch for each part of the reflection and each eye, bent onto the pane every frame (Bend).
        private const int PatchCells = 10;
        private static readonly Mesh[] Patches = new Mesh[2 * Parts.Length];
        private static readonly Vector3[] PatchCorners = new Vector3[(PatchCells + 1) * (PatchCells + 1)];
        // Drawn this many times as far from the eye as it is, each point on its own line of sight: the picture in
        // the eye is the same, but nothing of the pane lies inside the camera's near plane any more (5 cm; the pane is
        // 8 cm from the head's middle and nearer to an eye, so parts of it were cut off at some angles; Raik).
        private const float Away = 12f;
        private static Mesh crackMesh;
        private static Texture2D dust;
        private static readonly Texture2D[] Pictures = new Texture2D[4];
        private static Material dustMaterial;
        private static Material crackMaterial;
        // One for each part of the sun's reflection: a material's color counts when the commands run, not when they
        // are written, so parts of different colors cannot share one.
        private static readonly Material[] PartMaterials = new Material[Parts.Length];
        private static bool made;

        private static readonly List<VisorGlass.Crack> Shown = new List<VisorGlass.Crack>();
        private static readonly VisorGlass.Lines Lines = new VisorGlass.Lines();
        // Where each crack's triangles begin in Lines: each crack is a part of the cracks' mesh of its own.
        private static readonly List<int> Starts = new List<int>();
        private static int shownCracks = -1;
        private static int shownHoles = -1;
        private static int shownShift;
        private static bool shownShattered;
        private static float shownDistance;

        private static World queryWorld;
        private static EntityQuery player;
        private static float nextState;
        private static VisorGlass.Damage damage;

        private static Light sun;
        private static Transform sunBody;
        private static int bodyShift;
        private static int bodyTries;
        private static float nextSun;
        private static float sunSeen;
        private static Vector3 toSun;
        private static int updatedFrame = -1;
        private static int logs;
        private static int drawnEyes;

        private static bool On => VrSettings.VisorGlassOn == null || VrSettings.VisorGlassOn.Value;

        // With the glass switched off there are no cracks of the mod's, so the game's show whatever is chosen.
        public static bool ShowsGameCracks => !On || VrSettings.GlassCracks == null || VrSettings.GlassCracks.Value != Cracks.Eigene;

        private static bool OwnCracks => On && VrSettings.GlassCracks != null && VrSettings.GlassCracks.Value != Cracks.Spiel;

        // From our UI pass for each eye (VrUiPass), before the visor display, so that stays readable on top.
        public static void Draw(CustomPassContext context, Camera vrCamera)
        {
            if (vrCamera == null || context.hdCamera.camera != vrCamera || VrCamera.Instance == null) return;
            if (!On || !VrXr.IsRunning || !VrHelmet.Worn) return;
            var strength = VrSettings.VisorGlass != null ? VrSettings.VisorGlass.Value : 0f;
            var head = VrCamera.Instance.transform;
            if (updatedFrame != Time.frameCount)
            {
                updatedFrame = Time.frameCount;
                Update(head);
            }
            var cracks = OwnCracks && Shown.Count > 0;
            if (strength <= 0f && !cracks) return;
            if (!made) Create();

            var eye = VrUi.GetEye(context.hdCamera, out var view, out var proj);
            var size = VrSettings.GlassDistance.Value * VrCamera.WorldScale;
            var frame = Matrix4x4.TRS(head.position, head.rotation, Vector3.one * size);
            // The sun and the eye in the head's frame, the pane's distance as 1.
            var sunInHead = Quaternion.Inverse(head.rotation) * toSun;
            var eyeAt = view.inverse.MultiplyPoint(Vector3.zero);
            var eyeInHead = Quaternion.Inverse(head.rotation) * (eyeAt - head.position) / Mathf.Max(size, 1e-4f);
            frame = Matrix4x4.Translate(eyeAt) * Matrix4x4.Scale(Vector3.one * Away) * Matrix4x4.Translate(-eyeAt) * frame;
            if (eyeInHead.magnitude > 0.9f) eyeInHead = eyeInHead.normalized * 0.9f;
            var gain = VisorGlass.SunGain(sunInHead) * sunSeen;
            var sunPoint = VisorGlass.SunPoint(eyeInHead, sunInHead);

            var cmd = context.cmd;
            cmd.SetRenderTarget(context.cameraColorBuffer, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            cmd.SetViewProjectionMatrices(view, proj);
            if (strength > 0f && adds) DrawLit(cmd, eye & 1, frame, sunPoint, sunInHead, strength * 2f, gain, sunSeen);
            else if (strength > 0f)
            {
                var paneOfEye = Panes[eye & 1];
                Light(paneOfEye, sunPoint, strength, gain);
                cmd.DrawMesh(paneOfEye, frame, dustMaterial, 0, 0);
                if (gain > 0.002f && !VisorGlass.InHole(Shown, VisorGlass.Angles(sunPoint))) Flare(cmd, frame, eye & 1, sunPoint, strength * gain);
            }
            if (cracks && crackMesh.vertexCount > 0 && adds) DrawLitCracks(cmd, frame, sunPoint, gain);
            else if (cracks && crackMesh.vertexCount > 0)
            {
                crackMaterial.color = new Color(1f, 1f, 1f, Mathf.Clamp01(CrackShade + CrackSun * gain));
                for (var i = 0; i < crackMesh.subMeshCount; i++) cmd.DrawMesh(crackMesh, frame, crackMaterial, i, 0);
            }
            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            context.renderContext.SetupCameraProperties(context.hdCamera.camera, true);

            if ((drawnEyes & (1 << eye)) == 0)
            {
                drawnEyes |= 1 << eye;
                Plugin.Log.LogInfo($"Visor glass drawn (eye {eye}, {(adds ? "light added" : "laid over")}, strength {strength:0.00}, {VrSettings.GlassDistance.Value:0.00} m from the head, the eye {eyeInHead.magnitude:0.00} pane distances off its middle, cracks: {VrSettings.GlassCracks.Value})");
            }
        }

        // The dust's light for one eye, into its pane's corners: a little everywhere, much around where that eye sees
        // the sun; nothing where the glass has a hole or the pane ends (glass).
        private static void Light(Mesh paneOfEye, Vector3 sunPoint, float strength, float gain)
        {
            var shade = strength * DustShade;
            var lit = strength * DustSun * gain;
            for (var i = 0; i < corners.Length; i++)
            {
                var alpha = glass[i] <= 0f ? 0f : glass[i] * Mathf.Min(1f, shade + (lit > 0f ? lit * VisorGlass.Lit(corners[i], sunPoint) : 0f));
                colors[i].a = alpha;
            }
            paneOfEye.SetColors(colors);
        }

        // The sun's reflection on the pane, for the eye that sees the sun at sunPoint.
        private static void Flare(CommandBuffer cmd, Matrix4x4 frame, int eye, Vector3 sunPoint, float strength)
        {
            for (var i = 0; i < Parts.Length; i++)
            {
                var part = Parts[i];
                var color = part.Color;
                color.a = Mathf.Clamp01(color.a * strength * 1.4f);
                if (color.a <= 0.002f) continue;
                var at = part.Share < 0f ? sunPoint : VisorGlass.Ghost(sunPoint, part.Share);
                var patch = Patches[eye * Parts.Length + i];
                Bend(patch, at, part.Width, part.Height);
                PartMaterials[i].color = color;
                cmd.DrawMesh(patch, frame, PartMaterials[i], 0, 0);
            }
        }

        // A part's patch laid onto the pane around a place of it, its width and height as angles on the pane, upright
        // as the head is. Raik: as flat squares touching the pane the parts did not follow the glass, they looked flat.
        private static void Bend(Mesh patch, Vector3 at, float width, float height)
        {
            var up = Vector3.ProjectOnPlane(Vector3.up, at);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.forward;
            up.Normalize();
            var right = Vector3.Cross(up, at);
            var i = 0;
            for (var row = 0; row <= PatchCells; row++)
            {
                var b = (row / (float)PatchCells - 0.5f) * height;
                var sinB = Mathf.Sin(b);
                var cosB = Mathf.Cos(b);
                for (var column = 0; column <= PatchCells; column++, i++)
                {
                    var a = (column / (float)PatchCells - 0.5f) * width;
                    PatchCorners[i] = (at * Mathf.Cos(a) + right * Mathf.Sin(a)) * cosB + up * sinB;
                }
            }
            patch.vertices = PatchCorners;
        }

        // Once a frame: the suit's damage, the sun and whether it is seen.
        private static void Update(Transform head)
        {
            if (Time.unscaledTime >= nextState)
            {
                nextState = Time.unscaledTime + StateEvery;
                damage = Read();
            }
            if (damage.Cracks != shownCracks || damage.Holes != shownHoles || damage.Shattered != shownShattered || VrHelmet.Shift != shownShift || VrSettings.GlassDistance.Value != shownDistance) Rebuild();

            if (Time.unscaledTime >= nextSun)
            {
                nextSun = Time.unscaledTime + 5f;
                var before = sun;
                sun = null;
                foreach (var light in Object.FindObjectsOfType<Light>())
                    if (light != null && light.type == LightType.Directional && light.isActiveAndEnabled && (sun == null || light.intensity > sun.intensity)) sun = light;
                if (sun != before && logs++ < 20) Plugin.Log.LogInfo("Visor glass: lit by " + (sun != null ? $"the light '{sun.name}'" : "no sun, none found"));
                if (sunBody == null && sun != null) FindBody(head);
            }
            var seen = 0f;
            if (sun != null && sun.isActiveAndEnabled)
            {
                // Where one sees the sun: its body in the sky if the game has one, else where the light comes from.
                toSun = sunBody != null && sunBody.gameObject.activeInHierarchy ? (sunBody.position - head.position).normalized : -sun.transform.forward;
                // Asked only when it can reach the glass: from ahead, or from the side for the sheen at the pane's rim.
                if (Vector3.Dot(head.forward, toSun) > SunFromBeside
                    && !Physics.Raycast(head.position, toSun, SunReach * VrCamera.WorldScale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) seen = 1f;
            }
            else toSun = Vector3.zero;
            sunSeen = Mathf.MoveTowards(sunSeen, seen, SunFade * Time.unscaledDeltaTime);
        }

        // Raik, 2026-12-04: the reflection stood beside the sun one sees, "two suns in the picture". The bay's main
        // light ('Salvage Bay Directional  (MAIN)') does not shine from where the game draws its sun. So the sun's body
        // is looked for: something drawn whose name, or whose parent's, has "sun" in it, the farthest one from the
        // head. Looked for a few times per shift only (it goes through every renderer); the log names what was found
        // and how far off the light it stands, and without one the light's direction stays.
        private static void FindBody(Transform head)
        {
            if (bodyShift != VrHelmet.Shift)
            {
                bodyShift = VrHelmet.Shift;
                bodyTries = 0;
            }
            if (bodyTries >= 4) return;
            bodyTries++;
            Transform found = null;
            var farthest = 0f;
            var named = 0;
            foreach (var renderer in Object.FindObjectsOfType<Renderer>())
            {
                if (renderer == null || !renderer.enabled) continue;
                var at = renderer.transform;
                if (!Sunny(at.name) && (at.parent == null || !Sunny(at.parent.name))) continue;
                var distance = (at.position - head.position).magnitude;
                var off = Vector3.Angle(at.position - head.position, -sun.transform.forward);
                if (named++ < 8 && logs < 60)
                {
                    logs++;
                    Plugin.Log.LogInfo($"Visor glass: '{VrUtil.Path(at)}' ({renderer.GetType().Name}) could be the sun, {distance:0} m away, {off:0} degrees off the light");
                }
                if (distance > farthest)
                {
                    farthest = distance;
                    found = at;
                }
            }
            // Something a few meters away is no sun.
            if (found != null && farthest < 200f * VrCamera.WorldScale) found = null;
            sunBody = found;
            if (logs++ < 60)
                Plugin.Log.LogInfo(found != null
                    ? $"Visor glass: the sun is seen at '{VrUtil.Path(found)}', {farthest:0} m away, {Vector3.Angle(found.position - head.position, -sun.transform.forward):0} degrees off the light"
                    : $"Visor glass: no sun's body found (try {bodyTries} of 4, {named} named like one), the reflection stands where the light comes from");
        }

        private static bool Sunny(string name)
        {
            var at = name.IndexOf("sun", System.StringComparison.OrdinalIgnoreCase);
            return at >= 0 && name.IndexOf("sunk", System.StringComparison.OrdinalIgnoreCase) < 0;
        }

        // The suit's points as cracks and holes; with VrSettings.GlassTest above 0 that many cracks instead, to look at
        // them without flying into a wall (from the fourth on with a hole each, from 7 on the pane shattered).
        private static VisorGlass.Damage Read()
        {
            var test = VrSettings.GlassTest != null ? VrSettings.GlassTest.Value : 0;
            if (test > 0) return new VisorGlass.Damage { Cracks = Mathf.Min(test, VisorGlass.MaxCracks), Holes = Mathf.Clamp(test - 3, 0, VisorGlass.MaxCracks), Shattered = test >= 7 };
            var world = World.DefaultGameObjectInjectionWorld;
            if (world == null || !world.IsCreated) return default;
            var manager = world.EntityManager;
            if (queryWorld != world)
            {
                queryWorld = world;
                player = manager.CreateEntityQuery(ComponentType.ReadOnly<SingletonLocalPlayer>());
            }
            if (player.CalculateEntityCount() != 1) return default;
            var entity = player.GetSingletonEntity();
            if (!manager.HasComponent<SuitComponent>(entity)) return default;
            var suit = manager.GetComponentData<SuitComponent>(entity);
            var danger = manager.HasComponent<SuitInformation>(entity) ? manager.GetComponentData<SuitInformation>(entity).DangerPipCount : 0;
            var read = VisorGlass.From(suit.Current, suit.Max, danger);
            if ((read.Cracks != damage.Cracks || read.Holes != damage.Holes || read.Shattered != damage.Shattered) && logs++ < 60)
                Plugin.Log.LogInfo($"Visor glass: the suit has {suit.Current} of {suit.Max} points (loses its air below {danger}): {read.Cracks} crack(s), {read.Holes} with a hole{(read.Shattered ? ", the pane shattered" : "")}");
            return read;
        }

        // The cracks' lines anew, and the pane clear where a hole is.
        private static void Rebuild()
        {
            if (!made) Create();
            shownCracks = damage.Cracks;
            shownHoles = damage.Holes;
            shownShift = VrHelmet.Shift;
            shownShattered = damage.Shattered;
            shownDistance = VrSettings.GlassDistance.Value;
            Shown.Clear();
            Lines.Clear();
            Starts.Clear();
            // The newest ones have the holes; a shattered pane has the main crack as its large hole.
            for (var i = 0; i < shownCracks; i++)
                Shown.Add(VisorGlass.Place(i, shownShift, i >= shownCracks - shownHoles, shownShattered));
            var thick = VisorGlass.SeenThickness / Mathf.Max(shownDistance, 0.01f);
            for (var i = 0; i < shownCracks; i++)
            {
                Starts.Add(Lines.Triangles.Count);
                VisorGlass.Build(Shown[i], Lines, thick, Shown);
            }
            crackMesh.Clear();
            crackMesh.SetVertices(Lines.Vertices);
            crackMesh.SetColors(Lines.Colors);
            crackMesh.subMeshCount = Mathf.Max(1, Starts.Count);
            for (var i = 0; i < Starts.Count; i++)
            {
                var end = i + 1 < Starts.Count ? Starts[i + 1] : Lines.Triangles.Count;
                crackMesh.SetTriangles(Lines.Triangles, Starts[i], end - Starts[i], i, false);
            }
            crackMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            Glaze();
        }

        // How much glass each of the pane's corners has: all of it, less towards the pane's rim so it has no edge one
        // could see, none in a hole.
        private static void Glaze()
        {
            ShadeWritten[0] = ShadeWritten[1] = -1f;
            var i = 0;
            for (var row = 0; row <= Rows; row++)
                for (var column = 0; column <= Columns; column++, i++)
                {
                    var rim = Mathf.Min(1f - Mathf.Abs(column / (float)Columns * 2f - 1f), 1f - Mathf.Abs(row / (float)Rows * 2f - 1f));
                    glass[i] = VisorGlass.InHole(Shown, VisorGlass.Angles(corners[i])) ? 0f : Mathf.Clamp01(rim * 6f);
                }
        }

        private static Texture2D Paint(string name, int size, byte[] alpha, TextureWrapMode wrap)
        {
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, true) { name = "ShipbreakerVR Visor " + name, wrapMode = wrap, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[alpha.Length];
            for (var i = 0; i < alpha.Length; i++) pixels[i] = new Color32(255, 255, 255, alpha[i]);
            texture.SetPixels32(pixels);
            texture.Apply(true, true);
            return texture;
        }

        private static Material Overlay(string name, Texture texture)
        {
            var material = VrUtil.OverlayMaterial();
            material.name = "ShipbreakerVR Visor " + name;
            material.hideFlags = HideFlags.HideAndDontSave;
            if (texture != null) material.mainTexture = texture;
            return material;
        }

        private static void Create()
        {
            made = true;
            BuildPanes();
            crackMesh = new Mesh { name = "ShipbreakerVR Visor Cracks", hideFlags = HideFlags.HideAndDontSave };
            crackMesh.MarkDynamic();
            crackMaterial = Overlay("Cracks", null);
            // With light added to the picture (VrVisorGlassLight.cs) nothing of what follows is needed.
            CreateLight();
            if (adds) return;

            for (var i = 0; i < Patches.Length; i++) Patches[i] = Patch();
            dust = Paint("Dust", DustSize, VisorGlass.Dust(DustSize, 20261204), TextureWrapMode.Repeat);
            Pictures[(int)Picture.Glow] = Paint("Glow", 128, VisorGlass.Glow(128), TextureWrapMode.Clamp);
            Pictures[(int)Picture.Star] = Paint("Star", 512, VisorGlass.Star(512, 7), TextureWrapMode.Clamp);
            Pictures[(int)Picture.Ring] = Paint("Ring", 256, VisorGlass.Ring(256), TextureWrapMode.Clamp);
            Pictures[(int)Picture.Hexagon] = Paint("Hexagon", 128, VisorGlass.Hexagon(128), TextureWrapMode.Clamp);

            dustMaterial = Overlay("Dust", dust);
            for (var i = 0; i < Parts.Length; i++) PartMaterials[i] = Overlay("Flare", Pictures[(int)Parts[i].Picture]);
            Plugin.Log.LogInfo($"Visor glass made: pane {Columns}x{Rows}, dust {DustSize}x{DustSize} laid {DustTiles:0} times across, {Parts.Length} parts of the sun's reflection, shader '{dustMaterial.shader.name}'");
        }

        // The panes at the distance 1 from the head, the dust's picture laid over them DustTiles times each way.
        private static void BuildPanes()
        {
            var count = (Columns + 1) * (Rows + 1);
            corners = new Vector3[count];
            glass = new float[count];
            colors = new Color[count];
            var uvs = new Vector2[count];
            var triangles = new List<int>(Columns * Rows * 6);
            var i = 0;
            for (var row = 0; row <= Rows; row++)
                for (var column = 0; column <= Columns; column++, i++)
                {
                    var u = Mathf.Lerp(-VisorGlass.HalfWidth, VisorGlass.HalfWidth, column / (float)Columns);
                    var v = Mathf.Lerp(-VisorGlass.HalfHeight, VisorGlass.HalfHeight, row / (float)Rows);
                    corners[i] = VisorGlass.Direction(u, v);
                    uvs[i] = VisorGlass.Uv(u, v) * DustTiles;
                    colors[i] = new Color(1f, 1f, 1f, 0f);
                }
            for (var row = 0; row < Rows; row++)
                for (var column = 0; column < Columns; column++)
                {
                    var a = row * (Columns + 1) + column;
                    var b = a + Columns + 1;
                    triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                    triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
                }
            for (var eye = 0; eye < Panes.Length; eye++)
            {
                var mesh = new Mesh { name = "ShipbreakerVR Visor Pane", hideFlags = HideFlags.HideAndDontSave };
                mesh.MarkDynamic();
                mesh.vertices = corners;
                mesh.uv = uvs;
                mesh.colors = colors;
                mesh.SetTriangles(triangles, 0);
                mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
                Panes[eye] = mesh;
            }
        }

        // A square of PatchCells x PatchCells fields with a picture laid over it once; where its corners lie is set
        // each frame (Bend).
        private static Mesh Patch()
        {
            var count = (PatchCells + 1) * (PatchCells + 1);
            var uvs = new Vector2[count];
            var white = new Color[count];
            var triangles = new List<int>(PatchCells * PatchCells * 6);
            var i = 0;
            for (var row = 0; row <= PatchCells; row++)
                for (var column = 0; column <= PatchCells; column++, i++)
                {
                    uvs[i] = new Vector2(column / (float)PatchCells, row / (float)PatchCells);
                    white[i] = Color.white;
                }
            for (var row = 0; row < PatchCells; row++)
                for (var column = 0; column < PatchCells; column++)
                {
                    var a = row * (PatchCells + 1) + column;
                    var b = a + PatchCells + 1;
                    triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                    triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
                }
            var mesh = new Mesh { name = "ShipbreakerVR Visor Patch", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.vertices = new Vector3[count];
            mesh.uv = uvs;
            mesh.colors = white;
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            return mesh;
        }

        // On unload (hot reload): what was made here is in no scene and would stay behind.
        public static void Release()
        {
            ReleaseLight();
            foreach (var o in new Object[] { Panes[0], Panes[1], crackMesh, dust, dustMaterial, crackMaterial })
                if (o != null) Object.Destroy(o);
            foreach (var picture in Pictures)
                if (picture != null) Object.Destroy(picture);
            foreach (var material in PartMaterials)
                if (material != null) Object.Destroy(material);
            foreach (var patch in Patches)
                if (patch != null) Object.Destroy(patch);
            System.Array.Clear(Patches, 0, Patches.Length);
            System.Array.Clear(Panes, 0, Panes.Length);
            System.Array.Clear(Pictures, 0, Pictures.Length);
            System.Array.Clear(PartMaterials, 0, PartMaterials.Length);
            crackMesh = null;
            dust = null;
            dustMaterial = crackMaterial = null;
            made = false;
            Shown.Clear();
            shownCracks = shownHoles = -1;
            queryWorld = null;
            sun = null;
            sunBody = null;
            bodyTries = 0;
        }
    }
}
