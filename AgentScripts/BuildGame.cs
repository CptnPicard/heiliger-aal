using System.Collections.Generic;
using System.IO;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Builds the whole "Heiliger Aal" scene (Assets/Scenes/Main.unity) from code:
// light, post, cameras, meadow with winding path, dense forest, flowers, cloud
// shadows, both castles, 4 plots per side, 6 building and 6 unit templates
// (with dark inverted-hull outlines and team tinting), hero, effects, HUD, NavMesh.
// Re-runnable. Run: unity command script run --file AgentScripts/BuildGame.cs --entry BuildGame.All
public static class BuildGame
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string MatDir = "Assets/Art/Materials";
    const string MeshDir = "Assets/Art/Meshes";
    const int UnitLayer = 2; // "Ignore Raycast": never blocks clicks or the NavMesh bake

    static System.Random rng;
    static Mesh cone, cone6, pyramid, prism, flatQuad, torus;
    static Texture2D soft;
    static Material outlineMat;
    static readonly HashSet<Material> noHull = new HashSet<Material>();
    static readonly List<Renderer> teamParts = new List<Renderer>();
    static readonly List<Renderer> stoneParts = new List<Renderer>();

    // materials
    static Material meadow, meadowDark, meadowLight, lane, laneEdge, foliage, foliageLight, conifer, bark;
    static Material ally, enemy, allyLight, stoneCool, stoneWarm, stone, wood, hay, snow, pink, skin, hair, robe;
    static Material glass, iron, shadow, gold, goldGlow, eyeGlow, flower1, flower2, steel, water, plotStone, plotRim;
    static Material fxSoft, fxAdd, smokeMat, cloudMat, bloodMat, markerMat, rayMat;

    public static string All()
    {
        rng = new System.Random(11);
        EnsureFolder("Assets/Art");
        EnsureFolder(MatDir);
        EnsureFolder(MeshDir);
        EnsureFolder("Assets/Art/Textures");
        if (AssetDatabase.LoadAssetAtPath<Object>("Assets/TextMesh Pro") == null)
            TMPro.TMP_PackageResourceImporter.ImportResources(true, false, false);

        MakeAssets();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Lighting();
        var titleCam = Cameras();
        Environment();

        // ---------------------------------------------------------------- gameplay
        var gameplay = new GameObject("Gameplay").transform;
        var templates = new GameObject("Templates").transform;
        templates.SetParent(gameplay, false);
        templates.gameObject.SetActive(false);

        var playerCastle = BuildCastle(gameplay, Team.Ally, new Vector3(-44f, 0f, 0f));
        var enemyCastle = BuildCastle(gameplay, Team.Enemy, new Vector3(44f, 0f, 0f));

        var rabbit = RabbitTemplate(templates);
        var knight = KnightTemplate(templates);
        var rider = RiderTemplate(templates);
        var monk = MonkTemplate(templates);
        var catapult = CatapultTemplate(templates);
        var prophet = ProphetTemplate(templates);

        var defs = new[]
        {
            Def("Hasenbau", "Weiße Hasen", "Flink, flauschig und gemeingefährlich. Beißt in alles.", 60, 13f, Palette.Snow, BuildingTemplate(templates, "Hasenbau", Hasenbau, 300f), rabbit, 2),
            Def("Stall", "Steckenpferd-Reiter", "Reiter ohne Pferd. Schnell, und man hört sie von Weitem.", 80, 14f, Palette.Hay, BuildingTemplate(templates, "Stall", Stall, 340f), rider),
            Def("Ritterhalle", "Schwarze Ritter", "Sehr zäh. Gibt nie auf, auch nicht ohne Arme.", 100, 19f, Palette.StoneCool, BuildingTemplate(templates, "Ritterhalle", Ritterhalle, 380f), knight),
            Def("Kapelle", "Granatenmönche", "Zählen bis drei (ungefähr). Flächenschaden.", 120, 22f, Palette.Gold, BuildingTemplate(templates, "Kapelle", Kapelle, 340f), monk),
            Def("Werkstatt", "Katapulte", "Einzige echte Waffe gegen Türme. Manchmal fliegt eine Kuh.", 130, 24f, Palette.Wood, BuildingTemplate(templates, "Werkstatt", Werkstatt, 340f), catapult),
            Def("Sternenstall", "Propheten", "Predigt feindliche Truppen auf deine Seite.", 150, 28f, Palette.Flower2, BuildingTemplate(templates, "Sternenstall", Sternenstall, 300f), prophet),
        };

        var plots = new GameObject("Plots").transform;
        plots.SetParent(gameplay, false);
        var allyPlots = new List<Plot>();
        var enemyPlots = new List<Plot>();
        foreach (var x in new[] { 34.5f, 26.5f })
            foreach (var z in new[] { 8f, -8f })
            {
                allyPlots.Add(BuildPlot(plots, Team.Ally, new Vector3(-x, 0f, z)));
                enemyPlots.Add(BuildPlot(plots, Team.Enemy, new Vector3(x, 0f, z)));
            }

        // gold crystals removed: gold only for last hits
        // two defence towers per side, flanking the path in front of each castle
        foreach (var side in new[] { -1f, 1f })
            foreach (var dz in new[] { 4.8f, -4.8f })
            {
                float tx = 19f * side;
                BuildTower(gameplay, side < 0 ? Team.Ally : Team.Enemy, new Vector3(tx, 0f, LaneZ(tx) + dz));
            }
        var hero = HeroRig(gameplay);

        // ---- gameplay camera ----
        var gameCamGo = new GameObject("GameCam");
        gameCamGo.transform.rotation = Quaternion.Euler(54f, 0f, 0f);
        gameCamGo.transform.position = hero.transform.position + Quaternion.Euler(54f, 0f, 0f) * new Vector3(0, 0, -25f);
        var gameCam = gameCamGo.AddComponent<CinemachineCamera>();
        gameCam.Follow = hero.transform;
        gameCam.Lens.FieldOfView = 38f;
        gameCam.Lens.FarClipPlane = 250f;
        gameCam.Priority = 10;
        var composer = gameCamGo.AddComponent<CinemachinePositionComposer>();
        composer.CameraDistance = 25f;
        composer.Damping = new Vector3(0.5f, 0.5f, 0.5f);
        composer.TargetOffset = new Vector3(0f, 1f, 0f);
        gameCamGo.AddComponent<CinemachineImpulseListener>();

        var fx = Effects(templates);

        // ---- game: loop, AI, audio, HUD, input, cameras, save ----
        var game = new GameObject("Game");
        var loop = game.AddComponent<GameLoop>();
        loop.buildings = defs;
        loop.playerCastle = playerCastle;
        loop.enemyCastle = enemyCastle;
        loop.hero = hero;
        var ai = game.AddComponent<EnemyAI>();
        ai.plots = enemyPlots.ToArray();
        game.AddComponent<Sfx>();
        var hud = game.AddComponent<Hud>();
        hud.worldCamera = Camera.main;
        var input = game.AddComponent<InputRouter>();
        input.cam = Camera.main;
        input.hero = hero;
        input.clickMask = ~(1 << UnitLayer);
        var director = game.AddComponent<CameraDirector>();
        director.titleCam = titleCam;
        director.gameCam = gameCam;
        director.mapCenter = Vector3.zero;
        game.AddComponent<LiveProgress>();

        // ---- NavMesh ----
        var navGo = new GameObject("NavMesh");
        var surface = navGo.AddComponent<NavMeshSurface>();
        surface.collectObjects = CollectObjects.All;
        surface.useGeometry = NavMeshCollectGeometry.PhysicsColliders;
        surface.layerMask = ~(1 << UnitLayer);
        surface.BuildNavMesh();
        EnsureFolder("Assets/Scenes/Main");
        const string navPath = "Assets/Scenes/Main/NavMesh.asset";
        AssetDatabase.DeleteAsset(navPath);
        AssetDatabase.CreateAsset(surface.navMeshData, navPath);

        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();

        var tri = NavMesh.CalculateTriangulation();
        var p = new NavMeshPath();
        bool path = NavMesh.CalculatePath(new Vector3(37f, 0, 4f), new Vector3(-37f, 0, 0), NavMesh.AllAreas, p);
        int renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include).Length;
        return $"built {ScenePath}: navmesh verts={tri.vertices.Length} path={path}/{p.status} renderers={renderers}";
    }

    static BuildingDef Def(string name, string unit, string blurb, int cost, float interval, Color icon, Building b, Unit u, int perSpawn = 1) =>
        new BuildingDef { name = name, unitName = unit, blurb = blurb, cost = cost, spawnInterval = interval, iconColor = icon, template = b, unitTemplate = u, unitsPerSpawn = perSpawn };

    // ==================================================================== assets
    static void MakeAssets()
    {
        soft = SoftTexture();
        cone = SaveMesh(Cone(10, 0f, 0.5f), "Cone");
        cone6 = SaveMesh(Cone(6, 0f, 0.5f), "Cone6");
        pyramid = SaveMesh(Cone(4, 45f, 0.7071f), "Pyramid");
        prism = SaveMesh(Prism(), "Prism");
        flatQuad = SaveMesh(FlatQuad(), "FlatQuad");
        torus = SaveMesh(Torus(0.5f, 0.07f, 28, 8), "Torus");

        meadow = Mat("Meadow", Palette.Meadow, 0.05f);
        meadowDark = Mat("MeadowDark", Palette.MeadowDark, 0.05f);
        meadowLight = Mat("MeadowLight", Color.Lerp(Palette.Meadow, Palette.Hay, 0.18f), 0.05f);
        lane = Mat("Lane", Palette.Lane, 0.05f);
        laneEdge = Mat("LaneEdge", Palette.LaneEdge, 0.05f);
        foliage = Mat("Foliage", Palette.Foliage, 0.1f);
        foliageLight = Mat("FoliageLight", Color.Lerp(Palette.Foliage, Palette.Meadow, 0.45f), 0.1f);
        conifer = Mat("Conifer", Palette.Conifer, 0.1f);
        bark = Mat("Bark", Palette.Bark, 0.1f);
        ally = Mat("Ally", Palette.Ally, 0.25f);
        enemy = Mat("Enemy", Palette.Enemy, 0.25f);
        allyLight = Mat("AllyLight", Palette.AllyLight, 0.2f);
        stoneCool = Mat("StoneCool", Palette.StoneCool, 0.12f);
        stoneWarm = Mat("StoneWarm", Palette.StoneWarm, 0.12f);
        stone = Mat("Stone", Palette.Stone, 0.12f);
        wood = Mat("Wood", Palette.Wood, 0.1f);
        hay = Mat("Hay", Palette.Hay, 0.05f);
        snow = Mat("Snow", Palette.Snow, 0.2f);
        pink = Mat("Pink", Palette.Pink, 0.2f);
        skin = Mat("Skin", Palette.Skin, 0.2f);
        hair = Mat("Hair", Palette.Hair, 0.1f);
        robe = Mat("Robe", Palette.Robe, 0.08f);
        glass = Mat("Glass", Palette.Glass, 0.8f, emission: Palette.Glass * 0.6f);
        iron = Mat("Iron", Palette.Iron, 0.65f);
        steel = Mat("Steel", Color.Lerp(Palette.StoneCool, Palette.Snow, 0.4f), 0.8f);
        shadow = Mat("Shadow", Palette.Shadow, 0.2f);
        gold = Mat("Gold", Palette.Gold, 0.55f);
        goldGlow = Mat("GoldGlow", Palette.Gold, 0.6f, emission: Palette.Gold * 0.9f);
        eyeGlow = Mat("EyeGlow", Palette.Blood, 0.5f, emission: Palette.Enemy * 2.5f);
        flower1 = Mat("Flower1", Palette.Flower1, 0.2f);
        flower2 = Mat("Flower2", Palette.Flower2, 0.2f);
        water = Mat("Water", Palette.Glass, 0.9f);
        plotStone = Mat("PlotStone", Color.Lerp(Palette.Stone, Palette.Lane, 0.45f), 0.1f);
        plotRim = Mat("PlotRim", Palette.Gold, 0.4f, emission: Palette.Gold * 0.4f);

        var unlit = Shader.Find("Universal Render Pipeline/Unlit");
        outlineMat = Mat("Outline", Palette.Shadow, shader: unlit);
        outlineMat.SetFloat("_Cull", (float)CullMode.Front);
        EditorUtility.SetDirty(outlineMat);

        var sprite = Shader.Find("Sprites/Default");
        fxSoft = SpriteMat("FxSoft", Color.white, sprite);
        smokeMat = SpriteMat("FxSmoke", Color.white, sprite);
        cloudMat = SpriteMat("CloudShadow", Palette.WithAlpha(Palette.Shadow, 0.17f), sprite);
        bloodMat = SpriteMat("BloodSplat", Palette.WithAlpha(Palette.Blood, 0.85f), sprite);
        markerMat = SpriteMat("ClickMarker", Palette.WithAlpha(Palette.AllyLight, 0.9f), sprite);
        fxAdd = AdditiveMat("FxAdd", Color.white * 2.2f);
        rayMat = AdditiveMat("LightRay", Palette.WithAlpha(Palette.Gold, 0.35f));

        noHull.Clear();
        foreach (var m in new[] { glass, goldGlow, eyeGlow, water, fxSoft, smokeMat, cloudMat, bloodMat, markerMat, fxAdd, rayMat, plotRim, outlineMat })
            noHull.Add(m);
    }

    static Material SpriteMat(string name, Color c, Shader sprite)
    {
        var m = Mat(name, c, shader: sprite);
        m.color = c;
        m.mainTexture = soft;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Material AdditiveMat(string name, Color c)
    {
        var sh = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        var m = Mat(name, c, shader: sh);
        m.SetTexture("_BaseMap", soft);
        m.SetColor("_BaseColor", c);
        m.SetFloat("_Surface", 1f);
        m.SetFloat("_Blend", 2f);
        m.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        m.SetFloat("_DstBlend", (float)BlendMode.One);
        m.SetFloat("_ZWrite", 0f);
        m.SetOverrideTag("RenderType", "Transparent");
        m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        m.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(m);
        return m;
    }

    static Texture2D SoftTexture()
    {
        const string path = "Assets/Art/Textures/SoftCircle.png";
        if (!File.Exists(path))
        {
            var t = new Texture2D(64, 64, TextureFormat.RGBA32, false);
            for (int y = 0; y < 64; y++)
                for (int x = 0; x < 64; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(32, 32)) / 32f;
                    float a = Mathf.Clamp01(1f - d);
                    a = a * a * (3f - 2f * a);
                    t.SetPixel(x, y, new Color(1, 1, 1, a));
                }
            File.WriteAllBytes(path, t.EncodeToPNG());
            AssetDatabase.ImportAsset(path);
            var imp = (TextureImporter)AssetImporter.GetAtPath(path);
            imp.alphaIsTransparency = true;
            imp.wrapMode = TextureWrapMode.Clamp;
            imp.SaveAndReimport();
        }
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Mesh SaveMesh(Mesh m, string name)
    {
        string path = $"{MeshDir}/{name}.asset";
        AssetDatabase.DeleteAsset(path);
        m.name = name;
        AssetDatabase.CreateAsset(m, path);
        return m;
    }

    static void Tri(List<Vector3> v, Vector3 a, Vector3 b, Vector3 c, Vector3 inside)
    {
        Vector3 n = Vector3.Cross(b - a, c - a);
        if (Vector3.Dot(n, (a + b + c) / 3f - inside) < 0f) { var t = b; b = c; c = t; }
        v.Add(a); v.Add(b); v.Add(c);
    }

    static Mesh FromTris(List<Vector3> v)
    {
        var m = new Mesh();
        m.SetVertices(v);
        var idx = new int[v.Count];
        for (int i = 0; i < idx.Length; i++) idx[i] = i;
        m.SetTriangles(idx, 0);
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // base radius r at y=0, apex at y=1 (flat shaded)
    static Mesh Cone(int n, float startDeg, float r)
    {
        var v = new List<Vector3>();
        var apex = new Vector3(0, 1, 0);
        var inside = new Vector3(0, 0.3f, 0);
        for (int i = 0; i < n; i++)
        {
            float a0 = (startDeg + i * 360f / n) * Mathf.Deg2Rad, a1 = (startDeg + (i + 1) * 360f / n) * Mathf.Deg2Rad;
            var p0 = new Vector3(Mathf.Cos(a0) * r, 0, Mathf.Sin(a0) * r);
            var p1 = new Vector3(Mathf.Cos(a1) * r, 0, Mathf.Sin(a1) * r);
            Tri(v, apex, p0, p1, inside);
            Tri(v, Vector3.zero, p1, p0, inside);
        }
        return FromTris(v);
    }

    // gable roof: 1x1 footprint, ridge along z at y=1
    static Mesh Prism()
    {
        var v = new List<Vector3>();
        var inside = new Vector3(0, 0.35f, 0);
        Vector3 a = new(-0.5f, 0, -0.5f), b = new(-0.5f, 0, 0.5f), c = new(0.5f, 0, 0.5f), d = new(0.5f, 0, -0.5f);
        Vector3 r0 = new(0, 1, -0.5f), r1 = new(0, 1, 0.5f);
        Tri(v, a, b, r1, inside); Tri(v, a, r1, r0, inside);
        Tri(v, d, c, r1, inside); Tri(v, d, r1, r0, inside);
        Tri(v, a, d, r0, inside); Tri(v, b, c, r1, inside);
        Tri(v, a, b, c, inside); Tri(v, a, c, d, inside);
        return FromTris(v);
    }

    static Mesh FlatQuad()
    {
        var m = new Mesh();
        m.vertices = new[] { new Vector3(-0.5f, 0, -0.5f), new Vector3(-0.5f, 0, 0.5f), new Vector3(0.5f, 0, 0.5f), new Vector3(0.5f, 0, -0.5f) };
        m.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
        m.triangles = new[] { 0, 1, 2, 0, 2, 3 };
        m.RecalculateNormals();
        m.RecalculateBounds();
        return m;
    }

    // ring in the XZ plane
    static Mesh Torus(float R, float r, int seg, int side)
    {
        var verts = new List<Vector3>();
        var tris = new List<int>();
        for (int i = 0; i <= seg; i++)
        {
            float u = i * Mathf.PI * 2f / seg;
            var center = new Vector3(Mathf.Cos(u) * R, 0, Mathf.Sin(u) * R);
            for (int j = 0; j <= side; j++)
            {
                float w = j * Mathf.PI * 2f / side;
                verts.Add(center + (center.normalized * Mathf.Cos(w) + Vector3.up * Mathf.Sin(w)) * r);
            }
        }
        for (int i = 0; i < seg; i++)
            for (int j = 0; j < side; j++)
            {
                int a = i * (side + 1) + j, b = (i + 1) * (side + 1) + j, c = b + 1, d = a + 1;
                tris.AddRange(new[] { a, d, b, b, d, c });
            }
        var m = new Mesh();
        m.SetVertices(verts);
        m.SetTriangles(tris, 0);
        m.RecalculateNormals();
        // make sure the faces point outward
        var n = m.normals;
        if (Vector3.Dot(n[1], verts[1] - new Vector3(R, 0, 0)) < 0f)
        {
            for (int k = 0; k < tris.Count; k += 3) { int t = tris[k + 1]; tris[k + 1] = tris[k + 2]; tris[k + 2] = t; }
            m.SetTriangles(tris, 0);
            m.RecalculateNormals();
        }
        m.RecalculateBounds();
        return m;
    }

    // ==================================================================== light, post, cameras
    static void Lighting()
    {
        var urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
        if (urp == null) throw new System.Exception("URP is not the active pipeline.");
        urp.supportsHDR = true;
        urp.shadowDistance = 75f;
        EditorUtility.SetDirty(urp);

        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = Palette.SunWarm;
        sun.intensity = 1.25f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.8f;
        sunGo.transform.rotation = Quaternion.Euler(46f, 32f, 0f);
        RenderSettings.sun = sun;

        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = Color.Lerp(Palette.SkyCool, Color.black, 0.3f);
        RenderSettings.ambientEquatorColor = Color.Lerp(Palette.Meadow, Palette.AllyLight, 0.45f) * 0.6f;
        RenderSettings.ambientGroundColor = Color.Lerp(Palette.Bark, Color.black, 0.45f);
        var sky = Mat("Skybox_Palette", Color.white, shader: Shader.Find("Skybox/Procedural"));
        sky.SetColor("_SkyTint", Palette.SkyCool);
        sky.SetColor("_GroundColor", Palette.Shadow);
        sky.SetFloat("_AtmosphereThickness", 0.7f);
        RenderSettings.skybox = sky;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = Color.Lerp(Palette.SkyCool, Palette.AllyLight, 0.5f);
        RenderSettings.fogStartDistance = 50f;
        RenderSettings.fogEndDistance = 120f;

        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        const string path = "Assets/Settings/LaneDefenseVolume.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.ACES);
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.55f);
        bloom.threshold.Override(1.0f);
        bloom.scatter.Override(0.6f);
        bloom.tint.Override(Palette.SunWarm);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.24f);
        vig.color.Override(Palette.Shadow);
        var ca = profile.Add<ColorAdjustments>(true);
        ca.saturation.Override(14f);
        ca.contrast.Override(8f);
        ca.postExposure.Override(0.2f);
        profile.Add<WhiteBalance>(true).temperature.Override(6f);
        foreach (var c in profile.components) AssetDatabase.AddObjectToAsset(c, profile);
        EditorUtility.SetDirty(profile);
        vol.sharedProfile = profile;
    }

    static CinemachineCamera Cameras()
    {
        var camGo = new GameObject("Main Camera");
        camGo.tag = "MainCamera";
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = Color.Lerp(Palette.SkyCool, Palette.AllyLight, 0.3f);
        cam.fieldOfView = 40f;
        cam.farClipPlane = 250f;
        camGo.AddComponent<AudioListener>();
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = true;
        data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing;
        data.antialiasingQuality = AntialiasingQuality.High;
        camGo.AddComponent<CinemachineBrain>();
        camGo.transform.SetPositionAndRotation(new Vector3(0f, 52f, -44f), Quaternion.Euler(50f, 0f, 0f));

        var titleGo = new GameObject("TitleCam");
        var titleCam = titleGo.AddComponent<CinemachineCamera>();
        titleCam.Lens.FieldOfView = 40f;
        titleCam.Lens.FarClipPlane = 250f;
        titleCam.Priority = 20;
        titleGo.transform.SetPositionAndRotation(new Vector3(0f, 52f, -44f), Quaternion.Euler(50f, 0f, 0f));
        return titleCam;
    }

    // ==================================================================== world
    static float LaneZ(float x) => 1.6f * Mathf.Sin(x * 0.07f + 0.4f);
    static float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

    static void Environment()
    {
        var world = new GameObject("World").transform;

        // ground: what right-clicks hit and the NavMesh bakes on
        Prim(PrimitiveType.Cube, "Ground", world, new Vector3(0, -0.5f, 0), new Vector3(132, 1, 70), Vector3.zero, meadow, keepCollider: true);

        // invisible bounds keep everyone on the meadow
        foreach (var (pos, size) in new[] {
            (new Vector3(0, 1.5f, 15.8f), new Vector3(110, 3, 1)), (new Vector3(0, 1.5f, -15.8f), new Vector3(110, 3, 1)),
            (new Vector3(-51.5f, 1.5f, 0), new Vector3(1, 3, 34)), (new Vector3(51.5f, 1.5f, 0), new Vector3(1, 3, 34)) })
        {
            var b = new GameObject("Bound");
            b.transform.SetParent(world, false);
            b.transform.localPosition = pos;
            b.AddComponent<BoxCollider>().size = size;
        }

        // meadow patches
        for (int i = 0; i < 40; i++)
        {
            float x = R(-60, 60), z = R(-26, 26), s = R(3, 9);
            Prim(PrimitiveType.Cylinder, "Patch", world, new Vector3(x, 0.001f * (i % 3), z), new Vector3(s, 0.002f, s * R(0.5f, 0.9f)), new Vector3(0, R(0, 180), 0), i % 2 == 0 ? meadowDark : meadowLight);
        }

        // winding dirt path: overlapping discs, darker rim underneath
        var path = new GameObject("Path").transform;
        path.SetParent(world, false);
        for (float x = -46f; x <= 46f; x += 1.3f)
        {
            float z = LaneZ(x);
            Prim(PrimitiveType.Cylinder, "Edge", path, new Vector3(x, 0.006f, z), new Vector3(7.6f, 0.006f, 7.6f), Vector3.zero, laneEdge);
            Prim(PrimitiveType.Cylinder, "Dirt", path, new Vector3(x, 0.014f, z), new Vector3(6.4f, 0.006f, 6.4f), Vector3.zero, lane);
        }
        // pebbles along the path
        for (int i = 0; i < 160; i++)
        {
            float x = R(-46, 46), side = rng.Next(2) == 0 ? 1 : -1;
            float z = LaneZ(x) + side * R(2.6f, 4.2f);
            float s = R(0.15f, 0.4f);
            Prim(PrimitiveType.Sphere, "Pebble", path, new Vector3(x, 0.03f, z), new Vector3(s, s * 0.45f, s * R(0.7f, 1.1f)), new Vector3(0, R(0, 360), 0), rng.Next(3) == 0 ? stoneWarm : stoneCool);
        }

        // flowers and grass tufts in clusters, never on the path, plots or castles
        var deco = new GameObject("Flowers").transform;
        deco.SetParent(world, false);
        var petals = new[] { flower1, flower2, pink, snow };
        for (int c = 0; c < 70; c++)
        {
            float cx = R(-50, 50), cz = R(-15, 15);
            var petal = petals[rng.Next(petals.Length)];
            for (int i = 0; i < 9; i++)
            {
                float x = cx + R(-1.6f, 1.6f), z = cz + R(-1.6f, 1.6f);
                if (Blocked(x, z)) continue;
                if (rng.Next(3) == 0)
                {
                    float s = R(0.25f, 0.45f);
                    Mesh0(cone6, "Tuft", deco, new Vector3(x, 0, z), new Vector3(s, s * 1.8f, s), new Vector3(0, R(0, 60), R(-8, 8)), foliageLight);
                }
                else
                {
                    Prim(PrimitiveType.Cylinder, "Stem", deco, new Vector3(x, 0.12f, z), new Vector3(0.04f, 0.12f, 0.04f), Vector3.zero, foliage);
                    Prim(PrimitiveType.Sphere, "Bloom", deco, new Vector3(x, 0.27f, z), new Vector3(0.2f, 0.12f, 0.2f), Vector3.zero, petal);
                }
            }
        }

        // forest: dense mixed band north and south, and behind both castles
        var forest = new GameObject("Forest").transform;
        forest.SetParent(world, false);
        for (float x = -66; x <= 66; x += 2.5f)
            for (float zAbs = 17f; zAbs <= 34f; zAbs += 2.6f)
                foreach (var side in new[] { 1f, -1f })
                    Tree(forest, new Vector3(x + R(-1f, 1f), 0, side * (zAbs + R(-0.9f, 0.9f))), zAbs < 21f);
        for (float xAbs = 53f; xAbs <= 66f; xAbs += 2.6f)
            for (float z = -15f; z <= 15f; z += 2.6f)
                foreach (var side in new[] { 1f, -1f })
                    Tree(forest, new Vector3(side * (xAbs + R(-0.8f, 0.8f)), 0, z + R(-0.9f, 0.9f)), xAbs < 56f);
        // a few lone trees and bushes on the meadow
        foreach (var p in new[] { new Vector2(-14, 13.8f), new Vector2(-2, -14f), new Vector2(11, 14.2f), new Vector2(17, -13.6f), new Vector2(-24, -14.2f), new Vector2(4, 14.5f) })
            Tree(forest, new Vector3(p.x, 0, p.y), true);
        for (int i = 0; i < 30; i++)
        {
            float x = R(-48, 48), z = (rng.Next(2) == 0 ? 1 : -1) * R(12.5f, 15.5f);
            if (Blocked(x, z)) continue;
            var bush = new GameObject("Bush").transform;
            bush.SetParent(forest, false);
            bush.localPosition = new Vector3(x, 0, z);
            float s = R(0.7f, 1.2f);
            Prim(PrimitiveType.Sphere, "Leaves", bush, new Vector3(0, 0.4f * s, 0), new Vector3(1.4f, 1f, 1.2f) * s, Vector3.zero, foliageLight);
            Prim(PrimitiveType.Sphere, "Leaves2", bush, new Vector3(0.5f * s, 0.3f * s, 0.2f), new Vector3(0.9f, 0.75f, 0.9f) * s, Vector3.zero, foliage);
            Outline(bush.gameObject, 0.045f);
        }
        // rocks
        for (int i = 0; i < 14; i++)
        {
            float x = R(-48, 48), z = (rng.Next(2) == 0 ? 1 : -1) * R(11, 15);
            if (Blocked(x, z)) continue;
            float s = R(0.6f, 1.4f);
            var r = Prim(PrimitiveType.Sphere, "Rock", world, new Vector3(x, 0.2f * s, z), new Vector3(1.5f, 0.8f, 1.1f) * s, new Vector3(R(-10, 10), R(0, 360), R(-10, 10)), rng.Next(2) == 0 ? stoneCool : stoneWarm);
            Outline(r, 0.05f);
        }

        foreach (var t in world.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);

        // drifting cloud shadows
        var clouds = new GameObject("CloudShadows").transform;
        clouds.gameObject.AddComponent<CloudDrift>();
        for (int i = 0; i < 8; i++)
        {
            var c = Mesh0(flatQuad, "Cloud", clouds, new Vector3(R(-65, 65), 0.09f + i * 0.002f, R(-30, 30)), new Vector3(R(12, 22), 1, R(8, 13)), new Vector3(0, R(-20, 20), 0), cloudMat);
            c.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static bool Blocked(float x, float z)
    {
        if (Mathf.Abs(z - LaneZ(x)) < 4.6f) return true;
        if (Mathf.Abs(x) > 37f && Mathf.Abs(z) < 7.5f) return true;                 // castles
        if (Mathf.Abs(x) > 22.5f && Mathf.Abs(x) < 38.5f && Mathf.Abs(z) > 4.8f && Mathf.Abs(z) < 11.2f) return true; // plots
        return false;
    }

    static void Tree(Transform parent, Vector3 pos, bool outline)
    {
        var t = new GameObject("Tree").transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localEulerAngles = new Vector3(0, R(0, 360), R(-3, 3));
        float s = R(0.85f, 1.4f);
        t.localScale = Vector3.one * s;
        if (rng.Next(5) < 2)
        {
            // conifer: three stacked cones
            Prim(PrimitiveType.Cylinder, "Trunk", t, new Vector3(0, 0.5f, 0), new Vector3(0.35f, 0.5f, 0.35f), Vector3.zero, bark);
            Mesh0(cone, "Tier1", t, new Vector3(0, 0.8f, 0), new Vector3(2.6f, 2.2f, 2.6f), Vector3.zero, conifer);
            Mesh0(cone, "Tier2", t, new Vector3(0, 1.9f, 0), new Vector3(2.1f, 1.9f, 2.1f), new Vector3(0, 18, 0), conifer);
            Mesh0(cone, "Tier3", t, new Vector3(0, 2.9f, 0), new Vector3(1.5f, 1.7f, 1.5f), new Vector3(0, 36, 0), conifer);
        }
        else
        {
            var leaf = rng.Next(3) == 0 ? foliageLight : foliage;
            Prim(PrimitiveType.Cylinder, "Trunk", t, new Vector3(0, 0.9f, 0), new Vector3(0.42f, 0.9f, 0.42f), Vector3.zero, bark);
            Prim(PrimitiveType.Sphere, "Crown", t, new Vector3(0, 2.5f, 0), new Vector3(2.5f, 2.1f, 2.5f), Vector3.zero, leaf);
            Prim(PrimitiveType.Sphere, "Crown2", t, new Vector3(0.6f, 3.2f, -0.2f), new Vector3(1.6f, 1.4f, 1.6f), Vector3.zero, leaf);
            Prim(PrimitiveType.Sphere, "Crown3", t, new Vector3(-0.7f, 2.9f, 0.3f), new Vector3(1.4f, 1.2f, 1.4f), Vector3.zero, leaf);
        }
        if (outline) Outline(t.gameObject, 0.05f);
    }

    // ==================================================================== castles
    static Castle BuildCastle(Transform parent, Team team, Vector3 pos)
    {
        bool isAlly = team == Team.Ally;
        var roof = isAlly ? ally : enemy;
        var st = isAlly ? stoneCool : stoneWarm;
        var root = new GameObject(isAlly ? "PlayerCastle" : "EnemyCastle");
        root.transform.SetParent(parent, false);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0, isAlly ? 90f : -90f, 0); // gate (+z) faces the lane
        var v = new GameObject("Visual").transform;
        v.SetParent(root.transform, false);
        var banners = new List<Transform>();

        Prim(PrimitiveType.Cylinder, "Earth", v, new Vector3(0, 0.02f, 0), new Vector3(13.5f, 0.02f, 13.5f), Vector3.zero, laneEdge);
        Prim(PrimitiveType.Cube, "Yard", v, new Vector3(0, 0.08f, 0), new Vector3(8f, 0.1f, 8f), Vector3.zero, lane);

        // curtain walls with battlements
        void Wall(Vector3 c, Vector3 size)
        {
            Prim(PrimitiveType.Cube, "Wall", v, c, size, Vector3.zero, st);
            bool alongX = size.x > size.z;
            float len = alongX ? size.x : size.z;
            int n = Mathf.FloorToInt(len / 0.9f);
            for (int i = 0; i < n; i++)
            {
                if (i % 2 == 1) continue;
                float o = -len / 2f + 0.45f + i * 0.9f;
                var mp = c + (alongX ? new Vector3(o, size.y / 2f + 0.22f, 0) : new Vector3(0, size.y / 2f + 0.22f, o));
                Prim(PrimitiveType.Cube, "Merlon", v, mp, alongX ? new Vector3(0.5f, 0.45f, size.z) : new Vector3(size.x, 0.45f, 0.5f), Vector3.zero, st);
            }
        }
        Wall(new Vector3(0, 1.4f, -4.2f), new Vector3(8.4f, 2.8f, 0.9f));
        Wall(new Vector3(-4.2f, 1.4f, 0), new Vector3(0.9f, 2.8f, 8.4f));
        Wall(new Vector3(4.2f, 1.4f, 0), new Vector3(0.9f, 2.8f, 8.4f));
        Wall(new Vector3(-2.75f, 1.4f, 4.2f), new Vector3(2.9f, 2.8f, 0.9f));
        Wall(new Vector3(2.75f, 1.4f, 4.2f), new Vector3(2.9f, 2.8f, 0.9f));

        // corner towers with pointed roofs and pennants
        foreach (var cx in new[] { -4.2f, 4.2f })
            foreach (var cz in new[] { -4.2f, 4.2f })
            {
                var c = new Vector3(cx, 0, cz);
                Prim(PrimitiveType.Cylinder, "Tower", v, c + new Vector3(0, 2.3f, 0), new Vector3(2f, 2.3f, 2f), Vector3.zero, st);
                Prim(PrimitiveType.Cylinder, "TowerCap", v, c + new Vector3(0, 4.65f, 0), new Vector3(2.4f, 0.15f, 2.4f), Vector3.zero, st);
                Prim(PrimitiveType.Cube, "Window", v, c + new Vector3(0, 3.2f, 1.0f * Mathf.Sign(cz)), new Vector3(0.3f, 0.6f, 0.1f), Vector3.zero, shadow);
                Mesh0(cone, "Roof", v, c + new Vector3(0, 4.8f, 0), new Vector3(2.7f, 2.6f, 2.7f), Vector3.zero, roof);
                banners.Add(Pennant(v, c + new Vector3(0, 7.3f, 0), roof, 0.9f));
            }

        // gatehouse with portcullis and hanging banners
        foreach (var gx in new[] { -1.35f, 1.35f })
        {
            Prim(PrimitiveType.Cube, "GateTower", v, new Vector3(gx, 1.9f, 4.4f), new Vector3(1.2f, 3.8f, 1.5f), Vector3.zero, st);
            Prim(PrimitiveType.Cube, "GateMerlon", v, new Vector3(gx, 4.0f, 4.4f), new Vector3(1.3f, 0.4f, 1.6f), Vector3.zero, st);
            Prim(PrimitiveType.Cube, "Banner", v, new Vector3(gx, 2.4f, 5.18f), new Vector3(0.85f, 1.8f, 0.06f), Vector3.zero, roof);
            Eel(v, new Vector3(gx, 2.5f, 5.23f), 0.5f);
            // archer on the gatehouse
            Prim(PrimitiveType.Capsule, "Archer", v, new Vector3(gx, 4.6f, 4.3f), new Vector3(0.38f, 0.32f, 0.38f), Vector3.zero, roof);
            Prim(PrimitiveType.Sphere, "ArcherHead", v, new Vector3(gx, 5.08f, 4.3f), Vector3.one * 0.28f, Vector3.zero, skin);
            Prim(PrimitiveType.Cylinder, "ArcherHelm", v, new Vector3(gx, 5.2f, 4.3f), new Vector3(0.3f, 0.05f, 0.3f), Vector3.zero, steel);
            Prim(PrimitiveType.Cube, "Bow", v, new Vector3(gx + 0.15f, 4.7f, 4.55f), new Vector3(0.05f, 0.75f, 0.06f), new Vector3(0, 0, 10), wood);
        }
        Prim(PrimitiveType.Cube, "Lintel", v, new Vector3(0, 3.15f, 4.4f), new Vector3(1.6f, 1.1f, 1.4f), Vector3.zero, st);
        Prim(PrimitiveType.Cube, "GateDark", v, new Vector3(0, 1.3f, 4.35f), new Vector3(1.5f, 2.6f, 1.3f), Vector3.zero, shadow);
        for (int i = -2; i <= 2; i++)
            Prim(PrimitiveType.Cube, "Bar", v, new Vector3(i * 0.3f, 1.45f, 5.05f), new Vector3(0.07f, 2.4f, 0.07f), Vector3.zero, iron);
        for (int i = 0; i < 3; i++)
            Prim(PrimitiveType.Cube, "Rail", v, new Vector3(0, 0.7f + i * 0.75f, 5.05f), new Vector3(1.45f, 0.07f, 0.07f), Vector3.zero, iron);

        // keep with roof and big banner
        Prim(PrimitiveType.Cube, "Keep", v, new Vector3(0, 3.1f, -1.2f), new Vector3(3.6f, 6.2f, 3.6f), Vector3.zero, st);
        for (int i = 0; i < 4; i++)
        {
            float o = -1.35f + i * 0.9f;
            Prim(PrimitiveType.Cube, "KMerlon", v, new Vector3(o, 6.4f, 0.6f), new Vector3(0.5f, 0.45f, 0.4f), Vector3.zero, st);
            Prim(PrimitiveType.Cube, "KMerlon", v, new Vector3(o, 6.4f, -3.0f), new Vector3(0.5f, 0.45f, 0.4f), Vector3.zero, st);
        }
        Mesh0(pyramid, "KeepRoof", v, new Vector3(0, 6.2f, -1.2f), new Vector3(3.2f, 2.8f, 3.2f), Vector3.zero, roof);
        Prim(PrimitiveType.Cube, "KeepDoor", v, new Vector3(0, 0.9f, 0.62f), new Vector3(1.0f, 1.6f, 0.08f), Vector3.zero, wood);
        foreach (var wy in new[] { 2.9f, 4.6f })
            foreach (var wx in new[] { -0.8f, 0.8f })
                Prim(PrimitiveType.Cube, "KeepWindow", v, new Vector3(wx, wy, 0.62f), new Vector3(0.35f, 0.7f, 0.06f), Vector3.zero, glass);
        Prim(PrimitiveType.Cube, "KeepBanner", v, new Vector3(0, 4.0f, 0.65f), new Vector3(0.9f, 1.7f, 0.05f), Vector3.zero, roof);
        Eel(v, new Vector3(0, 4.1f, 0.7f), 0.55f);
        banners.Add(Pennant(v, new Vector3(0, 9.0f, -1.2f), roof, 1.3f));

        // courtyard well
        Prim(PrimitiveType.Cylinder, "Well", v, new Vector3(2.2f, 0.45f, 1.8f), new Vector3(1.1f, 0.4f, 1.1f), Vector3.zero, st);
        Prim(PrimitiveType.Cylinder, "WellWater", v, new Vector3(2.2f, 0.86f, 1.8f), new Vector3(0.85f, 0.02f, 0.85f), Vector3.zero, water);
        foreach (var o in new[] { -0.5f, 0.5f })
            Prim(PrimitiveType.Cube, "WellPost", v, new Vector3(2.2f + o, 1.2f, 1.8f), new Vector3(0.1f, 1.2f, 0.1f), Vector3.zero, wood);
        Mesh0(prism, "WellRoof", v, new Vector3(2.2f, 1.8f, 1.8f), new Vector3(1.4f, 0.6f, 0.9f), new Vector3(0, 90, 0), roof);
        // barrels and hay in the yard
        Prim(PrimitiveType.Cylinder, "Barrel", v, new Vector3(-2.6f, 0.5f, 2.6f), new Vector3(0.7f, 0.45f, 0.7f), Vector3.zero, wood);
        Prim(PrimitiveType.Cylinder, "Barrel", v, new Vector3(-2.0f, 0.5f, 3.2f), new Vector3(0.7f, 0.45f, 0.7f), Vector3.zero, wood);
        Prim(PrimitiveType.Cylinder, "Hay", v, new Vector3(-2.6f, 0.45f, -2.4f), new Vector3(0.9f, 0.6f, 0.9f), new Vector3(0, 0, 90), hay);

        Outline(v.gameObject, 0.07f);

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 1.5f, 0);
        col.size = new Vector3(9.4f, 3f, 9.4f);
        var h = root.AddComponent<Health>();
        h.team = team;
        h.max = 2200f;
        h.radius = 5.0f;
        h.isStructure = true;
        h.punchTarget = v;
        var dv = root.AddComponent<DamageVisuals>();
        dv.smoke = LoopFx(root.transform, "Smoke", new Vector3(0, 6.5f, -1.2f), Smoke());
        dv.fire = LoopFx(root.transform, "Fire", new Vector3(0, 5.5f, -1.2f), Fire());
        var castle = root.AddComponent<Castle>();
        castle.keep = v;
        castle.banners = banners.ToArray();
        var posts = new List<Transform>();
        foreach (var px in new[] { -1.35f, 1.35f })
        {
            var post = new GameObject("ArcherPost").transform;
            post.SetParent(root.transform, false);
            post.localPosition = new Vector3(px, 4.9f, 4.6f);
            posts.Add(post);
        }
        castle.archerPosts = posts.ToArray();
        return castle;
    }

    // ==================================================================== towers
    static Tower BuildTower(Transform parent, Team team, Vector3 pos)
    {
        bool isAlly = team == Team.Ally;
        var roof = isAlly ? ally : enemy;
        var st = isAlly ? stoneCool : stoneWarm;
        var root = new GameObject(isAlly ? "EnglishTower" : "FrenchTower");
        root.transform.SetParent(parent, false);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0, -Mathf.Sign(pos.z - LaneZ(pos.x)))); // faces the path
        var v = new GameObject("Visual").transform;
        v.SetParent(root.transform, false);
        var banners = new List<Transform>();

        Prim(PrimitiveType.Cylinder, "Earth", v, new Vector3(0, 0.02f, 0), new Vector3(4.2f, 0.02f, 4.2f), Vector3.zero, laneEdge);
        Prim(PrimitiveType.Cylinder, "Plinth", v, new Vector3(0, 0.45f, 0), new Vector3(3.3f, 0.45f, 3.3f), Vector3.zero, st);
        Prim(PrimitiveType.Cylinder, "Shaft", v, new Vector3(0, 3.2f, 0), new Vector3(2.5f, 2.6f, 2.5f), Vector3.zero, st);
        Prim(PrimitiveType.Cylinder, "Band", v, new Vector3(0, 2.2f, 0), new Vector3(2.62f, 0.12f, 2.62f), Vector3.zero, shadow);
        Prim(PrimitiveType.Cylinder, "Gallery", v, new Vector3(0, 6.0f, 0), new Vector3(3.2f, 0.25f, 3.2f), Vector3.zero, st);
        for (int i = 0; i < 10; i++)
        {
            float a = i * Mathf.PI * 2f / 10f;
            Prim(PrimitiveType.Cube, "Merlon", v, new Vector3(Mathf.Cos(a) * 1.45f, 6.55f, Mathf.Sin(a) * 1.45f), new Vector3(0.5f, 0.7f, 0.35f), new Vector3(0, -a * Mathf.Rad2Deg + 90f, 0), st);
        }
        // arrow slits and door toward the path
        foreach (var y in new[] { 3.0f, 4.6f })
            Prim(PrimitiveType.Cube, "Slit", v, new Vector3(0, y, 1.24f), new Vector3(0.18f, 0.7f, 0.08f), Vector3.zero, shadow);
        Prim(PrimitiveType.Cube, "Door", v, new Vector3(0, 1.4f, 1.22f), new Vector3(0.8f, 1.3f, 0.1f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Banner", v, new Vector3(0.75f, 4.1f, 1.08f), new Vector3(0.6f, 1.4f, 0.05f), new Vector3(0, 30f, 0), roof);
        Prim(PrimitiveType.Cube, "Banner", v, new Vector3(-0.75f, 4.1f, 1.08f), new Vector3(0.6f, 1.4f, 0.05f), new Vector3(0, -30f, 0), roof);
        // crossbowman on top under a pointed roof on four posts
        Prim(PrimitiveType.Capsule, "Guard", v, new Vector3(0, 6.75f, 0.3f), new Vector3(0.45f, 0.4f, 0.45f), Vector3.zero, roof);
        Prim(PrimitiveType.Sphere, "GuardHead", v, new Vector3(0, 7.35f, 0.3f), Vector3.one * 0.34f, Vector3.zero, skin);
        Prim(PrimitiveType.Cylinder, "GuardHelm", v, new Vector3(0, 7.5f, 0.3f), new Vector3(0.38f, 0.06f, 0.38f), Vector3.zero, steel);
        Prim(PrimitiveType.Cube, "Crossbow", v, new Vector3(0, 7.0f, 0.75f), new Vector3(0.9f, 0.08f, 0.12f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Stock", v, new Vector3(0, 7.0f, 0.6f), new Vector3(0.1f, 0.1f, 0.6f), Vector3.zero, wood);
        foreach (var px in new[] { -1.05f, 1.05f })
            foreach (var pz in new[] { -1.05f, 1.05f })
                Prim(PrimitiveType.Cube, "Post", v, new Vector3(px, 7.4f, pz), new Vector3(0.14f, 1.6f, 0.14f), Vector3.zero, wood);
        Mesh0(cone, "Roof", v, new Vector3(0, 8.15f, 0), new Vector3(3.4f, 2.6f, 3.4f), Vector3.zero, roof);
        banners.Add(Pennant(v, new Vector3(0, 11.3f, 0), roof, 1.0f));
        Outline(v.gameObject, 0.07f);
        v.localScale = Vector3.one * 0.7f; // keep it below the camera's sightline over the path

        var obstacle = root.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Capsule;
        obstacle.center = new Vector3(0, 1.5f, 0);
        obstacle.radius = 1.7f;
        obstacle.height = 3f;
        obstacle.carving = true;
        var h = root.AddComponent<Health>();
        h.team = team;
        h.max = 1400f;
        h.radius = 1.7f;
        h.isStructure = true;
        h.nonSiegeFactor = 0.08f;
        h.punchTarget = v;
        var dv = root.AddComponent<DamageVisuals>();
        dv.smoke = LoopFx(root.transform, "Smoke", new Vector3(0, 4.8f, 0), Smoke());
        dv.fire = LoopFx(root.transform, "Fire", new Vector3(0, 4.2f, 0), Fire());
        var fire = new GameObject("FirePoint").transform;
        fire.SetParent(root.transform, false);
        fire.localPosition = new Vector3(0, 4.9f, 0.65f);
        var tower = root.AddComponent<Tower>();
        tower.firePoint = fire;
        tower.visual = v;
        tower.banners = banners.ToArray();
        SetLayer(root, UnitLayer);
        return tower;
    }

    // golden eel emblem: the Holy Eel
    static void Eel(Transform parent, Vector3 at, float size)
    {
        for (int i = 0; i < 7; i++)
        {
            float t = i / 6f;
            var p = at + new Vector3(Mathf.Sin(t * Mathf.PI * 2f) * 0.22f * size, (0.5f - t) * 1.3f * size, 0);
            float s = Mathf.Lerp(0.26f, 0.1f, t) * size;
            Prim(PrimitiveType.Sphere, "Eel", parent, p, new Vector3(s, s, s * 0.4f), Vector3.zero, gold);
        }
    }

    // pole + waving flag; returns the flag pivot
    static Transform Pennant(Transform parent, Vector3 top, Material cloth, float size)
    {
        Prim(PrimitiveType.Cylinder, "Pole", parent, top - new Vector3(0, 0.8f * size, 0), new Vector3(0.07f, 0.8f * size, 0.07f), Vector3.zero, wood);
        Prim(PrimitiveType.Sphere, "Knob", parent, top + new Vector3(0, 0.02f, 0), Vector3.one * 0.14f, Vector3.zero, gold);
        var pivot = new GameObject("Flag").transform;
        pivot.SetParent(parent, false);
        pivot.localPosition = top - new Vector3(0, 0.35f * size, 0);
        Prim(PrimitiveType.Cube, "Cloth", pivot, new Vector3(0.5f * size, 0, 0), new Vector3(1f * size, 0.55f * size, 0.04f), Vector3.zero, cloth);
        return pivot;
    }

    // ==================================================================== plots
    static Plot BuildPlot(Transform parent, Team team, Vector3 pos)
    {
        var go = new GameObject((team == Team.Ally ? "AllyPlot" : "EnemyPlot"));
        go.transform.SetParent(parent, false);
        go.transform.position = pos;
        go.transform.rotation = Quaternion.LookRotation(new Vector3(0, 0, -Mathf.Sign(pos.z))); // faces the path
        var t = go.transform;
        Prim(PrimitiveType.Cube, "Slab", t, new Vector3(0, 0.12f, 0), new Vector3(4.8f, 0.24f, 4.8f), Vector3.zero, plotStone);
        var rim = Prim(PrimitiveType.Cube, "Rim", t, new Vector3(0, 0.06f, 0), new Vector3(5.4f, 0.12f, 5.4f), Vector3.zero, plotRim);
        var cloth = team == Team.Ally ? ally : enemy;
        foreach (var cx in new[] { -2.4f, 2.4f })
            foreach (var cz in new[] { -2.4f, 2.4f })
            {
                Prim(PrimitiveType.Cube, "Stake", t, new Vector3(cx, 0.55f, cz), new Vector3(0.14f, 0.9f, 0.14f), Vector3.zero, wood);
                Prim(PrimitiveType.Cube, "Ribbon", t, new Vector3(cx, 0.85f, cz), new Vector3(0.18f, 0.18f, 0.18f), Vector3.zero, cloth);
            }
        // rubble shown once the building is destroyed
        var rubble = new GameObject("Rubble").transform;
        rubble.SetParent(t, false);
        for (int i = 0; i < 10; i++)
        {
            float s = R(0.4f, 1.0f);
            Prim(PrimitiveType.Cube, "Stone", rubble, new Vector3(R(-1.8f, 1.8f), 0.3f + s * 0.2f, R(-1.8f, 1.8f)), new Vector3(s, s * 0.6f, s * 0.8f), new Vector3(R(-25, 25), R(0, 360), R(-25, 25)), rng.Next(2) == 0 ? stoneCool : stoneWarm);
        }
        for (int i = 0; i < 4; i++)
            Prim(PrimitiveType.Cube, "Beam", rubble, new Vector3(R(-1.5f, 1.5f), 0.4f, R(-1.5f, 1.5f)), new Vector3(0.22f, 0.22f, R(1.6f, 2.6f)), new Vector3(R(-15, 15), R(0, 180), 0), shadow);
        Outline(go, 0.05f);
        rubble.gameObject.SetActive(false);

        var col = go.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 0.12f, 0);
        col.size = new Vector3(4.8f, 0.24f, 4.8f);
        var plot = go.AddComponent<Plot>();
        plot.team = team;
        plot.rim = rim.GetComponent<Renderer>();
        plot.rubble = rubble.gameObject;
        return plot;
    }

    // ==================================================================== buildings
    static Building BuildingTemplate(Transform templates, string name, System.Action<Transform> visual, float hp)
    {
        teamParts.Clear();
        stoneParts.Clear();
        var go = new GameObject(name);
        go.transform.SetParent(templates, false);
        var v = new GameObject("Visual").transform;
        v.SetParent(go.transform, false);
        visual(v);
        Outline(v.gameObject, 0.06f);

        var door = new GameObject("Door").transform;
        door.SetParent(go.transform, false);
        door.localPosition = new Vector3(0, 0, 3.1f);

        var obstacle = go.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0, 1.5f, 0);
        obstacle.size = new Vector3(4.4f, 3f, 4.4f);
        obstacle.carving = true;
        var h = go.AddComponent<Health>();
        h.max = hp;
        h.radius = 2.4f;
        h.isStructure = true;
        h.punchTarget = v;
        var dv = go.AddComponent<DamageVisuals>();
        dv.smoke = LoopFx(go.transform, "Smoke", new Vector3(0, 3.2f, 0), Smoke());
        dv.fire = LoopFx(go.transform, "Fire", new Vector3(0, 2.4f, 0), Fire());
        var chimney = v.Find("ChimneyTop");
        if (chimney) dv.chimney = LoopFx(go.transform, "Chimney", chimney.localPosition, Chimney());
        var tint = go.AddComponent<TeamTint>();
        tint.parts = teamParts.ToArray();
        tint.allyMaterial = ally;
        tint.enemyMaterial = enemy;
        tint.stoneParts = stoneParts.ToArray();
        tint.allyStone = stoneCool;
        tint.enemyStone = stoneWarm;
        var b = go.AddComponent<Building>();
        b.door = door;
        b.visualRoot = v;
        b.tint = tint;
        SetLayer(go, UnitLayer);
        return b;
    }

    static GameObject T(PrimitiveType type, string n, Transform p, Vector3 lp, Vector3 ls, Vector3 le)
    {
        var g = Prim(type, n, p, lp, ls, le, ally);
        teamParts.Add(g.GetComponent<Renderer>());
        return g;
    }

    static GameObject TM(Mesh mesh, string n, Transform p, Vector3 lp, Vector3 ls, Vector3 le)
    {
        var g = Mesh0(mesh, n, p, lp, ls, le, ally);
        teamParts.Add(g.GetComponent<Renderer>());
        return g;
    }

    static GameObject S(PrimitiveType type, string n, Transform p, Vector3 lp, Vector3 ls, Vector3 le)
    {
        var g = Prim(type, n, p, lp, ls, le, stoneCool);
        stoneParts.Add(g.GetComponent<Renderer>());
        return g;
    }

    static void ChimneyTop(Transform v, Vector3 at)
    {
        var c = new GameObject("ChimneyTop").transform;
        c.SetParent(v, false);
        c.localPosition = at;
    }

    static void Hasenbau(Transform v)
    {
        Prim(PrimitiveType.Sphere, "Mound", v, new Vector3(0, 0, -0.5f), new Vector3(4.0f, 2.5f, 3.6f), Vector3.zero, meadowDark);
        Prim(PrimitiveType.Sphere, "Mound2", v, new Vector3(-1.2f, 0.2f, -1.0f), new Vector3(2.4f, 2.2f, 2.4f), Vector3.zero, meadow);
        for (int i = 0; i < 6; i++)
        {
            float a = i * 60f * Mathf.Deg2Rad;
            Mesh0(cone6, "Tuft", v, new Vector3(Mathf.Cos(a) * 1.1f, 0.95f, Mathf.Sin(a) * 1.0f - 0.6f), new Vector3(0.4f, 0.7f, 0.4f), new Vector3(0, 0, R(-15, 15)), foliageLight);
        }
        S(PrimitiveType.Sphere, "ArchL", v, new Vector3(-0.8f, 0.45f, 1.45f), new Vector3(0.55f, 0.95f, 0.55f), Vector3.zero);
        S(PrimitiveType.Sphere, "ArchR", v, new Vector3(0.8f, 0.45f, 1.45f), new Vector3(0.55f, 0.95f, 0.55f), Vector3.zero);
        S(PrimitiveType.Cube, "ArchTop", v, new Vector3(0, 1.0f, 1.45f), new Vector3(1.9f, 0.35f, 0.5f), new Vector3(0, 0, 0));
        Prim(PrimitiveType.Sphere, "Hole", v, new Vector3(0, 0.4f, 1.45f), new Vector3(1.1f, 1.0f, 0.5f), Vector3.zero, shadow);
        foreach (var e in new[] { new Vector3(-0.2f, 0.55f, 1.68f), new Vector3(0.2f, 0.55f, 1.68f), new Vector3(0.1f, 0.25f, 1.68f), new Vector3(0.32f, 0.27f, 1.66f) })
            Prim(PrimitiveType.Sphere, "Eye", v, e, new Vector3(0.1f, 0.07f, 0.05f), Vector3.zero, eyeGlow);
        // bones in front of the burrow
        Prim(PrimitiveType.Cylinder, "Bone", v, new Vector3(0.9f, 0.08f, 2.4f), new Vector3(0.09f, 0.32f, 0.09f), new Vector3(90, 35, 0), snow);
        Prim(PrimitiveType.Cylinder, "Bone", v, new Vector3(-0.5f, 0.08f, 2.6f), new Vector3(0.08f, 0.25f, 0.08f), new Vector3(90, -60, 0), snow);
        Prim(PrimitiveType.Sphere, "Skull", v, new Vector3(1.4f, 0.16f, 2.0f), new Vector3(0.34f, 0.3f, 0.36f), new Vector3(0, -30, 0), snow);
        Prim(PrimitiveType.Sphere, "SkullEye", v, new Vector3(1.47f, 0.2f, 2.15f), Vector3.one * 0.08f, Vector3.zero, shadow);
        // warning sign "!!!"
        Prim(PrimitiveType.Cube, "SignPost", v, new Vector3(-1.75f, 0.75f, 2.0f), new Vector3(0.12f, 1.5f, 0.12f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "SignBoard", v, new Vector3(-1.75f, 1.35f, 2.07f), new Vector3(1.1f, 0.55f, 0.08f), new Vector3(0, 0, -6), wood);
        var txt = new GameObject("SignText");
        txt.transform.SetParent(v, false);
        txt.transform.localPosition = new Vector3(-1.75f, 1.34f, 2.13f);
        txt.transform.localRotation = Quaternion.Euler(0, 180, -6);
        var tmp = txt.AddComponent<TMPro.TextMeshPro>();
        tmp.text = "!!!";
        tmp.fontSize = 5f;
        tmp.fontStyle = TMPro.FontStyles.Bold;
        tmp.alignment = TMPro.TextAlignmentOptions.Center;
        tmp.color = Palette.Blood;
        tmp.rectTransform.sizeDelta = new Vector2(1.1f, 0.6f);
        T(PrimitiveType.Cube, "Pennant", v, new Vector3(-1.45f, 1.85f, 2.0f), new Vector3(0.6f, 0.32f, 0.04f), Vector3.zero);
        Prim(PrimitiveType.Cube, "PennantPole", v, new Vector3(-1.75f, 1.75f, 2.0f), new Vector3(0.06f, 0.6f, 0.06f), Vector3.zero, wood);
        // carrots
        foreach (var c in new[] { new Vector3(1.6f, 0.15f, 1.2f), new Vector3(1.9f, 0.15f, 0.9f) })
            Mesh0(cone6, "Carrot", v, c, new Vector3(0.18f, 0.5f, 0.18f), new Vector3(100, R(0, 360), 0), Mat("Carrot", Color.Lerp(Palette.Gold, Palette.Enemy, 0.45f), 0.2f));
    }

    static void Ritterhalle(Transform v)
    {
        S(PrimitiveType.Cube, "Walls", v, new Vector3(0, 1.15f, -0.2f), new Vector3(4.2f, 2.3f, 3.0f), Vector3.zero);
        TM(prism, "Roof", v, new Vector3(0, 2.3f, -0.2f), new Vector3(3.6f, 2.3f, 4.7f), new Vector3(0, 90, 0));
        Prim(PrimitiveType.Cube, "RidgeBeam", v, new Vector3(0, 4.6f, -0.2f), new Vector3(4.9f, 0.16f, 0.16f), Vector3.zero, bark);
        S(PrimitiveType.Cube, "Gable", v, new Vector3(0, 2.7f, 1.31f), new Vector3(1.2f, 0.8f, 0.1f), Vector3.zero);
        Prim(PrimitiveType.Cube, "Door", v, new Vector3(0, 0.85f, 1.32f), new Vector3(1.0f, 1.7f, 0.08f), Vector3.zero, wood);
        Prim(PrimitiveType.Cylinder, "DoorArch", v, new Vector3(0, 1.7f, 1.32f), new Vector3(1.0f, 0.04f, 1.0f), new Vector3(90, 0, 0), wood);
        foreach (var bx in new[] { -1.4f, 1.4f })
        {
            T(PrimitiveType.Cube, "Banner", v, new Vector3(bx, 1.3f, 1.33f), new Vector3(0.6f, 1.3f, 0.05f), Vector3.zero);
            Prim(PrimitiveType.Cube, "BannerStripe", v, new Vector3(bx, 1.3f, 1.37f), new Vector3(0.14f, 1.1f, 0.02f), Vector3.zero, gold);
            Prim(PrimitiveType.Cube, "BannerRod", v, new Vector3(bx, 1.98f, 1.36f), new Vector3(0.75f, 0.06f, 0.06f), Vector3.zero, wood);
        }
        foreach (var wx in new[] { -1.2f, 0f, 1.2f })
            Prim(PrimitiveType.Cube, "Window", v, new Vector3(wx, 1.5f, -1.72f), new Vector3(0.35f, 0.6f, 0.06f), Vector3.zero, shadow);
        S(PrimitiveType.Cube, "Chimney", v, new Vector3(1.4f, 3.4f, -1.0f), new Vector3(0.5f, 1.8f, 0.5f), Vector3.zero);
        ChimneyTop(v, new Vector3(1.4f, 4.4f, -1.0f));
        // weapon rack and a sword in a stone
        Prim(PrimitiveType.Cube, "Rack", v, new Vector3(2.4f, 0.6f, 1.0f), new Vector3(0.12f, 1.2f, 1.4f), Vector3.zero, wood);
        foreach (var o in new[] { 0.5f, 0f, -0.5f })
            Prim(PrimitiveType.Cube, "Spear", v, new Vector3(2.48f, 0.9f, 1.0f + o), new Vector3(0.05f, 1.6f, 0.05f), new Vector3(0, 0, 8), steel);
        Prim(PrimitiveType.Cube, "Dummy", v, new Vector3(-2.4f, 0.8f, 1.2f), new Vector3(0.1f, 1.6f, 0.1f), Vector3.zero, wood);
        Prim(PrimitiveType.Sphere, "DummyHay", v, new Vector3(-2.4f, 1.25f, 1.2f), new Vector3(0.6f, 0.75f, 0.45f), Vector3.zero, hay);
        Prim(PrimitiveType.Cube, "DummyArms", v, new Vector3(-2.4f, 1.3f, 1.2f), new Vector3(1.0f, 0.1f, 0.1f), Vector3.zero, wood);
    }

    static void Stall(Transform v)
    {
        Prim(PrimitiveType.Cube, "Barn", v, new Vector3(0, 1.0f, -0.3f), new Vector3(3.8f, 2.0f, 2.9f), Vector3.zero, wood);
        foreach (var px in new[] { -1.9f, 1.9f })
            Prim(PrimitiveType.Cube, "Corner", v, new Vector3(px, 1.0f, 1.15f), new Vector3(0.2f, 2.0f, 0.2f), Vector3.zero, bark);
        TM(prism, "Roof", v, new Vector3(0, 2.0f, -0.3f), new Vector3(3.5f, 2.1f, 4.3f), new Vector3(0, 90, 0));
        Prim(PrimitiveType.Cube, "RidgeBeam", v, new Vector3(0, 4.1f, -0.3f), new Vector3(4.5f, 0.15f, 0.15f), Vector3.zero, bark);
        Prim(PrimitiveType.Cube, "Gable", v, new Vector3(0, 2.3f, 1.16f), new Vector3(1.4f, 0.5f, 0.08f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Door", v, new Vector3(0, 0.85f, 1.18f), new Vector3(1.6f, 1.7f, 0.06f), Vector3.zero, bark);
        Prim(PrimitiveType.Cube, "DoorX1", v, new Vector3(0, 0.85f, 1.22f), new Vector3(0.12f, 2.2f, 0.04f), new Vector3(0, 0, 43), wood);
        Prim(PrimitiveType.Cube, "DoorX2", v, new Vector3(0, 0.85f, 1.22f), new Vector3(0.12f, 2.2f, 0.04f), new Vector3(0, 0, -43), wood);
        T(PrimitiveType.Cube, "Loft", v, new Vector3(0, 2.35f, 1.2f), new Vector3(0.6f, 0.4f, 0.04f), Vector3.zero);
        // hay bales
        foreach (var hp in new[] { new Vector3(2.15f, 0.4f, 1.5f), new Vector3(2.3f, 0.4f, 0.4f), new Vector3(2.2f, 1.1f, 0.95f) })
            Prim(PrimitiveType.Cylinder, "Bale", v, hp, new Vector3(0.75f, 0.45f, 0.75f), new Vector3(90, 0, 0), hay);
        // fence
        for (int i = 0; i < 4; i++)
            Prim(PrimitiveType.Cube, "FencePost", v, new Vector3(-2.3f, 0.45f, -1.5f + i * 1.0f), new Vector3(0.12f, 0.9f, 0.12f), Vector3.zero, wood);
        foreach (var fy in new[] { 0.35f, 0.7f })
            Prim(PrimitiveType.Cube, "FenceRail", v, new Vector3(-2.3f, fy, 0f), new Vector3(0.07f, 0.09f, 3.2f), Vector3.zero, wood);
        // the coconuts that make the hoofbeats
        Prim(PrimitiveType.Cylinder, "Barrel", v, new Vector3(-1.4f, 0.45f, 2.0f), new Vector3(0.6f, 0.45f, 0.6f), Vector3.zero, wood);
        Prim(PrimitiveType.Sphere, "Coconut", v, new Vector3(-1.55f, 0.95f, 2.0f), new Vector3(0.3f, 0.2f, 0.3f), Vector3.zero, hair);
        Prim(PrimitiveType.Sphere, "Coconut", v, new Vector3(-1.25f, 0.95f, 2.05f), new Vector3(0.3f, 0.2f, 0.3f), new Vector3(180, 0, 0), hair);
        // stick horses leaning on the wall
        foreach (var sx in new[] { 0.95f, 1.35f })
        {
            Prim(PrimitiveType.Cylinder, "Stick", v, new Vector3(sx, 0.7f, 1.3f), new Vector3(0.05f, 0.7f, 0.05f), new Vector3(-12, 0, 0), wood);
            Prim(PrimitiveType.Cube, "HorseHead", v, new Vector3(sx, 1.45f, 1.42f), new Vector3(0.16f, 0.3f, 0.4f), new Vector3(-40, 0, 0), bark);
        }
    }

    static void Kapelle(Transform v)
    {
        Prim(PrimitiveType.Cube, "Nave", v, new Vector3(0, 1.2f, -0.6f), new Vector3(2.6f, 2.4f, 3.0f), Vector3.zero, snow);
        TM(prism, "Roof", v, new Vector3(0, 2.4f, -0.6f), new Vector3(3.0f, 2.2f, 3.3f), Vector3.zero);
        foreach (var wz in new[] { -1.4f, -0.2f })
            foreach (var wx in new[] { -1.31f, 1.31f })
                Prim(PrimitiveType.Cube, "Window", v, new Vector3(wx, 1.4f, wz), new Vector3(0.06f, 0.9f, 0.4f), Vector3.zero, glass);
        Prim(PrimitiveType.Cube, "Tower", v, new Vector3(0, 1.9f, 1.25f), new Vector3(1.4f, 3.8f, 1.4f), Vector3.zero, snow);
        Prim(PrimitiveType.Cube, "Belfry", v, new Vector3(0, 3.2f, 1.96f), new Vector3(0.6f, 0.7f, 0.04f), Vector3.zero, shadow);
        Prim(PrimitiveType.Sphere, "Bell", v, new Vector3(0, 3.15f, 1.9f), new Vector3(0.38f, 0.42f, 0.38f), Vector3.zero, gold);
        TM(pyramid, "Spire", v, new Vector3(0, 3.8f, 1.25f), new Vector3(1.7f, 2.0f, 1.7f), Vector3.zero);
        Prim(PrimitiveType.Cube, "CrossV", v, new Vector3(0, 6.25f, 1.25f), new Vector3(0.12f, 0.9f, 0.12f), Vector3.zero, goldGlow);
        Prim(PrimitiveType.Cube, "CrossH", v, new Vector3(0, 6.4f, 1.25f), new Vector3(0.5f, 0.12f, 0.12f), Vector3.zero, goldGlow);
        Prim(PrimitiveType.Cylinder, "Rose", v, new Vector3(0, 2.3f, 1.96f), new Vector3(0.6f, 0.03f, 0.6f), new Vector3(90, 0, 0), glass);
        Prim(PrimitiveType.Cube, "Door", v, new Vector3(0, 0.7f, 1.97f), new Vector3(0.7f, 1.4f, 0.06f), Vector3.zero, wood);
        T(PrimitiveType.Cube, "Runner", v, new Vector3(0, 0.02f, 2.6f), new Vector3(0.8f, 0.03f, 1.2f), Vector3.zero);
        // little graveyard
        foreach (var g in new[] { new Vector3(-1.9f, 0.35f, 0.4f), new Vector3(-1.9f, 0.35f, -0.8f), new Vector3(1.9f, 0.35f, -0.2f) })
            Prim(PrimitiveType.Cube, "Grave", v, g, new Vector3(0.12f, 0.7f, 0.5f), Vector3.zero, stoneCool);
    }

    static void Werkstatt(Transform v)
    {
        foreach (var px in new[] { -1.8f, 1.8f })
            foreach (var pz in new[] { -1.2f, 1.2f })
                Prim(PrimitiveType.Cube, "Post", v, new Vector3(px, 1.05f, pz), new Vector3(0.2f, 2.1f, 0.2f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "BackWall", v, new Vector3(0, 1.0f, -1.3f), new Vector3(3.6f, 2.0f, 0.15f), Vector3.zero, wood);
        T(PrimitiveType.Cube, "Awning", v, new Vector3(0, 2.25f, 0), new Vector3(4.2f, 0.14f, 3.2f), new Vector3(-12, 0, 0));
        T(PrimitiveType.Cube, "AwningEdge", v, new Vector3(0, 1.95f, 1.62f), new Vector3(4.2f, 0.3f, 0.06f), Vector3.zero);
        // half-built catapult
        Prim(PrimitiveType.Cube, "FrameL", v, new Vector3(-0.5f, 0.25f, 0.2f), new Vector3(0.15f, 0.15f, 1.9f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "FrameR", v, new Vector3(0.5f, 0.25f, 0.2f), new Vector3(0.15f, 0.15f, 1.9f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Upright", v, new Vector3(-0.5f, 0.8f, 0f), new Vector3(0.12f, 1.0f, 0.12f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "ArmLeaning", v, new Vector3(0.2f, 0.7f, -0.6f), new Vector3(0.12f, 0.12f, 1.6f), new Vector3(-30, 20, 0), wood);
        Prim(PrimitiveType.Cylinder, "Wheel", v, new Vector3(1.3f, 0.35f, 0.9f), new Vector3(0.7f, 0.05f, 0.7f), new Vector3(0, 0, 75), bark);
        // log pile and workbench
        for (int i = 0; i < 3; i++)
            Prim(PrimitiveType.Cylinder, "Log", v, new Vector3(2.4f, 0.22f + (i == 2 ? 0.38f : 0f), 0.2f + (i == 2 ? 0f : i * 0.45f - 0.2f)), new Vector3(0.4f, 0.8f, 0.4f), new Vector3(90, 0, 0), bark);
        Prim(PrimitiveType.Cube, "Bench", v, new Vector3(-1.2f, 0.5f, -0.8f), new Vector3(1.2f, 0.1f, 0.6f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Hammer", v, new Vector3(-1.2f, 0.6f, -0.8f), new Vector3(0.5f, 0.06f, 0.06f), new Vector3(0, 30, 0), iron);
        // forge with chimney
        S(PrimitiveType.Cube, "Forge", v, new Vector3(1.3f, 0.6f, -0.85f), new Vector3(0.9f, 1.2f, 0.7f), Vector3.zero);
        Prim(PrimitiveType.Cube, "Embers", v, new Vector3(1.3f, 0.75f, -0.48f), new Vector3(0.5f, 0.35f, 0.05f), Vector3.zero, eyeGlow);
        S(PrimitiveType.Cube, "Chimney", v, new Vector3(1.3f, 2.2f, -0.95f), new Vector3(0.4f, 2.0f, 0.4f), Vector3.zero);
        ChimneyTop(v, new Vector3(1.3f, 3.3f, -0.95f));
        // a stunned cow, waiting
        Cow(v, new Vector3(-2.3f, 0f, 1.3f), 0.8f, new Vector3(0, 60, 0));
    }

    static void Sternenstall(Transform v)
    {
        Prim(PrimitiveType.Cube, "Back", v, new Vector3(0, 0.9f, -1.2f), new Vector3(3.2f, 1.8f, 0.15f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "SideL", v, new Vector3(-1.55f, 0.9f, -0.1f), new Vector3(0.15f, 1.8f, 2.3f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "SideR", v, new Vector3(1.55f, 0.9f, -0.1f), new Vector3(0.15f, 1.8f, 2.3f), Vector3.zero, wood);
        foreach (var px in new[] { -1.55f, 1.55f })
            Prim(PrimitiveType.Cube, "FrontPost", v, new Vector3(px, 0.9f, 1.05f), new Vector3(0.18f, 1.8f, 0.18f), Vector3.zero, bark);
        Mesh0(prism, "Thatch", v, new Vector3(0, 1.8f, -0.1f), new Vector3(3.0f, 1.8f, 3.7f), new Vector3(0, 90, 0), hay);
        var thatchDark = Mat("ThatchDark", Color.Lerp(Palette.Hay, Palette.Wood, 0.45f), 0.05f);
        foreach (var f in new[] { 0.12f, 0.4f, 0.68f })
        {
            Prim(PrimitiveType.Cube, "ThatchRow", v, new Vector3(0, 1.8f + 1.8f * f, -0.1f + 1.5f * (1f - f)), new Vector3(3.8f, 0.09f, 0.22f), new Vector3(50, 0, 0), thatchDark);
            Prim(PrimitiveType.Cube, "ThatchRow", v, new Vector3(0, 1.8f + 1.8f * f, -0.1f - 1.5f * (1f - f)), new Vector3(3.8f, 0.09f, 0.22f), new Vector3(-50, 0, 0), thatchDark);
        }
        T(PrimitiveType.Cube, "Ridge", v, new Vector3(0, 3.6f, -0.1f), new Vector3(0.2f, 0.14f, 3.9f), new Vector3(0, 90, 0));
        Prim(PrimitiveType.Cube, "Manger", v, new Vector3(0, 0.35f, -0.3f), new Vector3(1.1f, 0.45f, 0.6f), Vector3.zero, wood);
        Prim(PrimitiveType.Sphere, "MangerHay", v, new Vector3(0, 0.6f, -0.3f), new Vector3(1.0f, 0.3f, 0.5f), Vector3.zero, hay);
        Prim(PrimitiveType.Sphere, "Sheep", v, new Vector3(-0.9f, 0.4f, 0.4f), new Vector3(0.8f, 0.6f, 0.6f), Vector3.zero, snow);
        Prim(PrimitiveType.Sphere, "SheepHead", v, new Vector3(-0.45f, 0.5f, 0.55f), new Vector3(0.28f, 0.28f, 0.3f), Vector3.zero, shadow);
        // star with a ray of light
        var star = new GameObject("Star").transform;
        star.SetParent(v, false);
        star.localPosition = new Vector3(0, 6.0f, 0.3f);
        Prim(PrimitiveType.Cube, "StarA", star, Vector3.zero, new Vector3(0.9f, 0.9f, 0.18f), new Vector3(0, 0, 45), goldGlow);
        Prim(PrimitiveType.Cube, "StarB", star, Vector3.zero, new Vector3(0.9f, 0.9f, 0.18f), Vector3.zero, goldGlow);
        Prim(PrimitiveType.Sphere, "StarCore", star, Vector3.zero, Vector3.one * 0.55f, Vector3.zero, goldGlow);
        var spin = star.gameObject.AddComponent<Spinner>();
        spin.degreesPerSecond = new Vector3(0, 50, 0);
        spin.bobAmplitude = 0.2f;
        var ray = Prim(PrimitiveType.Cylinder, "LightRay", v, new Vector3(0, 4.8f, 0.3f), new Vector3(0.6f, 1.1f, 0.6f), Vector3.zero, rayMat);
        ray.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        var lightGo = new GameObject("StarLight");
        lightGo.transform.SetParent(star, false);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = Palette.Gold;
        l.range = 6f;
        l.intensity = 2.5f;
        l.shadows = LightShadows.None;
        T(PrimitiveType.Cube, "Pennant", v, new Vector3(1.95f, 2.1f, 1.05f), new Vector3(0.55f, 0.3f, 0.04f), Vector3.zero);
        Prim(PrimitiveType.Cylinder, "PennantPole", v, new Vector3(1.7f, 1.4f, 1.05f), new Vector3(0.06f, 1.4f, 0.06f), Vector3.zero, wood);
    }

    static void Cow(Transform parent, Vector3 pos, float s, Vector3 rot)
    {
        var c = new GameObject("Cow").transform;
        c.SetParent(parent, false);
        c.localPosition = pos;
        c.localEulerAngles = rot;
        c.localScale = Vector3.one * s;
        Prim(PrimitiveType.Cube, "Body", c, new Vector3(0, 0.75f, 0), new Vector3(0.75f, 0.6f, 1.2f), Vector3.zero, snow);
        Prim(PrimitiveType.Cube, "Spot", c, new Vector3(0.2f, 0.85f, 0.2f), new Vector3(0.4f, 0.4f, 0.45f), Vector3.zero, shadow);
        Prim(PrimitiveType.Cube, "Spot2", c, new Vector3(-0.22f, 0.7f, -0.3f), new Vector3(0.35f, 0.35f, 0.4f), Vector3.zero, shadow);
        Prim(PrimitiveType.Cube, "Head", c, new Vector3(0, 0.95f, 0.75f), new Vector3(0.45f, 0.45f, 0.45f), Vector3.zero, snow);
        Prim(PrimitiveType.Cube, "Snout", c, new Vector3(0, 0.85f, 1.0f), new Vector3(0.4f, 0.22f, 0.12f), Vector3.zero, pink);
        Prim(PrimitiveType.Cube, "HornL", c, new Vector3(-0.22f, 1.22f, 0.7f), new Vector3(0.06f, 0.18f, 0.06f), new Vector3(0, 0, 30), hay);
        Prim(PrimitiveType.Cube, "HornR", c, new Vector3(0.22f, 1.22f, 0.7f), new Vector3(0.06f, 0.18f, 0.06f), new Vector3(0, 0, -30), hay);
        foreach (var lx in new[] { -0.25f, 0.25f })
            foreach (var lz in new[] { -0.45f, 0.45f })
                Prim(PrimitiveType.Cube, "Leg", c, new Vector3(lx, 0.25f, lz), new Vector3(0.15f, 0.5f, 0.15f), Vector3.zero, snow);
    }

    // ==================================================================== units
    static GameObject UnitRoot(Transform templates, string name, float bodyY, out Transform body)
    {
        teamParts.Clear();
        var go = new GameObject(name);
        go.transform.SetParent(templates, false);
        body = new GameObject("Body").transform;
        body.SetParent(go.transform, false);
        body.localPosition = new Vector3(0, bodyY, 0);
        return go;
    }

    static T FinishUnit<T>(GameObject go, Transform body, float bodyY, float scale, UnitKind kind, string display,
        float hp, float dmg, float structMult, float interval, float range, float aggro, float speed, float agentRadius) where T : Unit
    {
        go.transform.localScale = Vector3.one * scale;
        Outline(go, 0.035f);
        // team ring on the ground: tells red from blue at a glance
        var ring = Mesh0(torus, "TeamRing", go.transform, new Vector3(0, 0.04f, 0), new Vector3(agentRadius * 2.6f, 0.15f, agentRadius * 2.6f), Vector3.zero, ally);
        ring.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        teamParts.Add(ring.GetComponent<Renderer>());
        SetLayer(go, UnitLayer);
        var agent = go.AddComponent<NavMeshAgent>();
        agent.radius = agentRadius;
        agent.height = 1.6f;
        agent.speed = speed;
        agent.acceleration = 14f;
        agent.angularSpeed = 600f;
        agent.stoppingDistance = 0.15f;
        agent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        var h = go.AddComponent<Health>();
        h.max = hp;
        h.radius = agentRadius * scale;
        h.punchTarget = body;
        var tint = go.AddComponent<TeamTint>();
        tint.parts = teamParts.ToArray();
        tint.allyMaterial = ally;
        tint.enemyMaterial = enemy;
        var u = go.AddComponent<T>();
        u.kind = kind;
        u.displayName = display;
        u.damage = dmg;
        u.structureDamageMultiplier = structMult;
        u.attackInterval = interval;
        u.attackRange = range;
        u.aggroRange = aggro;
        u.body = body;
        u.tint = tint;
        u.bodyBaseY = bodyY;
        return u;
    }

    static Unit RabbitTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "Rabbit", 0.42f, out var b);
        Prim(PrimitiveType.Sphere, "Torso", b, new Vector3(0, 0, -0.05f), new Vector3(0.72f, 0.62f, 0.85f), Vector3.zero, snow);
        Prim(PrimitiveType.Sphere, "Head", b, new Vector3(0, 0.32f, 0.33f), Vector3.one * 0.5f, Vector3.zero, snow);
        Prim(PrimitiveType.Sphere, "Cheeks", b, new Vector3(0, 0.25f, 0.43f), new Vector3(0.42f, 0.28f, 0.3f), Vector3.zero, snow);
        foreach (var ex in new[] { -0.13f, 0.13f })
            Prim(PrimitiveType.Sphere, "Eye", b, new Vector3(ex, 0.4f, 0.53f), new Vector3(0.1f, 0.11f, 0.06f), Vector3.zero, eyeGlow);
        Prim(PrimitiveType.Sphere, "Nose", b, new Vector3(0, 0.3f, 0.59f), Vector3.one * 0.08f, Vector3.zero, pink);
        Prim(PrimitiveType.Cube, "Teeth", b, new Vector3(0, 0.17f, 0.56f), new Vector3(0.1f, 0.09f, 0.03f), Vector3.zero, snow);
        var earL = new GameObject("EarL").transform;
        earL.SetParent(b, false);
        earL.localPosition = new Vector3(-0.1f, 0.52f, 0.28f);
        earL.localEulerAngles = new Vector3(-10, 0, 12);
        Prim(PrimitiveType.Sphere, "Ear", earL, new Vector3(0, 0.26f, 0), new Vector3(0.15f, 0.58f, 0.09f), Vector3.zero, snow);
        Prim(PrimitiveType.Sphere, "Inner", earL, new Vector3(0, 0.26f, 0.03f), new Vector3(0.08f, 0.42f, 0.04f), Vector3.zero, pink);
        var earR = new GameObject("EarR").transform;
        earR.SetParent(b, false);
        earR.localPosition = new Vector3(0.1f, 0.52f, 0.28f);
        earR.localEulerAngles = new Vector3(-10, 0, -12);
        Prim(PrimitiveType.Sphere, "Ear", earR, new Vector3(0, 0.26f, 0), new Vector3(0.15f, 0.58f, 0.09f), Vector3.zero, snow);
        Prim(PrimitiveType.Sphere, "Inner", earR, new Vector3(0, 0.26f, 0.03f), new Vector3(0.08f, 0.42f, 0.04f), Vector3.zero, pink);
        T(PrimitiveType.Cylinder, "Scarf", b, new Vector3(0, 0.13f, 0.2f), new Vector3(0.5f, 0.05f, 0.5f), new Vector3(15, 0, 0));
        T(PrimitiveType.Cube, "ScarfTail", b, new Vector3(0.18f, 0.0f, 0.38f), new Vector3(0.1f, 0.25f, 0.04f), new Vector3(0, 0, 20));
        Prim(PrimitiveType.Sphere, "Tail", b, new Vector3(0, 0.05f, -0.5f), Vector3.one * 0.24f, Vector3.zero, snow);
        foreach (var fx in new[] { -0.18f, 0.18f })
            Prim(PrimitiveType.Sphere, "Foot", b, new Vector3(fx, -0.28f, 0.02f), new Vector3(0.18f, 0.1f, 0.38f), Vector3.zero, snow);
        var r = FinishUnit<Rabbit>(go, b, 0.42f, 1.15f, UnitKind.Rabbit, "Weißer Hase", 34f, 7f, 0.4f, 0.65f, 0.9f, 7f, 5.2f, 0.32f);
        r.earL = earL;
        r.earR = earR;
        r.attackLines = new[] { "knabber", "knabber knabber" };
        return r;
    }

    static Unit KnightTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "BlackKnight", 0.95f, out var b);
        var legs = new Transform[2];
        for (int i = 0; i < 2; i++)
        {
            var leg = new GameObject(i == 0 ? "LegL" : "LegR").transform;
            leg.SetParent(go.transform, false);
            leg.localPosition = new Vector3(i == 0 ? -0.16f : 0.16f, 0.62f, 0);
            Prim(PrimitiveType.Capsule, "Leg", leg, new Vector3(0, -0.3f, 0), new Vector3(0.22f, 0.3f, 0.22f), Vector3.zero, iron);
            Prim(PrimitiveType.Cube, "Boot", leg, new Vector3(0, -0.56f, 0.06f), new Vector3(0.22f, 0.13f, 0.34f), Vector3.zero, shadow);
            legs[i] = leg;
        }
        Prim(PrimitiveType.Capsule, "Torso", b, new Vector3(0, 0.12f, 0), new Vector3(0.62f, 0.45f, 0.48f), Vector3.zero, iron);
        T(PrimitiveType.Cube, "Belt", b, new Vector3(0, -0.2f, 0), new Vector3(0.64f, 0.11f, 0.5f), Vector3.zero);
        Prim(PrimitiveType.Cube, "Buckle", b, new Vector3(0, -0.2f, 0.26f), new Vector3(0.12f, 0.1f, 0.03f), Vector3.zero, gold);
        Prim(PrimitiveType.Cylinder, "Helm", b, new Vector3(0, 0.72f, 0), new Vector3(0.44f, 0.24f, 0.44f), Vector3.zero, iron);
        Prim(PrimitiveType.Sphere, "HelmTop", b, new Vector3(0, 0.93f, 0), new Vector3(0.44f, 0.3f, 0.44f), Vector3.zero, iron);
        Prim(PrimitiveType.Cube, "Visor", b, new Vector3(0, 0.74f, 0.22f), new Vector3(0.32f, 0.05f, 0.03f), Vector3.zero, eyeGlow);
        T(PrimitiveType.Cube, "Plume", b, new Vector3(0, 1.1f, -0.05f), new Vector3(0.07f, 0.22f, 0.4f), new Vector3(-10, 0, 0));
        foreach (var sx in new[] { -0.36f, 0.36f })
            Prim(PrimitiveType.Sphere, "Pauldron", b, new Vector3(sx, 0.36f, 0), new Vector3(0.32f, 0.26f, 0.34f), Vector3.zero, iron);
        var shieldArm = new GameObject("ShieldArm").transform;
        shieldArm.SetParent(b, false);
        shieldArm.localPosition = new Vector3(-0.44f, 0.3f, 0);
        Prim(PrimitiveType.Capsule, "Arm", shieldArm, new Vector3(0, -0.22f, 0), new Vector3(0.17f, 0.22f, 0.17f), Vector3.zero, iron);
        T(PrimitiveType.Cube, "Shield", shieldArm, new Vector3(-0.09f, -0.3f, 0.16f), new Vector3(0.07f, 0.62f, 0.5f), Vector3.zero);
        Prim(PrimitiveType.Cube, "ShieldCrossV", shieldArm, new Vector3(-0.13f, -0.3f, 0.16f), new Vector3(0.02f, 0.46f, 0.08f), Vector3.zero, gold);
        Prim(PrimitiveType.Cube, "ShieldCrossH", shieldArm, new Vector3(-0.13f, -0.22f, 0.16f), new Vector3(0.02f, 0.08f, 0.36f), Vector3.zero, gold);
        var swordArm = new GameObject("SwordArm").transform;
        swordArm.SetParent(b, false);
        swordArm.localPosition = new Vector3(0.44f, 0.3f, 0);
        Prim(PrimitiveType.Capsule, "Arm", swordArm, new Vector3(0, -0.22f, 0), new Vector3(0.17f, 0.22f, 0.17f), Vector3.zero, iron);
        Prim(PrimitiveType.Cube, "Blade", swordArm, new Vector3(0.04f, -0.42f, 0.55f), new Vector3(0.06f, 0.04f, 0.9f), Vector3.zero, steel);
        Prim(PrimitiveType.Cube, "Guard", swordArm, new Vector3(0.04f, -0.42f, 0.08f), new Vector3(0.28f, 0.05f, 0.05f), Vector3.zero, gold);
        var k = FinishUnit<BlackKnight>(go, b, 0.95f, 1.3f, UnitKind.BlackKnight, "Schwarzer Ritter", 170f, 13f, 1f, 1.1f, 1.3f, 6.5f, 3.2f, 0.4f);
        k.shieldArm = shieldArm;
        k.swordArm = swordArm;
        k.legL = legs[0];
        k.legR = legs[1];
        return k;
    }

    static Unit RiderTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "HobbyRider", 0.9f, out var b);
        foreach (var lx in new[] { -0.15f, 0.15f })
        {
            Prim(PrimitiveType.Capsule, "Leg", b, new Vector3(lx, -0.48f, 0), new Vector3(0.2f, 0.3f, 0.2f), Vector3.zero, shadow);
            Prim(PrimitiveType.Cube, "Boot", b, new Vector3(lx, -0.78f, 0.06f), new Vector3(0.2f, 0.12f, 0.3f), Vector3.zero, bark);
        }
        Prim(PrimitiveType.Capsule, "Mail", b, new Vector3(0, 0.12f, 0), new Vector3(0.56f, 0.42f, 0.46f), Vector3.zero, steel);
        T(PrimitiveType.Cube, "Tabard", b, new Vector3(0, 0.08f, 0.0f), new Vector3(0.5f, 0.6f, 0.5f), Vector3.zero);
        Prim(PrimitiveType.Cube, "Belt", b, new Vector3(0, -0.17f, 0), new Vector3(0.54f, 0.08f, 0.54f), Vector3.zero, bark);
        Prim(PrimitiveType.Sphere, "Head", b, new Vector3(0, 0.66f, 0), Vector3.one * 0.38f, Vector3.zero, skin);
        Prim(PrimitiveType.Sphere, "Beard", b, new Vector3(0, 0.56f, 0.12f), new Vector3(0.3f, 0.24f, 0.2f), Vector3.zero, hair);
        Prim(PrimitiveType.Cylinder, "Helmet", b, new Vector3(0, 0.82f, 0), new Vector3(0.42f, 0.1f, 0.42f), Vector3.zero, steel);
        T(PrimitiveType.Sphere, "Plume", b, new Vector3(0, 0.98f, -0.05f), new Vector3(0.12f, 0.2f, 0.3f), Vector3.zero);
        // arms holding coconut halves
        foreach (var ax in new[] { -0.32f, 0.32f })
        {
            Prim(PrimitiveType.Capsule, "Arm", b, new Vector3(ax, 0.15f, 0.15f), new Vector3(0.14f, 0.2f, 0.14f), new Vector3(60, 0, 0), steel);
            Prim(PrimitiveType.Sphere, "Coconut", b, new Vector3(ax * 0.75f, 0.2f, 0.4f), new Vector3(0.2f, 0.14f, 0.2f), new Vector3(0, 0, ax > 0 ? 90 : -90), hair);
        }
        // the stick horse
        var horse = new GameObject("HorseHead").transform;
        horse.SetParent(b, false);
        horse.localPosition = new Vector3(0, -0.25f, 0.45f);
        Prim(PrimitiveType.Cylinder, "Stick", horse, new Vector3(0, -0.05f, -0.45f), new Vector3(0.06f, 0.55f, 0.06f), new Vector3(72, 0, 0), wood);
        Prim(PrimitiveType.Cube, "Head", horse, new Vector3(0, 0.28f, 0.08f), new Vector3(0.18f, 0.34f, 0.46f), new Vector3(-30, 0, 0), bark);
        Prim(PrimitiveType.Cube, "Mane", horse, new Vector3(0, 0.45f, -0.05f), new Vector3(0.06f, 0.3f, 0.3f), new Vector3(-30, 0, 0), shadow);
        Prim(PrimitiveType.Sphere, "Eye", horse, new Vector3(0.1f, 0.35f, 0.15f), Vector3.one * 0.06f, Vector3.zero, shadow);
        T(PrimitiveType.Cube, "Bridle", horse, new Vector3(0, 0.2f, 0.22f), new Vector3(0.2f, 0.05f, 0.05f), new Vector3(-30, 0, 0));
        var r = FinishUnit<HobbyRider>(go, b, 0.9f, 1.25f, UnitKind.Rider, "Steckenpferd-Reiter", 75f, 9f, 0.7f, 0.8f, 1.2f, 7f, 6.5f, 0.36f);
        r.horseHead = horse;
        return r;
    }

    static Unit MonkTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "GrenadeMonk", 0.05f, out var b);
        Mesh0(cone, "Robe", b, Vector3.zero, new Vector3(0.9f, 1.4f, 0.9f), Vector3.zero, robe);
        T(PrimitiveType.Cylinder, "Rope", b, new Vector3(0, 0.62f, 0), new Vector3(0.44f, 0.04f, 0.44f), Vector3.zero);
        T(PrimitiveType.Cube, "RopeEnd", b, new Vector3(0.15f, 0.42f, 0.2f), new Vector3(0.05f, 0.35f, 0.05f), new Vector3(0, 0, 8));
        Prim(PrimitiveType.Sphere, "Hood", b, new Vector3(0, 1.38f, -0.03f), Vector3.one * 0.46f, Vector3.zero, robe);
        Prim(PrimitiveType.Sphere, "Face", b, new Vector3(0, 1.34f, 0.12f), new Vector3(0.28f, 0.3f, 0.24f), Vector3.zero, skin);
        Mesh0(cone6, "HoodTip", b, new Vector3(0, 1.48f, -0.15f), new Vector3(0.3f, 0.4f, 0.3f), new Vector3(-50, 0, 0), robe);
        Prim(PrimitiveType.Cube, "Book", b, new Vector3(-0.25f, 0.92f, 0.3f), new Vector3(0.26f, 0.32f, 0.09f), new Vector3(15, 20, 0), bark);
        Prim(PrimitiveType.Cube, "BookCross", b, new Vector3(-0.24f, 0.93f, 0.35f), new Vector3(0.05f, 0.18f, 0.02f), new Vector3(15, 20, 0), gold);
        var arm = new GameObject("ThrowArm").transform;
        arm.SetParent(b, false);
        arm.localPosition = new Vector3(0.33f, 1.08f, 0);
        Prim(PrimitiveType.Capsule, "Sleeve", arm, new Vector3(0, -0.2f, 0.06f), new Vector3(0.18f, 0.22f, 0.18f), new Vector3(-20, 0, 0), robe);
        var grenade = new GameObject("Grenade").transform;
        grenade.SetParent(arm, false);
        grenade.localPosition = new Vector3(0, -0.42f, 0.16f);
        Prim(PrimitiveType.Sphere, "Orb", grenade, Vector3.zero, Vector3.one * 0.26f, Vector3.zero, goldGlow);
        Prim(PrimitiveType.Cube, "CrossV", grenade, new Vector3(0, 0.2f, 0), new Vector3(0.05f, 0.18f, 0.05f), Vector3.zero, gold);
        Prim(PrimitiveType.Cube, "CrossH", grenade, new Vector3(0, 0.22f, 0), new Vector3(0.13f, 0.05f, 0.05f), Vector3.zero, gold);
        var m = FinishUnit<GrenadeMonk>(go, b, 0.05f, 1.25f, UnitKind.Monk, "Granatenmönch", 60f, 50f, 1.3f, 5f, 7f, 9f, 3f, 0.38f);
        m.throwArm = arm;
        m.grenade = grenade;
        return m;
    }

    static Unit CatapultTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "Catapult", 0.55f, out var b);
        foreach (var sx in new[] { -0.55f, 0.55f })
        {
            Prim(PrimitiveType.Cube, "Rail", b, new Vector3(sx, 0, 0), new Vector3(0.16f, 0.16f, 2.0f), Vector3.zero, wood);
            Prim(PrimitiveType.Cube, "Upright", b, new Vector3(sx * 0.9f, 0.5f, -0.1f), new Vector3(0.13f, 1.0f, 0.13f), Vector3.zero, wood);
            Prim(PrimitiveType.Cube, "Brace", b, new Vector3(sx * 0.9f, 0.4f, 0.25f), new Vector3(0.1f, 0.9f, 0.1f), new Vector3(-35, 0, 0), wood);
        }
        foreach (var cz in new[] { -0.85f, 0.85f })
            Prim(PrimitiveType.Cube, "Cross", b, new Vector3(0, 0, cz), new Vector3(1.26f, 0.15f, 0.15f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Axle", b, new Vector3(0, 0.95f, -0.1f), new Vector3(1.15f, 0.1f, 0.1f), Vector3.zero, iron);
        Prim(PrimitiveType.Cube, "Stop", b, new Vector3(0, 1.0f, 0.25f), new Vector3(1.0f, 0.15f, 0.15f), Vector3.zero, wood);
        T(PrimitiveType.Cube, "Flag", b, new Vector3(0.85f, 1.25f, -0.9f), new Vector3(0.5f, 0.3f, 0.04f), new Vector3(0, 90, 0));
        Prim(PrimitiveType.Cylinder, "FlagPole", b, new Vector3(0.62f, 0.7f, -0.9f), new Vector3(0.05f, 0.7f, 0.05f), Vector3.zero, wood);
        T(PrimitiveType.Cube, "Trim", b, new Vector3(0, 0.08f, 0.93f), new Vector3(1.2f, 0.1f, 0.03f), Vector3.zero);
        var arm = new GameObject("Arm").transform;
        arm.SetParent(b, false);
        arm.localPosition = new Vector3(0, 0.95f, -0.1f);
        arm.localEulerAngles = new Vector3(-15, 0, 0);
        Prim(PrimitiveType.Cube, "Beam", arm, new Vector3(0, 0, -0.7f), new Vector3(0.13f, 0.13f, 1.5f), Vector3.zero, wood);
        Prim(PrimitiveType.Cube, "Bucket", arm, new Vector3(0, 0.08f, -1.4f), new Vector3(0.42f, 0.14f, 0.42f), Vector3.zero, bark);
        var rock = Prim(PrimitiveType.Sphere, "Rock", arm, new Vector3(0, 0.3f, -1.4f), Vector3.one * 0.42f, Vector3.zero, stoneCool);
        var wheels = new List<Transform>();
        foreach (var wx in new[] { -0.72f, 0.72f })
            foreach (var wz in new[] { -0.65f, 0.65f })
            {
                var w = Prim(PrimitiveType.Cylinder, "Wheel", go.transform, new Vector3(wx, 0.32f, wz), new Vector3(0.64f, 0.06f, 0.64f), new Vector3(0, 0, 90), wood);
                Prim(PrimitiveType.Cube, "Spoke", w.transform, Vector3.zero, new Vector3(0.12f, 1.2f, 0.95f), Vector3.zero, bark);
                Prim(PrimitiveType.Cube, "Spoke2", w.transform, Vector3.zero, new Vector3(0.95f, 1.2f, 0.12f), Vector3.zero, bark);
                wheels.Add(w.transform);
            }
        var c = FinishUnit<Catapult>(go, b, 0.55f, 1.1f, UnitKind.Catapult, "Katapult", 130f, 30f, 2.5f, 5.5f, 10f, 11f, 2.3f, 0.75f);
        c.arm = arm;
        c.loadedRock = rock.transform;
        c.wheels = wheels.ToArray();
        return c;
    }

    static Unit ProphetTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "Prophet", 0.05f, out var b);
        Mesh0(cone, "Robe", b, Vector3.zero, new Vector3(0.85f, 1.45f, 0.85f), Vector3.zero, allyLight);
        T(PrimitiveType.Cylinder, "Sash", b, new Vector3(0, 0.66f, 0), new Vector3(0.42f, 0.05f, 0.42f), Vector3.zero);
        T(PrimitiveType.Cube, "Stole", b, new Vector3(0, 0.95f, 0.2f), new Vector3(0.12f, 0.6f, 0.04f), new Vector3(-12, 0, 0));
        Prim(PrimitiveType.Sphere, "Head", b, new Vector3(0, 1.42f, 0), Vector3.one * 0.36f, Vector3.zero, skin);
        Prim(PrimitiveType.Sphere, "Hair", b, new Vector3(0, 1.48f, -0.05f), Vector3.one * 0.38f, Vector3.zero, snow);
        Mesh0(cone6, "Beard", b, new Vector3(0, 1.34f, 0.13f), new Vector3(0.3f, 0.45f, 0.22f), new Vector3(180, 0, 0), snow);
        Transform Arm(string n, float x)
        {
            var a = new GameObject(n).transform;
            a.SetParent(b, false);
            a.localPosition = new Vector3(x, 1.12f, 0);
            Prim(PrimitiveType.Capsule, "Sleeve", a, new Vector3(0, -0.22f, 0.04f), new Vector3(0.17f, 0.24f, 0.17f), Vector3.zero, allyLight);
            Prim(PrimitiveType.Sphere, "Hand", a, new Vector3(0, -0.48f, 0.05f), Vector3.one * 0.12f, Vector3.zero, skin);
            return a;
        }
        var armL = Arm("ArmL", -0.3f);
        var armR = Arm("ArmR", 0.3f);
        Prim(PrimitiveType.Cylinder, "Staff", armR, new Vector3(0.05f, -0.4f, 0.12f), new Vector3(0.06f, 0.85f, 0.06f), Vector3.zero, wood);
        var halo = new GameObject("Halo").transform;
        halo.SetParent(b, false);
        halo.localPosition = new Vector3(0, 1.82f, -0.05f);
        Mesh0(torus, "Ring", halo, Vector3.zero, new Vector3(0.5f, 0.6f, 0.5f), new Vector3(-12, 0, 0), goldGlow);
        var beamGo = new GameObject("Beam");
        beamGo.transform.SetParent(go.transform, false);
        var beam = beamGo.AddComponent<LineRenderer>();
        beam.useWorldSpace = true;
        beam.positionCount = 2;
        beam.widthMultiplier = 0.14f;
        beam.sharedMaterial = fxAdd;
        beam.startColor = Palette.Gold;
        beam.endColor = Palette.WithAlpha(Palette.SunWarm, 0.6f);
        beam.shadowCastingMode = ShadowCastingMode.Off;
        beam.enabled = false;
        var p = FinishUnit<Prophet>(go, b, 0.05f, 1.25f, UnitKind.Prophet, "Prophet", 70f, 8f, 1f, 9f, 6f, 8f, 3f, 0.36f);
        p.prayerSeconds = 1.6f;
        p.armL = armL;
        p.armR = armR;
        p.halo = halo;
        p.beam = beam;
        return p;
    }

    // ==================================================================== hero, crystals
    static Hero HeroRig(Transform parent)
    {
        var heroGo = new GameObject("Hero");
        heroGo.transform.SetParent(parent, false);
        heroGo.transform.position = new Vector3(-36.5f, 0f, 0f);
        heroGo.transform.rotation = Quaternion.LookRotation(Vector3.right);
        var hBody = new GameObject("Body").transform;
        hBody.SetParent(heroGo.transform, false);
        hBody.localPosition = new Vector3(0, 0.95f, 0);
        Prim(PrimitiveType.Capsule, "Torso", hBody, Vector3.zero, new Vector3(0.7f, 0.5f, 0.55f), Vector3.zero, steel);
        Prim(PrimitiveType.Cube, "Tabard", hBody, new Vector3(0, -0.02f, 0), new Vector3(0.6f, 0.66f, 0.5f), Vector3.zero, ally);
        Prim(PrimitiveType.Cube, "Emblem", hBody, new Vector3(0, 0.05f, 0.26f), new Vector3(0.18f, 0.24f, 0.02f), Vector3.zero, gold);
        Prim(PrimitiveType.Cube, "Belt", hBody, new Vector3(0, -0.3f, 0), new Vector3(0.66f, 0.1f, 0.54f), Vector3.zero, bark);
        Prim(PrimitiveType.Sphere, "Head", hBody, new Vector3(0, 0.72f, 0.02f), Vector3.one * 0.44f, Vector3.zero, skin);
        Prim(PrimitiveType.Sphere, "Beard", hBody, new Vector3(0, 0.6f, 0.14f), new Vector3(0.34f, 0.26f, 0.22f), Vector3.zero, hair);
        Prim(PrimitiveType.Cylinder, "Crown", hBody, new Vector3(0, 0.94f, 0.02f), new Vector3(0.42f, 0.08f, 0.42f), Vector3.zero, gold);
        for (int i = 0; i < 5; i++)
        {
            float a = i * 72f * Mathf.Deg2Rad;
            Mesh0(pyramid, "CrownTip", hBody, new Vector3(Mathf.Cos(a) * 0.19f, 1.0f, 0.02f + Mathf.Sin(a) * 0.19f), new Vector3(0.12f, 0.16f, 0.12f), Vector3.zero, gold);
        }
        var crest = new GameObject("Crest").transform;
        crest.SetParent(hBody, false);
        crest.localPosition = new Vector3(0, 1.0f, -0.05f);
        Prim(PrimitiveType.Sphere, "Gem", crest, new Vector3(0, 0.05f, 0.2f), Vector3.one * 0.09f, Vector3.zero, goldGlow);
        foreach (var sx in new[] { -0.4f, 0.4f })
            Prim(PrimitiveType.Sphere, "Shoulder", hBody, new Vector3(sx, 0.32f, 0), Vector3.one * 0.32f, Vector3.zero, steel);
        var armL = new GameObject("ArmL").transform;
        armL.SetParent(hBody, false);
        armL.localPosition = new Vector3(-0.46f, 0.25f, 0);
        Prim(PrimitiveType.Capsule, "Arm", armL, new Vector3(0, -0.25f, 0), new Vector3(0.17f, 0.24f, 0.17f), Vector3.zero, steel);
        Prim(PrimitiveType.Cube, "Shield", armL, new Vector3(-0.1f, -0.3f, 0.12f), new Vector3(0.08f, 0.62f, 0.48f), new Vector3(0, -8, 0), ally);
        Prim(PrimitiveType.Cube, "Boss", armL, new Vector3(-0.15f, -0.3f, 0.12f), new Vector3(0.05f, 0.2f, 0.2f), new Vector3(45, 0, 0), gold);
        var armR = new GameObject("ArmR").transform;
        armR.SetParent(hBody, false);
        armR.localPosition = new Vector3(0.46f, 0.25f, 0);
        Prim(PrimitiveType.Capsule, "Arm", armR, new Vector3(0, -0.25f, 0), new Vector3(0.17f, 0.24f, 0.17f), Vector3.zero, steel);
        Prim(PrimitiveType.Cylinder, "Staff", armR, new Vector3(0.05f, -0.15f, 0.2f), new Vector3(0.07f, 0.65f, 0.07f), new Vector3(70, 0, 0), wood);
        Prim(PrimitiveType.Sphere, "StaffOrb", armR, new Vector3(0.05f, 0.05f, 0.82f), Vector3.one * 0.2f, Vector3.zero, goldGlow);
        var cape = new GameObject("Cape").transform;
        cape.SetParent(hBody, false);
        cape.localPosition = new Vector3(0, 0.42f, -0.24f);
        Prim(PrimitiveType.Cube, "Cloth", cape, new Vector3(0, -0.42f, -0.02f), new Vector3(0.62f, 0.85f, 0.05f), Vector3.zero, ally);
        Transform Leg(string n, float x)
        {
            var l = new GameObject(n).transform;
            l.SetParent(heroGo.transform, false);
            l.localPosition = new Vector3(x, 0.6f, 0);
            Prim(PrimitiveType.Capsule, "Leg", l, new Vector3(0, -0.3f, 0), new Vector3(0.22f, 0.3f, 0.22f), Vector3.zero, shadow);
            Prim(PrimitiveType.Sphere, "Boot", l, new Vector3(0, -0.55f, 0.06f), new Vector3(0.2f, 0.14f, 0.3f), Vector3.zero, bark);
            return l;
        }
        var legL = Leg("LegL", -0.17f);
        var legR = Leg("LegR", 0.17f);
        heroGo.transform.localScale = Vector3.one * 1.35f;
        Outline(heroGo, 0.035f);
        SetLayer(heroGo, UnitLayer);
        var agent = heroGo.AddComponent<NavMeshAgent>();
        agent.radius = 0.45f;
        agent.height = 2f;
        agent.speed = 7f;
        agent.acceleration = 40f;
        agent.angularSpeed = 900f;
        agent.stoppingDistance = 0.1f;
        agent.avoidancePriority = 40;
        heroGo.AddComponent<Rigidbody>().isKinematic = true;
        var trig = heroGo.AddComponent<SphereCollider>();
        trig.isTrigger = true;
        trig.radius = 0.7f;
        trig.center = new Vector3(0, 0.9f, 0);
        var h = heroGo.AddComponent<Health>();
        h.team = Team.Ally;
        h.max = 180f;
        h.radius = 0.5f;
        h.punchTarget = hBody;
        var hero = heroGo.AddComponent<Hero>();
        hero.body = hBody;
        hero.legL = legL;
        hero.legR = legR;
        hero.armL = armL;
        hero.armR = armR;
        hero.crest = crest;
        hero.cape = cape;
        return hero;
    }

    static void Crystals(Transform parent)
    {
        var root = new GameObject("GoldCrystals").transform;
        root.SetParent(parent, false);
        Vector2[] spots = { new(-20, 12), new(-14, -12), new(-6, 11.5f), new(2, -12), new(8, 12.5f), new(14, -11.5f), new(20, 12), new(-22, -12.5f) };
        foreach (var p in spots)
        {
            var c = new GameObject("GoldCrystal");
            c.transform.SetParent(root, false);
            c.transform.position = new Vector3(p.x, 0f, p.y);
            Prim(PrimitiveType.Sphere, "Ore", c.transform, new Vector3(0, 0.1f, 0), new Vector3(1.6f, 0.4f, 1.4f), Vector3.zero, stoneCool);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(c.transform, false);
            vis.localPosition = new Vector3(0, 0.7f, 0);
            Prim(PrimitiveType.Cube, "Shard", vis, Vector3.zero, new Vector3(0.45f, 0.9f, 0.45f), new Vector3(0, 0, 12), goldGlow);
            Prim(PrimitiveType.Cube, "Shard2", vis, new Vector3(0.3f, -0.2f, 0.1f), new Vector3(0.3f, 0.55f, 0.3f), new Vector3(0, 30, -25), goldGlow);
            Prim(PrimitiveType.Cube, "Shard3", vis, new Vector3(-0.25f, -0.25f, -0.15f), new Vector3(0.25f, 0.45f, 0.25f), new Vector3(10, -20, 28), goldGlow);
            Outline(c, 0.04f);
            SetLayer(c, UnitLayer);
            var trig = c.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 1.1f;
            trig.center = new Vector3(0, 0.7f, 0);
            c.AddComponent<GoldCrystal>().visual = vis;
        }
    }

    // ==================================================================== effects
    static Fx Effects(Transform templates)
    {
        var fxGo = new GameObject("Fx");
        var fx = fxGo.AddComponent<Fx>();
        fx.burst = OneShot(fxGo.transform, "Burst", fxSoft, 0.9f, ParticleSystemRenderMode.Billboard, shrink: true, grow: false);
        fx.dust = OneShot(fxGo.transform, "Dust", smokeMat, -0.05f, ParticleSystemRenderMode.Billboard, shrink: false, grow: true);
        fx.rays = OneShot(fxGo.transform, "Rays", fxAdd, 0f, ParticleSystemRenderMode.Stretch, shrink: true, grow: false);
        fx.motes = Motes(fxGo.transform);
        var impulse = fxGo.AddComponent<CinemachineImpulseSource>();
        impulse.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
        impulse.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
        impulse.ImpulseDefinition.ImpulseDuration = 0.25f;
        impulse.DefaultVelocity = new Vector3(0.4f, -1f, 0f);
        fx.impulse = impulse;
        var flash = new GameObject("FlashLight").AddComponent<Light>();
        flash.transform.SetParent(fxGo.transform, false);
        flash.type = LightType.Point;
        flash.color = Palette.Gold;
        flash.range = 14f;
        flash.intensity = 0f;
        flash.shadows = LightShadows.None;
        fx.flashLight = flash;

        // hero bolt
        var projGo = Prim(PrimitiveType.Sphere, "Bolt", templates, Vector3.zero, Vector3.one * 0.32f, Vector3.zero, goldGlow);
        projGo.layer = UnitLayer;
        projGo.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        var proj = projGo.AddComponent<Projectile>();
        proj.body = projGo.GetComponent<Renderer>();
        fx.projectileTemplate = proj;

        // lobbed: grenade, boulder, cow
        var lobGo = new GameObject("Lobbed");
        lobGo.transform.SetParent(templates, false);
        var g = new GameObject("Grenade").transform;
        g.SetParent(lobGo.transform, false);
        Prim(PrimitiveType.Sphere, "Orb", g, Vector3.zero, Vector3.one * 0.4f, Vector3.zero, goldGlow);
        Prim(PrimitiveType.Cube, "CrossV", g, new Vector3(0, 0.3f, 0), new Vector3(0.07f, 0.26f, 0.07f), Vector3.zero, gold);
        Prim(PrimitiveType.Cube, "CrossH", g, new Vector3(0, 0.33f, 0), new Vector3(0.2f, 0.07f, 0.07f), Vector3.zero, gold);
        var bo = Prim(PrimitiveType.Sphere, "Boulder", lobGo.transform, Vector3.zero, new Vector3(0.6f, 0.52f, 0.56f), Vector3.zero, stoneCool);
        var cowRoot = new GameObject("CowRoot").transform;
        cowRoot.SetParent(lobGo.transform, false);
        Cow(cowRoot, new Vector3(0, -0.6f, 0), 0.65f, Vector3.zero);
        Outline(lobGo, 0.03f);
        SetLayer(lobGo, UnitLayer);
        var lob = lobGo.AddComponent<Lobbed>();
        lob.grenadeVisual = g.gameObject;
        lob.boulderVisual = bo;
        lob.cowVisual = cowRoot.gameObject;
        fx.lobTemplate = lob;

        var splat = Mesh0(flatQuad, "BloodSplat", templates, Vector3.zero, Vector3.one, Vector3.zero, bloodMat);
        splat.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        fx.bloodSplatTemplate = splat.GetComponent<Renderer>();

        var markerRoot = new GameObject("ClickMarker").transform;
        markerRoot.SetParent(fxGo.transform, false);
        var marker = Mesh0(flatQuad, "Ring", markerRoot, Vector3.zero, new Vector3(2f, 1f, 2f), Vector3.zero, markerMat);
        marker.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        markerRoot.gameObject.SetActive(false);
        fx.clickMarker = markerRoot;
        return fx;
    }

    static ParticleSystem OneShot(Transform parent, string name, Material mat, float gravity, ParticleSystemRenderMode mode, bool shrink, bool grow)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startSpeed = 0f;
        main.gravityModifier = gravity;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 2000;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var shape = ps.shape;
        shape.enabled = false;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, grow ? AnimationCurve.EaseInOut(0, 0.6f, 1, 1.6f) : AnimationCurve.Linear(0, 1, 1, shrink ? 0 : 1));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                   new[] { new GradientAlphaKey(grow ? 0.8f : 1f, 0), new GradientAlphaKey(grow ? 0.5f : 1f, 0.5f), new GradientAlphaKey(0, 1) });
        col.color = gr;
        if (grow)
        {
            var lim = ps.limitVelocityOverLifetime;
            lim.enabled = true;
            lim.dampen = 0.15f;
            lim.limit = 0.5f;
        }
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.renderMode = mode;
        if (mode == ParticleSystemRenderMode.Stretch)
        {
            r.lengthScale = 2.5f;
            r.velocityScale = 0.06f;
        }
        r.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    struct LoopSpec { public Material mat; public Color c0, c1; public float size, life, speed, radius, grow; }
    static LoopSpec Smoke() => new LoopSpec { mat = smokeMat, c0 = Palette.WithAlpha(Palette.Shadow, 0.75f), c1 = Palette.WithAlpha(Palette.Stone, 0f), size = 1.1f, life = 2.6f, speed = 1.4f, radius = 0.6f, grow = 2.6f };
    static LoopSpec Fire() => new LoopSpec { mat = fxAdd, c0 = Palette.Gold, c1 = Palette.WithAlpha(Palette.Enemy, 0f), size = 0.9f, life = 0.7f, speed = 1.8f, radius = 0.8f, grow = 0.3f };
    static LoopSpec Chimney() => new LoopSpec { mat = smokeMat, c0 = Palette.WithAlpha(Palette.AllyLight, 0.55f), c1 = Palette.WithAlpha(Palette.SkyCool, 0f), size = 0.45f, life = 3f, speed = 0.8f, radius = 0.1f, grow = 3f };

    static ParticleSystem LoopFx(Transform parent, string name, Vector3 lp, LoopSpec s)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = lp;
        go.transform.localRotation = Quaternion.Euler(-90, 0, 0);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = new ParticleSystem.MinMaxCurve(s.life * 0.7f, s.life);
        main.startSpeed = new ParticleSystem.MinMaxCurve(s.speed * 0.6f, s.speed);
        main.startSize = new ParticleSystem.MinMaxCurve(s.size * 0.7f, s.size);
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 200;
        var em = ps.emission;
        em.rateOverTime = 0f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 12f;
        shape.radius = s.radius;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0, 1f, 1, s.grow));
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var gr = new Gradient();
        gr.SetKeys(new[] { new GradientColorKey(s.c0, 0), new GradientColorKey(s.c1, 1) },
                   new[] { new GradientAlphaKey(0f, 0), new GradientAlphaKey(s.c0.a, 0.15f), new GradientAlphaKey(0, 1) });
        col.color = gr;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = s.mat;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    static ParticleSystem Motes(Transform parent)
    {
        var go = new GameObject("Motes");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0, 2.5f, 0);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = 9f;
        main.startSpeed = 0.25f;
        main.startSize = 0.13f;
        main.startColor = Palette.WithAlpha(Palette.SunWarm, 0.6f);
        main.maxParticles = 120;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.prewarm = true;
        var em = ps.emission;
        em.rateOverTime = 12f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(100f, 3f, 30f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Palette.SunWarm, 0), new GradientColorKey(Palette.SunWarm, 1) },
                  new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.7f, 0.3f), new GradientAlphaKey(0, 1) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = fxSoft;
        r.shadowCastingMode = ShadowCastingMode.Off;
        return ps;
    }

    // ==================================================================== helpers
    // Dark outline: a front-culled, slightly enlarged copy of every mesh (inverted hull).
    static void Outline(GameObject root, float thickness)
    {
        var list = root.GetComponentsInChildren<MeshRenderer>(true);
        foreach (var r in list)
        {
            if (r.name == "Hull" || noHull.Contains(r.sharedMaterial)) continue;
            if (r.GetComponent<TMPro.TMP_Text>() != null) continue;
            var mf = r.GetComponent<MeshFilter>();
            if (mf == null || mf.sharedMesh == null) continue;
            var bounds = mf.sharedMesh.bounds;
            Vector3 ls = r.transform.lossyScale;
            Vector3 size = new Vector3(Mathf.Abs(bounds.size.x * ls.x), Mathf.Abs(bounds.size.y * ls.y), Mathf.Abs(bounds.size.z * ls.z));
            Vector3 f = new Vector3(Factor(size.x, thickness), Factor(size.y, thickness), Factor(size.z, thickness));
            var hull = new GameObject("Hull");
            hull.layer = r.gameObject.layer;
            hull.transform.SetParent(r.transform, false);
            hull.transform.localScale = f;
            hull.transform.localPosition = -Vector3.Scale(bounds.center, f - Vector3.one);
            hull.AddComponent<MeshFilter>().sharedMesh = mf.sharedMesh;
            var hr = hull.AddComponent<MeshRenderer>();
            hr.sharedMaterial = outlineMat;
            hr.shadowCastingMode = ShadowCastingMode.Off;
            hr.receiveShadows = false;
        }
    }

    static float Factor(float size, float t) => size < 1e-4f ? 1f : (size + 2f * t) / size;

    static void SetLayer(GameObject go, int layer)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
    }

    static GameObject Mesh0(Mesh mesh, string name, Transform parent, Vector3 lp, Vector3 ls, Vector3 le, Material m)
    {
        var g = new GameObject(name);
        g.transform.SetParent(parent, false);
        g.transform.localPosition = lp;
        g.transform.localScale = ls;
        g.transform.localEulerAngles = le;
        g.AddComponent<MeshFilter>().sharedMesh = mesh;
        g.AddComponent<MeshRenderer>().sharedMaterial = m;
        return g;
    }

    public static Material Mat(string name, Color c, float smooth = 0.15f, Color? emission = null, Shader shader = null)
    {
        string path = $"{MatDir}/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m != null && shader != null && m.shader != shader) { AssetDatabase.DeleteAsset(path); m = null; }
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
