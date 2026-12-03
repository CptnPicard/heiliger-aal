using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Style prototype "Spielzeug-Diorama": a Holzhütte with timber framing, a Bauer
// as a painted toy figure and a toy tree on a little game board. Built in a
// throwaway scene from custom meshes (rounded boxes, turned/lathe shapes),
// rendered to a PNG, then the main scene is reopened. Nothing is saved.
// Run: unity command script run --file AgentScripts/ToyPreview.cs --entry ToyPreview.Render -- <png path>
public static class ToyPreview
{
    static Shader lit;
    static System.Random rng;

    const int Layer = 31;
    static Transform root;
    static bool inPlay;

    // In Play mode the diorama is built far below the running game on its own
    // layer, lit by the game's sun (borrowed for the shot), then removed again.
    public static string Render(string outPath)
    {
        inPlay = EditorApplication.isPlaying;
        string back = EditorSceneManager.GetActiveScene().path;
        if (!inPlay && EditorSceneManager.GetActiveScene().isDirty) return "error: the open scene has unsaved changes";
        lit = Shader.Find("Universal Render Pipeline/Lit");
        rng = new System.Random(3);
        var urp = (UniversalRenderPipelineAsset)GraphicsSettings.currentRenderPipeline;
        float shadowDist = urp.shadowDistance;
        urp.shadowDistance = 30f;
        var amb = (RenderSettings.ambientMode, RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.fog);
        var sunL = RenderSettings.sun;
        var sunState = sunL ? (sunL.transform.rotation, sunL.color, sunL.intensity, sunL.shadowStrength) : default;

        if (!inPlay) EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        root = new GameObject("ToyPreview").transform;
        root.position = inPlay ? new Vector3(0f, -1000f, 0f) : Vector3.zero;
        var cam = Stage();
        Board();
        var house = Child("Holzhuette", new Vector3(-0.3f, 0.42f, -0.6f), -12f);
        House(house);
        var bauer = Child("Bauer", new Vector3(1.85f, 0.42f, 1.9f), 0f);
        bauer.localScale = Vector3.one * 1.45f;
        Peasant(bauer);
        Tree(new Vector3(-3.0f, 0.42f, 0.9f), 1.05f);
        Tree(new Vector3(2.7f, 0.42f, -1.9f), 0.85f);
        foreach (var t in root.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
        cam.cullingMask = 1 << Layer;

        string result = Shoot(cam, outPath, 1920, 1200);
        urp.shadowDistance = shadowDist;
        if (inPlay)
        {
            Object.DestroyImmediate(root.gameObject);
            (RenderSettings.ambientMode, RenderSettings.ambientSkyColor, RenderSettings.ambientEquatorColor, RenderSettings.ambientGroundColor, RenderSettings.fog) = amb;
            if (sunL) (sunL.transform.rotation, sunL.color, sunL.intensity, sunL.shadowStrength) = sunState;
        }
        else if (!string.IsNullOrEmpty(back)) EditorSceneManager.OpenScene(back);
        return result;
    }

    static Transform Child(string name, Vector3 local, float yaw)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, false);
        t.localPosition = local;
        t.localRotation = Quaternion.Euler(0, yaw, 0);
        return t;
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
        var sunGo = sun.gameObject;
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.93f, 0.82f);
        sun.intensity = 1.7f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.72f;
        sun.shadowBias = 0.02f;
        sun.shadowNormalBias = 0.2f;
        sunGo.transform.rotation = Quaternion.Euler(47f, 140f, 0f);
        RenderSettings.sun = sun;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = new Color(0.62f, 0.7f, 0.82f);
        RenderSettings.ambientEquatorColor = new Color(0.55f, 0.52f, 0.45f);
        RenderSettings.ambientGroundColor = new Color(0.3f, 0.24f, 0.18f);
        RenderSettings.fog = false;
        if (!inPlay) RenderSettings.skybox = null;

        // the table the board stands on
        var table = Part(null, "Table", RBox(new Vector3(60, 1, 60), 0.1f, 1), M(H("#B7A48C"), 0.25f), new Vector3(0, -0.5f, 0), Vector3.zero);
        table.GetComponent<MeshRenderer>().receiveShadows = true;

        var camGo = new GameObject("Cam");
        camGo.transform.SetParent(root, false);
        var cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.fieldOfView = 24f;
        cam.nearClipPlane = 0.3f;
        cam.farClipPlane = 200f;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = H("#B7A48C");
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        var focus = new Vector3(0.2f, 1.0f, 0.2f);
        camGo.transform.rotation = Quaternion.Euler(34f, 160f, 0f);
        camGo.transform.position = root.TransformPoint(focus) - camGo.transform.forward * 17f;

        var volGo = new GameObject("Volume");
        volGo.transform.SetParent(root, false);
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.priority = 100f;
        var p = ScriptableObject.CreateInstance<VolumeProfile>();
        p.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
        var ca = p.Add<ColorAdjustments>(true);
        ca.saturation.Override(12f);
        ca.contrast.Override(12f);
        ca.postExposure.Override(0.35f);
        var bloom = p.Add<Bloom>(true);
        bloom.intensity.Override(0.25f);
        bloom.threshold.Override(1.1f);
        var vig = p.Add<Vignette>(true);
        vig.intensity.Override(0.28f);
        vig.smoothness.Override(0.5f);
        var dof = p.Add<DepthOfField>(true); // miniature look: sharp board, blurred table
        dof.mode.Override(DepthOfFieldMode.Bokeh);
        dof.focusDistance.Override(17f);
        dof.focalLength.Override(95f);
        dof.aperture.Override(3.2f);
        p.Add<WhiteBalance>(true).temperature.Override(0f);
        vol.profile = p;
        return cam;
    }

    static void Board()
    {
        var wood = M(H("#8A5A36"), 0.4f);
        Part(null, "Board", Lathe(RoundedCyl(4.6f, 0.34f, 0.1f), 64), wood, Vector3.zero, Vector3.zero);
        Part(null, "BoardRim", Lathe(RoundedCyl(4.75f, 0.12f, 0.05f), 64), M(H("#6E4428"), 0.4f), new Vector3(0, 0.02f, 0), Vector3.zero);
        Part(null, "Grass", Lathe(Dome(4.35f, 0.12f, 0.06f), 64), M(H("#79B04A"), 0.15f), new Vector3(0, 0.33f, 0), Vector3.zero);
        // path of flat stepping stones to the door
        var stone = M(H("#B9B2A3"), 0.3f);
        for (int i = 0; i < 5; i++)
        {
            float t = i / 4f;
            var pos = Vector3.Lerp(new Vector3(-0.1f, 0.45f, 0.75f), new Vector3(0.9f, 0.45f, 3.4f), t) + new Vector3(R(-0.1f, 0.1f), 0, 0);
            Part(null, "Stone", Lathe(RoundedCyl(R(0.26f, 0.34f), 0.08f, 0.035f), 18), stone, pos, new Vector3(0, R(0, 90), 0), new Vector3(1f, 1f, R(0.75f, 0.95f)));
        }
        // flowers and toy bushes
        var petals = new[] { M(H("#F2E6F0")), M(H("#F7D74C")), M(H("#E98AA0")), M(H("#FFFFFF")) };
        for (int i = 0; i < 26; i++)
        {
            float a = R(0, Mathf.PI * 2), r = R(1.8f, 4.0f);
            var pos = new Vector3(Mathf.Cos(a) * r, 0.43f, Mathf.Sin(a) * r);
            if (pos.z > 0.3f && Mathf.Abs(pos.x - 0.4f) < 1.0f) continue;
            Part(null, "Stem", Lathe(RoundedCyl(0.025f, 0.16f, 0.01f), 6), M(H("#3F7F35")), pos, Vector3.zero);
            Part(null, "Bloom", Lathe(Sphere(0.07f), 10), petals[i % petals.Length], pos + Vector3.up * 0.18f, Vector3.zero, new Vector3(1, 0.65f, 1));
        }
        var bush = M(H("#4E8F3A"), 0.2f);
        var bushLight = M(H("#69A84A"), 0.2f);
        foreach (var c in new[] { new Vector3(-2.2f, 0.42f, 2.6f), new Vector3(3.4f, 0.42f, 0.6f), new Vector3(-1.6f, 0.42f, -3.2f) })
        {
            Part(null, "Bush", Lathe(Sphere(0.42f), 20), bush, c + new Vector3(0, 0.25f, 0), Vector3.zero, new Vector3(1.2f, 0.9f, 1f));
            Part(null, "Bush2", Lathe(Sphere(0.3f), 20), bushLight, c + new Vector3(0.38f, 0.2f, 0.12f), Vector3.zero, new Vector3(1f, 0.85f, 1f));
        }
        // a short picket fence along the front edge
        var picket = M(H("#F1E6CF"), 0.35f);
        for (int i = 0; i < 9; i++)
        {
            var pos = new Vector3(-3.2f + i * 0.42f, 0.42f, 2.9f + Mathf.Sin(i * 0.5f) * 0.12f);
            if (i >= 7) break;
            Part(null, "Picket", Lathe(Picket(0.07f, 0.62f), 4), picket, pos, new Vector3(0, 45f, 0));
        }
        Part(null, "Rail", RBox(new Vector3(2.75f, 0.08f, 0.06f), 0.03f), picket, new Vector3(-1.95f, 0.75f, 3.0f), new Vector3(0, -3f, 0));
        Part(null, "Rail2", RBox(new Vector3(2.75f, 0.08f, 0.06f), 0.03f), picket, new Vector3(-1.95f, 0.55f, 3.0f), new Vector3(0, -3f, 0));
    }

    // ------------------------------------------------------------------ Holzhütte
    static void House(Transform h)
    {
        var plaster = M(H("#F1E3C4"), 0.2f);
        var timber = M(H("#5B3A24"), 0.35f);
        var stoneA = M(H("#A8A39A"), 0.25f);
        var stoneB = M(H("#8F8A82"), 0.25f);
        var roofA = M(H("#3F78C4"), 0.45f);
        var roofB = M(H("#356AAF"), 0.45f);
        var roofC = M(H("#4A86D0"), 0.45f);
        var glass = M(H("#9FD3F0"), 0.85f);
        var shutter = M(H("#3E7F4E"), 0.4f);
        var door = M(H("#8C5A30"), 0.35f);
        var gold = M(H("#F2B634"), 0.7f);
        float W = 3.0f, D = 2.3f, wallH = 1.6f, baseH = 0.32f;

        // foundation: individual stones around the footprint
        for (int side = 0; side < 4; side++)
        {
            bool alongX = side % 2 == 0;
            float len = alongX ? W + 0.2f : D + 0.2f;
            float x = -len / 2;
            while (x < len / 2 - 0.05f)
            {
                float w = Mathf.Min(R(0.36f, 0.6f), len / 2 - x);
                var c = new Vector3(x + w / 2, baseH / 2, (side < 2 ? 1 : -1) * ((alongX ? D : W) / 2 + 0.02f));
                if (side == 1 || side == 3) c = new Vector3((side == 1 ? 1 : -1) * (W / 2 + 0.02f), baseH / 2, x + w / 2);
                if (side == 2) c.z = -(D / 2 + 0.02f);
                Part(h, "Stone", RBox(new Vector3(alongX ? w - 0.03f : 0.3f, baseH * R(0.85f, 1f), alongX ? 0.3f : w - 0.03f), 0.08f), rng.Next(2) == 0 ? stoneA : stoneB, c, Vector3.zero);
                x += w;
            }
        }
        // plaster walls and the timber frame
        float y0 = baseH, y1 = baseH + wallH;
        Part(h, "Walls", RBox(new Vector3(W - 0.08f, wallH, D - 0.08f), 0.05f), plaster, new Vector3(0, (y0 + y1) / 2, 0), Vector3.zero);
        foreach (var sx in new[] { -1f, 1f })
            foreach (var sz in new[] { -1f, 1f })
                Part(h, "Post", RBox(new Vector3(0.17f, wallH + 0.04f, 0.17f), 0.05f), timber, new Vector3(sx * (W / 2 - 0.06f), (y0 + y1) / 2, sz * (D / 2 - 0.06f)), Vector3.zero);
        foreach (var sz in new[] { -1f, 1f })
        {
            foreach (var y in new[] { y0 + 0.06f, y1 - 0.06f, y0 + wallH * 0.55f })
                Part(h, "BeamX", RBox(new Vector3(W, 0.13f, 0.14f), 0.045f), timber, new Vector3(0, y, sz * (D / 2 - 0.03f)), Vector3.zero);
            Part(h, "PostMid", RBox(new Vector3(0.14f, wallH, 0.14f), 0.045f), timber, new Vector3(-0.55f, (y0 + y1) / 2, sz * (D / 2 - 0.02f)), Vector3.zero);
        }
        foreach (var sx in new[] { -1f, 1f })
        {
            foreach (var y in new[] { y0 + 0.06f, y1 - 0.06f })
                Part(h, "BeamZ", RBox(new Vector3(0.14f, 0.13f, D), 0.045f), timber, new Vector3(sx * (W / 2 - 0.03f), y, 0), Vector3.zero);
            // diagonal braces on the gable sides
            foreach (var dz in new[] { -1f, 1f })
                Part(h, "Brace", RBox(new Vector3(0.12f, 0.95f, 0.12f), 0.04f), timber, new Vector3(sx * (W / 2 - 0.02f), y0 + wallH * 0.5f, dz * 0.55f), new Vector3(dz * 38f, 0, 0));
        }
        // front: door with knob and step, window with shutters and a flower box
        float fz = D / 2 + 0.01f;
        Part(h, "DoorFrame", RBox(new Vector3(0.82f, 1.22f, 0.1f), 0.04f), timber, new Vector3(0.45f, y0 + 0.6f, fz), Vector3.zero);
        Part(h, "Door", RBox(new Vector3(0.66f, 1.1f, 0.1f), 0.06f), door, new Vector3(0.45f, y0 + 0.56f, fz + 0.03f), Vector3.zero);
        for (int i = 0; i < 3; i++)
            Part(h, "Plank", RBox(new Vector3(0.02f, 1.0f, 0.02f), 0.01f), timber, new Vector3(0.28f + i * 0.17f, y0 + 0.56f, fz + 0.085f), Vector3.zero);
        Part(h, "Knob", Lathe(Sphere(0.05f), 12), gold, new Vector3(0.68f, y0 + 0.55f, fz + 0.11f), Vector3.zero);
        Part(h, "Step", RBox(new Vector3(0.9f, 0.12f, 0.4f), 0.05f), stoneA, new Vector3(0.45f, 0.06f, fz + 0.22f), Vector3.zero);
        Window(h, new Vector3(-0.85f, y0 + 0.95f, fz), timber, glass, shutter, true);
        Window(h, new Vector3(W / 2 + 0.01f, y0 + 0.95f, -0.25f), timber, glass, shutter, false);
        var flowers = new[] { M(H("#E94F6A")), M(H("#F7D74C")), M(H("#F2F0EA")) };
        Part(h, "FlowerBox", RBox(new Vector3(0.82f, 0.16f, 0.2f), 0.05f), door, new Vector3(-0.85f, y0 + 0.5f, fz + 0.1f), Vector3.zero);
        for (int i = 0; i < 6; i++)
            Part(h, "Flower", Lathe(Sphere(0.06f), 10), flowers[i % 3], new Vector3(-1.17f + i * 0.13f, y0 + 0.62f, fz + 0.1f + (i % 2) * 0.05f), Vector3.zero);

        // gable roof: two plates with rows of chunky shingles, a ridge beam
        float pitch = 36f, over = 0.28f;
        float half = D / 2 + over;
        float eaveY = y1 - 0.02f, ridgeY = eaveY + half * Mathf.Tan(pitch * Mathf.Deg2Rad);
        float slope = half / Mathf.Cos(pitch * Mathf.Deg2Rad);
        var roofMats = new[] { roofA, roofB, roofC };
        foreach (var s in new[] { 1f, -1f })
        {
            var plate = new GameObject("RoofSide").transform;
            plate.SetParent(h, false);
            plate.localPosition = new Vector3(0, (eaveY + ridgeY) / 2, s * half / 2);
            plate.localRotation = Quaternion.Euler(s * pitch, 0, 0);
            Part(plate, "Plate", RBox(new Vector3(W + 0.5f, 0.1f, slope), 0.04f), timber, Vector3.zero, Vector3.zero);
            int rows = 5;
            for (int r = 0; r < rows; r++)
            {
                float zz = s * (-slope / 2 + (r + 0.5f) * slope / rows);
                float off = (r % 2) * 0.2f;
                for (float x = -(W + 0.5f) / 2 + 0.2f - off; x < (W + 0.5f) / 2 - 0.1f; x += 0.4f)
                {
                    if (x < -(W + 0.5f) / 2 + 0.1f) continue;
                    Part(plate, "Shingle", RBox(new Vector3(0.38f, 0.08f, slope / rows + 0.08f), 0.035f), roofMats[rng.Next(3)],
                        new Vector3(x, 0.08f + (rows - r) * 0.012f, zz), new Vector3(s * -4f, 0, 0));
                }
            }
        }
        Part(h, "Ridge", Lathe(RoundedCyl(0.12f, W + 0.6f, 0.06f), 12), timber, new Vector3(-(W + 0.6f) / 2, ridgeY + 0.08f, 0), new Vector3(0, 0, -90));
        // plaster gables with a beam cross
        foreach (var sx in new[] { -1f, 1f })
        {
            var g = Part(h, "Gable", Extrude(new[] { new Vector2(-D / 2 + 0.05f, 0), new Vector2(D / 2 - 0.05f, 0), new Vector2(0, ridgeY - y1 - 0.02f) }, 0.12f), plaster,
                new Vector3(sx * (W / 2 - 0.08f), y1 - 0.02f, 0), new Vector3(0, 90, 0));
            Part(h, "GableBeam", RBox(new Vector3(0.12f, ridgeY - y1, 0.12f), 0.04f), timber, new Vector3(sx * (W / 2 - 0.01f), (y1 + ridgeY) / 2 - 0.05f, 0), Vector3.zero);
        }
        // chimney of stacked stones with a cap
        for (int i = 0; i < 6; i++)
            Part(h, "ChimneyStone", RBox(new Vector3(0.44f, 0.2f, 0.44f), 0.06f), i % 2 == 0 ? stoneA : stoneB, new Vector3(0.95f, ridgeY - 0.5f + i * 0.19f, -0.45f), new Vector3(0, i * 9f, 0));
        Part(h, "ChimneyCap", RBox(new Vector3(0.54f, 0.08f, 0.54f), 0.03f), timber, new Vector3(0.95f, ridgeY + 0.66f, -0.45f), Vector3.zero);
        // pennant on the ridge in the team colour
        Part(h, "Pole", Lathe(RoundedCyl(0.035f, 0.9f, 0.015f), 8), timber, new Vector3(-1.25f, ridgeY, 0), Vector3.zero);
        Part(h, "Pennant", Extrude(new[] { new Vector2(0, 0), new Vector2(0.55f, 0.13f), new Vector2(0, 0.28f) }, 0.04f), roofA, new Vector3(-1.25f, ridgeY + 0.6f, 0), Vector3.zero);
        Part(h, "PoleKnob", Lathe(Sphere(0.06f), 10), gold, new Vector3(-1.25f, ridgeY + 0.92f, 0), Vector3.zero);

        // wood pile and chopping block with an axe
        var log = M(H("#8A5A36"), 0.3f);
        var cut = M(H("#E8C690"), 0.3f);
        for (int i = 0; i < 6; i++)
        {
            int row = i < 3 ? 0 : i < 5 ? 1 : 2;
            float z = row == 0 ? -0.5f + i * 0.34f : row == 1 ? -0.33f + (i - 3) * 0.34f : -0.16f;
            var pos = new Vector3(-W / 2 - 0.42f, 0.17f + row * 0.29f, z);
            Part(h, "Log", Lathe(RoundedCyl(0.16f, 0.9f, 0.04f), 14), log, pos, new Vector3(0, 0, 90), null, new Vector3(0, -0.45f, 0));
            Part(h, "LogEnd", Lathe(RoundedCyl(0.13f, 0.02f, 0.008f), 14), cut, pos + new Vector3(0.46f, 0, 0), new Vector3(0, 0, -90));
        }
        Part(h, "Block", Lathe(RoundedCyl(0.28f, 0.36f, 0.05f), 16), log, new Vector3(-1.6f, 0f, 1.6f), Vector3.zero);
        Part(h, "BlockTop", Lathe(RoundedCyl(0.25f, 0.02f, 0.01f), 16), cut, new Vector3(-1.6f, 0.355f, 1.6f), Vector3.zero);
        Part(h, "AxeHandle", Lathe(RoundedCyl(0.035f, 0.7f, 0.02f), 8), timber, new Vector3(-1.62f, 0.3f, 1.6f), new Vector3(0, 0, -22f));
        Part(h, "AxeHead", RBox(new Vector3(0.28f, 0.2f, 0.06f), 0.04f), M(H("#9AA3AE"), 0.75f), new Vector3(-1.48f, 0.9f, 1.6f), new Vector3(0, 0, -22f));
        Blob(h, new Vector3(0, 0.01f, 0), new Vector2(W + 1.2f, D + 1.2f), 0.5f);
    }

    static void Window(Transform h, Vector3 at, Material timber, Material glass, Material shutter, bool front)
    {
        var rot = front ? Vector3.zero : new Vector3(0, 90, 0);
        var t = new GameObject("Window").transform;
        t.SetParent(h, false);
        t.localPosition = at;
        t.localEulerAngles = rot;
        Part(t, "Frame", RBox(new Vector3(0.66f, 0.6f, 0.1f), 0.04f), timber, Vector3.zero, Vector3.zero);
        Part(t, "Glass", RBox(new Vector3(0.5f, 0.45f, 0.1f), 0.02f), glass, new Vector3(0, 0, 0.02f), Vector3.zero);
        Part(t, "BarV", RBox(new Vector3(0.05f, 0.46f, 0.04f), 0.015f), timber, new Vector3(0, 0, 0.07f), Vector3.zero);
        Part(t, "BarH", RBox(new Vector3(0.5f, 0.05f, 0.04f), 0.015f), timber, new Vector3(0, 0, 0.07f), Vector3.zero);
        foreach (var s in new[] { -1f, 1f })
        {
            Part(t, "Shutter", RBox(new Vector3(0.3f, 0.62f, 0.06f), 0.04f), shutter, new Vector3(s * 0.5f, 0, 0.05f), new Vector3(0, s * 12f, 0));
            Part(t, "ShutterSlat", RBox(new Vector3(0.26f, 0.04f, 0.02f), 0.01f), timber, new Vector3(s * 0.5f, 0.1f, 0.09f), new Vector3(0, s * 12f, 0));
        }
    }

    // ------------------------------------------------------------------ Bauer
    static void Peasant(Transform b)
    {
        var skin = M(H("#F0C29A"), 0.45f);
        var cheek = M(H("#EE9C93"), 0.45f);
        var tunic = M(H("#A86A3A"), 0.4f);
        var trousers = M(H("#5E4A3A"), 0.4f);
        var straw = M(H("#E3C25F"), 0.35f);
        var team = M(H("#3E7CC9"), 0.5f);
        var white = M(H("#FFFFFF"), 0.9f);
        var black = M(H("#15151A"), 0.9f);
        var dark = M(H("#3B2A20"), 0.4f);
        var iron = M(H("#9AA3AE"), 0.75f);
        var wood = M(H("#7A4E2C"), 0.35f);

        // the round toy base in team colour, like a board game piece
        Part(b, "Base", Lathe(RoundedCyl(0.42f, 0.1f, 0.04f), 28), team, Vector3.zero, Vector3.zero);
        foreach (var lx in new[] { -0.11f, 0.11f })
        {
            Part(b, "Leg", Lathe(RoundedCyl(0.1f, 0.3f, 0.04f), 14), trousers, new Vector3(lx, 0.1f, 0), Vector3.zero);
            Part(b, "Shoe", Lathe(Sphere(0.11f), 14), dark, new Vector3(lx, 0.14f, 0.05f), Vector3.zero, new Vector3(1f, 0.6f, 1.35f));
        }
        // bell-shaped tunic, rope belt, scarf
        Part(b, "Tunic", Lathe(new[] { new Vector2(0f, 0.32f), new Vector2(0.33f, 0.32f), new Vector2(0.35f, 0.36f), new Vector2(0.3f, 0.6f), new Vector2(0.25f, 0.86f), new Vector2(0.2f, 0.96f), new Vector2(0.1f, 1.0f), new Vector2(0f, 1.0f) }, 24), tunic, Vector3.zero, Vector3.zero);
        Part(b, "Belt", Lathe(RoundedCyl(0.315f, 0.07f, 0.03f), 24), straw, new Vector3(0, 0.55f, 0), Vector3.zero);
        Part(b, "Patch", RBox(new Vector3(0.14f, 0.14f, 0.03f), 0.03f), straw, new Vector3(-0.12f, 0.75f, 0.24f), new Vector3(-10, 0, 14));
        Part(b, "Scarf", Lathe(RoundedCyl(0.22f, 0.08f, 0.035f), 20), team, new Vector3(0, 0.94f, 0), Vector3.zero);
        Part(b, "ScarfTail", RBox(new Vector3(0.1f, 0.22f, 0.04f), 0.03f), team, new Vector3(0.12f, 0.86f, 0.19f), new Vector3(10, 0, -18));
        // big head, bigger nose, googly eyes, grumpy brows
        Part(b, "Head", Lathe(Sphere(0.31f), 28), skin, new Vector3(0, 1.28f, 0.02f), Vector3.zero);
        Part(b, "Nose", Lathe(Sphere(0.11f), 16), cheek, new Vector3(0, 1.22f, 0.34f), Vector3.zero, new Vector3(1f, 1.15f, 1.05f));
        foreach (var sx in new[] { -1f, 1f })
        {
            Part(b, "Cheek", Lathe(Sphere(0.07f), 12), cheek, new Vector3(sx * 0.19f, 1.17f, 0.22f), Vector3.zero, new Vector3(1f, 0.7f, 0.5f));
            var eye = new Vector3(sx * 0.11f, 1.37f, 0.25f);
            Part(b, "Eye", Lathe(Sphere(0.095f), 16), white, eye, Vector3.zero, new Vector3(1f, 1f, 0.75f));
            Part(b, "Pupil", Lathe(Sphere(0.042f), 12), black, eye + new Vector3(sx * -0.02f, -0.035f, 0.07f), Vector3.zero);
            Part(b, "Brow", RBox(new Vector3(0.13f, 0.035f, 0.04f), 0.015f), dark, new Vector3(sx * 0.11f, 1.48f, 0.27f), new Vector3(0, 0, sx * -16f));
        }
        Part(b, "Mouth", RBox(new Vector3(0.12f, 0.025f, 0.03f), 0.012f), dark, new Vector3(0.02f, 1.09f, 0.29f), new Vector3(0, 0, -8f));
        // floppy straw hat with a team-coloured band
        var hat = new GameObject("Hat").transform;
        hat.SetParent(b, false);
        hat.localPosition = new Vector3(0, 1.52f, -0.01f);
        hat.localRotation = Quaternion.Euler(-8f, 0, 7f);
        Part(hat, "Brim", Lathe(new[] { new Vector2(0f, 0.02f), new Vector2(0.4f, -0.03f), new Vector2(0.45f, -0.06f), new Vector2(0.44f, -0.02f), new Vector2(0.2f, 0.04f), new Vector2(0f, 0.05f) }, 28), straw, Vector3.zero, Vector3.zero);
        Part(hat, "Crown", Lathe(Dome(0.22f, 0.2f, 0.06f), 24), straw, new Vector3(0, 0.02f, 0), Vector3.zero);
        Part(hat, "Band", Lathe(RoundedCyl(0.225f, 0.05f, 0.02f), 24), team, new Vector3(0, 0.03f, 0), Vector3.zero);
        // arms: one hangs, one shoulders the axe
        Part(b, "ArmL", Lathe(RoundedCyl(0.075f, 0.36f, 0.07f), 12), tunic, new Vector3(-0.3f, 0.6f, 0.02f), new Vector3(0, 0, -10f));
        Part(b, "HandL", Lathe(Sphere(0.08f), 12), skin, new Vector3(-0.34f, 0.58f, 0.03f), Vector3.zero);
        var arm = new GameObject("ArmR").transform;
        arm.SetParent(b, false);
        arm.localPosition = new Vector3(0.28f, 0.92f, 0.02f);
        arm.localRotation = Quaternion.Euler(-35f, 0, 25f);
        Part(arm, "Arm", Lathe(RoundedCyl(0.075f, 0.34f, 0.07f), 12), tunic, new Vector3(0, -0.34f, 0), Vector3.zero);
        Part(arm, "Hand", Lathe(Sphere(0.08f), 12), skin, new Vector3(0, -0.36f, 0.02f), Vector3.zero);
        Part(arm, "Handle", Lathe(RoundedCyl(0.035f, 0.85f, 0.02f), 8), wood, new Vector3(0, -0.36f, 0.02f), new Vector3(-17f, 0, 0), null, new Vector3(0, -0.25f, 0));
        Part(arm, "AxeHead", RBox(new Vector3(0.06f, 0.24f, 0.3f), 0.04f), iron, new Vector3(0, 0.16f, -0.18f), new Vector3(-17f, 0, 0), null, new Vector3(0, 0, -0.12f));
        Blob(b, new Vector3(0, 0.005f, 0), new Vector2(1.2f, 1.2f), 0.55f);
    }

    // ------------------------------------------------------------------ toy tree
    static void Tree(Vector3 at, float s)
    {
        var t = new GameObject("Tree").transform;
        t.SetParent(root, false);
        t.localPosition = at;
        t.localScale = Vector3.one * s;
        Part(t, "Trunk", Lathe(new[] { new Vector2(0, 0), new Vector2(0.24f, 0), new Vector2(0.17f, 0.15f), new Vector2(0.14f, 1.1f), new Vector2(0, 1.1f) }, 14), M(H("#7A4E2C"), 0.35f), Vector3.zero, Vector3.zero);
        var greens = new[] { M(H("#3F8A3C"), 0.3f), M(H("#4E9E45"), 0.3f), M(H("#63B24E"), 0.3f) };
        for (int i = 0; i < 3; i++)
        {
            float r = 1.05f - i * 0.25f, y = 0.85f + i * 0.62f;
            Part(t, "Crown", Lathe(new[] { new Vector2(0, 0), new Vector2(r * 0.75f, 0), new Vector2(r, 0.1f), new Vector2(r * 0.9f, 0.2f), new Vector2(r * 0.3f, 0.85f), new Vector2(0.06f, 0.96f), new Vector2(0, 0.97f) }, 22), greens[i], new Vector3(0, y, 0), new Vector3(0, i * 20f, 0));
        }
        Blob(t, new Vector3(0, 0.005f, 0), new Vector2(2.2f, 2.2f), 0.45f);
    }

    // ------------------------------------------------------------------ meshes
    static GameObject Part(Transform parent, string name, Mesh mesh, Material m, Vector3 pos, Vector3 euler, Vector3? scale = null, Vector3? pivotOffset = null)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent != null ? parent : root, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(euler);
        if (scale.HasValue) go.transform.localScale = scale.Value;
        if (pivotOffset.HasValue) go.transform.localPosition += go.transform.localRotation * pivotOffset.Value;
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.On;
        return go;
    }

    static Material M(Color c, float smooth = 0.3f)
    {
        var m = new Material(lit);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Smoothness", smooth);
        return m;
    }

    static Color H(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }
    static float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

    // A box with every edge rounded by r (smooth normals).
    static Mesh RBox(Vector3 size, float r, int s = 4)
    {
        Vector3 h = size * 0.5f;
        r = Mathf.Min(r, Mathf.Min(h.x, Mathf.Min(h.y, h.z)) * 0.98f);
        float[] Coords(float hh)
        {
            var l = new List<float>();
            for (int i = 0; i <= s; i++) l.Add(-(hh - r) - r * Mathf.Cos(i / (float)s * Mathf.PI * 0.5f));
            for (int i = s; i >= 0; i--) l.Add((hh - r) + r * Mathf.Cos(i / (float)s * Mathf.PI * 0.5f));
            return l.ToArray();
        }
        var cs = new[] { Coords(h.x), Coords(h.y), Coords(h.z) };
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var tris = new List<int>();
        for (int k = 0; k < 3; k++)
            foreach (var sign in new[] { -1f, 1f })
            {
                int u = (k + 1) % 3, v = (k + 2) % 3;
                int start = verts.Count, nu = cs[u].Length, nv = cs[v].Length;
                for (int j = 0; j < nv; j++)
                    for (int i = 0; i < nu; i++)
                    {
                        var p = Vector3.zero;
                        p[k] = sign * h[k]; p[u] = cs[u][i]; p[v] = cs[v][j];
                        var inner = new Vector3(Mathf.Clamp(p.x, -(h.x - r), h.x - r), Mathf.Clamp(p.y, -(h.y - r), h.y - r), Mathf.Clamp(p.z, -(h.z - r), h.z - r));
                        var n = (p - inner).normalized;
                        verts.Add(inner + n * r);
                        norms.Add(n);
                    }
                for (int j = 0; j < nv - 1; j++)
                    for (int i = 0; i < nu - 1; i++)
                    {
                        int a = start + j * nu + i;
                        Quad(tris, verts, norms, a, a + 1, a + nu + 1, a + nu);
                    }
            }
        return Build(verts, norms, tris);
    }

    // Surface of revolution around y from a (radius, height) profile, bottom to top.
    static Mesh Lathe(Vector2[] prof, int seg)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var tris = new List<int>();
        int n = prof.Length;
        for (int j = 0; j < n; j++)
        {
            Vector2 a = prof[Mathf.Max(0, j - 1)], b = prof[Mathf.Min(n - 1, j + 1)];
            Vector2 t = (b - a).normalized;
            Vector2 n2 = new Vector2(t.y, -t.x);
            if (prof[j].x < 1e-4f) n2 = new Vector2(0, j == 0 ? -1 : 1);
            for (int i = 0; i <= seg; i++)
            {
                float ang = i / (float)seg * Mathf.PI * 2f;
                float c = Mathf.Cos(ang), sn = Mathf.Sin(ang);
                verts.Add(new Vector3(prof[j].x * c, prof[j].y, prof[j].x * sn));
                norms.Add(new Vector3(n2.x * c, n2.y, n2.x * sn).normalized);
            }
        }
        for (int j = 0; j < n - 1; j++)
            for (int i = 0; i < seg; i++)
            {
                int a = j * (seg + 1) + i;
                Quad(tris, verts, norms, a, a + 1, a + seg + 2, a + seg + 1);
            }
        return Build(verts, norms, tris);
    }

    // Flat polygon (convex, in x/y) extruded along z, flat shaded.
    static Mesh Extrude(Vector2[] poly, float depth)
    {
        var verts = new List<Vector3>();
        var norms = new List<Vector3>();
        var tris = new List<int>();
        foreach (var z in new[] { -depth / 2, depth / 2 })
        {
            int st = verts.Count;
            var nn = new Vector3(0, 0, Mathf.Sign(z));
            foreach (var p in poly) { verts.Add(new Vector3(p.x, p.y, z)); norms.Add(nn); }
            for (int i = 1; i < poly.Length - 1; i++) Tri(tris, verts, norms, st, st + i, st + i + 1);
        }
        for (int i = 0; i < poly.Length; i++)
        {
            var a = poly[i]; var b = poly[(i + 1) % poly.Length];
            var e = (b - a).normalized;
            var c = Vector2.zero; foreach (var p in poly) c += p; c /= poly.Length;
            var nn = new Vector3(e.y, -e.x, 0);
            if (Vector2.Dot(new Vector2(nn.x, nn.y), (a + b) / 2 - c) < 0) nn = -nn;
            int st = verts.Count;
            verts.Add(new Vector3(a.x, a.y, -depth / 2)); verts.Add(new Vector3(b.x, b.y, -depth / 2));
            verts.Add(new Vector3(b.x, b.y, depth / 2)); verts.Add(new Vector3(a.x, a.y, depth / 2));
            for (int k = 0; k < 4; k++) norms.Add(nn);
            Quad(tris, verts, norms, st, st + 1, st + 2, st + 3);
        }
        return Build(verts, norms, tris);
    }

    static void Quad(List<int> t, List<Vector3> v, List<Vector3> n, int a, int b, int c, int d)
    {
        Tri(t, v, n, a, b, c);
        Tri(t, v, n, a, c, d);
    }

    // adds a triangle facing the way its vertex normals point
    static void Tri(List<int> t, List<Vector3> v, List<Vector3> n, int a, int b, int c)
    {
        var face = Vector3.Cross(v[b] - v[a], v[c] - v[a]);
        if (face.sqrMagnitude < 1e-12f) return;
        if (Vector3.Dot(face, n[a] + n[b] + n[c]) < 0) { t.Add(a); t.Add(c); t.Add(b); }
        else { t.Add(a); t.Add(b); t.Add(c); }
    }

    static Mesh Build(List<Vector3> v, List<Vector3> n, List<int> t)
    {
        var m = new Mesh { indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
        m.SetVertices(v);
        m.SetNormals(n);
        m.SetTriangles(t, 0);
        m.RecalculateBounds();
        return m;
    }

    static Vector2[] RoundedCyl(float r, float h, float bevel, int steps = 4)
    {
        bevel = Mathf.Min(bevel, r * 0.99f, h * 0.49f);
        var l = new List<Vector2> { new Vector2(0, 0) };
        for (int i = 0; i <= steps; i++) { float a = -Mathf.PI / 2 + i / (float)steps * Mathf.PI / 2; l.Add(new Vector2(r - bevel + Mathf.Cos(a) * bevel, bevel + Mathf.Sin(a) * bevel)); }
        for (int i = 0; i <= steps; i++) { float a = i / (float)steps * Mathf.PI / 2; l.Add(new Vector2(r - bevel + Mathf.Cos(a) * bevel, h - bevel + Mathf.Sin(a) * bevel)); }
        l.Add(new Vector2(0, h));
        return l.ToArray();
    }

    static Vector2[] Sphere(float r, int steps = 12)
    {
        var l = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++) { float a = -Mathf.PI / 2 + i / (float)steps * Mathf.PI; l[i] = new Vector2(Mathf.Cos(a) * r, Mathf.Sin(a) * r); }
        l[0].x = 0; l[steps].x = 0;
        return l;
    }

    // a flat-bottomed dome: rounded edge, gently curved top
    static Vector2[] Dome(float r, float h, float bevel)
    {
        var l = new List<Vector2> { new Vector2(0, 0), new Vector2(r - bevel, 0) };
        for (int i = 0; i <= 4; i++) { float a = -Mathf.PI / 2 + i / 4f * Mathf.PI / 2; l.Add(new Vector2(r - bevel + Mathf.Cos(a) * bevel, bevel + Mathf.Sin(a) * bevel)); }
        for (int i = 1; i <= 6; i++) { float t = i / 6f; l.Add(new Vector2(r * Mathf.Cos(t * Mathf.PI / 2), bevel + (h - bevel) * Mathf.Sin(t * Mathf.PI / 2))); }
        l[l.Count - 1] = new Vector2(0, h);
        return l.ToArray();
    }

    static Vector2[] Picket(float r, float h) => new[] { new Vector2(0, 0), new Vector2(r, 0), new Vector2(r, h * 0.85f), new Vector2(0, h) };

    // soft dark blob on the ground: contact shadow / ambient occlusion
    static Texture2D blobTex;
    static Material blobMat;
    static void Blob(Transform parent, Vector3 at, Vector2 size, float strength)
    {
        if (blobTex == null)
        {
            blobTex = new Texture2D(64, 64, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = new Vector2((x + 0.5f) / 32f - 1f, (y + 0.5f) / 32f - 1f).magnitude;
                    float a = Mathf.Clamp01(1f - d);
                    blobTex.SetPixel(x, y, new Color(0, 0, 0, a * a));
                }
            blobTex.Apply();
            blobMat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            blobMat.SetTexture("_BaseMap", blobTex);
            blobMat.SetFloat("_Surface", 1f);
            blobMat.SetFloat("_Blend", 0f);
            blobMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            blobMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            blobMat.SetFloat("_ZWrite", 0f);
            blobMat.SetOverrideTag("RenderType", "Transparent");
            blobMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            blobMat.renderQueue = (int)RenderQueue.Transparent;
        }
        var m = new Material(blobMat);
        m.SetColor("_BaseColor", new Color(0.15f, 0.1f, 0.05f, strength));
        var q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        Object.DestroyImmediate(q.GetComponent<Collider>());
        q.name = "Blob";
        q.transform.SetParent(parent, false);
        q.transform.localPosition = at;
        q.transform.localRotation = Quaternion.Euler(90, 0, 0);
        q.transform.localScale = new Vector3(size.x, size.y, 1);
        var r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = m;
        r.shadowCastingMode = ShadowCastingMode.Off;
    }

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
