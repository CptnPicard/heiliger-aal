using System.Collections.Generic;
using System.IO;
using System.Linq;
using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

// Builds the whole "Heiliger Aal" scene (Assets/Scenes/Main.unity) from code:
// light, post, cameras, an engraved meadow with a winding road, dense forest
// (front rows can be chopped), cloud shadows, both Haupthäuser, gold
// veins, 9 building and 7 unit templates, the RTS camera, effects, HUD, NavMesh.
// Everything visible is a paper cut-out painted by Assets/Editor/PaperArt.cs.
// Re-runnable. Run: unity command script run --file AgentScripts/BuildGame.cs --entry BuildGame.All
public static class BuildGame
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string MatDir = "Assets/Art/Materials";
    const string MeshDir = "Assets/Art/Meshes";
    const int UnitLayer = 2; // "Ignore Raycast": never blocks clicks or the NavMesh bake
    // the playable meadow: x in [-HX, HX], z in [-HZ, HZ]; forest beyond
    const float HX = 75f, HZ = 23f, CastleX = 60f;
    const float CamPitch = 50f;

    static System.Random rng;
    static Mesh cone, cone6, pyramid, prism, flatQuad, torus;
    static Texture2D soft;
    static Material outlineMat, pupilMat, ghostMat;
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
        PaperArt.Begin();
        var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Lighting();
        var titleCam = Cameras();
        Environment();

        // ---------------------------------------------------------------- gameplay
        var gameplay = new GameObject("Gameplay").transform;
        var templates = new GameObject("Templates").transform;
        templates.SetParent(gameplay, false);
        templates.gameObject.SetActive(false);

        var playerCastle = BuildCastle(gameplay, Team.Ally, new Vector3(-CastleX, 0f, 0f));
        var enemyCastle = BuildCastle(gameplay, Team.Enemy, new Vector3(CastleX, 0f, 0f));

        var rabbit = RabbitTemplate(templates);
        var knight = KnightTemplate(templates);
        var rider = RiderTemplate(templates);
        var monk = MonkTemplate(templates);
        var catapult = CatapultTemplate(templates);
        var prophet = ProphetTemplate(templates);

        // units are free: each production building sends one out every `time` seconds
        var units = new[]
        {
            U("Weißer Hase", "Flink, flauschig und gemeingefährlich. Beißt in alles.", 0, 0, 12f, Palette.Snow, rabbit),
            U("Steckenpferd-Reiter", "Reiter ohne Pferd. Schnell, und man hört sie von Weitem.", 0, 0, 18f, Palette.Hay, rider),
            U("Schwarzer Ritter", "Sehr zäh. Gibt nie auf, auch nicht ohne Arme.", 0, 0, 27f, Palette.StoneCool, knight),
            U("Granatenmönch", "Zählt bis drei (ungefähr). Flächenschaden.", 0, 0, 24f, Palette.Gold, monk),
            U("Katapult", "Einzige echte Waffe gegen Türme und Mauern. Manchmal fliegt eine Kuh.", 0, 0, 36f, Palette.Wood, catapult),
            U("Prophet", "Predigt feindliche Truppen auf deine Seite.", 0, 0, 33f, Palette.Flower2, prophet),
        };
        string Every(int i) => $"Schickt alle {units[i].trainTime:0} s: {units[i].name}.";
        var defs = new[]
        {
            B("Goldmine", "Gräbt von selbst Gold. Auf einem Goldvorkommen doppelt so viel, bis es leer ist.", 100, 0, 12f, BuildingKind.Mine, Palette.Gold, BuildingTemplate(templates, "Goldmine", Goldmine, 700f, 2.6f, 4.0f), -1, 2.6f),
            B("Hasenbau", Every(0), 120, 0, 14f, BuildingKind.Production, Palette.Snow, BuildingTemplate(templates, "Hasenbau", Hasenbau, 450f), 0),
            B("Stall", Every(1), 160, 0, 16f, BuildingKind.Production, Palette.Hay, BuildingTemplate(templates, "Stall", Stall, 500f), 1),
            B("Ritterhalle", Every(2), 220, 0, 20f, BuildingKind.Production, Palette.StoneCool, BuildingTemplate(templates, "Ritterhalle", Ritterhalle, 600f), 2),
            B("Kapelle", Every(3), 200, 0, 18f, BuildingKind.Production, Palette.Gold, BuildingTemplate(templates, "Kapelle", Kapelle, 500f), 3),
            B("Werkstatt", Every(4), 260, 0, 22f, BuildingKind.Production, Palette.Wood, BuildingTemplate(templates, "Werkstatt", Werkstatt, 500f), 4),
            B("Sternenstall", Every(5), 260, 0, 22f, BuildingKind.Production, Palette.Flower2, BuildingTemplate(templates, "Sternenstall", Sternenstall, 450f), 5),
            B("Wachturm", "Schießt auf Feinde in der Nähe. Frei oder in eine eigene Mauer gesetzt.", 120, 0, 12f, BuildingKind.Tower, Palette.Stone, TowerTemplate(templates), -1, 1.9f, 1),
            B("Mauer", "Ein Feld Mauer. Ziehen baut eine ganze Reihe. Feinde müssen sie einreißen.", 10, 0, 2f, BuildingKind.Wall, Palette.StoneCool, WallTemplate(templates), -1, 1.6f, 1),
            B("Tor", "In eine eigene Mauer setzen. Nur eigene Truppen kommen durch.", 40, 0, 5f, BuildingKind.Gate, Palette.Wood, GateTemplate(templates), -1, 1.6f, 1),
        };
        foreach (var d in defs)
        {
            var tr = d.template.GetComponent<Trainer>();
            if (d.trains >= 0) tr.options = new[] { units[d.trains] };
            else Object.DestroyImmediate(tr);
        }

        // gold veins (point-symmetric), all round the middle between the two
        // sides, off the road: whoever wants gold has to go out for it
        var veins = new GameObject("GoldDeposits").transform;
        veins.SetParent(gameplay, false);
        GoldDeposit firstVein = null;
        foreach (var (pos, amount) in new[] { (new Vector3(-9f, 0f, 13.5f), 2500), (new Vector3(-15f, 0f, -10.5f), 2500), (new Vector3(-3f, 0f, -16.5f), 2000) })
        {
            var dv = BuildDeposit(veins, pos, amount);
            if (firstVein == null) firstVein = dv;
            BuildDeposit(veins, -pos, amount);
        }
        var hudArt = new HudArt();
        MakeHudArt(hudArt, playerCastle, firstVein, units, defs);
        hudArt.minimap = MinimapArt();

        // ---- gameplay camera: follows a pivot the RtsCamera moves ----
        var pivot = new GameObject("CameraPivot");
        pivot.transform.position = new Vector3(-CastleX + 22f, 0f, 2f);
        var gameCamGo = new GameObject("GameCam");
        gameCamGo.transform.rotation = Quaternion.Euler(CamPitch, 0f, 0f);
        gameCamGo.transform.position = pivot.transform.position + Quaternion.Euler(CamPitch, 0f, 0f) * new Vector3(0, 0, -StartDistance);
        var gameCam = gameCamGo.AddComponent<CinemachineCamera>();
        gameCam.Follow = pivot.transform;
        gameCam.Lens.FieldOfView = 38f;
        gameCam.Lens.FarClipPlane = 400f;
        gameCam.Priority = 10;
        var composer = gameCamGo.AddComponent<CinemachinePositionComposer>();
        composer.CameraDistance = StartDistance; // far out: the whole half at a glance; zoom in to look at units
        composer.Damping = new Vector3(0.12f, 0.12f, 0.12f);
        composer.TargetOffset = Vector3.zero;
        gameCamGo.AddComponent<CinemachineImpulseListener>();
        var rts = pivot.AddComponent<RtsCamera>();
        rts.composer = composer;
        rts.xRange = new Vector2(-HX, HX);
        rts.zRange = new Vector2(-HZ, HZ - 4f);

        var fx = Effects(templates);

        // ---- game: loop, AI, audio, HUD, input, cameras, save ----
        var game = new GameObject("Game");
        var loop = game.AddComponent<GameLoop>();
        loop.units = units;
        loop.buildings = defs;
        loop.playerCastle = playerCastle;
        loop.enemyCastle = enemyCastle;
        loop.mapHalf = new Vector2(HX - 1.5f, HZ + 0.5f);
        game.AddComponent<EnemyAI>();
        game.AddComponent<Sfx>();
        var hud = game.AddComponent<Hud>();
        hud.worldCamera = Camera.main;
        hud.art = hudArt;
        hud.paperFont = AssetDatabase.LoadAssetAtPath<Font>("Assets/Art/Fonts/IMFellEnglish.ttf");
        hud.cursor = PaperCursor(out hud.cursorHotspot);
        hud.mapRect = new Vector4(MapMinX, MapMinZ, MapMaxX, MapMaxZ);
        var input = game.AddComponent<InputRouter>();
        input.cam = Camera.main;
        input.clickMask = ~(1 << UnitLayer);
        input.ghostMaterial = ghostMat;
        input.boardMaterial = BoardMaterial();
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
        Brighten(templates, playerCastle.transform, enemyCastle.transform);
        EditorSceneManager.SaveScene(scene, ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();

        var tri = NavMesh.CalculateTriangulation();
        var p = new NavMeshPath();
        bool path = NavMesh.CalculatePath(new Vector3(CastleX - 8f, 0, 4f), new Vector3(-CastleX + 8f, 0, 4f), NavMesh.AllAreas, p);
        int renderers = Object.FindObjectsByType<Renderer>(FindObjectsInactive.Include).Length;
        return $"built {ScenePath}: navmesh verts={tri.vertices.Length} path={path}/{p.status} renderers={renderers}";
    }

    static UnitDef U(string name, string blurb, int gold, int wood, float time, Color icon, Unit template) =>
        new UnitDef { name = name, blurb = blurb, gold = gold, wood = wood, trainTime = time, iconColor = icon, template = template };

    static BuildingDef B(string name, string blurb, int gold, int wood, float time, BuildingKind kind, Color icon, Building template, int trains, float radius = 2.8f, int cells = 2) =>
        new BuildingDef { name = name, blurb = blurb, gold = gold, wood = wood, buildTime = time, kind = kind, iconColor = icon, template = template, trains = trains, radius = radius, cells = cells };

    // the chessboard shown while building: unlit, coloured per square by vertex colour
    static Material BoardMaterial()
    {
        const string path = MatDir + "/Chessboard.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(Shader.Find("Sprites/Default"));
            AssetDatabase.CreateAsset(m, path);
        }
        m.renderQueue = 3000;
        EditorUtility.SetDirty(m);
        return m;
    }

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

        pupilMat = Mat("Pupil", new Color(0.06f, 0.05f, 0.08f), 0.6f);
        // the placement ghost: unlit and see-through, tinted green or red per frame
        ghostMat = Mat("Ghost", new Color(0.4f, 1f, 0.5f, 0.42f), shader: unlit);
        ghostMat.SetFloat("_Surface", 1f);
        ghostMat.SetFloat("_Blend", 0f);
        ghostMat.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
        ghostMat.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
        ghostMat.SetFloat("_ZWrite", 0f);
        ghostMat.SetOverrideTag("RenderType", "Transparent");
        ghostMat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
        ghostMat.renderQueue = (int)RenderQueue.Transparent;
        EditorUtility.SetDirty(ghostMat);
        noHull.Clear();
        foreach (var m in new[] { pupilMat, glass, goldGlow, eyeGlow, water, fxSoft, smokeMat, cloudMat, bloodMat, markerMat, fxAdd, rayMat, plotRim, outlineMat })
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
        urp.shadowDistance = 150f; // the camera starts far out
        EditorUtility.SetDirty(urp);
        // every quality level (the browser plays on the Mobile one) sees as far
        foreach (var guid in AssetDatabase.FindAssets("t:UniversalRenderPipelineAsset", new[] { "Assets/Settings" }))
        {
            var a = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(AssetDatabase.GUIDToAssetPath(guid));
            if (a == null || a == urp) continue;
            a.supportsHDR = true;
            a.shadowDistance = 150f;
            EditorUtility.SetDirty(a);
        }

        // soft warm sun from the front left: the cut-outs cast their shadows behind them
        var sunGo = new GameObject("Sun");
        var sun = sunGo.AddComponent<Light>();
        sun.type = LightType.Directional;
        sun.color = new Color(1f, 0.95f, 0.86f);
        sun.intensity = 1.15f;
        sun.shadows = LightShadows.Soft;
        sun.shadowStrength = 0.55f;
        sunGo.transform.rotation = Quaternion.Euler(46f, 28f, 0f);
        RenderSettings.sun = sun;

        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.8f, 0.76f, 0.68f);
        RenderSettings.skybox = null;
        // the far forest fades into the paper
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.Linear;
        RenderSettings.fogColor = PaperArt.PaperColor;
        RenderSettings.fogStartDistance = 130f;
        RenderSettings.fogEndDistance = 260f;

        var volGo = new GameObject("Global Volume");
        var vol = volGo.AddComponent<Volume>();
        vol.isGlobal = true;
        const string path = "Assets/Settings/LaneDefenseVolume.asset";
        AssetDatabase.DeleteAsset(path);
        var profile = ScriptableObject.CreateInstance<VolumeProfile>();
        AssetDatabase.CreateAsset(profile, path);
        profile.Add<Tonemapping>(true).mode.Override(TonemappingMode.Neutral);
        var bloom = profile.Add<Bloom>(true);
        bloom.intensity.Override(0.25f);
        bloom.threshold.Override(1.1f);
        bloom.scatter.Override(0.5f);
        var ca = profile.Add<ColorAdjustments>(true);
        ca.saturation.Override(-6f);
        ca.contrast.Override(12f);
        ca.postExposure.Override(0.35f);
        ca.colorFilter.Override(new Color(1f, 0.97f, 0.9f));
        var grain = profile.Add<FilmGrain>(true);
        grain.type.Override(FilmGrainLookup.Thin1);
        grain.intensity.Override(0.12f);
        var vig = profile.Add<Vignette>(true);
        vig.intensity.Override(0.3f);
        vig.color.Override(PaperArt.Hex("#3A2614"));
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
        cam.backgroundColor = PaperArt.PaperColor;
        cam.fieldOfView = 40f;
        cam.farClipPlane = 400f;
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
    const float StartDistance = 60f;

    static float LaneZ(float x) => 2.6f * Mathf.Sin(x * 0.05f + 0.4f);
    static float R(float a, float b) => Mathf.Lerp(a, b, (float)rng.NextDouble());

    static void Environment()
    {
        var world = new GameObject("World").transform;

        // ground: what right-clicks hit and the NavMesh bakes on; an engraved meadow
        var grassMat = PaperArt.Meadow(1f);
        grassMat.SetTextureScale("_BaseMap", new Vector2((2 * HX + 60) / 9f, (2 * HZ + 60) / 9f));
        var ground = Prim(PrimitiveType.Cube, "Ground", world, new Vector3(0, -0.5f, 0), new Vector3(2 * HX + 60, 1, 2 * HZ + 60), Vector3.zero, grassMat, keepCollider: true);
        ground.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;

        // invisible bounds keep everyone on the meadow; north and south right
        // on the chessboard's edge, or there'd be a way round every wall
        const float edgeZ = BuildGrid.H * BuildGrid.Cell * 0.5f + 0.5f;
        foreach (var (pos, size) in new[] {
            (new Vector3(0, 1.5f, edgeZ), new Vector3(2 * HX + 10, 3, 1)), (new Vector3(0, 1.5f, -edgeZ), new Vector3(2 * HX + 10, 3, 1)),
            (new Vector3(-HX - 3f, 1.5f, 0), new Vector3(1, 3, 2 * HZ + 10)), (new Vector3(HX + 3f, 1.5f, 0), new Vector3(1, 3, 2 * HZ + 10)) })
        {
            var b = new GameObject("Bound");
            b.transform.SetParent(world, false);
            b.transform.localPosition = pos;
            b.AddComponent<BoxCollider>().size = size;
        }

        // the winding dirt road: one ribbon along the lane
        {
            var verts = new List<Vector3>();
            var uvs = new List<Vector2>();
            var tris = new List<int>();
            const float halfW = 3.7f;
            float len = 0f;
            Vector3 last = Vector3.zero;
            int n = 0;
            for (float x = -CastleX - 4f; x <= CastleX + 4.01f; x += 1f, n++)
            {
                var c = new Vector3(x, 0.025f, LaneZ(x));
                var t = new Vector3(1f, 0f, LaneZ(x + 0.5f) - LaneZ(x - 0.5f)).normalized;
                var side = new Vector3(-t.z, 0f, t.x);
                if (n > 0) len += (c - last).magnitude;
                last = c;
                verts.Add(c - side * halfW); verts.Add(c + side * halfW);
                float u = len / (4f * halfW);
                uvs.Add(new Vector2(u, 0f)); uvs.Add(new Vector2(u, 1f));
                if (n > 0)
                {
                    int a = (n - 1) * 2;
                    tris.AddRange(new[] { a, a + 1, a + 3, a, a + 3, a + 2 });
                }
            }
            var mesh = new Mesh();
            mesh.SetVertices(verts);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(tris, 0);
            mesh.RecalculateNormals();
            var nrm = mesh.normals;
            if (nrm[0].y < 0f) { for (int k = 0; k < tris.Count; k += 3) { int tmp = tris[k + 1]; tris[k + 1] = tris[k + 2]; tris[k + 2] = tmp; } mesh.SetTriangles(tris, 0); mesh.RecalculateNormals(); }
            mesh.RecalculateBounds();
            SaveMesh(mesh, "Road");
            var road = new GameObject("Road");
            road.transform.SetParent(world, false);
            road.AddComponent<MeshFilter>().sharedMesh = mesh;
            var rr = road.AddComponent<MeshRenderer>();
            rr.sharedMaterial = PaperArt.Road();
            rr.shadowCastingMode = ShadowCastingMode.Off;

            // the sand of each side's Sammelplatz (BuildGrid.RallyYard): cells
            // RallyNear..RallyFar in front of the castle, RallyHalf to each side,
            // a little wider for the ragged edge; over the road
            float depth = BuildGrid.RallyFar - BuildGrid.RallyNear + 1f, width = 2f * BuildGrid.RallyHalf + 1f;
            var sandMat = PaperArt.SandYard(depth, width);
            foreach (var side in new[] { -1f, 1f })
            {
                float mid = side * CastleX - side * (BuildGrid.RallyNear + BuildGrid.RallyFar) * 0.5f;
                var yard = Mesh0(flatQuad, "Sammelplatz", world, new Vector3(mid, 0.035f, 0f), new Vector3(depth, 1f, width), Vector3.zero, sandMat);
                yard.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
            }
        }

        // forest: dense mixed band north and south, and behind both castles
        var forest = new GameObject("Forest").transform;
        forest.SetParent(world, false);
        for (float x = -HX - 22; x <= HX + 22; x += 2.5f)
            for (float zAbs = HZ + 0.5f; zAbs <= HZ + 18f; zAbs += 2.6f)
                foreach (var side in new[] { 1f, -1f })
                {
                    var p = new Vector3(x + R(-1f, 1f), 0, side * (zAbs + R(-0.9f, 0.9f)));
                    Tree(forest, p, zAbs < HZ + 3.5f);
                }
        for (float xAbs = HX + 4.5f; xAbs <= HX + 20f; xAbs += 2.6f)
            for (float z = -HZ; z <= HZ; z += 2.6f)
                foreach (var side in new[] { 1f, -1f })
                    Tree(forest, new Vector3(side * (xAbs + R(-0.8f, 0.8f)), 0, z + R(-0.9f, 0.9f)), xAbs < HX + 7f);
        for (int i = 0; i < 60; i++)
        {
            float x = R(-HX, HX), z = (rng.Next(2) == 0 ? 1 : -1) * R(HZ - 2f, HZ - 0.5f);
            if (Blocked(x, z)) continue;
            Standee(forest, PaperArt.Bush(), new Vector3(x, 0, z), R(0.7f, 1.2f), rng.Next(2) == 0);
        }
        // rocks
        for (int i = 0; i < 30; i++)
        {
            float x = R(-HX, HX), z = (rng.Next(2) == 0 ? 1 : -1) * R(HZ - 1.8f, HZ - 0.4f);
            if (Blocked(x, z)) continue;
            Standee(world, PaperArt.Rock(), new Vector3(x, 0, z), R(0.6f, 1.3f), rng.Next(2) == 0);
        }

        foreach (var t in world.GetComponentsInChildren<Transform>(true))
            GameObjectUtility.SetStaticEditorFlags(t.gameObject, StaticEditorFlags.BatchingStatic | StaticEditorFlags.ContributeGI);

        // drifting cloud shadows
        var clouds = new GameObject("CloudShadows").transform;
        clouds.gameObject.AddComponent<CloudDrift>();
        for (int i = 0; i < 18; i++)
        {
            var c = Mesh0(flatQuad, "Cloud", clouds, new Vector3(R(-HX - 20, HX + 20), 0.09f + i * 0.002f, R(-HZ - 10, HZ + 10)), new Vector3(R(12, 22), 1, R(8, 13)), new Vector3(0, R(-20, 20), 0), cloudMat);
            c.GetComponent<Renderer>().shadowCastingMode = ShadowCastingMode.Off;
        }
    }

    static bool Blocked(float x, float z)
    {
        if (Mathf.Abs(z - LaneZ(x)) < 4.6f) return true;
        if (Mathf.Abs(x) > CastleX - 8f && Mathf.Abs(z) < 8f) return true; // castles
        return false;
    }


    // a cut-out on the ground, facing the camera
    static Transform Standee(Transform parent, PaperSprite sprite, Vector3 pos, float scale, bool mirror, bool shadows = true, string name = null)
    {
        var t = new GameObject(name ?? sprite.mat.name).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localScale = Vector3.one * scale;
        var paper = PaperArt.Plane(t);
        if (mirror) paper.localScale = new Vector3(-1f, 1f, 1f);
        var r = PaperArt.Card(paper, sprite, Vector3.zero, new Vector2(0.5f, 0.03f));
        if (!shadows) r.shadowCastingMode = ShadowCastingMode.Off;
        return t;
    }

    static PaperSprite[] treeKinds;
    static Transform Tree(Transform parent, Vector3 pos, bool outline)
    {
        treeKinds ??= new[] { PaperArt.Tree(0), PaperArt.Tree(1), PaperArt.Tree(2), PaperArt.Fir() };
        var kind = rng.Next(5) < 2 ? treeKinds[3] : treeKinds[rng.Next(3)];
        return Standee(parent, kind, pos, R(0.75f, 1.15f), rng.Next(2) == 0, name: "Tree");
    }

    // ==================================================================== castles
    // Units and buildings glow a little from inside, so they stand out bright
    // against the duller meadow, road and forest (no extra marks needed).
    const float Glow = 0.32f;
    static void Brighten(params Transform[] roots)
    {
        var mats = new HashSet<Material>();
        foreach (var root in roots)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true))
                if (!(r is ParticleSystemRenderer)) foreach (var m in r.sharedMaterials) if (m) mats.Add(m);
            foreach (var t in root.GetComponentsInChildren<TeamTint>(true))
            {
                foreach (var m in new[] { t.allyMaterial, t.enemyMaterial, t.allyStone, t.enemyStone }) if (m) mats.Add(m);
                if (t.allyCards != null) foreach (var m in t.allyCards) if (m) mats.Add(m);
                if (t.enemyCards != null) foreach (var m in t.enemyCards) if (m) mats.Add(m);
            }
        }
        foreach (var m in mats)
        {
            if (!m.HasProperty("_EmissionColor")) continue;
            var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : null;
            var tint = m.HasProperty("_BaseColor") ? m.GetColor("_BaseColor") : Color.white;
            m.SetTexture("_EmissionMap", tex);
            m.SetColor("_EmissionColor", (tex ? Color.white : tint) * Glow);
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
            EditorUtility.SetDirty(m);
        }
        AssetDatabase.SaveAssets();
    }

    static Castle BuildCastle(Transform parent, Team team, Vector3 pos)
    {
        bool isAlly = team == Team.Ally;
        var root = new GameObject(isAlly ? "PlayerCastle" : "EnemyCastle");
        root.transform.SetParent(parent, false);
        root.transform.position = pos;
        root.transform.rotation = Quaternion.Euler(0, isAlly ? 90f : -90f, 0); // gate (+z) faces the lane
        var v = new GameObject("Visual").transform;
        v.SetParent(root.transform, false);
        var banners = new List<Transform>();

        // a trodden yard on the ground, then the castle as two layers of cut-outs
        var flat = new GameObject("Yard").transform;
        flat.SetParent(v, false);
        flat.position = pos + new Vector3(0, 0.03f, 0);
        flat.rotation = Quaternion.Euler(90f, 0f, 0f);
        PaperArt.Card(flat, PaperArt.Yard(), Vector3.zero, new Vector2(0.5f, 0.5f)).shadowCastingMode = ShadowCastingMode.Off;
        var paper = PaperArt.Plane(v);
        PaperArt.Card(paper, PaperArt.CastleBack(isAlly), new Vector3(0, 0, 2.6f), new Vector2(0.5f, 0.01f));
        PaperArt.Card(paper, PaperArt.CastleFront(isAlly), new Vector3(0, 0, -3.6f), new Vector2(0.5f, 0.01f));
        foreach (var (fx, fy, fz) in new[] { (0f, 10.55f, 2.62f), (-4.4f, 8.95f, 2.62f), (4.4f, 8.95f, 2.62f), (-5f, 6.12f, -3.58f), (5f, 6.12f, -3.58f) })
            banners.Add(PaperArt.Joint(paper, "Flag", new Vector3(fx, fy, fz), PaperArt.Flag(isAlly), new Vector2(8f / 130f, 0.01f)));
        var posts = new List<Transform>();
        foreach (var px in new[] { -1.3f, 1.3f })
        {
            PaperArt.Card(paper, PaperArt.Archer(isAlly), new Vector3(px, 4.55f, -3.5f), new Vector2(0.5f, 0.05f));
            var post = new GameObject("ArcherPost").transform;
            post.SetParent(paper, false);
            post.localPosition = new Vector3(px, 5.2f, -3.6f);
            posts.Add(post);
        }

        var col = root.AddComponent<BoxCollider>();
        col.center = new Vector3(0, 1.5f, 0);
        col.size = new Vector3(9.4f, 3f, 9.4f);
        var h = root.AddComponent<Health>();
        h.team = team;
        h.max = 2200f;
        h.radius = 5.8f;
        h.isStructure = true;
        h.punchTarget = v;
        var dv = root.AddComponent<DamageVisuals>();
        dv.smoke = LoopFx(root.transform, "Smoke", new Vector3(0, 6.5f, -1.2f), Smoke());
        dv.fire = LoopFx(root.transform, "Fire", new Vector3(0, 5.5f, -1.2f), Fire());
        var castle = root.AddComponent<Castle>();
        castle.keep = v;
        castle.banners = banners.ToArray();
        castle.archerPosts = posts.ToArray();
        return castle;
    }

    // ==================================================================== towers
    // Wachturm: round stone tower with a crossbowman under a pointed roof.
    // Built by Knechte like any other building; the Tower component does the shooting.
    static readonly List<Transform> towerBanners = new List<Transform>();
    static Transform towerFire;
    static void Wachturm(Transform v)
    {
        towerBanners.Clear();
        var paper = PaperArt.Plane(v);
        const float k = 0.85f;
        PaperArt.TeamCard(paper, PaperArt.Wachturm(), new Vector3(0, 0, 0.3f), new Vector2(0.5f, 0.01f), k);
        var flag = new GameObject("Flag").transform;
        flag.SetParent(paper, false);
        flag.localPosition = new Vector3(0, 7.95f * k, 0.32f);
        PaperArt.TeamCard(flag, (PaperArt.Flag(true), PaperArt.Flag(false)), Vector3.zero, new Vector2(8f / 130f, 0.01f), 0.8f);
        towerBanners.Add(flag);
        towerFire = new GameObject("FirePoint").transform;
        towerFire.SetParent(paper, false);
        towerFire.localPosition = new Vector3(0.4f, 6.2f * k, 0.1f);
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

    // ==================================================================== buildings
    static Building BuildingTemplate(Transform templates, string name, System.Action<Transform> visual, float hp, float radius = 2.8f, float footprint = 4.4f)
    {
        teamParts.Clear();
        stoneParts.Clear();
        PaperArt.BeginTeam();
        var go = new GameObject(name);
        go.transform.SetParent(templates, false);
        var v = new GameObject("Visual").transform;
        v.SetParent(go.transform, false);
        visual(v);
        var paper = v.Find("Paper");
        if (paper) paper.gameObject.AddComponent<PaperFacing>().root = go.transform;

        var door = new GameObject("Door").transform;
        door.SetParent(go.transform, false);
        door.localPosition = new Vector3(0, 0, footprint * 0.5f + 0.9f);

        var obstacle = go.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0, 1.5f, 0);
        obstacle.size = new Vector3(footprint, 3f, footprint);
        obstacle.carving = true;
        var h = go.AddComponent<Health>();
        h.max = hp;
        h.radius = radius;
        h.isStructure = true;
        h.punchTarget = v;
        var dv = go.AddComponent<DamageVisuals>();
        dv.smoke = LoopFx(go.transform, "Smoke", new Vector3(0, 3.2f, 0), Smoke());
        dv.fire = LoopFx(go.transform, "Fire", new Vector3(0, 2.4f, 0), Fire());
        var chimney = paper ? paper.Find("ChimneyTop") : null;
        if (chimney)
        {
            dv.chimney = LoopFx(paper, "Chimney", chimney.localPosition, Chimney());
            dv.chimney.transform.rotation = Quaternion.Euler(-90f, 0f, 0f);
        }
        var tint = go.AddComponent<TeamTint>();
        tint.parts = teamParts.ToArray();
        tint.allyMaterial = ally;
        tint.enemyMaterial = enemy;
        tint.stoneParts = stoneParts.ToArray();
        tint.allyStone = stoneCool;
        tint.enemyStone = stoneWarm;
        PaperArt.ApplyTeam(tint);
        var b = go.AddComponent<Building>();
        b.door = door;
        var tr = go.AddComponent<Trainer>();
        tr.door = door;
        b.visualRoot = v;
        b.tint = tint;
        SetLayer(go, UnitLayer);
        return b;
    }

    static Building TowerTemplate(Transform templates)
    {
        var b = BuildingTemplate(templates, "Wachturm", Wachturm, 900f, 1.9f, 3.0f);
        var h = b.GetComponent<Health>();
        h.nonSiegeFactor = 0.3f;
        var tower = b.gameObject.AddComponent<Tower>();
        tower.firePoint = towerFire;
        tower.banners = towerBanners.ToArray();
        tower.range = 11f;
        tower.damageVsUnits = 22f;
        tower.interval = 1.5f;
        return b;
    }

    // a sheet lying flat at height y, picture up
    static void Lid(Transform parent, PaperSprite sp, Vector3 pos, Vector2 size)
    {
        var h = new GameObject("Lid").transform;
        h.SetParent(parent, false);
        h.localPosition = pos;
        h.localRotation = Quaternion.LookRotation(Vector3.down, Vector3.forward);
        PaperArt.Card(h, sp, Vector3.zero, new Vector2(0.5f, 0.5f)).transform.localScale = new Vector3(size.x, size.y, 1f);
    }

    // A cut-out standing up in `parent` (which must not turn), leaning back like
    // every other cut-out; its foot at `pos`.
    static Transform Upright(Transform parent, Transform root, string name, Vector3 pos)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.localPosition = pos;
        t.localRotation = PaperFacing.Facing;
        t.gameObject.AddComponent<PaperFacing>().root = root;
        return t;
    }

    // a fold of a north-south wall's zigzag is FoldH tall (about as high as a
    // leaning strip); WallPiece places it between its creases
    const float FoldH = 2.05f;

    // one fold from crease a to crease b (feet on the ground), its picture to
    // the camera's side (-z); cards are two-sided
    static void Fold(Transform parent, PaperSprite sp, Vector3 a, Vector3 b)
    {
        var along = b - a;
        var face = Vector3.Cross(Vector3.up, along).normalized; // perpendicular to the fold
        if (face.z > 0f) face = -face;                          // the side the camera sees
        var h = new GameObject("Fold").transform;
        h.SetParent(parent, false);
        h.localPosition = (a + b) * 0.5f;
        h.localRotation = Quaternion.LookRotation(-face, Vector3.up);
        var r = PaperArt.Card(h, sp, Vector3.zero, new Vector2(0.5f, 0f));
        r.transform.localScale = new Vector3(along.magnitude, FoldH, 1f);
        r.transform.localPosition = new Vector3(0f, FoldH * 0.5f, 0f);
    }

    // one square of wall, as flat cut-outs: a little flat
    // tower where the wall turns or ends; arms to the neighbours (WallPiece
    // shows them). An arm across the screen is one strip with battlements; an
    // arm into the screen is a fold of a zigzag sheet.
    static Building WallTemplate(Transform templates)
    {
        var arms = new Transform[4];
        GameObject post = null;
        var b = BuildingTemplate(templates, "Mauer", v =>
        {
            var root = v.parent;
            var strip = PaperArt.WallStrip();
            var p = new GameObject("Post").transform;
            p.SetParent(v, false);
            var pf = new Vector3(0f, 0f, -0.12f); // in front of the strips it joins
            PaperArt.Card(Upright(p, root, "Tower", pf), PaperArt.WallPost(), Vector3.zero, new Vector2(0.5f, 0.01f));
            post = p.gameObject;
            for (int i = 0; i < 4; i++)
            {
                var arm = new GameObject("Arm" + i).transform;
                arm.SetParent(v, false);
                if (i % 2 == 0)
                {
                    // across: one strip from the middle of this square out to the
                    // next (WallPiece shortens it in x towards a gate or tower)
                    PaperArt.Card(Upright(arm, root, "Strip", Vector3.zero), strip, Vector3.zero, new Vector2(i == 0 ? 0f : 1f, 0.01f), 3f / strip.w);
                }
                else
                {
                    // into the screen: a zigzag sheet, one fold per square (a
                    // whole zag every two squares), from a crease left of the
                    // wall's line in the middle of this square to one right of
                    // it in the middle of the next. WallPiece mirrors it on
                    // every other row so the creases meet, and shortens it in z
                    // towards a gate or tower. It stands upright on its own and
                    // shows the camera (looking north) its face.
                    Fold(arm, strip, new Vector3(-WallPiece.FoldX, 0f, 0f), new Vector3(WallPiece.FoldX, 0f, (i == 1 ? 1f : -1f) * BuildGrid.Cell));
                }
                arm.gameObject.SetActive(false);
                arms[i] = arm;
            }
        }, 380f, 1.6f, 3.0f);
        b.GetComponent<Health>().nonSiegeFactor = 0.6f;
        var wp = b.gameObject.AddComponent<WallPiece>();
        wp.arms = arms;
        wp.post = post;
        return b;
    }

    // A gate, in the walls' style: a stone arch cut out of paper with its two
    // wooden wings in front. In a wall across the screen it stands up facing the
    // camera, like a strip; in a wall running north-south it is one fold of
    // the wall's zigzag.
    // WallPiece shows the one that fits. No obstacle: the Gate script lets
    // friends through and holds foes.
    static Building GateTemplate(Transform templates)
    {
        var wings = new List<Transform>();
        GameObject across = null, along = null;
        var b = BuildingTemplate(templates, "Tor", v =>
        {
            var root = v.parent;
            var arch = PaperArt.TorBogen();
            const float k = 1.04f; // arch and wings a little over a square wide

            // the arch and its wings on a picture plane (x across, y up, the picture to -z)
            void Picture(Transform plane)
            {
                var a = PaperArt.Card(plane, arch, Vector3.zero, new Vector2(0.5f, 0.01f), k);
                foreach (var left in new[] { true, false })
                {
                    var w = new GameObject(left ? "WingL" : "WingR").transform;
                    w.SetParent(plane, false);
                    w.localPosition = new Vector3((left ? -0.86f : 0.86f) * k, 0f, -0.02f); // just in front of the arch
                    PaperArt.TeamCard(w, PaperArt.TorFluegel(left), Vector3.zero, new Vector2(left ? 0f : 1f, 0f), k);
                    wings.Add(w);
                }
            }

            var ac = new GameObject("Across").transform;
            ac.SetParent(v, false);
            Picture(Upright(ac, root, "Arch", Vector3.zero));
            across = ac.gameObject;

            var al = new GameObject("Along").transform;
            al.SetParent(v, false);
            // one fold of the zigzag, upright, from edge to edge of the square
            // (WallPiece places it and stretches it to the fold's length)
            var fold = new GameObject("Fold").transform;
            fold.SetParent(al, false);
            Picture(fold);
            along = al.gameObject;
            along.SetActive(false);
        }, 550f, 1.6f, 3.0f);
        Object.DestroyImmediate(b.GetComponent<NavMeshObstacle>());
        b.GetComponent<Health>().nonSiegeFactor = 0.6f;
        b.gameObject.AddComponent<Gate>().wings = wings.ToArray();
        var wp = b.gameObject.AddComponent<WallPiece>();
        wp.gateAcross = across;
        wp.gateAlong = along;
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

    static Transform HouseCard(Transform v, (PaperSprite, PaperSprite) art, float z = 0.4f)
    {
        var paper = PaperArt.Plane(v);
        PaperArt.TeamCard(paper, art, new Vector3(0, 0, z), new Vector2(0.5f, 0.01f));
        return paper;
    }

    static void Chimney(Transform paper, float x, float y)
    {
        var c = new GameObject("ChimneyTop").transform;
        c.SetParent(paper, false);
        c.localPosition = new Vector3(x, y, 0.4f);
    }

    static void Hasenbau(Transform v) => HouseCard(v, PaperArt.Hasenbau());
    static void Ritterhalle(Transform v) => Chimney(HouseCard(v, PaperArt.Ritterhalle()), 1.7f, 3.75f);
    static void Stall(Transform v) => HouseCard(v, PaperArt.Stall());
    static void Kapelle(Transform v) => HouseCard(v, PaperArt.Kapelle());
    static void Werkstatt(Transform v) => Chimney(HouseCard(v, PaperArt.Werkstatt()), 1.2f, 3.25f);
    static void Goldmine(Transform v) => HouseCard(v, PaperArt.Goldmine(), 0.2f);
    static void Holzhuette(Transform v) => Chimney(HouseCard(v, PaperArt.Holzhuette()), 0.7f, 3.05f);

    static void Sternenstall(Transform v)
    {
        var paper = HouseCard(v, PaperArt.Sternenstall());
        var star = new GameObject("Star").transform;
        star.SetParent(paper, false);
        star.localPosition = new Vector3(0, 4.9f, 0.45f);
        PaperArt.Card(star, PaperArt.Star(), Vector3.zero, new Vector2(0.5f, 0.5f));
        var spin = star.gameObject.AddComponent<Spinner>();
        spin.degreesPerSecond = new Vector3(0, 0, 35f);
        spin.bobAmplitude = 0.2f;
        PaperArt.Card(paper, PaperArt.StarRay(), new Vector3(0, 4.7f, 0.5f), new Vector2(0.5f, 1f)).shadowCastingMode = ShadowCastingMode.Off;
        var lightGo = new GameObject("StarLight");
        lightGo.transform.SetParent(star, false);
        lightGo.transform.localPosition = new Vector3(0, 0, -0.6f);
        var l = lightGo.AddComponent<Light>();
        l.type = LightType.Point;
        l.color = Palette.Gold;
        l.range = 6f;
        l.intensity = 2f;
        l.shadows = LightShadows.None;
    }

    // A gold vein: grey rocks studded with glowing crystals. A Goldmine goes on top.
    static GoldDeposit BuildDeposit(Transform parent, Vector3 pos, int amount)
    {
        var root = new GameObject("GoldDeposit");
        root.transform.SetParent(parent, false);
        root.transform.position = pos;
        var vis = new GameObject("Visual").transform;
        vis.SetParent(root.transform, false);
        var paper = PaperArt.Plane(vis);
        PaperArt.Card(paper, PaperArt.GoldRocks(), new Vector3(0, 0, 0.3f), new Vector2(0.5f, 0.02f));
        var shards = new List<Transform>();
        foreach (var (x, y, a) in new[] { (-1.0f, 0.45f, 18f), (-0.45f, 0.95f, 6f), (0.15f, 1.1f, -8f), (0.75f, 0.75f, -20f), (1.25f, 0.35f, -30f), (-0.1f, 0.4f, 0f) })
        {
            var sh = PaperArt.Card(paper, PaperArt.GoldShard(), new Vector3(x, y, 0.1f), new Vector2(0.5f, 0.05f), R(0.8f, 1.15f)).transform;
            sh.localRotation = Quaternion.Euler(0, 0, a);
            shards.Add(sh);
        }
        var ob = root.AddComponent<NavMeshObstacle>();
        ob.shape = NavMeshObstacleShape.Capsule;
        ob.center = new Vector3(0, 0.6f, 0);
        ob.radius = 1.5f;
        ob.height = 1.2f;
        ob.carving = true;
        var d = root.AddComponent<GoldDeposit>();
        d.amount = amount;
        d.visual = vis;
        d.shards = shards.ToArray();
        SetLayer(root, UnitLayer);
        return d;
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
    // A wobbly cartoon eye: white ball, flat dark pupil that GooglyEyes rolls around.
    static void Googly(Transform parent, Vector3 lp, float size, float yaw = 0f, Material pupil = null)
    {
        var eye = Prim(PrimitiveType.Sphere, "GooglyEye", parent, lp, new Vector3(size, size, size * 0.6f), new Vector3(0, yaw, 0), snow);
        Prim(PrimitiveType.Sphere, "Pupil", eye.transform, new Vector3(0, -0.2f, 0.4f), new Vector3(0.52f, 0.52f, 0.25f), Vector3.zero, pupil ? pupil : pupilMat);
    }

    static void AttachGoogly(GameObject go)
    {
        var pupils = new List<Transform>();
        foreach (var t in go.GetComponentsInChildren<Transform>(true))
            if (t.name == "Pupil") pupils.Add(t);
        if (pupils.Count == 0) return;
        var g = go.AddComponent<GooglyEyes>();
        g.pupils = pupils.ToArray();
        g.depth = -0.4f; // in front of the painted eye white
    }

    // Units are paper puppets: Paper (faces the camera, flips to the walking
    // direction) > Body (bobs) > the painted pieces; limbs are pinned joints.
    static GameObject UnitRoot(Transform templates, string name, float bodyY, out Transform body)
    {
        teamParts.Clear();
        PaperArt.BeginTeam();
        var go = new GameObject(name);
        go.transform.SetParent(templates, false);
        var paper = PaperArt.Plane(go.transform);
        var face = paper.gameObject.AddComponent<PaperFacing>();
        face.root = go.transform;
        face.flip = true;
        body = new GameObject("Body").transform;
        body.SetParent(paper, false);
        body.localPosition = new Vector3(0, bodyY, 0);
        return go;
    }

    static Transform PaperOf(GameObject go) => go.transform.Find("Paper");

    // eye whites of PaperArt's Head(c, r) on a card w cu wide, pivot at its bottom centre
    static void HeadEyes(Transform body, float sheetW, Vector2 c, float r, float y0 = 0f)
    {
        foreach (var dx in new[] { -0.27f, 0.33f })
            PaperArt.Eye(body, new Vector3((c.x + dx * r - sheetW * 0.5f) / 100f, y0 + (c.y + 0.2f * r) / 100f, 0f), 0.54f * r / 100f);
    }

    static T FinishUnit<T>(GameObject go, Transform body, float bodyY, float scale, UnitKind kind, string display,
        float hp, float dmg, float structMult, float interval, float range, float aggro, float speed, float agentRadius) where T : Unit
    {
        go.transform.localScale = Vector3.one * scale;
        // team ring on the ground: tells red from blue at a glance
        var ring = new GameObject("TeamRing").transform;
        ring.SetParent(go.transform, false);
        ring.localPosition = new Vector3(0, 0.04f, 0);
        ring.localRotation = Quaternion.Euler(90f, 0f, 0f);
        PaperArt.TeamCard(ring, PaperArt.TeamRing(), Vector3.zero, new Vector2(0.5f, 0.5f), agentRadius * 2.5f).shadowCastingMode = ShadowCastingMode.Off;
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
        PaperArt.ApplyTeam(tint);
        AttachGoogly(go);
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
        var go = UnitRoot(templates, "Rabbit", 0f, out var b);
        var earL = PaperArt.Joint(b, "EarL", new Vector3(0.13f, 0.66f, 0.02f), PaperArt.RabbitEar(), new Vector2(0.5f, 0.06f));
        PaperArt.TeamCard(b, PaperArt.RabbitBody(), Vector3.zero, new Vector2(0.5f, 0f));
        var earR = PaperArt.Joint(b, "EarR", new Vector3(0.24f, 0.68f, -0.02f), PaperArt.RabbitEar(), new Vector2(0.5f, 0.06f));
        PaperArt.Eye(b, new Vector3(0.22f, 0.58f, 0f), 0.15f, red: true);
        PaperArt.Eye(b, new Vector3(0.36f, 0.57f, 0f), 0.12f, red: true);
        var r = FinishUnit<Rabbit>(go, b, 0f, 1.15f, UnitKind.Rabbit, "Weißer Hase", 34f, 7f, 0.4f, 0.65f, 0.9f, 7f, 5.2f, 0.32f);
        r.earL = earL;
        r.earR = earR;
        r.attackLines = new[] { "knabber", "knabber knabber" };
        return r;
    }

    static Unit KnightTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "BlackKnight", 0.52f, out var b);
        var paper = PaperOf(go);
        var legL = PaperArt.Joint(paper, "LegL", new Vector3(-0.09f, 0.56f, 0.03f), PaperArt.KnightLeg(), new Vector2(14f / 34f, 56f / 62f));
        var legR = PaperArt.Joint(paper, "LegR", new Vector3(0.09f, 0.56f, 0.02f), PaperArt.KnightLeg(), new Vector2(14f / 34f, 56f / 62f));
        PaperArt.TeamCard(b, PaperArt.KnightPlume(), new Vector3(0.02f, 1.08f, 0.02f), new Vector2(0.15f, 0.35f));
        PaperArt.TeamCard(b, PaperArt.KnightTorso(), Vector3.zero, new Vector2(0.5f, 0f));
        PaperArt.Eye(b, new Vector3(-0.05f, 0.84f, 0f), 0.13f);
        PaperArt.Eye(b, new Vector3(0.12f, 0.84f, 0f), 0.13f);
        var swordArm = PaperArt.Joint(b, "SwordArm", new Vector3(0.3f, 0.62f, -0.04f), PaperArt.KnightSwordArm(), new Vector2(14f / 120f, 56f / 64f));
        swordArm.localRotation = Quaternion.Euler(0, 0, 35f);
        var shieldArm = PaperArt.TeamJoint(b, "ShieldArm", new Vector3(-0.26f, 0.62f, -0.06f), PaperArt.KnightShieldArm(), new Vector2(20f / 64f, 68f / 76f));
        shieldArm.localRotation = Quaternion.Euler(0, 0, 25f);
        var k = FinishUnit<BlackKnight>(go, b, 0.52f, 1.3f, UnitKind.BlackKnight, "Schwarzer Ritter", 170f, 13f, 1f, 1.1f, 1.3f, 6.5f, 3.2f, 0.4f);
        k.shieldArm = shieldArm;
        k.swordArm = swordArm;
        k.legL = legL;
        k.legR = legR;
        return k;
    }

    // A look-and-feel demo: the Schwarzer Ritter painted as before and as a
    // pencil drawing (PaperArt.Pencil), side by side on paper, in a scene of
    // its own (Assets/Scenes/BleistiftDemo.unity). Main.unity is reopened after.
    public static string PencilDemo()
    {
        rng = new System.Random(11);
        MakeAssets();
        PaperArt.Begin();
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        Lighting();
        RenderSettings.fog = false;
        var floor = Prim(PrimitiveType.Cube, "Paper", null, new Vector3(0f, -0.5f, 0f), new Vector3(12f, 1f, 8f), Vector3.zero, plotStone);
        floor.GetComponent<Renderer>().sharedMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = PaperArt.PaperColor };
        var stage = new GameObject("Knights").transform;
        var knights = new List<GameObject>();
        foreach (var pencil in new[] { false, true })
        {
            PaperArt.Pencil = pencil;
            var k = KnightTemplate(stage);
            k.name = pencil ? "Ritter (Bleistift)" : "Ritter (Papier)";
            k.transform.position = new Vector3(pencil ? 1.1f : -1.1f, 0f, 0f);
            var tint = k.GetComponent<TeamTint>();
            if (tint) tint.Apply(Team.Ally);
            knights.Add(k.gameObject);
        }
        PaperArt.Pencil = false;
        // nothing runs here: no game, just the pictures
        foreach (var k in knights)
        {
            foreach (var mb in k.GetComponentsInChildren<MonoBehaviour>(true)) if (!(mb is TeamTint)) Object.DestroyImmediate(mb);
            foreach (var ag in k.GetComponentsInChildren<NavMeshAgent>(true)) Object.DestroyImmediate(ag);
        }
        var camGo = new GameObject("Main Camera") { tag = "MainCamera" };
        var cam = camGo.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = PaperArt.PaperColor;
        cam.fieldOfView = 30f;
        camGo.AddComponent<UniversalAdditionalCameraData>();
        camGo.transform.rotation = Quaternion.Euler(18f, 0f, 0f);
        camGo.transform.position = new Vector3(0f, 0.75f, 0f) - camGo.transform.forward * 6.2f;
        const string path = "Assets/Scenes/BleistiftDemo.unity";
        EditorSceneManager.SaveScene(UnityEngine.SceneManagement.SceneManager.GetActiveScene(), path);
        EditorSceneManager.OpenScene(path);
        return "built " + path;
    }

    static Unit RiderTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "HobbyRider", 0f, out var b);
        PaperArt.TeamCard(b, PaperArt.RiderBody(), Vector3.zero, new Vector2(0.5f, 0f));
        HeadEyes(b, 100, new Vector2(52, 140), 24);
        var horse = PaperArt.Joint(b, "HorseHead", new Vector3(0.02f, 0.5f, -0.05f), PaperArt.HorseHead(), new Vector2(36f / 110f, 25f / 80f));
        PaperArt.Eye(horse, new Vector3(0.5f, 0.37f, -0.01f), 0.11f);
        var r = FinishUnit<HobbyRider>(go, b, 0f, 1.25f, UnitKind.Rider, "Steckenpferd-Reiter", 75f, 9f, 0.7f, 0.8f, 1.2f, 7f, 6.5f, 0.36f);
        r.horseHead = horse;
        return r;
    }

    static Unit MonkTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "GrenadeMonk", 0f, out var b);
        PaperArt.TeamCard(b, PaperArt.MonkBody(), Vector3.zero, new Vector2(0.5f, 0f));
        PaperArt.Eye(b, new Vector3(0f, 1.32f, 0f), 0.11f);
        PaperArt.Eye(b, new Vector3(0.14f, 1.32f, 0f), 0.11f);
        var arm = PaperArt.Joint(b, "ThrowArm", new Vector3(0.16f, 1.06f, -0.03f), PaperArt.MonkArm(), new Vector2(0.5f, 54f / 62f));
        var grenade = PaperArt.Card(arm, PaperArt.Grenade(), new Vector3(0.03f, -0.46f, -0.01f), new Vector2(0.5f, 0.35f)).transform;
        var m = FinishUnit<GrenadeMonk>(go, b, 0f, 1.25f, UnitKind.Monk, "Granatenmönch", 60f, 50f, 1.3f, 5f, 7f, 9f, 3f, 0.38f);
        m.throwArm = arm;
        m.grenade = grenade;
        return m;
    }

    static Unit CatapultTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "Catapult", 0f, out var b);
        var paper = PaperOf(go);
        var arm = PaperArt.Joint(b, "Arm", new Vector3(0.07f, 1.0f, 0.01f), PaperArt.CatapultArm(), new Vector2(128f / 140f, 0.5f));
        arm.localRotation = Quaternion.Euler(0, 0, 15f);
        var rock = PaperArt.Card(arm, PaperArt.Boulder(), new Vector3(-1.08f, 0.1f, -0.01f), new Vector2(0.5f, 0.2f)).transform;
        PaperArt.TeamCard(b, PaperArt.CatapultFrame(), Vector3.zero, new Vector2(0.5f, 0f));
        PaperArt.Eye(b, new Vector3(0.79f, 0.7f, 0f), 0.16f);
        PaperArt.Eye(b, new Vector3(0.93f, 0.7f, 0f), 0.14f);
        var wheels = new List<Transform>();
        foreach (var wx in new[] { -0.6f, 0.6f })
            wheels.Add(PaperArt.Joint(paper, "Wheel", new Vector3(wx, 0.3f, -0.05f), PaperArt.Wheel(), new Vector2(0.5f, 0.5f)));
        var c = FinishUnit<Catapult>(go, b, 0f, 1.1f, UnitKind.Catapult, "Katapult", 130f, 30f, 2.5f, 5.5f, 10f, 11f, 2.3f, 0.75f);
        c.arm = arm;
        c.loadedRock = rock;
        c.wheels = wheels.ToArray();
        return c;
    }

    // Knecht: a farmhand in nothing but short trousers, googly eyes, a big nose
    // and a hatchet. Carries a gold sack on his back or a log on his shoulder.

    static Unit ProphetTemplate(Transform templates)
    {
        var go = UnitRoot(templates, "Prophet", 0f, out var b);
        var halo = new GameObject("Halo").transform;
        halo.SetParent(b, false);
        halo.localPosition = new Vector3(0f, 1.74f, 0.02f);
        PaperArt.Card(halo, PaperArt.Halo(), Vector3.zero, new Vector2(0.5f, 0.5f));
        var armL = PaperArt.Joint(b, "ArmL", new Vector3(-0.16f, 1.1f, 0.02f), PaperArt.ProphetArm(false), new Vector2(0.5f, 54f / 62f));
        PaperArt.TeamCard(b, PaperArt.ProphetBody(), Vector3.zero, new Vector2(0.5f, 0f));
        HeadEyes(b, 92, new Vector2(46, 140), 22);
        var armR = PaperArt.Joint(b, "ArmR", new Vector3(0.18f, 1.1f, -0.03f), PaperArt.ProphetArm(true), new Vector2(14f / 44f, 114f / 160f));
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
        var p = FinishUnit<Prophet>(go, b, 0f, 1.25f, UnitKind.Prophet, "Prophet", 70f, 8f, 1f, 9f, 6f, 8f, 3f, 0.36f);
        p.prayerSeconds = 1.6f;
        p.armL = armL;
        p.armR = armR;
        p.halo = halo;
        p.beam = beam;
        return p;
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
        var lobPaper = PaperArt.Plane(lobGo.transform);
        var g = PaperArt.Card(lobPaper, PaperArt.Grenade(), Vector3.zero, new Vector2(0.5f, 0.4f), 1.4f).transform;
        var bo = PaperArt.Card(lobPaper, PaperArt.Boulder(), Vector3.zero, new Vector2(0.5f, 0.5f), 1.8f).gameObject;
        var cowRoot = PaperArt.Card(lobPaper, PaperArt.Cow(), Vector3.zero, new Vector2(0.5f, 0.5f), 1.1f).transform;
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

    // ==================================================================== icons & HUD art
    // Unit and building icons are rendered from the templates themselves; the
    // command and resource icons and the HUD frames are painted here with
    // signed-distance shapes (dark outline + fill, like the toon hulls in the world).
    const int IconLayer = 31;
    const string IconDir = "Assets/Art/Icons", UiDir = "Assets/Art/UI";
    const int IconSize = 256, IconSuper = 2;

    static Sprite RenderIcon(GameObject source, string name, Color bg, bool unit)
    {
        var sunLight = RenderSettings.sun;
        Quaternion sunRot = sunLight ? sunLight.transform.rotation : Quaternion.identity;
        var inst = Object.Instantiate(source);
        inst.name = "IconSubject";
        inst.transform.SetPositionAndRotation(new Vector3(0f, -400f, 0f), Quaternion.identity);
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            if (t.name == "Paper") t.rotation = PaperFacing.Facing;
        foreach (var t in inst.GetComponentsInChildren<Transform>(true))
            if (t.name == "Yard" || t.name == "TeamRing") t.gameObject.SetActive(false);
        inst.SetActive(true);
        foreach (var ps in inst.GetComponentsInChildren<ParticleSystem>(true)) ps.gameObject.SetActive(false);
        SetLayer(inst, IconLayer);
        var bounds = new Bounds();
        bool any = false;
        foreach (var r in inst.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || !r.enabled) continue;
            if (any) bounds.Encapsulate(r.bounds); else { bounds = r.bounds; any = true; }
        }

        var camGo = new GameObject("IconCam");
        var cam = camGo.AddComponent<Camera>();
        cam.enabled = false;
        cam.orthographic = true;
        cam.cullingMask = 1 << IconLayer;
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.nearClipPlane = 0.1f;
        cam.farClipPlane = 300f;
        var data = camGo.AddComponent<UniversalAdditionalCameraData>();
        data.renderPostProcessing = false;
        var ct = camGo.transform;
        ct.rotation = PaperFacing.Facing;
        ct.position = bounds.center - ct.forward * 100f;
        // fit the bounds' corners in view, centred
        Vector2 lo = new Vector2(float.MaxValue, float.MaxValue), hi = -lo;
        for (int i = 0; i < 8; i++)
        {
            var c = bounds.center + Vector3.Scale(bounds.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
            var l = ct.InverseTransformPoint(c);
            lo = Vector2.Min(lo, l); hi = Vector2.Max(hi, l);
        }
        Vector2 mid = (lo + hi) * 0.5f, ext = (hi - lo) * 0.5f;
        ct.position += ct.right * mid.x + ct.up * mid.y;
        if (unit)
        {
            // a portrait: head and chest
            ct.position += ct.up * ext.y * 0.28f;
            cam.orthographicSize = Mathf.Max(ext.x, ext.y) * 0.78f;
        }
        else cam.orthographicSize = Mathf.Max(ext.x, ext.y) * 1.06f;
        // key light from the camera's upper left
        if (sunLight) sunLight.transform.rotation = Quaternion.Euler(40f, 25f, 0f);

        int big = IconSize * IconSuper;
        var desc = new RenderTextureDescriptor(big, big, RenderTextureFormat.ARGB32, 24) { sRGB = true, msaaSamples = 1 };
        var rt = new RenderTexture(desc);
        bool fog = RenderSettings.fog;
        RenderSettings.fog = false; // the icon camera stands far back
        var onBlack = Grab(cam, rt, Color.black);
        var onWhite = Grab(cam, rt, Color.white);
        RenderSettings.fog = fog;
        if (sunLight) sunLight.transform.rotation = sunRot;
        rt.Release();
        Object.DestroyImmediate(rt);
        Object.DestroyImmediate(camGo);
        Object.DestroyImmediate(inst);

        // alpha from the difference of the two renders, then downsample
        var subject = new Color[IconSize * IconSize];
        for (int y = 0; y < IconSize; y++)
            for (int x = 0; x < IconSize; x++)
            {
                Color acc = Color.clear;
                for (int sy = 0; sy < IconSuper; sy++)
                    for (int sx = 0; sx < IconSuper; sx++)
                    {
                        int i = (y * IconSuper + sy) * big + x * IconSuper + sx;
                        Color b = onBlack[i].linear, w = onWhite[i].linear; // the read-back is gamma-encoded twice
                        float a = Mathf.Clamp01(1f - ((w.r - b.r) + (w.g - b.g) + (w.b - b.b)) / 3f);
                        acc += new Color(b.r, b.g, b.b, a); // premultiplied
                    }
                subject[y * IconSize + x] = acc / (IconSuper * IconSuper);
            }
        var px = IconBackground(bg);
        for (int i = 0; i < px.Length; i++)
        {
            Color f = subject[i];
            // a touch more saturation and contrast than the raw, untonemapped render
            Color c = f.a > 0.001f ? new Color(f.r / f.a, f.g / f.a, f.b / f.a) : Color.black;
            float l = c.r * 0.3f + c.g * 0.59f + c.b * 0.11f;
            c = Color.Lerp(new Color(l, l, l), c, 1.2f) * 1.08f;
            px[i] = Color.Lerp(px[i], new Color(c.r, c.g, c.b, 1f), f.a);
        }
        IconBevel(px);
        return SaveSprite(px, IconSize, IconSize, $"{IconDir}/{name}.png", Vector4.zero);
    }

    static Color[] Grab(Camera cam, RenderTexture rt, Color clear)
    {
        cam.backgroundColor = clear;
        cam.targetTexture = rt;
        var req = new RenderPipeline.StandardRequest { destination = rt };
        if (RenderPipeline.SupportsRenderRequest(cam, req)) RenderPipeline.SubmitRenderRequest(cam, req);
        else cam.Render();
        var prev = RenderTexture.active;
        RenderTexture.active = rt;
        var tex = new Texture2D(rt.width, rt.height, TextureFormat.RGBA32, false, false);
        tex.ReadPixels(new Rect(0, 0, rt.width, rt.height), 0, 0);
        tex.Apply();
        RenderTexture.active = prev;
        cam.targetTexture = null;
        var px = tex.GetPixels();
        Object.DestroyImmediate(tex);
        return px;
    }

    // radial glow behind the subject: lighter in the middle, dark at the rim
    static Color[] IconBackground(Color tint)
    {
        var px = new Color[IconSize * IconSize];
        // tinted paper, darker towards the rim
        Color inner = Color.Lerp(PaperArt.PaperColor, tint, 0.38f), outer = Color.Lerp(Color.Lerp(PaperArt.PaperColor, tint, 0.55f), PaperArt.Ink, 0.45f);
        for (int y = 0; y < IconSize; y++)
            for (int x = 0; x < IconSize; x++)
            {
                float dx = (x + 0.5f) / IconSize - 0.5f, dy = (y + 0.5f) / IconSize - 0.58f;
                float k = Mathf.Clamp01(Mathf.Sqrt(dx * dx + dy * dy) / 0.72f);
                var c = Color.Lerp(inner, outer, k * k * (3f - 2f * k));
                c.a = 1f;
                px[y * IconSize + x] = c;
            }
        return px;
    }

    // light upper-left edge, dark lower-right edge
    static void IconBevel(Color[] px)
    {
        int n = IconSize, w = 7;
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                int e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(n - 1 - x, n - 1 - y));
                if (e >= w) continue;
                float k = 1f - e / (float)w;
                // an ink frame, as if the picture were cut from an engraving
                var c = px[y * n + x];
                px[y * n + x] = e < 3 ? Color.Lerp(c, PaperArt.Ink, 0.9f) : Color.Lerp(c, PaperArt.Ink, 0.25f * k);
            }
    }

    static Sprite SaveSprite(Color[] px, int w, int h, string path, Vector4 border)
    {
        var tex = new Texture2D(w, h, TextureFormat.RGBA32, false);
        tex.SetPixels(px);
        tex.Apply();
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Sprite;
        imp.spriteImportMode = SpriteImportMode.Single;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.wrapMode = TextureWrapMode.Clamp;
        imp.filterMode = FilterMode.Bilinear;
        imp.sRGBTexture = true;
        imp.spriteBorder = border;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Sprite>(path);
    }

    // ---- 2D painter: shapes are signed distance functions in 0..1 (y up)
    static float Circle(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;

    static float Capsule(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 pa = p - a, ba = b - a;
        float h = Mathf.Clamp01(Vector2.Dot(pa, ba) / ba.sqrMagnitude);
        return (pa - ba * h).magnitude - r;
    }

    static float RoundBox(Vector2 p, Vector2 c, Vector2 half, float r)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half + new Vector2(r, r);
        return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f) - r;
    }

    // signed distance to a polygon (Inigo Quilez)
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

    static Vector2[] Curve(Vector2 a, Vector2 ctrl, Vector2 b, int steps)
    {
        var pts = new Vector2[steps + 1];
        for (int i = 0; i <= steps; i++)
        {
            float t = i / (float)steps;
            pts[i] = (1 - t) * (1 - t) * a + 2 * (1 - t) * t * ctrl + t * t * b;
        }
        return pts;
    }

    // An engraved picture, cut out with a white edge and laid on tinted paper.
    static Sprite PaperIcon(string name, Color bg, System.Action<PaperArt.Sheet> paint)
    {
        var sheet = new PaperArt.Sheet(100, 100, IconSize / 100f);
        paint(sheet);
        var cut = sheet.Finish(5);
        var px = IconBackground(bg);
        for (int i = 0; i < px.Length && i < cut.Length; i++)
        {
            Color c = cut[i];
            if (c.a > 0f) px[i] = new Color(c.r, c.g, c.b, 1f);
        }
        IconBevel(px);
        return SaveSprite(px, IconSize, IconSize, $"{IconDir}/{name}.png", Vector4.zero);
    }

    // ---- the minimap: an old hand-coloured map of the field (static part only;
    // units, buildings, gold and the camera view are drawn on it by the Hud)
    const float MapMinX = -HX - 4f, MapMaxX = HX + 4f, MapMinZ = -HZ - 4f, MapMaxZ = HZ + 4f;
    static Sprite MinimapArt()
    {
        const int W = 840;
        int H = Mathf.RoundToInt(W * (MapMaxZ - MapMinZ) / (MapMaxX - MapMinX));
        float sx = W / (MapMaxX - MapMinX), sz = H / (MapMaxZ - MapMinZ);
        Color ink = PaperArt.Ink, paper = PaperArt.PaperColor;
        Color meadow = Color.Lerp(paper, PaperArt.Hex("#9DB062"), 0.5f), wild = Color.Lerp(paper, PaperArt.Hex("#6F8A47"), 0.6f);
        Color road = Color.Lerp(paper, PaperArt.Hex("#C8A46A"), 0.65f);
        Color sandC = Color.Lerp(paper, PaperArt.Hex("#D6C08A"), 0.7f);
        Color leaf = PaperArt.Hex("#5E7F3E"), leafDark = PaperArt.Hex("#3F5A2C");
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float wx = MapMinX + (x + 0.5f) / sx, wz = MapMinZ + (y + 0.5f) / sz;
                var p = new Vector2(x, y);
                bool inside = Mathf.Abs(wx) < HX + 0.5f && Mathf.Abs(wz) < HZ + 0.5f;
                var c = inside ? meadow : wild;
                if (!inside) c = Color.Lerp(c, ink, Hatch(p, 4f, 1f, -40f) * 0.3f);
                float dr = Mathf.Abs(wz - LaneZ(wx)) - 3.7f;
                if (Mathf.Abs(wx) < CastleX + 4f)
                {
                    c = Color.Lerp(c, road, Cov(dr * sz));
                    c = Color.Lerp(c, ink, Cov(Mathf.Abs(dr * sz) - 0.9f) * 0.75f);
                }
                float ry = Mathf.Abs(wz) - BuildGrid.RallyHalf, rx = Mathf.Abs(Mathf.Abs(wx) - (CastleX - (BuildGrid.RallyNear + BuildGrid.RallyFar) * 0.5f)) - (BuildGrid.RallyFar - BuildGrid.RallyNear) * 0.5f;
                float dy = Mathf.Max(rx, ry); // the Sammelplatz: sand
                c = Color.Lerp(c, sandC, Cov(dy * sz));
                c = Color.Lerp(c, ink, Cov(Mathf.Abs(dy * sz) - 0.9f) * 0.6f);
                c = Grain(c, p, 0.06f);
                c.a = 1f;
                px[y * W + x] = c;
            }
        // every tree as a little inked crown, back rows first
        var trees = new List<Vector3>();
        foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsInactive.Exclude))
            if (t.name == "Tree") trees.Add(t.position);
        trees.Sort((a, b) => b.z.CompareTo(a.z));
        foreach (var t in trees)
        {
            float cx = (t.x - MapMinX) * sx, cy = (t.z - MapMinZ) * sz, r = 1.25f * sx;
            for (int y = Mathf.Max(0, (int)(cy - r - 2)); y < Mathf.Min(H, (int)(cy + r + 3)); y++)
                for (int x = Mathf.Max(0, (int)(cx - r - 2)); x < Mathf.Min(W, (int)(cx + r + 3)); x++)
                {
                    var q = new Vector2(x + 0.5f - cx, y + 0.5f - cy);
                    float d = q.magnitude - r;
                    if (d > 1f) continue;
                    var c = Color.Lerp(leaf, leafDark, Mathf.Clamp01(0.5f - q.y / r * 0.5f + q.x / r * 0.3f));
                    c = Color.Lerp(c, ink, Cov(-(d + 1.3f)) * 0.85f);
                    px[y * W + x] = Color.Lerp(px[y * W + x], c, Cov(d));
                }
        }
        // a double ink rule round the sheet
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float e = Mathf.Min(Mathf.Min(x, y), Mathf.Min(W - 1 - x, H - 1 - y));
                float a = Mathf.Max(Cov(Mathf.Abs(e - 1.5f) - 1.5f), 0.7f * Cov(Mathf.Abs(e - 6f) - 0.6f));
                px[y * W + x] = Color.Lerp(px[y * W + x], ink, a);
            }
        return SaveSprite(px, W, H, $"{UiDir}/Minimap.png", Vector4.zero);
    }

    // The mouse pointer: a little engraved hand pointing up-left, out of a lace cuff.
    const int CursorPx = 48;
    static Texture2D PaperCursor(out Vector2 hotspot)
    {
        Color skin = PaperArt.Hex("#E6BE9B"), lace = PaperArt.Hex("#F7F2E4"), sleeve = PaperArt.TeamBlue;
        var c = new Vector2(50, 50);
        const float tilt = 28f, k = 0.82f;
        float cs = Mathf.Cos(-tilt * Mathf.Deg2Rad), sn = Mathf.Sin(-tilt * Mathf.Deg2Rad);
        // drawn pointing straight up, then turned so the finger points up-left
        System.Func<Vector2, float> Up(System.Func<Vector2, float> f) => p =>
        {
            var d = (p - c) / k;
            return f(c + new Vector2(d.x * cs - d.y * sn, d.x * sn + d.y * cs)) * k;
        };
        float Finger(Vector2 q) => PaperArt.Cap(q, new Vector2(47, 52), new Vector2(47, 90), 8.5f);
        float Palm(Vector2 q) => Mathf.Min(PaperArt.Ell(q, new Vector2(56, 40), new Vector2(21, 17)), PaperArt.Cap(q, new Vector2(40, 34), new Vector2(31, 54), 7.5f));
        float Curled(Vector2 q) => Mathf.Min(PaperArt.Cap(q, new Vector2(59, 52), new Vector2(66, 50), 7.5f), Mathf.Min(PaperArt.Cap(q, new Vector2(64, 42), new Vector2(72, 41), 7f), PaperArt.Cap(q, new Vector2(66, 32), new Vector2(72, 31), 6.5f)));
        var s = new PaperArt.Sheet(100, 100, CursorPx / 100f);
        s.Fill(Up(q => PaperArt.Box(q, new Vector2(57, 8), new Vector2(17, 10))), sleeve, p => 0.45f, 60f, 3f, 2.2f, 0f);
        s.Fill(Up(q => PaperArt.Ell(q, new Vector2(56, 21), new Vector2(23, 8))), lace, p => 0.12f, 0f, 3f, 2.2f, 0f);
        s.Fill(Up(q => Mathf.Min(Palm(q), Curled(q))), skin, p => 0.3f, 70f, 3f, 2.2f, 0f);
        s.Fill(Up(Finger), skin, p => 0.12f, 70f, 3f, 2.2f, 0f);
        var px32 = s.Finish(3);
        var tex = new Texture2D(s.w, s.h, TextureFormat.RGBA32, false);
        tex.SetPixels32(px32);
        tex.Apply();
        string path = $"{UiDir}/Cursor_Finger.png";
        File.WriteAllBytes(path, tex.EncodeToPNG());
        Object.DestroyImmediate(tex);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Cursor;
        imp.isReadable = true;
        imp.mipmapEnabled = false;
        imp.alphaIsTransparency = true;
        imp.textureCompression = TextureImporterCompression.Uncompressed;
        imp.npotScale = TextureImporterNPOTScale.None;
        imp.SaveAndReimport();
        // the fingertip, turned like the drawing; Cursor hotspots count from the top-left
        var tip = new Vector2(0f, 90f + 8.5f - 50f) * k;
        float a = tilt * Mathf.Deg2Rad;
        tip = c + new Vector2(tip.x * Mathf.Cos(a) - tip.y * Mathf.Sin(a), tip.x * Mathf.Sin(a) + tip.y * Mathf.Cos(a));
        tip.x -= 3f * Mathf.Cos(a); // finger axis sits at x 47, not 50
        hotspot = new Vector2(Mathf.Round(tip.x * CursorPx / 100f), Mathf.Round((100f - tip.y) * CursorPx / 100f));
        hotspot = Vector2.Max(hotspot, Vector2.zero);
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    // The Holy Eel for the title screen: a long, wavy cut-out with a halo.
    static Sprite TitleEel()
    {
        const float x0 = 120f, x1 = 820f;
        Color back = PaperArt.Hex("#6F7F3E"), belly = PaperArt.Hex("#E2CF8A"), fin = PaperArt.Hex("#B99A4C"), gold = PaperArt.Hex("#E8B847");
        float SpineY(float x) => 160f + 55f * Mathf.Sin((x - x0) / (x1 - x0) * Mathf.PI * 2.2f + 0.4f);
        float Radius(float t) => t < 0.25f ? Mathf.Lerp(5f, 40f, t / 0.25f) : Mathf.Lerp(40f, 46f, (t - 0.25f) / 0.75f);
        var spine = new List<Vector2>();
        for (int i = 0; i <= 40; i++) { float x = Mathf.Lerp(x0, x1, i / 40f); spine.Add(new Vector2(x, SpineY(x))); }
        float Body(Vector2 p, float grow)
        {
            float d = 1e9f;
            for (int i = 0; i < spine.Count - 1; i++)
                d = Mathf.Min(d, PaperArt.Cap(p, spine[i], spine[i + 1], Radius(i / 40f) + grow));
            return d;
        }
        var head = new Vector2(x1 + 38f, SpineY(x1) + 4f);
        float Head(Vector2 p) => PaperArt.Ell(p, head, new Vector2(70f, 48f));
        float Eel(Vector2 p) => Mathf.Min(Body(p, 0f), Head(p));
        float Below(Vector2 p) => SpineY(Mathf.Min(p.x, x1)) - 6f - p.y;

        var s = new PaperArt.Sheet(1000, 340, 1f);
        // dorsal fin with rays, tail fin
        s.Fill(p => Mathf.Max(Body(p, 16f), Mathf.Max(Below(p) + 26f, p.x > x1 - 40f || p.x < x0 + 60f ? 1f : -1f)), fin, p => 0.25f, 0f, 4.5f, 2.6f, 4f);
        s.InkWhere(p => Body(p, 16f), p => Mathf.Abs(Mathf.Repeat(p.x, 14f) - 7f) < 0.8f && Body(p, 0f) > 0f ? 0.7f : 0f);
        var tail = spine[0];
        s.Fill(p => PaperArt.Poly(p, new[] { tail + new Vector2(14, 0), tail + new Vector2(-70, 46), tail + new Vector2(-52, 0), tail + new Vector2(-70, -46) }), fin, p => 0.3f, 20f, 4.5f, 2.6f, 4f);
        // the body: olive back, pale belly, a row of spots
        s.Fill(Eel, back, p => Below(p) < 0 ? 0.25f + Mathf.Clamp01((p.y - SpineY(Mathf.Min(p.x, x1))) / 45f) * 0.45f : 0.1f, 35f, 4.5f, 3f, 9f);
        s.Fill(p => Mathf.Max(Eel(p), -Below(p) + 16f), belly, p => 0.12f + Mathf.Clamp01((SpineY(Mathf.Min(p.x, x1)) - p.y) / 50f) * 0.35f, 70f, 4.5f, 0f, 6f);
        s.InkWhere(Eel, p => -Below(p) > -17.5f && -Below(p) < -14.5f ? 0.9f : 0f);
        for (int i = 6; i < 38; i += 3)
        {
            var c = spine[i] + new Vector2(0, Radius(i / 40f) * 0.45f);
            s.Ink(p => PaperArt.Ell(p, c, new Vector2(4.5f, 3.2f)));
        }
        // gills, a grumpy mouth, a big googly eye
        foreach (var k in new[] { 0f, 9f, 18f })
            s.InkWhere(Head, p => Mathf.Abs(PaperArt.Circ(p, head + new Vector2(-62f - k, -4f), 40f)) < 1.3f && p.x < head.x - 20f ? 0.9f : 0f);
        s.Ink(p => PaperArt.Cap(p, head + new Vector2(24, -24), head + new Vector2(70, -14), 2.4f));
        s.Ink(p => PaperArt.Cap(p, head + new Vector2(24, -24), head + new Vector2(18, -18), 2.2f));
        var eye = head + new Vector2(18f, 14f);
        s.Fill(p => PaperArt.Circ(p, eye, 21f), PaperArt.PaperColor, p => 0f, 0f, 4.5f, 3f, 0f);
        s.Ink(p => PaperArt.Circ(p, eye + new Vector2(7f, -5f), 10f));
        s.Fill(p => PaperArt.Circ(p, eye + new Vector2(10f, -2f), 3f), Color.white, p => 0f, 0f, 4.5f, 0f, 0f);
        // the halo: it is a Holy Eel after all
        var halo = head + new Vector2(-4f, 86f);
        s.Fill(p => Mathf.Abs(PaperArt.Ell(p, halo, new Vector2(58f, 15f))) - 6.5f, gold, p => 0.15f, 0f, 4.5f, 2.4f, 2f);
        foreach (var a in new[] { -1f, -0.5f, 0f, 0.5f, 1f })
        {
            var dir = new Vector2(Mathf.Sin(a * 0.9f), Mathf.Cos(a * 0.9f));
            s.Ink(p => PaperArt.Cap(p, halo + dir * 30f + new Vector2(0, 8), halo + dir * 46f + new Vector2(0, 8), 1.6f));
        }
        var cut = s.Finish(9);
        var px = new Color[cut.Length];
        for (int i = 0; i < cut.Length; i++) px[i] = cut[i];
        return SaveSprite(px, s.w, s.h, $"{UiDir}/Titel_Aal.png", Vector4.zero);
    }

    static void CommandIcons(HudArt art)
    {
        art.eel = TitleEel();
        Color steel = PaperArt.Hex("#C3C8CC"), brass = PaperArt.Hex("#C9A24B"), wood = PaperArt.Hex("#9A6A40"),
              gold = PaperArt.Hex("#E3B348"), red = PaperArt.Hex("#B8473B"), blue = PaperArt.TeamBlue, paper = PaperArt.PaperColor;

        void Sword(PaperArt.Sheet s, Vector2 tip, Vector2 pommel)
        {
            Vector2 dir = (tip - pommel).normalized, perp = new Vector2(-dir.y, dir.x);
            Vector2 guard = pommel + dir * 18f;
            s.Fill(p => PaperArt.Poly(p, new[] { guard + perp * 5.5f, tip - dir * 11f + perp * 5.5f, tip, tip - dir * 11f - perp * 5.5f, guard - perp * 5.5f }), steel, p => Vector2.Dot(p - guard, perp) < 0 ? 0.55f : 0.1f, 20f, 7f, 5f, 0f);
            s.Fill(p => PaperArt.Cap(p, pommel, guard, 3.6f), wood, p => 0.5f, 60f, 6f, 4.5f, 0f);
            s.Fill(p => PaperArt.Cap(p, guard + perp * 13f, guard - perp * 13f, 3.6f), brass, p => 0.35f, 0f, 6f, 4.5f, 0f);
            s.Fill(p => PaperArt.Circ(p, pommel, 5.2f), brass, p => 0.35f, 0f, 6f, 4.5f, 0f);
        }
        art.attack = PaperIcon("Cmd_Attack", red, s =>
        {
            Sword(s, new Vector2(84, 84), new Vector2(18, 18));
            Sword(s, new Vector2(16, 84), new Vector2(82, 18));
        });

        art.stop = PaperIcon("Cmd_Stop", PaperArt.Hex("#8C939A"), s =>
        {
            var top = new List<Vector2> { new Vector2(20, 86), new Vector2(80, 86) };
            top.AddRange(Curve(new Vector2(80, 86), new Vector2(82, 30), new Vector2(50, 10), 10).Skip(1));
            top.AddRange(Curve(new Vector2(50, 10), new Vector2(18, 30), new Vector2(20, 86), 10).Skip(1).Take(9));
            var shield = top.ToArray();
            s.Fill(p => PaperArt.Poly(p, shield), blue, p => 0.2f + Mathf.Clamp01((p.x - 50f) / 40f) * 0.5f, 90f, 6.5f, 5f, 10f);
            s.Fill(p => Mathf.Max(Mathf.Min(PaperArt.Box(p, new Vector2(50, 50), new Vector2(6, 44)), PaperArt.Box(p, new Vector2(50, 60), new Vector2(44, 6))), PaperArt.Poly(p, shield) + 6f), paper, p => 0.05f, 0f, 6f, 3.5f, 0f);
        });

        art.work = PaperIcon("Cmd_Work", wood, s =>
        {
            s.Fill(p => PaperArt.Cap(p, new Vector2(20, 13), new Vector2(66, 80), 4.5f), wood, p => 0.45f, 60f, 6f, 4.5f, 0f);
            var head = Curve(new Vector2(38, 93), new Vector2(68, 86), new Vector2(90, 56), 12);
            s.Fill(p =>
            {
                float d = 99f;
                for (int i = 0; i < head.Length - 1; i++)
                {
                    float t = i / (float)(head.Length - 1);
                    d = Mathf.Min(d, PaperArt.Cap(p, head[i], head[i + 1], Mathf.Lerp(2.5f, 6f, 1f - Mathf.Abs(t - 0.5f) * 2f)));
                }
                return d;
            }, steel, p => 0.35f, 20f, 6f, 4.5f, 0f);
            foreach (var (c, r) in new[] { (new Vector2(74, 24), 12f), (new Vector2(56, 16), 8f) })
                s.Fill(p => PaperArt.Poly(p, new[] { c + new Vector2(-r, -r * 0.6f), c + new Vector2(-r * 0.4f, r), c + new Vector2(r * 0.7f, r * 0.7f), c + new Vector2(r, -r * 0.5f) }), gold, p => (p.x - c.x) / r * 0.4f + 0.2f, 30f, 5f, 4.5f, 0f);
        });

        art.rally = PaperIcon("Cmd_Rally", PaperArt.Hex("#7D8A4E"), s =>
        {
            for (int i = 0; i < 5; i++)
            {
                var c = new Vector2(16 + i * 11, 14 + i * 4 + Mathf.Sin(i * 1.3f) * 3f);
                s.Ink(p => PaperArt.Ell(p, c, new Vector2(3.6f, 2.4f)));
            }
            s.Fill(p => PaperArt.Cap(p, new Vector2(72, 12), new Vector2(72, 92), 3.2f), wood, p => 0.4f, 0f, 6f, 4f, 0f);
            s.Fill(p => PaperArt.Circ(p, new Vector2(72, 92), 5f), brass, p => 0.3f, 0f, 6f, 4f, 0f);
            var banner = new[] { new Vector2(72, 88), new Vector2(26, 80), new Vector2(38, 68), new Vector2(26, 56), new Vector2(72, 52) };
            s.Fill(p => PaperArt.Poly(p, banner), blue, p => 0.15f + (72f - p.x) / 46f * 0.4f, 70f, 6f, 4.5f, 0f);
        });

        art.cancel = PaperIcon("Cmd_Cancel", PaperArt.Hex("#6E6A62"), s =>
            s.Fill(p => Mathf.Min(PaperArt.Cap(p, new Vector2(24, 24), new Vector2(76, 76), 8f), PaperArt.Cap(p, new Vector2(24, 76), new Vector2(76, 24), 8f)), red, p => 0.35f, 0f, 6f, 5f, 0f));

        // resources: a coin, two logs, a little Knecht
        art.gold = PaperIcon("Res_Gold", PaperArt.Hex("#B88A3A"), s =>
        {
            var c = new Vector2(50, 50);
            s.Fill(p => PaperArt.Circ(p, c, 38f), gold, p => 0.1f + Mathf.Clamp01((p.x - p.y) / 80f + 0.2f) * 0.5f, 40f, 6.5f, 5f, 10f);
            s.Ink(p => Mathf.Abs(PaperArt.Circ(p, c, 29f)) - 1.6f);
            s.Ink(p => Mathf.Min(PaperArt.Cap(p, new Vector2(50, 35), new Vector2(50, 66), 3.2f), PaperArt.Cap(p, new Vector2(40, 56), new Vector2(60, 56), 3f)));
        });
        art.wood = PaperIcon("Res_Wood", PaperArt.Hex("#7D8A4E"), s =>
        {
            foreach (var (a, b, r) in new[] { (new Vector2(14, 34), new Vector2(66, 34), 15f), (new Vector2(30, 64), new Vector2(80, 64), 14f) })
            {
                s.Fill(p => PaperArt.Cap(p, a, b, r), wood, p => 0.25f + Mathf.Clamp01((a.y - p.y) / r) * 0.5f, 0f, 5f, 5f, 0f);
                s.Fill(p => PaperArt.Circ(p, b, r * 0.92f), PaperArt.Hex("#D9B97C"), p => 0.1f, 45f, 7f, 4f, 0f);
                s.Ink(p => Mathf.Abs(PaperArt.Circ(p, b, r * 0.5f)) - 0.9f);
                s.Ink(p => Mathf.Abs(PaperArt.Circ(p, b, r * 0.22f)) - 0.8f);
            }
        });
        art.food = PaperIcon("Res_Food", blue, s =>
        {
            s.Fill(p => PaperArt.Ell(p, new Vector2(50, 10), new Vector2(30, 22)), PaperArt.Hex("#E6BE9B"), p => 0.2f + Mathf.Clamp01((p.x - 40f) / 40f) * 0.4f, 70f, 6f, 5f, 0f);
            PaperArt.Head(s, new Vector2(50, 54), 26f);
            foreach (var (x, a) in new[] { (32f, -0.6f), (42f, -0.25f), (50f, 0f), (58f, 0.25f), (68f, 0.6f) })
            {
                var root = new Vector2(x, 72 + (1 - Mathf.Abs(a)) * 4);
                var tip = root + new Vector2(a * 10, 12 - Mathf.Abs(a) * 4);
                s.Fill(p => PaperArt.Cap(p, root, tip, 4.5f), PaperArt.Hex("#6B4A2E"), p => 0.55f, 70f, 5f, 3.5f, 0f);
            }
        });
    }

    // ---- 9-slice HUD frames, painted at 1x in pixels
    static Sprite Frame(string name, int w, int h, int border, System.Func<float, Vector2, Color> shade)
    {
        var px = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                px[y * w + x] = shade(0f, new Vector2(x + 0.5f, y + 0.5f)); // d is filled in by the caller's closure
        return SaveSprite(px, w, h, $"{UiDir}/{name}.png", new Vector4(border, border, border, border));
    }

    static float RoundRectPx(Vector2 p, int w, int h, float r) => RoundBox(p, new Vector2(w * 0.5f, h * 0.5f), new Vector2(w * 0.5f, h * 0.5f), r);

    static Color Over(Color under, Color c, float a)
    {
        a = Mathf.Clamp01(a) * c.a;
        float outA = a + under.a * (1f - a);
        if (outA <= 0f) return Color.clear;
        var rgb = (new Color(c.r, c.g, c.b) * a + new Color(under.r, under.g, under.b) * under.a * (1f - a)) / outA;
        return new Color(rgb.r, rgb.g, rgb.b, outA);
    }

    static float Cov(float d) => Mathf.Clamp01(0.5f - d); // coverage of a 1 px pixel

    // ---- the HUD as printed paper: cream sheets with a ragged cut edge and an
    // engraved double rule, recessed slots with hatched shadow, red wax seals
    static Color Grain(Color c, Vector2 p, float amount = 0.05f) =>
        c * (1f - amount + amount * PaperArt.Noise(p * 0.45f)) * (1f - 0.03f * PaperArt.Noise(p * 0.07f + new Vector2(9, 4)));
    static float Hatch(Vector2 p, float spacing, float width, float angle = 45f)
    {
        var dir = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
        float t = Vector2.Dot(p, dir) / spacing;
        float dist = Mathf.Abs(t - Mathf.Round(t)) * spacing;
        return Mathf.Clamp01(width * 0.5f - dist + 0.5f);
    }
    static float Rag(Vector2 p, float amount) => (PaperArt.Noise(p * 0.3f) - 0.5f) * amount + (PaperArt.Noise(p * 0.9f + new Vector2(3, 7)) - 0.5f) * amount * 0.35f;

    static Sprite PaperFrame(string name, int w, int h, int border, float radius, float rag, float rule, bool ornaments, Color paper)
    {
        Color ink = PaperArt.Ink, age = PaperArt.Hex("#CDB98F"), cut = PaperArt.Hex("#A8987A");
        return Frame(name, w, h, border, (_, p) =>
        {
            float d = RoundRectPx(p, w, h, radius) + 1.5f + Rag(p, rag);
            if (d > 0.5f) return Color.clear;
            var c = Grain(paper, p);
            c = Color.Lerp(c, age, Mathf.Clamp01(1f + (d + 1f) / 9f) * 0.55f);     // aged rim
            c = Color.Lerp(c, cut, Mathf.Clamp01(1.4f - Mathf.Abs(d + 0.6f)) * 0.8f); // the cut edge
            float d0 = RoundRectPx(p, w, h, radius);
            c = Color.Lerp(c, ink, Cov(Mathf.Abs(d0 + rule) - 1.1f) * 0.92f);      // the engraved rule
            c = Color.Lerp(c, ink, Cov(Mathf.Abs(d0 + rule + 3.5f) - 0.45f) * 0.7f); // and its hairline
            if (ornaments)
                foreach (var k in new[] { new Vector2(rule + 1.5f, rule + 1.5f), new Vector2(w - rule - 1.5f, rule + 1.5f), new Vector2(rule + 1.5f, h - rule - 1.5f), new Vector2(w - rule - 1.5f, h - rule - 1.5f) })
                {
                    var q = p - k;
                    float diamond = (Mathf.Abs(q.x) + Mathf.Abs(q.y)) / 1.41f - 3.6f;
                    c = Color.Lerp(c, paper, Cov(diamond - 1.6f));
                    c = Color.Lerp(c, ink, Cov(diamond));
                }
            return Over(Color.clear, new Color(c.r, c.g, c.b, 1f), Cov(d));
        });
    }

    static void UiFrames(HudArt art)
    {
        Color ink = PaperArt.Ink, paper = PaperArt.PaperColor, red = PaperArt.Hex("#8F2A1A");

        art.panel = PaperFrame("Panel", 96, 96, 30, 5f, 3f, 8f, true, paper);
        art.banner = PaperFrame("Banner", 200, 200, 80, 4f, 9f, 16f, true, paper);

        // Slot: a darker, recessed square with an ink rim and hatched shadow top-left
        art.slot = Frame("Slot", 64, 64, 16, (_, p) =>
        {
            float d = RoundRectPx(p, 64, 64, 4f) + Rag(p, 1.2f);
            var c = Grain(PaperArt.Hex("#E3D4B2"), p, 0.07f);
            float fromTop = 64 - p.y, fromLeft = p.x;
            float sh = Mathf.Clamp01(1f - Mathf.Min(fromTop, fromLeft) / 11f);
            c = Color.Lerp(c, ink, Hatch(p, 3.2f, 1.1f) * sh * 0.6f);
            c = Color.Lerp(c, ink, Cov(-(d + 2.2f)) * 0.95f);
            return Over(Color.clear, new Color(c.r, c.g, c.b, 1f), Cov(d));
        });

        // a red-pencil double ring for the active / hovered slot
        art.highlight = Frame("Highlight", 64, 64, 16, (_, p) =>
        {
            float d = RoundRectPx(p, 64, 64, 4f) + Rag(p, 1.5f);
            float a = Mathf.Max(Cov(Mathf.Abs(d + 3f) - 1.8f), 0.7f * Cov(Mathf.Abs(d + 7f) - 0.7f));
            return Over(Color.clear, red, a);
        });

        // bar: ink rim, pale hatched paper inside; the fill is white with hatching (tinted by the Image)
        art.bar = Frame("BarTrack", 40, 22, 9, (_, p) =>
        {
            float d = RoundRectPx(p, 40, 22, 3f);
            var c = Grain(PaperArt.Hex("#E9DDC2"), p);
            c = Color.Lerp(c, ink, Hatch(p, 3f, 0.8f, -45f) * 0.22f);
            c = Color.Lerp(c, ink, Cov(-(d + 1.8f)));
            return Over(Color.clear, new Color(c.r, c.g, c.b, 1f), Cov(d));
        });
        art.barFill = Frame("BarFill", 32, 18, 7, (_, p) =>
        {
            float d = RoundRectPx(p, 32, 18, 2f);
            float v = p.y / 18f;
            var c = Color.white * Mathf.Lerp(0.82f, 1f, v);
            c = Color.Lerp(c, new Color(0.45f, 0.4f, 0.35f), Hatch(p, 3.2f, 0.9f) * 0.35f);
            c.a = 1f;
            return Over(Color.clear, c, Cov(d));
        });

        // button: a paper label (white, tinted by the Image), engraved rule, hatched lower edge
        art.button = Frame("Button", 96, 64, 24, (_, p) =>
        {
            float d = RoundRectPx(p, 96, 64, 5f) + 1f + Rag(p, 2f);
            var c = Grain(Color.white, p, 0.06f);
            c = Color.Lerp(c, ink, Hatch(p, 3.4f, 1f) * Mathf.Clamp01(1f - p.y / 20f) * 0.45f);
            float d0 = RoundRectPx(p, 96, 64, 5f);
            c = Color.Lerp(c, ink, Cov(Mathf.Abs(d0 + 6f) - 1.1f) * 0.9f);
            c = Color.Lerp(c, ink, Cov(-(d + 1.4f)) * 0.85f);
            c.a = 1f;
            return Over(Color.clear, c, Cov(d));
        });

        // badge for the hotkey letter: a little red wax seal
        art.badge = Frame("Badge", 32, 32, 0, (_, p) =>
        {
            var q = p - new Vector2(16, 16);
            float ang = Mathf.Atan2(q.y, q.x);
            float d = q.magnitude - 14.2f - Mathf.Sin(ang * 7f) * 0.6f - Mathf.Sin(ang * 3f + 1f) * 0.5f;
            var c = Color.Lerp(red, PaperArt.Hex("#C24A33"), Mathf.Clamp01((q.y + 10f) / 26f) * 0.6f);
            c = Color.Lerp(c, PaperArt.Hex("#5E1A10"), Cov(Mathf.Abs(q.magnitude - 11f) - 0.6f) * 0.6f);
            c.a = 1f;
            return Over(Color.clear, c, Cov(d));
        });

        // speech bubble: paper slip, ink outline, a tail in the lower left corner
        art.bubble = Frame("Bubble", 96, 64, 26, (_, p) =>
        {
            float body = RoundBox(p, new Vector2(48, 38), new Vector2(46, 24), 12f);
            float tail = Poly(p, new[] { new Vector2(13, 18), new Vector2(5, 1.5f), new Vector2(27, 18) });
            float d = Mathf.Min(body, tail) + Rag(p, 1.2f);
            var c = Grain(PaperArt.Hex("#FBF6EA"), p, 0.04f);
            c = Color.Lerp(c, ink, Cov(-(d + 2f)));
            c.a = 1f;
            return Over(Color.clear, c, Cov(d));
        });
    }

    static void MakeHudArt(HudArt art, Castle castle, GoldDeposit deposit, UnitDef[] units, BuildingDef[] defs)
    {
        EnsureFolder(IconDir);
        EnsureFolder(UiDir);
        UiFrames(art);
        CommandIcons(art);
        for (int i = 0; i < units.Length; i++)
            units[i].icon = RenderIcon(units[i].template.gameObject, "Unit_" + units[i].template.name, Color.Lerp(units[i].iconColor, Palette.Ally, 0.35f), true);
        foreach (var d in defs)
            d.icon = RenderIcon(d.template.gameObject, "Building_" + d.template.name, Color.Lerp(d.iconColor, Palette.Meadow, 0.4f), false);
        art.castle = RenderIcon(castle.gameObject, "Building_Haupthaus", Palette.Ally, false);
        art.deposit = RenderIcon(deposit.gameObject, "Res_Deposit", Palette.Gold, false);
    }

}
