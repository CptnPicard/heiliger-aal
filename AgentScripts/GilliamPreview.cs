using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Object = UnityEngine.Object;

// Style prototype "Scherenschnitt-Collage" (in the spirit of Victorian-engraving
// cut-out animation): every piece is a flat paper cut-out painted in code with
// engraving hatching, ink outlines, a pale hand-tinted wash and a white
// scissor-cut border, standing in a little paper theatre. The Bauer's arm is a
// separate piece fixed with a brass split pin. Rendered to a PNG; in Play mode
// far below the running game, removed afterwards. Nothing is saved.
// Run: unity command script run --file AgentScripts/GilliamPreview.cs --entry GilliamPreview.Render --args '["out.png"]'
public static class GilliamPreview
{
    const int Layer = 31;
    static Transform root;
    static bool inPlay;
    static Shader lit;
    static System.Random rng;
    static readonly Color Ink = Hex("#24190F");
    static readonly Color Paper = Hex("#F3EAD3");

    public static string Render(string outPath)
    {
        inPlay = EditorApplication.isPlaying;
        string back = EditorSceneManager.GetActiveScene().path;
        if (!inPlay && EditorSceneManager.GetActiveScene().isDirty) return "error: the open scene has unsaved changes";
        lit = Shader.Find("Universal Render Pipeline/Lit");
        rng = new System.Random(7);
        var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        float shadowDist = urp.shadowDistance;
        urp.shadowDistance = 30f;
        var amb = (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog);
        var sunL = RenderSettings.sun;
        var sunState = sunL ? (sunL.transform.rotation, sunL.color, sunL.intensity, sunL.shadowStrength) : default;

        if (!inPlay) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        root = new GameObject("GilliamPreview").transform;
        root.position = inPlay ? new Vector3(0f, -1000f, 0f) : Vector3.zero;
        var cam = Stage();

        Card(Ground(), 14f, new Vector3(0, 0, -0.5f), new Vector3(-90, 0, 0), new Vector2(0.5f, 0.5f), 22f / 14f);
        Card(Backdrop(), 10f, new Vector3(0, -0.4f, -6f), Vector3.zero, new Vector2(0.5f, 0f));
        Card(Sun(), 2.4f, new Vector3(-5.6f, 5.4f, -5.4f), new Vector3(0, 0, -8), new Vector2(0.5f, 0.5f));
        var cloud = Cloud();
        Card(cloud, 1.4f, new Vector3(4.6f, 5.7f, -5.0f), Vector3.zero, new Vector2(0.5f, 0.5f));
        Card(cloud, 1.1f, new Vector3(-1.2f, 6.4f, -5.3f), new Vector3(0, 0, 4), new Vector2(0.5f, 0.5f));
        Card(Tree(), 4.8f, new Vector3(-4.1f, 0, -2.3f), Vector3.zero, new Vector2(0.5f, 0f));
        Card(House(), 3.8f, new Vector3(-0.5f, 0, -1.2f), Vector3.zero, new Vector2(0.5f, 0f));
        Card(cloud, 0.7f, new Vector3(-1.35f, 4.15f, -1.25f), new Vector3(0, 0, 6), new Vector2(0.5f, 0.5f)); // chimney smoke
        Peasant(new Vector3(2.7f, 0, 0.8f), 2.6f);

        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        cam.cullingMask = 1 << Layer;
        string result = Shoot(cam, outPath, 1920, 1200);

        urp.shadowDistance = shadowDist;
        if (inPlay)
        {
            Object.DestroyImmediate(root.gameObject);
            (RenderSettings.ambientMode, RenderSettings.ambientLight, RenderSettings.fog) = amb;
            if (sunL) (sunL.transform.rotation, sunL.color, sunL.intensity, sunL.shadowStrength) = sunState;
        }
        else if (!string.IsNullOrEmpty(back)) EditorSceneManager.OpenScene(back);
        return result;
    }

    // ------------------------------------------------------------------ stage
    static Camera Stage()
    {
        var sun = inPlay ? RenderSettings.sun : null;
        if (sun == null)
        {
            var sg = new GameObject("Sun");
            sg.transform.SetParent(root, false);
            sun = sg.AddComponent<Light>();
        }
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.95f, 0.86f);
        sun.intensity = 1.2f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.55f;
        sun.transform.rotation = Quaternion.Euler(38f, 208f, 0f);
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.85f, 0.8f, 0.72f);
        RenderSettings.fog = false;

        var camGo = new GameObject("Cam");
        camGo.transform.SetParent(root, false);
        var cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = 36f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Paper;
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        camGo.transform.position = root.TransformPoint(new Vector3(-0.2f, 2.5f, 9.6f));
        camGo.transform.LookAt(root.TransformPoint(new Vector3(-0.4f, 2.4f, -1.5f)));

        var volGo = new GameObject("Volume");
        volGo.transform.SetParent(root, false);
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 100f;
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        p.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
        var ca = p.Add<ColorAdjustments>(true);
        ca.saturation.Override(-8f);
        ca.contrast.Override(14f);
        ca.postExposure.Override(0.55f);
        ca.colorFilter.Override(new Color(1f, 0.96f, 0.88f));
        var grain = p.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Medium3);
        grain.intensity.Override(0.45f);
        var vig = p.Add<Vignette>(true);
        vig.intensity.Override(0.3f);
        vig.color.Override(Hex("#3A2614"));
        p.Add<WhiteBalance>(true).temperature.Override(0f);
        p.Add<Bloom>(true).intensity.Override(0f);
        vol.profile = p;
        return cam;
    }

    // A flat paper cut-out: a quad of the texture's aspect, pivot in uv space.
    static GameObject Card(Texture2D tex, float height, Vector3 pos, Vector3 euler, Vector2 pivot, float aspect = -1f)
    {
        float w = height * (aspect > 0 ? aspect : tex.width / (float)tex.height);
        // u runs towards -x: seen from the camera (on +z) the picture is not mirrored
        float x0 = pivot.x * w, x1 = -(1 - pivot.x) * w, y0 = -pivot.y * height, y1 = (1 - pivot.y) * height;
        var m = new Mesh();
        m.vertices = new[] { new Vector3(x0, y0, 0), new Vector3(x1, y0, 0), new Vector3(x1, y1, 0), new Vector3(x0, y1, 0) };
        m.uv = new[] { new Vector2(0, 0), new Vector2(1, 0), new Vector2(1, 1), new Vector2(0, 1) };
        m.normals = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
        m.triangles = new[] { 0, 2, 1, 0, 3, 2 };
        m.RecalculateBounds();
        var go = new GameObject(tex.name);
        go.transform.SetParent(root, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        go.AddComponent<MeshFilter>().sharedMesh = m;
        var r = go.AddComponent<MeshRenderer>();
        var mat = new Material(lit);
        mat.SetTexture("_BaseMap", tex);
        mat.SetColor("_BaseColor", Color.white);
        mat.SetFloat("_AlphaClip", 1f);
        mat.SetFloat("_Cutoff", 0.5f);
        mat.EnableKeyword("_ALPHATEST_ON");
        mat.SetFloat("_Cull", 0f);
        mat.SetFloat("_Smoothness", 0.05f);
        mat.renderQueue = (int)RenderQueue.AlphaTest;
        r.sharedMaterial = mat;
        r.shadowCastingMode = ShadowCastingMode.TwoSided;
        return go;
    }

    // ------------------------------------------------------------------ pieces
    static Texture2D House()
    {
        var s = new Sheet(800, 820);
        var stone = Hex("#A79F8E"); var wall = Hex("#EADBB6"); var timber = Hex("#5A3E2B");
        var roof = Hex("#56739C"); var brick = Hex("#A6604A"); var glass = Hex("#A9BDB9"); var wood = Hex("#8A5E3A"); var brass = Hex("#C9A24B");
        // chimney first, the roof covers its foot
        s.Fill(p => Box(p, new Vector2(560, 715), new Vector2(34, 75)), brick, p => 0.25f + (p.x - 526) / 68f * 0.4f, 20f);
        s.InkWhere(p => Box(p, new Vector2(560, 715), new Vector2(34, 75)), p => Bricks(p, 22, 34));
        s.Fill(p => Box(p, new Vector2(560, 795), new Vector2(44, 10)), timber, p => 0.5f, 0f);
        // stone footing with joints
        s.Fill(p => Box(p, new Vector2(400, 95), new Vector2(300, 45)), stone, p => 0.2f + 0.25f * (p.x - 100) / 600f, 12f, 7f);
        s.InkWhere(p => Box(p, new Vector2(400, 95), new Vector2(300, 45)), p => Bricks(p, 30, 72));
        // plastered wall, then the timber frame on it
        s.Fill(p => Box(p, new Vector2(400, 290), new Vector2(275, 150)), wall, p => 0.08f + 0.3f * (p.x - 125) / 550f, 62f, 7f);
        foreach (var x in new[] { 140f, 400f, 660f })
            s.Fill(p => Box(p, new Vector2(x, 290), new Vector2(13, 150)), timber, p => 0.55f, 90f, 5f);
        foreach (var y in new[] { 150f, 290f, 430f })
            s.Fill(p => Box(p, new Vector2(400, y), new Vector2(275, 11)), timber, p => 0.55f, 0f, 5f);
        foreach (var (a, b) in new[] { (new Vector2(153, 160), new Vector2(260, 280)), (new Vector2(647, 160), new Vector2(540, 280)), (new Vector2(153, 420), new Vector2(240, 300)) })
            s.Fill(p => Capsule(p, a, b, 9), timber, p => 0.55f, 30f, 5f);
        // door with planks and a brass ring
        s.Fill(p => Box(p, new Vector2(300, 222), new Vector2(58, 82)), wood, p => 0.3f + 0.3f * (p.x - 242) / 116f, 85f, 5f);
        s.InkWhere(p => Box(p, new Vector2(300, 222), new Vector2(58, 82)), p => Mathf.Abs(((p.x - 242) % 29f) - 14.5f) > 13f ? 1f : 0f);
        s.Fill(p => Mathf.Abs(Circle(p, new Vector2(335, 222), 9)) - 3, brass, p => 0.2f, 0f, 4f, 1.2f);
        // window with bars and shutters
        s.Fill(p => Box(p, new Vector2(530, 350), new Vector2(55, 50)), glass, p => 0.15f + Mathf.Clamp01((p.y - 300) / 100f) * 0.25f, -45f, 4f);
        s.InkWhere(p => Box(p, new Vector2(530, 350), new Vector2(55, 50)), p => Mathf.Abs(p.x - 530) < 4 || Mathf.Abs(p.y - 350) < 4 ? 1f : 0f);
        foreach (var sx in new[] { -1f, 1f })
            s.Fill(p => Box(p, new Vector2(530 + sx * 80, 350), new Vector2(24, 52)), Hex("#5F7E58"), p => 0.35f, 90f, 5f);
        // roof: trapezoid with rows of scalloped tiles
        var roofPoly = new[] { new Vector2(70, 440), new Vector2(730, 440), new Vector2(630, 690), new Vector2(170, 690) };
        s.Fill(p => Poly(p, roofPoly), roof, p => 0.15f + 0.45f * (p.x - 70) / 660f, 70f, 6.5f);
        s.InkWhere(p => Poly(p, roofPoly) + 4, p => Tiles(p, 440, 36, 46));
        s.Fill(p => Box(p, new Vector2(400, 694), new Vector2(240, 10)), timber, p => 0.55f, 0f, 5f);
        return s.Finish("House", 9);
    }

    static Texture2D Tree()
    {
        var s = new Sheet(760, 980);
        var bark = Hex("#6E5136"); var leaf = Hex("#7A9150"); var leafDark = Hex("#5E7A43");
        var trunk = new[] { new Vector2(330, 0), new Vector2(450, 0), new Vector2(420, 120), new Vector2(412, 470), new Vector2(370, 470), new Vector2(360, 120) };
        s.Fill(p => Poly(p, trunk), bark, p => 0.3f + 0.45f * (p.x - 330) / 120f, 95f, 5f);
        s.InkWhere(p => Poly(p, trunk) + 3, p => Mathf.Abs(Mathf.Sin(p.x * 0.22f + Mathf.Sin(p.y * 0.05f) * 2f)) > 0.93f ? 0.9f : 0f);
        s.Fill(p => Capsule(p, new Vector2(395, 380), new Vector2(250, 560), 16), bark, p => 0.5f, 60f, 5f);
        s.Fill(p => Capsule(p, new Vector2(400, 420), new Vector2(560, 600), 14), bark, p => 0.5f, 60f, 5f);
        var blobs = new[] { (new Vector2(380, 760), 200f), (new Vector2(220, 640), 140f), (new Vector2(540, 650), 150f), (new Vector2(270, 840), 120f), (new Vector2(500, 850), 125f), (new Vector2(385, 600), 130f), (new Vector2(150, 760), 90f), (new Vector2(620, 760), 95f) };
        Func<Vector2, float> crown = p => { float d = 1e9f; foreach (var (c, r) in blobs) d = Mathf.Min(d, Circle(p, c, r)); return d; };
        s.Fill(crown, leaf, p => Mathf.Clamp01((p - new Vector2(260, 860)).magnitude / 520f) * 0.8f + Noise(p * 0.03f) * 0.2f, 40f, 6f, 2.5f, 40f);
        // darker clumps inside the crown, each with its own ink rim
        // leaf clumps: short ink crescents on the shadow side of each blob
        s.InkWhere(crown, p =>
        {
            float k = 0f;
            foreach (var (c, r) in blobs)
            {
                float d = Circle(p, c, r * 0.72f);
                var dir = (p - c).normalized;
                if (Mathf.Abs(d) < 1.6f && Vector2.Dot(dir, new Vector2(0.6f, -0.8f)) > 0.2f) k = 1f;
            }
            return k;
        });
        return s.Finish("Tree", 10);
    }

    static void Peasant(Vector3 at, float height)
    {
        var body = PeasantBody();
        var go = Card(body, height, at, Vector3.zero, new Vector2(0.5f, 0f));
        float k = height / body.height;
        var arm = PeasantArm();
        var shoulder = at + new Vector3(-(345 - body.width * 0.5f) * k, 505 * k, 0.03f);
        Card(arm, arm.height * k, shoulder, new Vector3(0, 0, -118f), new Vector2(150f / arm.width, 570f / arm.height));
    }

    static Texture2D PeasantBody()
    {
        var s = new Sheet(512, 960);
        var skin = Hex("#E6BE9B"); var tunic = Hex("#A0613A"); var hose = Hex("#5C4A3C"); var straw = Hex("#D7B862");
        var shoe = Hex("#3B2B20"); var team = Hex("#56739C"); var white = Hex("#F7F2E4"); var rosy = Hex("#D9897A");
        foreach (var x in new[] { 215f, 300f })
        {
            s.Fill(p => Box(p, new Vector2(x, 120), new Vector2(26, 95)), hose, p => 0.4f + (p.x - x + 26) / 52f * 0.3f, 90f, 5f);
            s.Fill(p => Ellipse(p, new Vector2(x + 18, 26), new Vector2(52, 22)), shoe, p => 0.55f, 0f, 5f);
        }
        var coat = new[] { new Vector2(120, 190), new Vector2(395, 190), new Vector2(345, 515), new Vector2(170, 515) };
        s.Fill(p => Poly(p, coat), tunic, p => 0.12f + 0.45f * (p.x - 120) / 275f, 60f, 6f);
        s.InkWhere(p => Poly(p, coat) + 6, p => Mathf.Abs(p.x - 258 - (p.y - 190) * 0.02f) < 2.2f ? 1f : 0f);
        s.Fill(p => Box(p, new Vector2(258, 330), new Vector2(122, 13)), straw, p => 0.3f, 0f, 4f);
        s.Fill(p => Box(p, new Vector2(215, 260), new Vector2(26, 26)), straw, p => 0.35f, 45f, 4f); // patch
        s.InkWhere(p => Box(p, new Vector2(215, 260), new Vector2(26, 26)) + 4, p => Mathf.Abs(((p.x + p.y) % 9f) - 4.5f) < 0.8f && (Mathf.Abs(p.x - 215) > 18 || Mathf.Abs(p.y - 260) > 18) ? 1f : 0f);
        // left arm hangs (the right one is its own pinned piece)
        s.Fill(p => Capsule(p, new Vector2(165, 490), new Vector2(128, 300), 27), tunic, p => 0.35f, 60f, 6f);
        s.Fill(p => Circle(p, new Vector2(124, 282), 29), skin, p => 0.3f, 40f, 6f);
        s.Fill(p => Ellipse(p, new Vector2(258, 520), new Vector2(110, 26)), team, p => 0.3f, 0f, 5f); // scarf
        // the big engraved head
        var hc = new Vector2(258, 690);
        s.Fill(p => Circle(p, hc, 160), skin, p => Mathf.Clamp01((p - new Vector2(200, 760)).magnitude / 160f - 0.45f) * 0.85f, 35f, 6.5f, 2.6f, 30f);
        foreach (var cx in new[] { 165f, 350f })
            s.Fill(p => Ellipse(p, new Vector2(cx, 640), new Vector2(34, 22)), rosy, p => 0.1f, 0f, 6f, 0f, 5f);
        foreach (var (cx, look) in new[] { (195f, 14f), (318f, -12f) }) // cross-eyed stare
        {
            s.Fill(p => Circle(p, new Vector2(cx, 730), 40), white, p => 0.05f, 0f, 6f, 3f, 10f);
            s.Fill(p => Circle(p, new Vector2(cx + look, 722), 15), Ink, p => 0f, 0f, 6f, 0f, 1f);
            s.Fill(p => Capsule(p, new Vector2(cx - 40, 785 + (cx < 258 ? -6 : 8)), new Vector2(cx + 38, 785 + (cx < 258 ? 10 : -6)), 9), Hex("#3A2A20"), p => 0.7f, 0f, 4f);
        }
        s.Fill(p => Ellipse(p, new Vector2(268, 650), new Vector2(46, 62)), Hex("#D99A82"), p => Mathf.Clamp01((p - new Vector2(250, 680)).magnitude / 60f) * 0.7f, 35f, 5f, 2.6f, 18f);
        foreach (var sx in new[] { -1f, 1f })
            s.Fill(p => Ellipse(p, new Vector2(258 + sx * 52, 590), new Vector2(58, 20)), Hex("#4A3426"), p => 0.6f, sx * 20f, 4f);
        s.Fill(p => Capsule(p, new Vector2(235, 560), new Vector2(290, 555), 6), Ink, p => 0f, 0f, 4f);
        // straw hat
        s.Fill(p => Mathf.Max(Ellipse(p, new Vector2(258, 838), new Vector2(118, 95)), 820 - p.y), straw, p => 0.15f + 0.35f * (p.x - 140) / 236f, 75f, 6f);
        s.Fill(p => Box(p, new Vector2(258, 836), new Vector2(116, 12)), team, p => 0.3f, 0f, 5f);
        s.Fill(p => Ellipse(p, new Vector2(258, 815), new Vector2(225, 30)), straw, p => 0.25f + 0.3f * (p.x - 33) / 450f, 75f, 6f);
        return s.Finish("Peasant", 8);
    }

    static Texture2D PeasantArm()
    {
        var s = new Sheet(560, 640);
        var tunic = Hex("#A0613A"); var skin = Hex("#E6BE9B"); var wood = Hex("#8A5E3A"); var steel = Hex("#A9AFB3"); var brass = Hex("#C9A24B");
        s.Fill(p => Capsule(p, new Vector2(150, 570), new Vector2(150, 330), 30), tunic, p => 0.25f + (p.x - 120) / 60f * 0.35f, 60f, 6f);
        s.Fill(p => Capsule(p, new Vector2(95, 300), new Vector2(520, 300), 13), wood, p => 0.35f, 0f, 5f);
        var head = new[] { new Vector2(470, 300), new Vector2(530, 250), new Vector2(555, 300), new Vector2(530, 380), new Vector2(470, 330) };
        s.Fill(p => Poly(p, head), steel, p => 0.2f + (p.y - 250) / 130f * 0.4f, -30f, 5f);
        s.Fill(p => Circle(p, new Vector2(150, 300), 38), skin, p => Mathf.Clamp01((p - new Vector2(135, 320)).magnitude / 38f) * 0.6f, 40f, 6f);
        // the brass split pin that holds the arm on
        s.Fill(p => Circle(p, new Vector2(150, 570), 15), brass, p => Mathf.Clamp01((p - new Vector2(145, 575)).magnitude / 15f) * 0.5f, 45f, 4f, 2.2f);
        s.InkWhere(p => Circle(p, new Vector2(150, 570), 12), p => Mathf.Abs(p.x - 150) < 1.5f ? 1f : 0f);
        return s.Finish("PeasantArm", 7);
    }

    static Texture2D Cloud()
    {
        var s = new Sheet(640, 320);
        var blobs = new[] { (new Vector2(320, 150), 110f), (new Vector2(190, 120), 85f), (new Vector2(450, 120), 90f), (new Vector2(100, 95), 60f), (new Vector2(545, 95), 62f), (new Vector2(260, 210), 70f), (new Vector2(390, 215), 75f) };
        s.Fill(p => { float d = 1e9f; foreach (var (c, r) in blobs) d = Mathf.Min(d, Circle(p, c, r)); return Mathf.Max(d, 50 - p.y); },
            Hex("#F2EEE2"), p => Mathf.Clamp01(1f - (p.y - 50) / 220f) * 0.55f, 5f, 6f, 2.4f, 22f);
        return s.Finish("Cloud", 7);
    }

    static Texture2D Sun()
    {
        var s = new Sheet(520, 520);
        var c = new Vector2(260, 260);
        var rays = new Vector2[32];
        for (int i = 0; i < 32; i++)
        {
            float a = i * Mathf.PI * 2f / 32f;
            float r = i % 2 == 0 ? 250f : 150f;
            rays[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * r;
        }
        s.Fill(p => Poly(p, rays), Hex("#E2B75A"), p => 0.2f, 0f, 6f);
        s.Fill(p => Circle(p, c, 140), Hex("#EFC769"), p => Mathf.Clamp01((p - new Vector2(220, 300)).magnitude / 140f - 0.3f) * 0.7f, 30f, 6f);
        // a sleepy face
        foreach (var sx in new[] { -1f, 1f })
            s.Fill(p => Mathf.Max(Ellipse(p, c + new Vector2(sx * 48, 30), new Vector2(30, 18)), c.y + 30 - p.y), Hex("#F7F2E4"), p => 0.1f, 0f, 6f, 3f);
        s.Fill(p => Mathf.Abs(Circle(p, c + new Vector2(0, 30), 70)) - 4 + Mathf.Max(0, p.y - (c.y - 10)), Ink, p => 0f, 0f, 6f, 0f);
        return s.Finish("Sun", 8);
    }

    static Texture2D Backdrop()
    {
        var s = new Sheet(1760, 800);
        // engraved sky: horizontal lines, denser towards the top, yellowed paper below
        s.Fill(p => -1f, Hex("#C5D3CA"), p => 0f, 0f, 9f, 0f, 0f);
        s.InkWhere(p => -1f, p =>
        {
            float k = Mathf.Clamp01((p.y - 380) / 420f);
            float t = Frac((p.y + Mathf.Sin(p.x * 0.01f) * 2f) / 8f);
            return t < 0.05f + k * 0.12f ? 0.3f : 0f;
        });
        s.TintWhere(p => -1f, p => Mathf.Clamp01(1f - (p.y - 150) / 450f) * 0.75f, Hex("#E7DCB9"));
        // far hills and the French castle on the horizon
        Func<Vector2, float> hills = p => p.y - (215 + 55 * Mathf.Sin(p.x * 0.004f + 1f) + 25 * Mathf.Sin(p.x * 0.011f));
        s.Fill(hills, Hex("#9DB083"), p => 0.05f + Noise(p * 0.01f) * 0.25f, 15f, 4f, 2f, 30f);
        var castle = new Vector2(1380, 250);
        foreach (var (dx, w, h) in new[] { (-90f, 34f, 160f), (90f, 34f, 160f), (0f, 120f, 110f), (-30f, 30f, 200f) })
        {
            var cx = castle.x + dx;
            s.Fill(p => Box(p, new Vector2(cx, castle.y + h / 2), new Vector2(w, h / 2)), Hex("#B4A691"), p => 0.15f + (p.x - cx + w) / (2 * w) * 0.35f, 90f, 4f, 2f, 8f);
            if (w < 40) s.Fill(p => Poly(p, new[] { new Vector2(cx - w - 6, castle.y + h), new Vector2(cx + w + 6, castle.y + h), new Vector2(cx, castle.y + h + 70) }), Hex("#B05C4C"), p => 0.35f, 60f, 5f);
        }
        s.Fill(p => Box(p, new Vector2(castle.x - 30, castle.y + 235), new Vector2(18, 10)), Hex("#B05C4C"), p => 0.2f, 0f, 5f);
        // near meadow band
        Func<Vector2, float> near = p => p.y - (120 + 30 * Mathf.Sin(p.x * 0.006f + 2f));
        s.Fill(near, Hex("#89A55E"), p => 0.05f + Noise(p * 0.02f) * 0.25f, -20f, 4f, 2f, 20f);
        var tex = s.Finish("Backdrop", 0);
        return tex;
    }

    static Texture2D Ground()
    {
        var s = new Sheet(1100, 700);
        s.Fill(p => -1f, Hex("#97AE68"), p => 0f, 0f, 9f, 0f, 0f);
        // grass strokes: one small tuft per cell
        s.InkWhere(p => -1f, p =>
        {
            int cx = Mathf.FloorToInt(p.x / 22f), cy = Mathf.FloorToInt(p.y / 18f);
            float h = Hash(cx, cy);
            if (h < 0.35f) return 0f;
            var o = new Vector2(cx * 22f + 4 + Hash(cy, cx) * 14f, cy * 18f + 3);
            float d = Mathf.Min(Capsule(p, o, o + new Vector2(-3, 11), 0.9f), Capsule(p, o + new Vector2(4, 0), o + new Vector2(7, 9), 0.9f));
            return d < 0 ? 0.45f : 0f;
        });
        // a worn path from the door to the front
        s.TintWhere(p => -1f, p => Mathf.Clamp01(1f - Mathf.Abs(p.x - 560 - (p.y - 350) * 0.35f + Mathf.Sin(p.y * 0.02f) * 25f) / 70f), Hex("#CDB98B"));
        return s.Finish("Ground", 0);
    }

    // ------------------------------------------------------------------ painter
    class Sheet
    {
        public readonly int w, h;
        readonly Color[] col;
        readonly float[] cov;
        public Sheet(int w, int h) { this.w = w; this.h = h; col = new Color[w * h]; cov = new float[w * h]; }

        // Ink outline, hatching whose density follows shade (0 = light, 1 = dark,
        // plus darkening towards the edge), over a pale hand-tinted wash.
        public void Fill(Func<Vector2, float> sdf, Color tint, Func<Vector2, float> shade, float angle, float spacing = 6f, float outline = 2.4f, float edge = 16f)
        {
            var d1 = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            var d2 = new Vector2(Mathf.Cos((angle + 72f) * Mathf.Deg2Rad), Mathf.Sin((angle + 72f) * Mathf.Deg2Rad));
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    float d = sdf(p);
                    if (d > 1f) continue;
                    float a = Mathf.Clamp01(0.5f - d);
                    float s = Mathf.Clamp01(shade(p) + (edge > 0 ? Mathf.Clamp01(1f + d / edge) * 0.3f : 0f));
                    float wob = Mathf.Sin(p.x * 0.043f + p.y * 0.029f) * 1.8f + Mathf.Sin(p.y * 0.11f) * 0.5f;
                    float ink = Line(Frac((Vector2.Dot(p, d1) + wob) / spacing), s * 0.62f, spacing);
                    if (s > 0.5f) ink = Mathf.Max(ink, Line(Frac((Vector2.Dot(p, d2) + wob) / spacing), (s - 0.5f) * 0.9f, spacing));
                    if (outline > 0f && -d < outline + 0.5f) ink = Mathf.Max(ink, Mathf.Clamp01(outline + 0.5f + d));
                    var c = tint * (0.93f + 0.07f * Noise(p * 0.35f));
                    c = Color.Lerp(c, Ink, ink * 0.92f);
                    int i = y * w + x;
                    col[i] = cov[i] > 0f ? Color.Lerp(col[i], c, a) : c;
                    cov[i] = Mathf.Max(cov[i], a);
                }
        }

        // extra ink lines (joints, planks, tiles) inside a shape
        public void InkWhere(Func<Vector2, float> mask, Func<Vector2, float> amount)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    if (mask(p) > 0f) continue;
                    float k = amount(p);
                    if (k <= 0f) continue;
                    int i = y * w + x;
                    col[i] = Color.Lerp(col[i], Ink, k * 0.9f);
                }
        }

        public void TintWhere(Func<Vector2, float> mask, Func<Vector2, float> amount, Color c)
        {
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    var p = new Vector2(x + 0.5f, y + 0.5f);
                    if (mask(p) > 0f) continue;
                    int i = y * w + x;
                    float k = Mathf.Clamp01(amount(p));
                    // keep the ink: tint the light parts only
                    float l = col[i].r * 0.3f + col[i].g * 0.59f + col[i].b * 0.11f;
                    col[i] = Color.Lerp(col[i], c * (0.93f + 0.07f * Noise(p * 0.35f)), k * Mathf.Clamp01(l * 1.6f - 0.3f));
                }
        }

        // White scissor-cut border of `border` px with a ragged edge, then a texture.
        public Texture2D Finish(string name, int border)
        {
            var dist = new float[w * h];
            for (int i = 0; i < dist.Length; i++) dist[i] = cov[i] > 0.5f ? 0f : 1e6f;
            const float D = 1.4142f;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x; float v = dist[i];
                    if (x > 0) v = Mathf.Min(v, dist[i - 1] + 1);
                    if (y > 0) { v = Mathf.Min(v, dist[i - w] + 1); if (x > 0) v = Mathf.Min(v, dist[i - w - 1] + D); if (x < w - 1) v = Mathf.Min(v, dist[i - w + 1] + D); }
                    dist[i] = v;
                }
            for (int y = h - 1; y >= 0; y--)
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x; float v = dist[i];
                    if (x < w - 1) v = Mathf.Min(v, dist[i + 1] + 1);
                    if (y < h - 1) { v = Mathf.Min(v, dist[i + w] + 1); if (x < w - 1) v = Mathf.Min(v, dist[i + w + 1] + D); if (x > 0) v = Mathf.Min(v, dist[i + w - 1] + D); }
                    dist[i] = v;
                }
            var px = new Color[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    var p = new Vector2(x, y);
                    float edgeAt = border + (Noise(p * 0.09f) - 0.5f) * border * 0.8f;
                    bool inPaper = border > 0 && dist[i] <= edgeAt;
                    var paper = Paper * (0.95f + 0.05f * Noise(p * 0.4f));
                    if (border > 0 && dist[i] > edgeAt - 1.5f && dist[i] <= edgeAt) paper = Color.Lerp(paper, Hex("#B9AC8E"), 0.6f); // the cut edge
                    Color c = cov[i] > 0f ? Color.Lerp(paper, col[i], cov[i]) : paper;
                    c.a = cov[i] > 0.5f || inPaper ? 1f : 0f;
                    px[i] = c;
                }
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true) { name = name, wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Trilinear, anisoLevel = 4 };
            tex.SetPixels(px);
            tex.Apply(true);
            return tex;
        }
    }

    static float Line(float t, float width, float spacing)
    {
        // a hatch line `width` of the period wide, about one pixel soft
        float dist = Mathf.Min(t, 1f - t) * spacing;
        return Mathf.Clamp01(width * spacing * 0.5f - dist + 0.5f);
    }

    static float Bricks(Vector2 p, float rowH, float brickW)
    {
        float row = Mathf.Floor(p.y / rowH);
        float yy = p.y - row * rowH;
        float xx = (p.x + (row % 2) * brickW * 0.5f) % brickW;
        return yy < 2.2f || xx < 2.2f ? 1f : 0f;
    }

    static float Tiles(Vector2 p, float y0, float rowH, float tileW)
    {
        float row = Mathf.Floor((p.y - y0) / rowH);
        float yy = p.y - y0 - row * rowH;
        float xx = ((p.x + (row % 2) * tileW * 0.5f) % tileW) - tileW * 0.5f;
        float arc = Mathf.Abs(new Vector2(xx, (yy - rowH * 0.15f) * 1.7f).magnitude - tileW * 0.5f);
        return (arc < 1.6f && yy < rowH * 0.6f) || yy < 1.6f ? 1f : 0f;
    }

    // ------------------------------------------------------------------ shapes (pixels)
    static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
    static float Ellipse(Vector2 p, Vector2 c, Vector2 r)
    {
        var q = new Vector2((p.x - c.x) / r.x, (p.y - c.y) / r.y);
        return (q.magnitude - 1f) * Mathf.Min(r.x, r.y);
    }
    static float Box(Vector2 p, Vector2 c, Vector2 half)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half;
        return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
    }
    static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 pa = p - a, ba = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / ba.sqrMagnitude);
        return (pa - ba * t).magnitude - r;
    }
    static float Poly(Vector2 p, Vector2[] v)
    {
        float d = Vector2.Dot(p - v[0], p - v[0]);
        float s = 1f;
        for (int i = 0, j = v.Length - 1; i < v.Length; j = i, i++)
        {
            Vector2 e = v[j] - v[i], w = p - v[i];
            Vector2 b = w - e * Mathf.Clamp01(Vector2.Dot(w, e) / Vector2.Dot(e, e));
            d = Mathf.Min(d, Vector2.Dot(b, b));
            bool c1 = p.y >= v[i].y, c2 = p.y < v[j].y, c3 = e.x * w.y > e.y * w.x;
            if ((c1 && c2 && c3) || (!c1 && !c2 && !c3)) s = -s;
        }
        return s * Mathf.Sqrt(d);
    }

    static float Frac(float x) => x - Mathf.Floor(x);
    static float Hash(int x, int y)
    {
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return (h ^ (h >> 16)) / (float)uint.MaxValue;
    }
    static float Noise(Vector2 p)
    {
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
        float fx = p.x - x, fy = p.y - y;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        return Mathf.Lerp(Mathf.Lerp(Hash(x, y), Hash(x + 1, y), fx), Mathf.Lerp(Hash(x, y + 1), Hash(x + 1, y + 1), fx), fy);
    }
    static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }

    // ------------------------------------------------------------------ render
    static string Shoot(Camera cam, string path, int w, int h)
    {
        var desc = new RenderTextureDescriptor(w, h, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 };
        var rt = new RenderTexture(desc);
        cam.targetTexture = rt;
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
        else cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false, false);
        tex.ReadPixels(new Rect(0, 0, w, h), 0, 0);
        RenderTexture.active = prev;
        var px = tex.GetPixels();
        for (int i = 0; i < px.Length; i++) { var c = px[i].linear; c.a = 1f; px[i] = c; } // read-back is gamma-encoded twice
        tex.SetPixels(px);
        tex.Apply();
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        cam.targetTexture = null;
        rt.Release();
        return "saved " + path;
    }
}
