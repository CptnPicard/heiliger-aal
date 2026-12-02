using Unity.AI.Navigation;
using Unity.Cinemachine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// Adds the gameplay layer to Assets/Scenes/Main.unity: base, enemy portal, build
// pads, gold crystals, hero, unit templates, cameras, effects, NavMesh.
// Run BuildBaseline first. Re-runnable: removes what it added last time.
// Run: unity command script run --file AgentScripts/BuildGameplay.cs --entry BuildGameplay.All
public static class BuildGameplay
{
    const string ScenePath = "Assets/Scenes/Main.unity";
    const string MatDir = "Assets/Art/Materials";
    const int UnitLayer = 2; // "Ignore Raycast": units never block clicks or the NavMesh bake

    public static string All()
    {
        var scene = EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
        foreach (var name in new[] { "Gameplay", "Game", "Fx", "GameCam", "NavMesh" })
        {
            var old = GameObject.Find(name);
            if (old) Object.DestroyImmediate(old);
        }

        // ---- materials ----
        var ally = Mat("Ally", Palette.Ally, 0.25f);
        var allyLight = Mat("AllyLight", Palette.AllyLight, 0.2f);
        var enemy = Mat("Enemy", Palette.Enemy, 0.25f);
        var enemyDark = Mat("EnemyDark", Palette.EnemyDark, 0.2f);
        var stone = Mat("Stone", Palette.Stone, 0.2f);
        var shadow = Mat("Shadow", Palette.Shadow, 0.3f);
        var bark = Mat("Bark", Palette.Bark, 0.1f);
        var goldGlow = Mat("GoldGlow", Palette.Gold, 0.6f, emission: Palette.Gold * 0.85f);
        var goldSolid = Mat("Gold", Palette.Gold, 0.35f);
        var enemyGlow = Mat("EnemyGlow", Palette.Enemy, 0.5f, emission: Palette.Enemy * 2.2f);
        var padMat = Mat("PadStone", Color.Lerp(Palette.Stone, Palette.Lane, 0.4f), 0.15f);
        var padRim = Mat("PadRim", Palette.Gold, 0.4f, emission: Palette.Gold * 0.4f);
        var spriteShader = Shader.Find("Sprites/Default");
        if (spriteShader == null) throw new System.Exception("Sprites/Default shader not found");
        var particleMat = Mat("FxParticle", Color.white, shader: spriteShader);
        var ringMat = Mat("RangeRing", Palette.WithAlpha(Palette.Gold, 0.16f), shader: spriteShader);
        ringMat.color = Palette.WithAlpha(Palette.Gold, 0.16f);
        var markerMat = Mat("ClickMarker", Palette.WithAlpha(Palette.AllyLight, 0.8f), shader: spriteShader);
        markerMat.color = Palette.WithAlpha(Palette.AllyLight, 0.8f);

        var gameplay = new GameObject("Gameplay").transform;
        var templates = new GameObject("Templates").transform;
        templates.SetParent(gameplay, false);
        templates.gameObject.SetActive(false);

        // ---- player base (west) ----
        var baseGo = new GameObject("PlayerBase");
        baseGo.transform.SetParent(gameplay, false);
        baseGo.transform.position = new Vector3(-43f, 0f, 0f);
        Prim(PrimitiveType.Cylinder, "Platform", baseGo.transform, new Vector3(0, 0.25f, 0), new Vector3(7.5f, 0.25f, 7.5f), Vector3.zero, stone);
        var keep = Prim(PrimitiveType.Cylinder, "Keep", baseGo.transform, new Vector3(0, 2.1f, 0), new Vector3(4.2f, 1.6f, 4.2f), Vector3.zero, allyLight);
        Prim(PrimitiveType.Cylinder, "Roof", baseGo.transform, new Vector3(0, 3.8f, 0), new Vector3(5f, 0.22f, 5f), Vector3.zero, ally);
        for (int i = 0; i < 6; i++)
        {
            float a = i * 60f * Mathf.Deg2Rad;
            Prim(PrimitiveType.Cube, "Merlon", baseGo.transform, new Vector3(Mathf.Cos(a) * 2.2f, 4.2f, Mathf.Sin(a) * 2.2f), new Vector3(0.7f, 0.6f, 0.7f), new Vector3(0, -i * 60f, 0), ally);
        }
        Prim(PrimitiveType.Cube, "Door", baseGo.transform, new Vector3(2.05f, 1.3f, 0), new Vector3(0.3f, 1.6f, 1.2f), Vector3.zero, shadow);
        var crystalPivot = new GameObject("Crystal").transform;
        crystalPivot.SetParent(baseGo.transform, false);
        crystalPivot.localPosition = new Vector3(0, 5.2f, 0);
        Prim(PrimitiveType.Cube, "Gem", crystalPivot, Vector3.zero, new Vector3(1.1f, 1.1f, 1.1f), new Vector3(45f, 0f, 45f), goldGlow);
        var baseCol = baseGo.AddComponent<CapsuleCollider>();
        baseCol.center = new Vector3(0, 2f, 0);
        baseCol.radius = 3.1f;
        baseCol.height = 4f;
        var baseHealth = baseGo.AddComponent<Health>();
        baseHealth.team = Team.Ally;
        baseHealth.max = 400f;
        baseHealth.radius = 3.2f;
        baseHealth.punchTarget = keep.transform;
        var baseCore = baseGo.AddComponent<BaseCore>();
        baseCore.crystal = crystalPivot;

        // ---- enemy portal (east) ----
        var portal = new GameObject("EnemyPortal").transform;
        portal.SetParent(gameplay, false);
        portal.position = new Vector3(46.5f, 0f, 0f);
        var pL = Prim(PrimitiveType.Cube, "PillarN", portal, new Vector3(0, 2.2f, 2.6f), new Vector3(1.2f, 4.4f, 1.2f), new Vector3(0, 0, -3), stone, keepCollider: true);
        var pR = Prim(PrimitiveType.Cube, "PillarS", portal, new Vector3(0, 2.2f, -2.6f), new Vector3(1.2f, 4.4f, 1.2f), new Vector3(0, 0, 3), stone, keepCollider: true);
        Prim(PrimitiveType.Cube, "Lintel", portal, new Vector3(0, 4.6f, 0), new Vector3(1.5f, 0.8f, 6.6f), Vector3.zero, enemyDark);
        Prim(PrimitiveType.Cylinder, "Rift", portal, new Vector3(0, 2.2f, 0), new Vector3(4f, 0.05f, 4.2f), new Vector3(0, 0, 90), enemyGlow);
        var spawn = new GameObject("EnemySpawn").transform;
        spawn.SetParent(gameplay, false);
        spawn.position = new Vector3(42.5f, 0f, 0f);

        // ---- projectile template ----
        var projGo = Prim(PrimitiveType.Sphere, "Bolt", templates, Vector3.zero, Vector3.one * 0.32f, Vector3.zero, goldGlow);
        projGo.layer = UnitLayer;
        var proj = projGo.AddComponent<Projectile>();
        proj.body = projGo.GetComponent<Renderer>();
        projGo.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        // ---- tower template ----
        var towerGo = new GameObject("Tower");
        towerGo.transform.SetParent(templates, false);
        Prim(PrimitiveType.Cylinder, "Footing", towerGo.transform, new Vector3(0, 0.2f, 0), new Vector3(2.1f, 0.2f, 2.1f), Vector3.zero, stone);
        var shaft = Prim(PrimitiveType.Cube, "Shaft", towerGo.transform, new Vector3(0, 1.55f, 0), new Vector3(1.25f, 2.4f, 1.25f), new Vector3(0, 45, 0), allyLight);
        Prim(PrimitiveType.Cube, "Top", towerGo.transform, new Vector3(0, 2.85f, 0), new Vector3(1.8f, 0.3f, 1.8f), new Vector3(0, 45, 0), ally);
        for (int i = 0; i < 4; i++)
        {
            var dir = Quaternion.Euler(0, 45 + i * 90, 0) * Vector3.forward * 0.78f;
            Prim(PrimitiveType.Cube, "Merlon", towerGo.transform, new Vector3(dir.x, 3.15f, dir.z), new Vector3(0.35f, 0.35f, 0.35f), new Vector3(0, 45, 0), ally);
        }
        var orb = new GameObject("Orb").transform;
        orb.SetParent(towerGo.transform, false);
        orb.localPosition = new Vector3(0, 3.35f, 0);
        Prim(PrimitiveType.Cube, "Gem", orb, Vector3.zero, Vector3.one * 0.5f, new Vector3(45, 0, 45), goldGlow);
        var ring = Prim(PrimitiveType.Cylinder, "RangeRing", towerGo.transform, new Vector3(0, 0.05f, 0), Vector3.one, Vector3.zero, ringMat);
        ring.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.SetActive(false);
        SetLayer(towerGo, UnitLayer);
        var towerCol = towerGo.AddComponent<BoxCollider>();
        towerCol.center = new Vector3(0, 1.6f, 0);
        towerCol.size = new Vector3(1.9f, 3.2f, 1.9f);
        var obstacle = towerGo.AddComponent<NavMeshObstacle>();
        obstacle.shape = NavMeshObstacleShape.Box;
        obstacle.center = new Vector3(0, 1.5f, 0);
        obstacle.size = new Vector3(1.9f, 3f, 1.9f);
        obstacle.carving = true;
        var towerHealth = towerGo.AddComponent<Health>();
        towerHealth.team = Team.Ally;
        towerHealth.max = 220f;
        towerHealth.radius = 1.1f;
        towerHealth.punchTarget = shaft.transform;
        var tower = towerGo.AddComponent<Tower>();
        tower.muzzle = orb;
        tower.orb = orb;
        tower.rangeRing = ring.transform;

        // ---- minion template (horned imp) ----
        var minionGo = new GameObject("Minion");
        minionGo.transform.SetParent(templates, false);
        var mBody = new GameObject("Body").transform;
        mBody.SetParent(minionGo.transform, false);
        mBody.localPosition = new Vector3(0, 0.55f, 0);
        Prim(PrimitiveType.Sphere, "Torso", mBody, Vector3.zero, new Vector3(0.8f, 0.72f, 0.78f), Vector3.zero, enemy);
        Prim(PrimitiveType.Sphere, "Belly", mBody, new Vector3(0, -0.08f, 0.22f), new Vector3(0.5f, 0.42f, 0.36f), Vector3.zero, enemyDark);
        Prim(PrimitiveType.Cube, "EyeL", mBody, new Vector3(-0.14f, 0.14f, 0.36f), new Vector3(0.12f, 0.07f, 0.06f), new Vector3(0, 0, -12), goldGlow);
        Prim(PrimitiveType.Cube, "EyeR", mBody, new Vector3(0.14f, 0.14f, 0.36f), new Vector3(0.12f, 0.07f, 0.06f), new Vector3(0, 0, 12), goldGlow);
        var hornL = new GameObject("HornL").transform;
        hornL.SetParent(mBody, false);
        hornL.localPosition = new Vector3(-0.22f, 0.28f, 0.05f);
        Prim(PrimitiveType.Cube, "Horn", hornL, new Vector3(0, 0.17f, 0), new Vector3(0.1f, 0.36f, 0.1f), Vector3.zero, shadow);
        var hornR = new GameObject("HornR").transform;
        hornR.SetParent(mBody, false);
        hornR.localPosition = new Vector3(0.22f, 0.28f, 0.05f);
        Prim(PrimitiveType.Cube, "Horn", hornR, new Vector3(0, 0.17f, 0), new Vector3(0.1f, 0.36f, 0.1f), Vector3.zero, shadow);
        Prim(PrimitiveType.Cube, "Club", mBody, new Vector3(0.45f, -0.05f, 0.15f), new Vector3(0.12f, 0.55f, 0.12f), new Vector3(25, 0, -15), bark);
        Prim(PrimitiveType.Sphere, "FootL", minionGo.transform, new Vector3(-0.18f, 0.1f, 0.05f), new Vector3(0.22f, 0.16f, 0.3f), Vector3.zero, enemyDark);
        Prim(PrimitiveType.Sphere, "FootR", minionGo.transform, new Vector3(0.18f, 0.1f, 0.05f), new Vector3(0.22f, 0.16f, 0.3f), Vector3.zero, enemyDark);
        SetLayer(minionGo, UnitLayer);
        minionGo.transform.localScale = Vector3.one * 1.3f;
        var mAgent = minionGo.AddComponent<NavMeshAgent>();
        mAgent.radius = 0.42f;
        mAgent.height = 1.2f;
        mAgent.speed = 3.2f;
        mAgent.acceleration = 12f;
        mAgent.angularSpeed = 540f;
        mAgent.stoppingDistance = 0.2f;
        mAgent.obstacleAvoidanceType = ObstacleAvoidanceType.LowQualityObstacleAvoidance;
        var mHealth = minionGo.AddComponent<Health>();
        mHealth.team = Team.Enemy;
        mHealth.max = 48f;
        mHealth.radius = 0.45f;
        mHealth.punchTarget = mBody;
        var minion = minionGo.AddComponent<Minion>();
        minion.body = mBody;
        minion.hornL = hornL;
        minion.hornR = hornR;

        // ---- build pads beside the lane ----
        var pads = new GameObject("BuildPads").transform;
        pads.SetParent(gameplay, false);
        float[] xs = { -30f, -20f, -10f, 0f, 10f, 20f };
        for (int i = 0; i < xs.Length; i++)
        {
            float z = (i % 2 == 0 ? 1f : -1f) * 5.8f;
            var pad = new GameObject("BuildPad" + (i + 1));
            pad.transform.SetParent(pads, false);
            pad.transform.position = new Vector3(xs[i], 0f, z);
            Prim(PrimitiveType.Cube, "Slab", pad.transform, new Vector3(0, 0.1f, 0), new Vector3(2.5f, 0.2f, 2.5f), Vector3.zero, padMat);
            var rim = Prim(PrimitiveType.Cube, "Rim", pad.transform, new Vector3(0, 0.05f, 0), new Vector3(3.0f, 0.1f, 3.0f), Vector3.zero, padRim);
            var ghost = Prim(PrimitiveType.Cylinder, "Ghost", pad.transform, new Vector3(0, 0.06f, 0), new Vector3(17f, 0.01f, 17f), Vector3.zero, ringMat);
            ghost.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            ghost.SetActive(false);
            var col = pad.AddComponent<BoxCollider>();
            col.center = new Vector3(0, 0.12f, 0);
            col.size = new Vector3(2.9f, 0.24f, 2.9f);
            var bp = pad.AddComponent<BuildPad>();
            bp.towerTemplate = tower;
            bp.rim = rim.GetComponent<Renderer>();
            bp.ghost = ghost.transform;
        }

        // ---- gold crystals in the meadows ----
        var crystals = new GameObject("GoldCrystals").transform;
        crystals.SetParent(gameplay, false);
        Vector2[] spots =
        {
            new(-34, 10), new(-25, -12), new(-15, 12.5f), new(-6, -9.5f), new(3, 11),
            new(12, -12.5f), new(18, 9.5f), new(27, -9), new(-38, -9), new(30, 12.5f)
        };
        foreach (var p in spots)
        {
            var c = new GameObject("GoldCrystal");
            c.transform.SetParent(crystals, false);
            c.transform.position = new Vector3(p.x, 0f, p.y);
            c.layer = UnitLayer;
            Prim(PrimitiveType.Cylinder, "Ore", c.transform, new Vector3(0, 0.12f, 0), new Vector3(1.4f, 0.12f, 1.4f), Vector3.zero, stone);
            var vis = new GameObject("Visual").transform;
            vis.SetParent(c.transform, false);
            vis.localPosition = new Vector3(0, 0.7f, 0);
            Prim(PrimitiveType.Cube, "Shard", vis, Vector3.zero, new Vector3(0.45f, 0.9f, 0.45f), new Vector3(0, 0, 12), goldGlow);
            Prim(PrimitiveType.Cube, "Shard2", vis, new Vector3(0.3f, -0.2f, 0.1f), new Vector3(0.3f, 0.55f, 0.3f), new Vector3(0, 30, -25), goldGlow);
            Prim(PrimitiveType.Cube, "Shard3", vis, new Vector3(-0.25f, -0.25f, -0.15f), new Vector3(0.25f, 0.45f, 0.25f), new Vector3(10, -20, 28), goldGlow);
            var trig = c.AddComponent<SphereCollider>();
            trig.isTrigger = true;
            trig.radius = 1.1f;
            trig.center = new Vector3(0, 0.7f, 0);
            var gc = c.AddComponent<GoldCrystal>();
            gc.visual = vis;
        }

        // ---- hero (knight-mage) ----
        var heroGo = new GameObject("Hero");
        heroGo.transform.SetParent(gameplay, false);
        heroGo.transform.position = new Vector3(-36f, 0f, 0f);
        heroGo.transform.rotation = Quaternion.LookRotation(Vector3.right);
        var hBody = new GameObject("Body").transform;
        hBody.SetParent(heroGo.transform, false);
        hBody.localPosition = new Vector3(0, 0.95f, 0);
        Prim(PrimitiveType.Capsule, "Torso", hBody, Vector3.zero, new Vector3(0.7f, 0.5f, 0.55f), Vector3.zero, ally);
        Prim(PrimitiveType.Sphere, "Chest", hBody, new Vector3(0, 0.08f, 0.17f), new Vector3(0.5f, 0.45f, 0.3f), Vector3.zero, allyLight);
        Prim(PrimitiveType.Cube, "Belt", hBody, new Vector3(0, -0.3f, 0), new Vector3(0.66f, 0.1f, 0.52f), Vector3.zero, shadow);
        Prim(PrimitiveType.Sphere, "Head", hBody, new Vector3(0, 0.72f, 0.02f), new Vector3(0.46f, 0.46f, 0.46f), Vector3.zero, allyLight);
        Prim(PrimitiveType.Cube, "Helm", hBody, new Vector3(0, 0.86f, 0), new Vector3(0.52f, 0.24f, 0.52f), new Vector3(-6, 0, 0), ally);
        Prim(PrimitiveType.Cube, "Visor", hBody, new Vector3(0, 0.72f, 0.22f), new Vector3(0.36f, 0.08f, 0.06f), Vector3.zero, shadow);
        var crest = new GameObject("Crest").transform;
        crest.SetParent(hBody, false);
        crest.localPosition = new Vector3(0, 0.98f, -0.05f);
        Prim(PrimitiveType.Cube, "Plume", crest, new Vector3(0, 0.16f, -0.06f), new Vector3(0.09f, 0.34f, 0.46f), new Vector3(-12, 0, 0), goldSolid);
        Prim(PrimitiveType.Sphere, "ShoulderL", hBody, new Vector3(-0.4f, 0.32f, 0), Vector3.one * 0.32f, Vector3.zero, ally);
        Prim(PrimitiveType.Sphere, "ShoulderR", hBody, new Vector3(0.4f, 0.32f, 0), Vector3.one * 0.32f, Vector3.zero, ally);
        var armL = new GameObject("ArmL").transform;
        armL.SetParent(hBody, false);
        armL.localPosition = new Vector3(-0.46f, 0.25f, 0);
        Prim(PrimitiveType.Capsule, "Arm", armL, new Vector3(0, -0.25f, 0), new Vector3(0.17f, 0.24f, 0.17f), Vector3.zero, ally);
        Prim(PrimitiveType.Cube, "Shield", armL, new Vector3(-0.1f, -0.3f, 0.12f), new Vector3(0.08f, 0.62f, 0.48f), new Vector3(0, -8, 0), allyLight);
        Prim(PrimitiveType.Cube, "Boss", armL, new Vector3(-0.15f, -0.3f, 0.12f), new Vector3(0.05f, 0.2f, 0.2f), new Vector3(45, 0, 0), goldSolid);
        var armR = new GameObject("ArmR").transform;
        armR.SetParent(hBody, false);
        armR.localPosition = new Vector3(0.46f, 0.25f, 0);
        Prim(PrimitiveType.Capsule, "Arm", armR, new Vector3(0, -0.25f, 0), new Vector3(0.17f, 0.24f, 0.17f), Vector3.zero, ally);
        Prim(PrimitiveType.Cylinder, "Staff", armR, new Vector3(0.05f, -0.15f, 0.2f), new Vector3(0.07f, 0.65f, 0.07f), new Vector3(70, 0, 0), bark);
        Prim(PrimitiveType.Sphere, "StaffOrb", armR, new Vector3(0.05f, 0.05f, 0.82f), Vector3.one * 0.2f, Vector3.zero, goldGlow);
        var cape = new GameObject("Cape").transform;
        cape.SetParent(hBody, false);
        cape.localPosition = new Vector3(0, 0.42f, -0.24f);
        Prim(PrimitiveType.Cube, "Cloth", cape, new Vector3(0, -0.42f, -0.02f), new Vector3(0.62f, 0.85f, 0.05f), Vector3.zero, shadow);
        var legL = new GameObject("LegL").transform;
        legL.SetParent(heroGo.transform, false);
        legL.localPosition = new Vector3(-0.17f, 0.6f, 0);
        Prim(PrimitiveType.Capsule, "Leg", legL, new Vector3(0, -0.3f, 0), new Vector3(0.22f, 0.3f, 0.22f), Vector3.zero, shadow);
        Prim(PrimitiveType.Sphere, "Boot", legL, new Vector3(0, -0.55f, 0.06f), new Vector3(0.2f, 0.14f, 0.3f), Vector3.zero, bark);
        var legR = new GameObject("LegR").transform;
        legR.SetParent(heroGo.transform, false);
        legR.localPosition = new Vector3(0.17f, 0.6f, 0);
        Prim(PrimitiveType.Capsule, "Leg", legR, new Vector3(0, -0.3f, 0), new Vector3(0.22f, 0.3f, 0.22f), Vector3.zero, shadow);
        Prim(PrimitiveType.Sphere, "Boot", legR, new Vector3(0, -0.55f, 0.06f), new Vector3(0.2f, 0.14f, 0.3f), Vector3.zero, bark);
        SetLayer(heroGo, UnitLayer);
        heroGo.transform.localScale = Vector3.one * 1.3f;
        var hAgent = heroGo.AddComponent<NavMeshAgent>();
        hAgent.radius = 0.45f;
        hAgent.height = 2f;
        hAgent.speed = 7f;
        hAgent.acceleration = 40f;
        hAgent.angularSpeed = 900f;
        hAgent.stoppingDistance = 0.1f;
        hAgent.autoBraking = true;
        var rb = heroGo.AddComponent<Rigidbody>();
        rb.isKinematic = true;
        var hTrig = heroGo.AddComponent<SphereCollider>();
        hTrig.isTrigger = true;
        hTrig.radius = 0.7f;
        hTrig.center = new Vector3(0, 0.9f, 0);
        var hHealth = heroGo.AddComponent<Health>();
        hHealth.team = Team.Ally;
        hHealth.max = 160f;
        hHealth.radius = 0.45f;
        hHealth.punchTarget = hBody;
        var hero = heroGo.AddComponent<Hero>();
        hero.body = hBody;
        hero.legL = legL;
        hero.legR = legR;
        hero.armL = armL;
        hero.armR = armR;
        hero.crest = crest;
        hero.cape = cape;

        // ---- cameras ----
        var titleCam = GameObject.Find("TitleCam").GetComponent<CinemachineCamera>();
        var gameCamGo = new GameObject("GameCam");
        gameCamGo.transform.rotation = Quaternion.Euler(54f, 0f, 0f);
        gameCamGo.transform.position = hero.transform.position + Quaternion.Euler(54f, 0f, 0f) * new Vector3(0, 0, -21f);
        var gameCam = gameCamGo.AddComponent<CinemachineCamera>();
        gameCam.Follow = heroGo.transform;
        gameCam.Lens.FieldOfView = 38f;
        gameCam.Lens.FarClipPlane = 250f;
        gameCam.Priority = 10;
        var composer = gameCamGo.AddComponent<CinemachinePositionComposer>();
        composer.CameraDistance = 21f;
        composer.Damping = new Vector3(0.5f, 0.5f, 0.5f);
        composer.TargetOffset = new Vector3(0f, 1f, 0f);
        gameCamGo.AddComponent<CinemachineImpulseListener>();

        // ---- effects ----
        var fxGo = new GameObject("Fx");
        var fx = fxGo.AddComponent<Fx>();
        fx.burst = MakeBurst(fxGo.transform, particleMat);
        fx.motes = MakeMotes(fxGo.transform, particleMat);
        var impulse = fxGo.AddComponent<CinemachineImpulseSource>();
        impulse.ImpulseDefinition.ImpulseType = CinemachineImpulseDefinition.ImpulseTypes.Uniform;
        impulse.ImpulseDefinition.ImpulseShape = CinemachineImpulseDefinition.ImpulseShapes.Bump;
        impulse.ImpulseDefinition.ImpulseDuration = 0.25f;
        impulse.DefaultVelocity = new Vector3(0.4f, -1f, 0f);
        fx.impulse = impulse;
        projGo.transform.SetParent(templates, false);
        fx.projectileTemplate = proj;
        var marker = Prim(PrimitiveType.Cylinder, "ClickMarker", fxGo.transform, Vector3.zero, Vector3.one, Vector3.zero, markerMat);
        marker.transform.localScale = new Vector3(1f, 0.01f, 1f);
        marker.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        marker.SetActive(false);
        var markerRoot = new GameObject("ClickMarkerRoot").transform;
        markerRoot.SetParent(fxGo.transform, false);
        marker.transform.SetParent(markerRoot, false);
        marker.transform.localScale = new Vector3(1f, 0.01f, 1f);
        marker.SetActive(true);
        markerRoot.gameObject.SetActive(false);
        fx.clickMarker = markerRoot;

        // ---- game object: loop, audio, HUD, input, cameras, save ----
        var game = new GameObject("Game");
        var loop = game.AddComponent<GameLoop>();
        loop.playerBase = baseCore;
        loop.enemySpawn = spawn;
        loop.minionTemplate = minion;
        loop.hero = hero;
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
        director.mapCenter = new Vector3(-4f, 0f, 0f);
        game.AddComponent<LiveProgress>();

        // ---- NavMesh (baked and saved as an asset) ----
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
        EditorSceneManager.SaveScene(scene);
        AssetDatabase.SaveAssets();

        var tri = NavMesh.CalculateTriangulation();
        bool path = NavMesh.CalculatePath(new Vector3(42.5f, 0, 0), new Vector3(-38f, 0, 0), NavMesh.AllAreas, new NavMeshPath());
        return $"gameplay built; navmesh verts={tri.vertices.Length} spawn->base path={path}";
    }

    static ParticleSystem MakeBurst(Transform parent, Material mat)
    {
        var go = new GameObject("Burst");
        go.transform.SetParent(parent, false);
        var ps = go.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.playOnAwake = false;
        main.duration = 1f;
        main.startSpeed = 0f;
        main.startColor = Palette.Gold;
        main.gravityModifier = 0.7f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 1500;
        var emission = ps.emission;
        emission.rateOverTime = 0f;
        var shape = ps.shape;
        shape.enabled = false;
        var sol = ps.sizeOverLifetime;
        sol.enabled = true;
        sol.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, 1, 1, 0));
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    static ParticleSystem MakeMotes(Transform parent, Material mat)
    {
        var go = new GameObject("Motes");
        go.transform.SetParent(parent, false);
        go.transform.position = new Vector3(0, 3f, 0);
        var ps = go.AddComponent<ParticleSystem>();
        var main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.startLifetime = 9f;
        main.startSpeed = 0.25f;
        main.startSize = 0.14f;
        main.startColor = Palette.WithAlpha(Palette.SunWarm, 0.5f);
        main.maxParticles = 80;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.prewarm = true;
        var emission = ps.emission;
        emission.rateOverTime = 8f;
        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(96f, 3f, 38f);
        var col = ps.colorOverLifetime;
        col.enabled = true;
        var g = new Gradient();
        g.SetKeys(new[] { new GradientColorKey(Palette.SunWarm, 0), new GradientColorKey(Palette.SunWarm, 1) },
                  new[] { new GradientAlphaKey(0, 0), new GradientAlphaKey(0.6f, 0.3f), new GradientAlphaKey(0, 1) });
        col.color = g;
        var r = go.GetComponent<ParticleSystemRenderer>();
        r.sharedMaterial = mat;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return ps;
    }

    static void SetLayer(GameObject go, int layer)
    {
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = layer;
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
                var baseMat = UnityEngine.Rendering.GraphicsSettings.currentRenderPipeline.defaultMaterial;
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
