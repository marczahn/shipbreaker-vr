using UnityEngine;
using UnityEngine.Rendering;

namespace ShipbreakerVR
{
    // The helmet's glass lit by the sun (Raik, 2026-12-04: "a really good, realistic effect where the glass itself is
    // lit"). UI/Default lays a picture over the game's; light on glass is added to what is seen through it. The mod
    // has no shaders of its own (they need the Unity editor), but the engine brings one that adds a picture times
    // the corners' colors to the image, for its own lens flares: Hidden/Internal-Flare. With it:
    // - The pane itself: its picture is a haze with a fine grain and the dust's specks in it (VisorGlass.Glass), its
    //   corners' colors are the light in the glass for the eye drawn: next to nothing in the shade, a veil around
    //   where that eye sees the sun that lifts the whole pane a little (VisorGlass.Veil), and a sheen towards the
    //   pane's rim on the sun's side, also with the sun beside the view.
    // - Fine scratches (Glints): three pictures of scratches, each running its own way, stay where they are on the
    //   glass; around the sun those light up whose scratches run around it. So the light's place changes which
    //   scratches shine, and nothing swims over the glass.
    // - The sun's glare and its reflections (Shines): from one picture (an atlas), in one mesh for each eye.
    // - The cracks get light of their own on top, each by how near the sun stands to it (Hidden/Internal-Colored,
    //   set to add).
    // Whether the shader does what is expected of it is tried once on a small picture (Tried); if not, or without
    // the shader, VrVisorGlass draws as before.
    internal static partial class VrVisorGlass
    {
        private const string AddingShader = "Hidden/Internal-Flare";
        private const string ColoredShader = "Hidden/Internal-Colored";
        private static readonly int FlareTexture = Shader.PropertyToID("_FlareTexture");
        private static readonly int FlareTextureSt = Shader.PropertyToID("_FlareTexture_ST");
        private static readonly int ColorId = Shader.PropertyToID("_Color");

        private const int GlassSize = 1024;
        private const int ScratchSize = 512;
        private const int AtlasWidth = 1024;
        private const int AtlasHeight = 512;

        // The light added to the picture at the setting's middle (0.5), as shares of full white; the picture after
        // the game's post-processing is not yet in the screen's steps, so little is much (0.01 is a clear grey).
        // The veil at the sun, in the shade, and the rim's sheen with the sun on its side and in the shade.
        // Raik's second look at the glass drawn with UI/Default: light over the whole view was far too much, "as
        // through opal glass", one should see the sun well. So the veil is weak and close around the sun.
        private const float VeilAtSun = 0.075f;
        private const float InShade = 0.0015f;
        // Raik, 2026-12-07: less of the milky lift in the sun (0.05 before); scratches and cracks unchanged.
        private const float SheenInSun = 0.025f;
        private const float SheenInShade = 0.004f;
        // Raik, first look at the added light: fewer and fainter scratches ("looks too scuffed"), the glare around the
        // sun weaker and a little smaller, so that it does not dazzle.
        private const float GlintAtSun = 0.65f;
        // The cracks: laid over the picture as before, and the light added along them in the shade and at the sun.
        private const float CrackOver = 0.5f;
        private const float CrackInShade = 0.08f;
        private const float CrackInSun = 1.6f;
        private static readonly Color SunTint = new Color(1f, 0.97f, 0.92f, 1f);

        // A part of the sun's glare: where its picture lies in the atlas, where it lies on the pane (below 0: on the
        // sun, else across the middle of the view from it, by that share), its width and height as angles on the
        // pane, its light. Each is a patch of ShineCells x ShineCells fields bent onto the pane, as flat squares
        // do not follow the glass (Raik).
        private struct Shine
        {
            public Rect Region;
            public float Share;
            public float Width;
            public float Height;
            public Color Light;
            // Not light in the glass but the sun itself, brighter where no glass is before it: shown only in holes.
            public bool Through;
        }

        private static Rect Region(int x, int y, int size) =>
            new Rect((x + 0.5f) / AtlasWidth, (y + 0.5f) / AtlasHeight, (size - 1f) / AtlasWidth, (size - 1f) / AtlasHeight);

        private static readonly Rect GlareRegion = Region(0, 0, 512);
        private static readonly Rect RingRegion = Region(512, 0, 256);
        private static readonly Rect GlowRegion = Region(768, 0, 128);
        private static readonly Rect HexagonRegion = Region(896, 0, 128);

        private static Shine Lit(Rect region, float share, float width, float height, float r, float g, float b, float light) =>
            new Shine { Region = region, Share = share, Width = width, Height = height, Light = new Color(r * light, g * light, b * light, 1f) };

        private static readonly Shine[] Shines =
        {
            // The glare with its needles, a bloom on the sun, a thin streak and the halo, its colors apart.
            Lit(GlareRegion, -1f, 0.6f, 0.6f, 1f, 0.97f, 0.92f, 0.32f),
            Lit(GlowRegion, -1f, 0.3f, 0.3f, 1f, 0.96f, 0.88f, 0.07f),
            Lit(GlowRegion, -1f, 1.3f, 0.02f, 0.75f, 0.87f, 1f, 0.09f),
            Lit(RingRegion, -1f, 0.38f, 0.38f, 1f, 1f, 1f, 0.026f),
            // Raik, 2026-12-04: no reflections across the middle of the view (the six-sided ones that move with the
            // angle); they are gone. And the glass keeps some of the sun's light off the eye, so seen through a
            // hole the sun is brighter: a glow on it that shows only where the glass is gone.
            new Shine { Region = GlowRegion, Share = -1f, Width = 0.22f, Height = 0.22f, Light = new Color(0.45f, 0.43f, 0.38f, 1f), Through = true },
        };
        // Fine enough that a hole's rim cuts the glare where it is (each corner is in a hole or not).
        private const int ShineCells = 20;
        private const int ShineCorners = (ShineCells + 1) * (ShineCells + 1);
        // For each part, the sine and cosine of its fields' angles across and up, as its size never changes.
        private static readonly float[,] ShineSinAcross = new float[Shines.Length, ShineCells + 1];
        private static readonly float[,] ShineCosAcross = new float[Shines.Length, ShineCells + 1];
        private static readonly float[,] ShineSinUp = new float[Shines.Length, ShineCells + 1];
        private static readonly float[,] ShineCosUp = new float[Shines.Length, ShineCells + 1];

        // The scratches' light around the sun: rings of corners around it (their distances in radians on the pane),
        // a sheet of them for each way the scratches run.
        private const int Sheets = 3;
        private const int Turns = 48;
        private static readonly float[] Rings = { 0.015f, 0.05f, 0.1f, 0.17f, 0.26f, 0.36f, 0.48f };
        // How often each sheet's picture lies across the pane; different, so their repeats do not fall together.
        private static readonly float[] ScratchTiles = { 5f, 6f, 7f };
        private static readonly float[] RingLight = new float[Rings.Length];
        private static readonly float[,] TurnLight = new float[Sheets, Turns];
        private static readonly Vector2[] TurnWay = new Vector2[Turns];

        private static bool adds;
        private static Texture2D glassPicture;
        private static Texture2D atlas;
        private static readonly Texture2D[] ScratchPictures = new Texture2D[Sheets];
        private static Material glassMaterial;
        private static Material shineMaterial;
        private static readonly Material[] ScratchMaterials = new Material[Sheets];
        private static Material crackLight;
        private static MaterialPropertyBlock crackBlock;
        private static Color[] added;
        // The strength each eye's pane was last written with in the shade, where its light does not change from frame
        // to frame and need not be written again; below 0: write it.
        private static readonly float[] ShadeWritten = { -1f, -1f };
        private static float[] sheen;
        // For each eye, as the meshes are read when the frame's commands run, after both eyes were written.
        private static readonly Mesh[] ShineMeshes = new Mesh[2];
        private static readonly Mesh[] GlintMeshes = new Mesh[2];
        private static Vector3[] shineCorners;
        private static Color[] shineColors;
        private static Vector3[] glintCorners;
        private static Vector2[] glintUvs;
        private static Color[] glintColors;

        // The pane, the scratches around the sun and the sun's glare for one eye. amount: the setting's strength, 1
        // at its middle. gain: how much of the sun's glare shows (looking towards it, not hidden); seen: whether the
        // sun reaches the glass at all, also from beside the view.
        private static void DrawLit(CommandBuffer cmd, int eye, Matrix4x4 frame, Vector3 sunPoint, Vector3 sunInHead, float amount, float gain, float seen)
        {
            LightAdded(eye, sunPoint, sunInHead, amount, gain, seen);
            cmd.DrawMesh(Panes[eye], frame, glassMaterial, 0, 0);
            if (gain <= 0.002f) return;
            var sunAt = VisorGlass.Angles(sunPoint);
            // Where the glass has a hole there is nothing for the sun to shine in: scratches and glare are cut out
            // there, corner by corner, and show on the glass around it (Raik: a hole over a third of the glare
            // takes that third away).
            Glint(GlintMeshes[eye], sunAt, amount * gain);
            for (var sheet = 0; sheet < Sheets; sheet++) cmd.DrawMesh(GlintMeshes[eye], frame, ScratchMaterials[sheet], sheet, 0);
            Shining(ShineMeshes[eye], sunPoint, amount * gain);
            cmd.DrawMesh(ShineMeshes[eye], frame, shineMaterial, 0, 0);
        }

        // The light in the glass for one eye, into its pane's corners. The picture's haze is VisorGlass.Haze of full
        // white, so the corners' light is that much higher than what reaches the image.
        private static void LightAdded(int eye, Vector3 sunPoint, Vector3 sunInHead, float amount, float gain, float seen)
        {
            var inShade = gain <= 0f && seen <= 0f;
            if (inShade && ShadeWritten[eye] == amount) return;
            ShadeWritten[eye] = inShade ? amount : -1f;
            var scale = amount / VisorGlass.Haze;
            var shade = scale * InShade;
            var veil = scale * VeilAtSun * gain;
            var sheenShade = scale * SheenInShade;
            var sheenSun = scale * SheenInSun * seen;
            var sun = sunInHead.sqrMagnitude > 1e-8f ? sunInHead.normalized : Vector3.zero;
            for (var i = 0; i < corners.Length; i++)
            {
                var pane = glass[i];
                if (pane <= 0f)
                {
                    added[i] = Color.black;
                    continue;
                }
                var corner = corners[i];
                var light = shade;
                if (veil > 0f) light += veil * VisorGlass.Veil(corner, sunPoint);
                var rim = sheen[i];
                if (rim > 0f)
                {
                    var side = corner.x * sun.x + corner.y * sun.y + corner.z * sun.z;
                    light += rim * (sheenShade + (side > 0f ? sheenSun * side * side : 0f));
                }
                light *= pane;
                added[i] = new Color(light * SunTint.r, light * SunTint.g, light * SunTint.b, 1f);
            }
            Panes[eye].SetColors(added);
        }

        // The scratches' light around where the eye sees the sun (a place on the pane): each sheet's corners lie on
        // the pane around it, its picture stays where it is on the glass, and its light is strong where its
        // scratches run around the sun.
        private static void Glint(Mesh mesh, Vector2 sunAt, float amount)
        {
            var holes = shownHoles > 0;
            var perSheet = Rings.Length * Turns;
            for (var ring = 0; ring < Rings.Length; ring++)
                for (var turn = 0; turn < Turns; turn++)
                {
                    var place = sunAt + TurnWay[turn] * Rings[ring];
                    var pane = VisorGlass.Pane(VisorGlass.Rim(place.x, place.y));
                    if (pane > 0f && holes && VisorGlass.InHole(Shown, place)) pane = 0f;
                    var corner = VisorGlass.Direction(place.x, place.y);
                    var light = pane * RingLight[ring] * amount * GlintAtSun;
                    for (var sheet = 0; sheet < Sheets; sheet++)
                    {
                        var i = sheet * perSheet + ring * Turns + turn;
                        var lit = light * TurnLight[sheet, turn];
                        glintCorners[i] = corner;
                        glintUvs[i] = place * (ScratchTiles[sheet] / (2f * VisorGlass.HalfWidth));
                        glintColors[i] = new Color(lit * SunTint.r, lit * SunTint.g, lit * SunTint.b, 1f);
                    }
                }
            mesh.SetVertices(glintCorners);
            mesh.SetUVs(0, glintUvs);
            mesh.SetColors(glintColors);
        }

        // The glare's parts for the eye that sees the sun at sunPoint: each a patch bent onto the pane around its
        // place, upright as the head is.
        private static void Shining(Mesh mesh, Vector3 sunPoint, float amount)
        {
            var holes = shownHoles > 0;
            for (var i = 0; i < Shines.Length; i++)
            {
                var part = Shines[i];
                var at = part.Share < 0f ? sunPoint : VisorGlass.Ghost(sunPoint, part.Share);
                var up = Vector3.ProjectOnPlane(Vector3.up, at);
                if (up.sqrMagnitude < 1e-6f) up = Vector3.forward;
                up.Normalize();
                var right = Vector3.Cross(up, at);
                var color = new Color(part.Light.r * amount, part.Light.g * amount, part.Light.b * amount, 1f);
                var none = part.Through ? color : Color.black;
                var onGlass = part.Through ? Color.black : color;
                var corner = i * ShineCorners;
                for (var row = 0; row <= ShineCells; row++)
                {
                    var lifted = up * ShineSinUp[i, row];
                    var level = ShineCosUp[i, row];
                    for (var column = 0; column <= ShineCells; column++, corner++)
                    {
                        var place = (at * ShineCosAcross[i, column] + right * ShineSinAcross[i, column]) * level + lifted;
                        shineCorners[corner] = place;
                        shineColors[corner] = holes && VisorGlass.InHole(Shown, VisorGlass.Angles(place)) ? none : onGlass;
                    }
                }
            }
            mesh.SetVertices(shineCorners);
            mesh.SetColors(shineColors);
        }

        // The cracks: laid over the picture, so they show in the shade too, and light added along each by how near
        // the sun stands to it for the eye drawn. The light's strength goes with the draw (a property block), so each
        // eye has its own.
        private static void DrawLitCracks(CommandBuffer cmd, Matrix4x4 frame, Vector3 sunPoint, float gain)
        {
            crackMaterial.color = new Color(1f, 1f, 1f, CrackOver);
            for (var i = 0; i < Shown.Count && i < crackMesh.subMeshCount; i++)
            {
                cmd.DrawMesh(crackMesh, frame, crackMaterial, i, 0);
                if (crackLight == null) continue;
                var at = Shown[i].At;
                var light = CrackInShade + CrackInSun * gain * VisorGlass.Lit(VisorGlass.Direction(at.x, at.y), sunPoint);
                crackBlock.SetColor(ColorId, new Color(SunTint.r, SunTint.g, SunTint.b, light));
                cmd.DrawMesh(crackMesh, frame, crackLight, i, 0, crackBlock);
            }
        }

        // Finds the shader that adds, tries it, and makes what the lit glass needs. Leaves adds false, and nothing
        // made, when the glass has to be drawn as before.
        private static void CreateLight()
        {
            adds = false;
            ShadeWritten[0] = ShadeWritten[1] = -1f;
            var shader = Shader.Find(AddingShader);
            if (shader == null)
            {
                Plugin.Log.LogInfo($"Visor glass: no shader '{AddingShader}', so no light added to the picture; drawn with UI/Default");
                return;
            }
            bool works;
            Color once, twice;
            try
            {
                works = Tried(shader, out once, out twice);
            }
            catch (System.Exception e)
            {
                Plugin.Log.LogWarning($"Visor glass: trying '{AddingShader}' failed ({e.GetType().Name}: {e.Message}); drawn with UI/Default");
                return;
            }
            var result = $"drawn once ({once.r:0.00}, {once.g:0.00}, {once.b:0.00}), twice ({twice.r:0.00}, {twice.g:0.00}, {twice.b:0.00}), expected (0.50, 0.25, 0.00) and (1.00, 0.50, 0.00)";
            if (!works)
            {
                Plugin.Log.LogWarning($"Visor glass: '{AddingShader}' does not add a picture times the corners' colors: {result}; drawn with UI/Default");
                return;
            }

            added = new Color[corners.Length];
            sheen = new float[corners.Length];
            var corner = 0;
            for (var row = 0; row <= Rows; row++)
                for (var column = 0; column <= Columns; column++, corner++)
                {
                    var u = Mathf.Lerp(-VisorGlass.HalfWidth, VisorGlass.HalfWidth, column / (float)Columns);
                    var v = Mathf.Lerp(-VisorGlass.HalfHeight, VisorGlass.HalfHeight, row / (float)Rows);
                    sheen[corner] = VisorGlass.Sheen(VisorGlass.Rim(u, v));
                }

            glassPicture = Painted("Glass", GlassSize, GlassSize, Grey(VisorGlass.Glass(GlassSize, 20261204)), TextureWrapMode.Repeat, true);
            glassMaterial = Adding(shader, "Glass", glassPicture);
            for (var sheet = 0; sheet < Sheets; sheet++)
            {
                var way = sheet * Mathf.PI / Sheets;
                ScratchPictures[sheet] = Painted("Scratches", ScratchSize, ScratchSize, Grey(VisorGlass.Scratches(ScratchSize, 4711 + sheet, way)), TextureWrapMode.Repeat, true);
                ScratchMaterials[sheet] = Adding(shader, "Scratches", ScratchPictures[sheet]);
                // A scratch shines when the light comes from across it: where it runs around the sun.
                for (var turn = 0; turn < Turns; turn++)
                {
                    var across = Mathf.Abs(Mathf.Sin(turn * 2f * Mathf.PI / Turns - way));
                    TurnLight[sheet, turn] = across * across * across * across * across * across;
                }
            }
            for (var turn = 0; turn < Turns; turn++)
            {
                var angle = turn * 2f * Mathf.PI / Turns;
                TurnWay[turn] = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
            }
            var last = Rings[Rings.Length - 1];
            for (var ring = 0; ring < Rings.Length; ring++)
            {
                var far = Rings[ring];
                RingLight[ring] = Mathf.Clamp01(far / 0.04f) * Mathf.Clamp01((last - far) / 0.2f) / (1f + far / 0.12f * (far / 0.12f));
            }
            atlas = Painted("Glare", AtlasWidth, AtlasHeight, Atlas(), TextureWrapMode.Clamp, false);
            shineMaterial = Adding(shader, "Glare", atlas);
            for (var eye = 0; eye < 2; eye++)
            {
                ShineMeshes[eye] = ShineMesh();
                GlintMeshes[eye] = GlintMesh();
            }

            var colored = Shader.Find(ColoredShader);
            if (colored != null)
            {
                crackLight = new Material(colored) { name = "ShipbreakerVR Visor Crack Light", hideFlags = HideFlags.HideAndDontSave };
                crackLight.SetInt("_SrcBlend", (int)BlendMode.SrcAlpha);
                crackLight.SetInt("_DstBlend", (int)BlendMode.One);
                crackLight.SetInt("_Cull", (int)CullMode.Off);
                crackLight.SetInt("_ZWrite", 0);
                crackLight.SetInt("_ZTest", (int)CompareFunction.Always);
            }
            crackBlock = new MaterialPropertyBlock();
            adds = true;
            Plugin.Log.LogInfo($"Visor glass: light is added to the picture with '{AddingShader}' ({result}); cracks lit with {(crackLight != null ? "'" + ColoredShader + "'" : "nothing, no '" + ColoredShader + "'")}; {Shines.Length} parts of the glare from one picture {AtlasWidth}x{AtlasHeight}, {Sheets} sheets of scratches {ScratchSize}x{ScratchSize}");
        }

        // Draws a grey square in the colors (1, 0.5, 0) onto black, once and twice, and reads the middle back: a
        // shader that adds the picture times the corners' colors gives (0.5, 0.25, 0) and then twice that.
        private static bool Tried(Shader shader, out Color once, out Color twice)
        {
            var grey = Painted("Try", 2, 2, new[] { Half, Half, Half, Half }, TextureWrapMode.Clamp, false);
            var material = Adding(shader, "Try", grey);
            var tint = new Color(1f, 0.5f, 0f, 1f);
            var square = new Mesh { name = "ShipbreakerVR Visor Try", hideFlags = HideFlags.HideAndDontSave };
            square.vertices = new[] { new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f) };
            square.uv = new[] { new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f) };
            square.colors = new[] { tint, tint, tint, tint };
            square.triangles = new[] { 0, 2, 1, 1, 2, 3 };
            var target = RenderTexture.GetTemporary(4, 4, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.Linear);
            var read = new Texture2D(4, 4, TextureFormat.RGBA32, false, true) { hideFlags = HideFlags.HideAndDontSave };
            var cmd = new CommandBuffer { name = "ShipbreakerVR Visor Try" };
            var active = RenderTexture.active;
            try
            {
                cmd.SetRenderTarget(target);
                cmd.ClearRenderTarget(false, true, Color.black);
                cmd.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                cmd.DrawMesh(square, Matrix4x4.Scale(new Vector3(2f, 2f, 1f)), material, 0, 0);
                Graphics.ExecuteCommandBuffer(cmd);
                once = Middle(target, read);
                cmd.Clear();
                cmd.SetRenderTarget(target);
                cmd.SetViewProjectionMatrices(Matrix4x4.identity, Matrix4x4.identity);
                cmd.DrawMesh(square, Matrix4x4.Scale(new Vector3(2f, 2f, 1f)), material, 0, 0);
                Graphics.ExecuteCommandBuffer(cmd);
                twice = Middle(target, read);
            }
            finally
            {
                RenderTexture.active = active;
                cmd.Release();
                RenderTexture.ReleaseTemporary(target);
                Object.Destroy(read);
                Object.Destroy(square);
                Object.Destroy(material);
                Object.Destroy(grey);
            }
            return Near(once, 0.5f, 0.25f, 0f) && Near(twice, 1f, 0.5f, 0f);
        }

        private static readonly Color32 Half = new Color32(128, 128, 128, 255);

        private static Color Middle(RenderTexture target, Texture2D read)
        {
            RenderTexture.active = target;
            read.ReadPixels(new Rect(0, 0, 4, 4), 0, 0);
            return read.GetPixel(1, 1);
        }

        private static bool Near(Color color, float r, float g, float b) =>
            Mathf.Abs(color.r - r) < 0.06f && Mathf.Abs(color.g - g) < 0.06f && Mathf.Abs(color.b - b) < 0.06f;

        // The glare's pictures side by side in one: the glare, the halo with its colors apart, a glow, a hexagon.
        private static Color32[] Atlas()
        {
            var pixels = new Color32[AtlasWidth * AtlasHeight];
            for (var i = 0; i < pixels.Length; i++) pixels[i] = new Color32(0, 0, 0, 255);
            var glare = VisorGlass.Glare(512, 7);
            Into(pixels, 0, 0, 512, glare, glare, glare);
            Into(pixels, 512, 0, 256, VisorGlass.Ring(256, 0.84f), VisorGlass.Ring(256, 0.8f), VisorGlass.Ring(256, 0.76f));
            var glow = VisorGlass.Glow(128);
            Into(pixels, 768, 0, 128, glow, glow, glow);
            var hexagon = VisorGlass.Hexagon(128);
            Into(pixels, 896, 0, 128, hexagon, hexagon, hexagon);
            return pixels;
        }

        private static void Into(Color32[] pixels, int x, int y, int size, byte[] red, byte[] green, byte[] blue)
        {
            for (var row = 0; row < size; row++)
                for (var column = 0; column < size; column++)
                {
                    var from = row * size + column;
                    pixels[(y + row) * AtlasWidth + x + column] = new Color32(red[from], green[from], blue[from], 255);
                }
        }

        private static Color32[] Grey(byte[] values)
        {
            var pixels = new Color32[values.Length];
            for (var i = 0; i < values.Length; i++) pixels[i] = new Color32(values[i], values[i], values[i], 255);
            return pixels;
        }

        // A picture whose colors are the light itself (no conversion from the screen's steps).
        private static Texture2D Painted(string name, int width, int height, Color32[] pixels, TextureWrapMode wrap, bool mips)
        {
            var texture = new Texture2D(width, height, TextureFormat.RGBA32, mips, true) { name = "ShipbreakerVR Visor " + name, wrapMode = wrap, hideFlags = HideFlags.HideAndDontSave };
            texture.SetPixels32(pixels);
            texture.Apply(mips, true);
            return texture;
        }

        // The shader names no properties, so the picture's scale is set by hand; without it every corner reads the
        // picture's first point.
        private static Material Adding(Shader shader, string name, Texture texture)
        {
            var material = new Material(shader) { name = "ShipbreakerVR Visor " + name, hideFlags = HideFlags.HideAndDontSave };
            material.SetTexture(FlareTexture, texture);
            material.SetVector(FlareTextureSt, new Vector4(1f, 1f, 0f, 0f));
            return material;
        }

        // A patch for each part of the glare, its picture laid over it once; where its corners lie and their light
        // are written each frame (Shining).
        private static Mesh ShineMesh()
        {
            var count = Shines.Length;
            shineCorners = new Vector3[count * ShineCorners];
            shineColors = new Color[count * ShineCorners];
            var uvs = new Vector2[count * ShineCorners];
            var triangles = new int[count * ShineCells * ShineCells * 6];
            var t = 0;
            for (var i = 0; i < count; i++)
            {
                var part = Shines[i];
                var first = i * ShineCorners;
                for (var step = 0; step <= ShineCells; step++)
                {
                    var share = step / (float)ShineCells;
                    ShineSinAcross[i, step] = Mathf.Sin((share - 0.5f) * part.Width);
                    ShineCosAcross[i, step] = Mathf.Cos((share - 0.5f) * part.Width);
                    ShineSinUp[i, step] = Mathf.Sin((share - 0.5f) * part.Height);
                    ShineCosUp[i, step] = Mathf.Cos((share - 0.5f) * part.Height);
                    for (var column = 0; column <= ShineCells; column++)
                        uvs[first + step * (ShineCells + 1) + column] = new Vector2(
                            Mathf.Lerp(part.Region.xMin, part.Region.xMax, column / (float)ShineCells),
                            Mathf.Lerp(part.Region.yMin, part.Region.yMax, share));
                }
                for (var row = 0; row < ShineCells; row++)
                    for (var column = 0; column < ShineCells; column++)
                    {
                        var a = first + row * (ShineCells + 1) + column;
                        var b = a + ShineCells + 1;
                        triangles[t++] = a; triangles[t++] = b; triangles[t++] = a + 1;
                        triangles[t++] = a + 1; triangles[t++] = b; triangles[t++] = b + 1;
                    }
            }
            var mesh = new Mesh { name = "ShipbreakerVR Visor Glare", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.vertices = shineCorners;
            mesh.uv = uvs;
            mesh.colors = shineColors;
            mesh.triangles = triangles;
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 8f);
            return mesh;
        }

        // The sheets of the scratches' light: rings of corners, one part of the mesh for each sheet.
        private static Mesh GlintMesh()
        {
            var perSheet = Rings.Length * Turns;
            glintCorners = new Vector3[Sheets * perSheet];
            glintUvs = new Vector2[Sheets * perSheet];
            glintColors = new Color[Sheets * perSheet];
            var mesh = new Mesh { name = "ShipbreakerVR Visor Scratches", hideFlags = HideFlags.HideAndDontSave };
            mesh.MarkDynamic();
            mesh.vertices = glintCorners;
            mesh.uv = glintUvs;
            mesh.colors = glintColors;
            mesh.subMeshCount = Sheets;
            for (var sheet = 0; sheet < Sheets; sheet++)
            {
                var triangles = new int[(Rings.Length - 1) * Turns * 6];
                var t = 0;
                for (var ring = 0; ring < Rings.Length - 1; ring++)
                    for (var turn = 0; turn < Turns; turn++)
                    {
                        var a = sheet * perSheet + ring * Turns + turn;
                        var b = sheet * perSheet + ring * Turns + (turn + 1) % Turns;
                        triangles[t++] = a; triangles[t++] = a + Turns; triangles[t++] = b;
                        triangles[t++] = b; triangles[t++] = a + Turns; triangles[t++] = b + Turns;
                    }
                mesh.SetTriangles(triangles, sheet, false);
            }
            mesh.bounds = new Bounds(Vector3.zero, Vector3.one * 8f);
            return mesh;
        }

        private static void ReleaseLight()
        {
            foreach (var o in new Object[] { glassPicture, atlas, glassMaterial, shineMaterial, crackLight, ShineMeshes[0], ShineMeshes[1], GlintMeshes[0], GlintMeshes[1] })
                if (o != null) Object.Destroy(o);
            foreach (var picture in ScratchPictures)
                if (picture != null) Object.Destroy(picture);
            foreach (var material in ScratchMaterials)
                if (material != null) Object.Destroy(material);
            System.Array.Clear(ScratchPictures, 0, Sheets);
            System.Array.Clear(ScratchMaterials, 0, Sheets);
            System.Array.Clear(ShineMeshes, 0, 2);
            System.Array.Clear(GlintMeshes, 0, 2);
            glassPicture = atlas = null;
            glassMaterial = shineMaterial = crackLight = null;
            crackBlock = null;
            adds = false;
        }
    }
}
