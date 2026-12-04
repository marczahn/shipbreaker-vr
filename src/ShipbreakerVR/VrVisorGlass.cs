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
    // - Dust: a faint picture of specks, smears and scratches made at run time (no file), a little of it always, far
    //   more of it when one looks towards the sun and the sun is not hidden by something (a ray from the head).
    // - The sun's reflection: a soft glow where the sun stands, a streak through it and three small reflections across
    //   the middle of the view, as strong as the dust's light.
    // - Damage: the player's SuitComponent (the suit's points) against its most and the game's
    //   SuitInformation.DangerPipCount. A crack for every point lost, each at its own place for the shift; below the
    //   danger count, where the suit loses its air, the newest cracks have a hole. Where the glass has a hole there is
    //   no glass: no dust, no reflection of the sun there (Raik: "the pane has a hole in fact"). The suit patched,
    //   the newest cracks go again.
    // VrSettings.VisorGlass is the strength of dust and reflection (0: none). VrSettings.GlassCracks: the mod's cracks,
    // the game's own (its effects on the helmet's model, VrHelmet) or both.
    // Not seen in the headset yet: how near the pane may be (GlassDistance; a pane a hand's width from the eyes cannot
    // be looked at, so it is drawn further out than a real visor), and how the game's cracks look in VR.
    internal static class VrVisorGlass
    {
        static VrVisorGlass() => VrSession.OnUnload("visor glass", Release);

        public enum Cracks { Eigene, Spiel, Beide }

        private const int DustSize = 512;
        private const int GlowSize = 64;
        private const int Columns = 28;
        private const int Rows = 22;
        // The dust's alpha at full strength: in the shade, and added when one looks straight into the sun.
        private const float DustShade = 0.14f;
        private const float DustSun = 1.1f;
        // The cracks catch the light too.
        private const float CrackShade = 0.7f;
        private const float CrackSun = 0.6f;
        // How fast the sun's light on the glass comes and goes as something moves in front of the sun (per second).
        private const float SunFade = 6f;
        private const float SunReach = 600f;
        private const float StateEvery = 0.25f;

        private static Mesh pane;
        private static Mesh quad;
        private static Mesh crackMesh;
        private static Texture2D dust;
        private static Texture2D glow;
        private static Material dustMaterial;
        private static Material crackMaterial;
        // One for each part of the sun's reflection: a material's color counts when the commands run, not when they
        // are written, so parts of different colors cannot share one.
        private static readonly Material[] GlowMaterials = new Material[5];
        private static byte[] dustAlpha;

        private static readonly List<VisorGlass.Crack> Shown = new List<VisorGlass.Crack>();
        private static readonly VisorGlass.Lines Lines = new VisorGlass.Lines();
        private static int shownCracks = -1;
        private static int shownHoles = -1;
        private static int shownShift;

        private static World queryWorld;
        private static EntityQuery player;
        private static float nextState;
        private static VisorGlass.Damage damage;

        private static Light sun;
        private static float nextSun;
        private static float sunSeen;
        private static Vector3 toSun;
        private static int updatedFrame = -1;
        private static int logs;
        private static int drawnEyes;

        public static bool ShowsGameCracks => VrSettings.GlassCracks == null || VrSettings.GlassCracks.Value != Cracks.Eigene;

        private static bool OwnCracks => VrSettings.GlassCracks != null && VrSettings.GlassCracks.Value != Cracks.Spiel;

        // From our UI pass for each eye (VrUiPass), before the visor display, so that stays readable on top.
        public static void Draw(CustomPassContext context, Camera vrCamera)
        {
            if (vrCamera == null || context.hdCamera.camera != vrCamera || VrCamera.Instance == null) return;
            if (!VrXr.IsRunning || !VrHelmet.Worn) return;
            var strength = VrSettings.VisorGlass != null ? VrSettings.VisorGlass.Value : 0f;
            var head = VrCamera.Instance.transform;
            if (updatedFrame != Time.frameCount)
            {
                updatedFrame = Time.frameCount;
                Update(head);
            }
            var cracks = OwnCracks && Shown.Count > 0;
            if (strength <= 0f && !cracks) return;
            if (pane == null) Create();

            var sunInHead = Quaternion.Inverse(head.rotation) * toSun;
            var gain = VisorGlass.SunGain(sunInHead) * sunSeen;
            var size = VrSettings.GlassDistance.Value * VrCamera.WorldScale;
            var frame = Matrix4x4.TRS(head.position, head.rotation, Vector3.one * size);

            var eye = VrUi.GetEye(context.hdCamera, out var view, out var proj);
            var cmd = context.cmd;
            cmd.SetRenderTarget(context.cameraColorBuffer, 0, CubemapFace.Unknown, -1);
            cmd.SetViewport(new Rect(0, 0, context.hdCamera.actualWidth, context.hdCamera.actualHeight));
            cmd.SetViewProjectionMatrices(view, proj);
            if (strength > 0f)
            {
                dustMaterial.color = new Color(1f, 1f, 1f, Mathf.Clamp01(strength * (DustShade + DustSun * gain)));
                cmd.DrawMesh(pane, frame, dustMaterial, 0, 0);
                if (gain > 0.002f && !VisorGlass.InHole(Shown, VisorGlass.Angles(sunInHead))) Flare(cmd, frame, sunInHead, strength * gain);
            }
            if (cracks && crackMesh != null && crackMesh.vertexCount > 0)
            {
                crackMaterial.color = new Color(1f, 1f, 1f, Mathf.Clamp01(CrackShade + CrackSun * gain));
                cmd.DrawMesh(crackMesh, frame, crackMaterial, 0, 0);
            }
            context.renderContext.ExecuteCommandBuffer(cmd);
            cmd.Clear();
            context.renderContext.SetupCameraProperties(context.hdCamera.camera, true);

            if ((drawnEyes & (1 << eye)) == 0)
            {
                drawnEyes |= 1 << eye;
                Plugin.Log.LogInfo($"Visor glass drawn (eye {eye}, strength {strength:0.00}, {VrSettings.GlassDistance.Value:0.00} m from the head, cracks: {VrSettings.GlassCracks.Value})");
            }
        }

        // The sun's reflection on the pane: a glow where it stands, a streak through it, three small ones across the
        // middle of the view.
        private static void Flare(CommandBuffer cmd, Matrix4x4 frame, Vector3 sunInHead, float strength)
        {
            var at = sunInHead.normalized;
            Glow(cmd, frame, 0, at, 0.55f, 0.55f, new Color(1f, 0.97f, 0.9f, 0.3f * strength));
            Glow(cmd, frame, 1, at, 1.5f, 0.035f, new Color(0.85f, 0.92f, 1f, 0.22f * strength));
            Glow(cmd, frame, 2, VisorGlass.Ghost(at, 0.35f), 0.07f, 0.07f, new Color(0.6f, 0.8f, 1f, 0.14f * strength));
            Glow(cmd, frame, 3, VisorGlass.Ghost(at, 0.7f), 0.13f, 0.13f, new Color(1f, 0.75f, 0.5f, 0.1f * strength));
            Glow(cmd, frame, 4, VisorGlass.Ghost(at, 1.15f), 0.05f, 0.05f, new Color(0.7f, 1f, 0.8f, 0.12f * strength));
        }

        private static void Glow(CommandBuffer cmd, Matrix4x4 frame, int part, Vector3 at, float width, float height, Color color)
        {
            if (color.a <= 0.002f) return;
            // Upright as the head is, facing it.
            var up = Vector3.ProjectOnPlane(Vector3.up, at);
            if (up.sqrMagnitude < 1e-6f) up = Vector3.forward;
            GlowMaterials[part].color = color;
            cmd.DrawMesh(quad, frame * Matrix4x4.TRS(at, Quaternion.LookRotation(at, up), new Vector3(width, height, 1f)), GlowMaterials[part], 0, 0);
        }

        // Once a frame: the suit's damage, the sun and whether it is seen.
        private static void Update(Transform head)
        {
            if (Time.unscaledTime >= nextState)
            {
                nextState = Time.unscaledTime + StateEvery;
                damage = Read();
            }
            if (damage.Cracks != shownCracks || damage.Holes != shownHoles || VrHelmet.Shift != shownShift) Rebuild();

            if (Time.unscaledTime >= nextSun)
            {
                nextSun = Time.unscaledTime + 5f;
                var before = sun;
                sun = null;
                foreach (var light in Object.FindObjectsOfType<Light>())
                    if (light != null && light.type == LightType.Directional && light.isActiveAndEnabled && (sun == null || light.intensity > sun.intensity)) sun = light;
                if (sun != before && logs++ < 20) Plugin.Log.LogInfo("Visor glass: lit by " + (sun != null ? $"the light '{sun.name}'" : "no sun, none found"));
            }
            var seen = 0f;
            if (sun != null && sun.isActiveAndEnabled)
            {
                toSun = -sun.transform.forward;
                // Asked only when one looks towards it at all.
                if (Vector3.Dot(head.forward, toSun) > 0f
                    && !Physics.Raycast(head.position, toSun, SunReach * VrCamera.WorldScale, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) seen = 1f;
            }
            else toSun = Vector3.zero;
            sunSeen = Mathf.MoveTowards(sunSeen, seen, SunFade * Time.unscaledDeltaTime);
        }

        // The suit's points as cracks and holes; with VrSettings.GlassTest above 0 that many cracks instead, to look at
        // them without flying into a wall (from the fourth on with a hole each).
        private static VisorGlass.Damage Read()
        {
            var test = VrSettings.GlassTest != null ? VrSettings.GlassTest.Value : 0;
            if (test > 0) return new VisorGlass.Damage { Cracks = Mathf.Min(test, VisorGlass.MaxCracks), Holes = Mathf.Clamp(test - 3, 0, VisorGlass.MaxCracks) };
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
            if ((read.Cracks != damage.Cracks || read.Holes != damage.Holes) && logs++ < 60)
                Plugin.Log.LogInfo($"Visor glass: the suit has {suit.Current} of {suit.Max} points (loses its air below {danger}): {read.Cracks} crack(s), {read.Holes} with a hole");
            return read;
        }

        // The cracks' lines anew, and the dust without what lies in a hole.
        private static void Rebuild()
        {
            if (pane == null) Create();
            shownCracks = damage.Cracks;
            shownHoles = damage.Holes;
            shownShift = VrHelmet.Shift;
            Shown.Clear();
            Lines.Clear();
            for (var i = 0; i < shownCracks; i++)
            {
                // The newest ones have the holes.
                var crack = VisorGlass.Place(i, shownShift, i >= shownCracks - shownHoles);
                Shown.Add(crack);
                VisorGlass.Build(crack, Lines);
            }
            crackMesh.Clear();
            crackMesh.SetVertices(Lines.Vertices);
            crackMesh.SetColors(Lines.Colors);
            crackMesh.SetTriangles(Lines.Triangles, 0);
            crackMesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            Paint(VisorGlass.WithHoles(dustAlpha, DustSize, Shown));
        }

        private static void Paint(byte[] alpha)
        {
            var pixels = new Color32[alpha.Length];
            for (var i = 0; i < alpha.Length; i++) pixels[i] = new Color32(255, 255, 255, alpha[i]);
            dust.SetPixels32(pixels);
            dust.Apply(true, false);
        }

        private static void Create()
        {
            pane = Pane();
            quad = Quad();
            crackMesh = new Mesh { name = "ShipbreakerVR Visor Cracks", hideFlags = HideFlags.HideAndDontSave };
            crackMesh.MarkDynamic();

            dustAlpha = VisorGlass.Dust(DustSize, 20261204);
            dust = new Texture2D(DustSize, DustSize, TextureFormat.RGBA32, true) { name = "ShipbreakerVR Visor Dust", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            Paint(dustAlpha);

            glow = new Texture2D(GlowSize, GlowSize, TextureFormat.RGBA32, true) { name = "ShipbreakerVR Visor Glow", wrapMode = TextureWrapMode.Clamp, hideFlags = HideFlags.HideAndDontSave };
            var pixels = new Color32[GlowSize * GlowSize];
            for (var y = 0; y < GlowSize; y++)
                for (var x = 0; x < GlowSize; x++)
                {
                    var dx = (x + 0.5f) / GlowSize * 2f - 1f;
                    var dy = (y + 0.5f) / GlowSize * 2f - 1f;
                    var share = Mathf.Clamp01(1f - Mathf.Sqrt(dx * dx + dy * dy));
                    pixels[y * GlowSize + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(share * share * 255f));
                }
            glow.SetPixels32(pixels);
            glow.Apply(true, false);

            dustMaterial = VrUtil.OverlayMaterial();
            dustMaterial.name = "ShipbreakerVR Visor Dust";
            dustMaterial.mainTexture = dust;
            crackMaterial = VrUtil.OverlayMaterial();
            crackMaterial.name = "ShipbreakerVR Visor Cracks";
            dustMaterial.hideFlags = crackMaterial.hideFlags = HideFlags.HideAndDontSave;
            for (var i = 0; i < GlowMaterials.Length; i++)
            {
                GlowMaterials[i] = VrUtil.OverlayMaterial();
                GlowMaterials[i].name = "ShipbreakerVR Visor Glow";
                GlowMaterials[i].mainTexture = glow;
                GlowMaterials[i].hideFlags = HideFlags.HideAndDontSave;
            }
            Plugin.Log.LogInfo($"Visor glass made: pane {Columns}x{Rows}, dust {DustSize}x{DustSize}, shader '{dustMaterial.shader.name}'");
        }

        // The pane at the distance 1 from the head, its picture laid over it once.
        private static Mesh Pane()
        {
            var vertices = new List<Vector3>();
            var uvs = new List<Vector2>();
            var colors = new List<Color>();
            var triangles = new List<int>();
            for (var row = 0; row <= Rows; row++)
                for (var column = 0; column <= Columns; column++)
                {
                    var u = Mathf.Lerp(-VisorGlass.HalfWidth, VisorGlass.HalfWidth, column / (float)Columns);
                    var v = Mathf.Lerp(-VisorGlass.HalfHeight, VisorGlass.HalfHeight, row / (float)Rows);
                    vertices.Add(VisorGlass.Direction(u, v));
                    uvs.Add(VisorGlass.Uv(u, v));
                    // Fades out towards its rim, so the pane has no edge one could see.
                    var rim = Mathf.Min(1f - Mathf.Abs(column / (float)Columns * 2f - 1f), 1f - Mathf.Abs(row / (float)Rows * 2f - 1f));
                    colors.Add(new Color(1f, 1f, 1f, Mathf.Clamp01(rim * 6f)));
                }
            for (var row = 0; row < Rows; row++)
                for (var column = 0; column < Columns; column++)
                {
                    var a = row * (Columns + 1) + column;
                    var b = a + Columns + 1;
                    triangles.Add(a); triangles.Add(b); triangles.Add(a + 1);
                    triangles.Add(a + 1); triangles.Add(b); triangles.Add(b + 1);
                }
            var mesh = new Mesh { name = "ShipbreakerVR Visor Pane", hideFlags = HideFlags.HideAndDontSave };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0, uvs);
            mesh.SetColors(colors);
            mesh.SetTriangles(triangles, 0);
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 4f);
            return mesh;
        }

        // A square of the size 1 around its middle, facing along z.
        private static Mesh Quad()
        {
            var mesh = new Mesh { name = "ShipbreakerVR Visor Quad", hideFlags = HideFlags.HideAndDontSave };
            mesh.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            mesh.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            mesh.colors = new[] { Color.white, Color.white, Color.white, Color.white };
            mesh.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            return mesh;
        }

        // On unload (hot reload): what was made here is in no scene and would stay behind.
        public static void Release()
        {
            foreach (var o in new Object[] { pane, quad, crackMesh, dust, glow, dustMaterial, crackMaterial })
                if (o != null) Object.Destroy(o);
            for (var i = 0; i < GlowMaterials.Length; i++)
            {
                if (GlowMaterials[i] != null) Object.Destroy(GlowMaterials[i]);
                GlowMaterials[i] = null;
            }
            pane = quad = crackMesh = null;
            dust = glow = null;
            dustMaterial = crackMaterial = null;
            Shown.Clear();
            shownCracks = shownHoles = -1;
            queryWorld = null;
            sun = null;
        }
    }
}
