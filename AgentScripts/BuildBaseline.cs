using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Builds the Lane Defense scene's visual baseline: environment, light, ambient,
// post-processing and cameras. Re-runnable: it rebuilds Assets/Scenes/Main.unity.
// Run: unity command script run --file AgentScripts/BuildBaseline.cs --entry BuildBaseline.All
public static class BuildBaseline
{
    public const string ScenePath = "Assets/Scenes/Main.unity";
    const string MatDir = "Assets/Art/Materials";

    public static string All()
    {
        EnsureFolder("Assets/Art");
        EnsureFolder(MatDir);

        // Fresh URP templates ship without TMP Essential Resources.
        if (AssetDatabase.LoadAssetAtPath<Object>("Assets/TextMesh Pro") == null)
            TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);

        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        // ---- Render pipeline asset: HDR on, shadows sized to the map ----
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) throw new System.Exception("URP is not the active pipeline.");
        urp.supportsHDR = true;
        urp.shadowDistance = 70f;
        EditorUtility.SetDirty(urp);

        // ---- Key light: warm sun from the south-west ----
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = Palette.SunWarm;
        sun.intensity = 1.2f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.85f;
        sunGo.transform.rotation = Quaternion.Euler(44f, 35f, 0f);
        RenderSettings.sun = sun;

        // ---- Ambient: trilight gradient keeps shadow sides alive ----
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Color.Lerp(Palette.SkyCool, Color.black, 0.35f);
        RenderSettings.ambientEquatorColor = Color.Lerp(Palette.Meadow, Palette.AllyLight, 0.4f) * 0.55f;
        RenderSettings.ambientGroundColor = Color.Lerp(Palette.Bark, Color.black, 0.5f);
        var sky = Mat("Skybox_Palette", Color.white, shader: Shader.Find("Skybox/Procedural"));
        sky.SetColor("_SkyTint", Palette.SkyCool);
        sky.SetColor("_GroundColor", Palette.Shadow);
        sky.SetFloat("_AtmosphereThickness", 0.7f);
        RenderSettings.skybox = sky;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Color.Lerp(Palette.SkyCool, Palette.AllyLight, 0.5f);
        RenderSettings.fogStartDistance = 45f;
        RenderSettings.fogEndDistance = 110f;

        // ---- Global post-processing volume ----
        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        vol.sharedProfile = BuildProfile();

        // ---- Cameras ----
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.Lerp(Palette.SkyCool, Palette.AllyLight, 0.3f);
        cam.fieldOfView = 40f;
        cam.farClipPlane = 250f;
        camGo.AddComponent<AudioListener>();
        var camData = camGo.AddComponent<UniversalAdditionalCameraData>();
        camData.renderPostProcessing = true;
        camData.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        camGo.AddComponent<CinemachineBrain>();
        camGo.transform.SetPositionAndRotation(new Vector3(0f, 34f, -40f), Quaternion.Euler(40f, 0f, 0f));

        var titleGo = new GameObject("TitleCam");
        var titleCam = titleGo.AddComponent<CinemachineCamera>();
        titleCam.Lens.FieldOfView = 40f;
        titleCam.Lens.FarClipPlane = 250f;
        titleCam.Priority = 20;
        titleGo.transform.SetPositionAndRotation(new Vector3(-4f, 46f, -31f), Quaternion.Euler(55f, 0f, 0f));

        // ---- Environment ----
        BuildEnvironment();

        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        return "baseline built: " + ScenePath;
    }

    static VolumeProfile BuildProfile()
    {
        const string path = "Assets/Settings/LaneDefenseVolume.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);

        var tone = profile.Add<Tonemapping>(true);
        tone.mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.4f);
        bloom.threshold.Override(1.1f);
        bloom.tint.Override(Palette.Gold);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.22f);
        vig.color.Override(Palette.Shadow);
        var ca = profile.Add<ColorAdjustments>(true);
        ca.saturation.Override(10f);
        ca.contrast.Override(6f);
        ca.postExposure.Override(0.15f);
        var wb = profile.Add<WhiteBalance>(true);
        wb.temperature.Override(6f);

        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        return profile;
    }

    static void BuildEnvironment()
    {
        var meadow = Mat("Meadow", Palette.Meadow, 0.05f);
        var meadowDark = Mat("MeadowDark", Palette.MeadowDark, 0.05f);
        var lane = Mat("Lane", Palette.Lane, 0.05f);
        var laneEdge = Mat("LaneEdge", Palette.LaneEdge, 0.05f);
        var stone = Mat("Stone", Palette.Stone, 0.2f);
        var foliage = Mat("Foliage", Palette.Foliage, 0.1f);
        var bark = Mat("Bark", Palette.Bark, 0.1f);

        var world = new GameObject("World").transform;
        world.gameObject.isStatic = true;

        // Ground keeps its collider: it is what right-clicks hit and what the NavMesh bakes on.
        Prim(PrimitiveType.Cube, "Ground", world, new Vector3(0, -0.5f, 0), new Vector3(104, 1, 44), Vector3.zero, meadow, keepCollider: true);

        // Lane strip with edge bands (visual only).
        Prim(PrimitiveType.Cube, "Lane", world, new Vector3(0, 0.01f, 0), new Vector3(86, 0.04f, 6.5f), Vector3.zero, lane);
        Prim(PrimitiveType.Cube, "LaneEdgeN", world, new Vector3(0, 0.015f, 3.45f), new Vector3(86, 0.04f, 0.5f), Vector3.zero, laneEdge);
        Prim(PrimitiveType.Cube, "LaneEdgeS", world, new Vector3(0, 0.015f, -3.45f), new Vector3(86, 0.04f, 0.5f), Vector3.zero, laneEdge);

        // Darker meadow patches break up the ground.
        var rng = new System.Random(7);
        for (int i = 0; i < 14; i++)
        {
            float x = Mathf.Lerp(-46, 46, (float)rng.NextDouble());
            float z = (rng.Next(2) == 0 ? 1 : -1) * Mathf.Lerp(6, 18, (float)rng.NextDouble());
            float s = Mathf.Lerp(4, 9, (float)rng.NextDouble());
            Prim(PrimitiveType.Cylinder, "Patch", world, new Vector3(x, 0.005f, z), new Vector3(s, 0.01f, s * 0.7f), new Vector3(0, (float)rng.NextDouble() * 180, 0), meadowDark);
        }

        // Border hedges frame the map and block the NavMesh at the edges.
        var border = new GameObject("Border").transform;
        border.SetParent(world, false);
        Prim(PrimitiveType.Cube, "HedgeN", border, new Vector3(0, 0.9f, 21.2f), new Vector3(104, 1.8f, 1.6f), Vector3.zero, foliage, keepCollider: true);
        Prim(PrimitiveType.Cube, "HedgeS", border, new Vector3(0, 0.9f, -21.2f), new Vector3(104, 1.8f, 1.6f), Vector3.zero, foliage, keepCollider: true);
        Prim(PrimitiveType.Cube, "HedgeW", border, new Vector3(-51.2f, 0.9f, 0), new Vector3(1.6f, 1.8f, 44), Vector3.zero, foliage, keepCollider: true);
        Prim(PrimitiveType.Cube, "HedgeE", border, new Vector3(51.2f, 0.9f, 0), new Vector3(1.6f, 1.8f, 44), Vector3.zero, foliage, keepCollider: true);

        // Trees and rocks: clustered near the border, a few in the meadows, never on the lane.
        var props = new GameObject("Props").transform;
        props.SetParent(world, false);
        for (int i = 0; i < 46; i++)
        {
            float x = Mathf.Lerp(-48, 48, (float)rng.NextDouble());
            float side = rng.Next(2) == 0 ? 1 : -1;
            float z = side * Mathf.Lerp(i < 30 ? 15.5f : 9.5f, 19.5f, (float)rng.NextDouble());
            if (Mathf.Abs(x) > 40 && Mathf.Abs(z) < 12) continue; // keep base and portal clear
            if (rng.Next(3) == 0) Rock(props, new Vector3(x, 0, z), stone, rng);
            else Tree(props, new Vector3(x, 0, z), foliage, bark, rng);
        }
    }

    static void Tree(Transform parent, Vector3 pos, Material leaf, Material bark, System.Random rng)
    {
        var t = new GameObject("Tree").transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localEulerAngles = new Vector3(0, (float)rng.NextDouble() * 360, (float)(rng.NextDouble() * 6 - 3));
        float s = Mathf.Lerp(0.8f, 1.35f, (float)rng.NextDouble());
        t.localScale = Vector3.one * s;
        var trunk = Prim(PrimitiveType.Cylinder, "Trunk", t, new Vector3(0, 0.9f, 0), new Vector3(0.45f, 0.9f, 0.45f), Vector3.zero, bark);
        trunk.AddComponent<BoxCollider>().size = new Vector3(1.2f, 2f, 1.2f);
        Prim(PrimitiveType.Sphere, "Crown", t, new Vector3(0, 2.4f, 0), new Vector3(2.2f, 1.9f, 2.2f), Vector3.zero, leaf);
        Prim(PrimitiveType.Sphere, "Crown2", t, new Vector3(0.35f, 3.25f, -0.15f), new Vector3(1.4f, 1.3f, 1.4f), new Vector3(0, 0, 8), leaf);
    }

    static void Rock(Transform parent, Vector3 pos, Material stone, System.Random rng)
    {
        float s = Mathf.Lerp(0.7f, 1.6f, (float)rng.NextDouble());
        var r = Prim(PrimitiveType.Cube, "Rock", parent, pos + new Vector3(0, 0.35f * s, 0), new Vector3(1.4f, 0.9f, 1.1f) * s,
            new Vector3((float)rng.NextDouble() * 20 - 10, (float)rng.NextDouble() * 360, (float)rng.NextDouble() * 20 - 10), stone);
        r.AddComponent<BoxCollider>();
    }

    // ---------- helpers (shared shape with the gameplay builder) ----------

    public static Material Mat(string name, Color c, float smooth = 0.15f, Color? emission = null, Shader shader = null)
    {
        EnsureFolder("Assets/Art");
        EnsureFolder(MatDir);
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            if (shader != null) m = new Material(shader);
            else
            {
                var baseMat = GraphicsSettings.currentRenderPipeline.defaultMaterial;
                if (baseMat == null) throw new System.Exception("URP default material is null");
                m = new Material(baseMat);
            }
            AssetDatabase.CreateAsset(m, path);
        }
        if (m.HasProperty("_BaseColor")) m.SetColor("_BaseColor", c);
        if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", smooth);
        if (emission.HasValue)
        {
            m.EnableKeyword("_EMISSION");
            m.SetColor("_EmissionColor", emission.Value);
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.RealtimeEmissive;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    public static GameObject Prim(PrimitiveType type, string name, Transform parent, Vector3 lp, Vector3 ls, Vector3 le, Material m, bool keepCollider = false)
    {
        var g = GameObject.CreatePrimitive(type);
        g.name = name;
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lp;
        g.transform.localScale = ls;
        g.transform.localEulerAngles = le;
        g.GetComponent<Renderer>().sharedMaterial = m;
        if (!keepCollider) Object.DestroyImmediate(g.GetComponent<Collider>());
        return g;
    }

    public static void EnsureFolder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int i = path.LastIndexOf('/');
        AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
    }
}
