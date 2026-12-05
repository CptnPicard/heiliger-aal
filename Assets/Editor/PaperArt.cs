using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

// Art bible ("Heiliger Aal", cut-out collage): every unit, building, tree and
// prop is a flat paper cut-out in the manner of a hand-tinted Victorian
// engraving: ink outline, hatching for shade, a pale wash of color and a white
// scissor-cut border, standing upright on a meadow that is itself an engraving.
// Limbs are separate pieces pinned at the joint. Palette: ink #24190F on paper
// #F3EAD3, muted earth tones, team colors blue and red.
//
// Painting happens in "cu" (1/100 of a local unit, origin bottom left); line
// widths and hatch spacing are in texture pixels. Used by AgentScripts/BuildGame.cs.
public class PaperSprite
{
    public Material mat;
    public float w, h;
}

public static class PaperArt
{
    public const string Dir = "Assets/Art/Paper";
    public static readonly Color Ink = Hex("#24190F");
    public static readonly Color PaperColor = Hex("#F3EAD3");
    public static readonly Color TeamBlue = Hex("#3F6FB0");
    public static readonly Color TeamRed = Hex("#B8473B");

    // colors of things
    static readonly Color Skin = Hex("#E6BE9B"), Rosy = Hex("#D9897A"), Tunic = Hex("#A0613A"), Hose = Hex("#5C4A3C");
    static readonly Color Straw = Hex("#D7B862"), Shoe = Hex("#3B2B20"), White = Hex("#F7F2E4"), Wood = Hex("#8A5E3A");
    static readonly Color Timber = Hex("#5A3E2B"), Bark = Hex("#6E5136"), Steel = Hex("#A9AFB3"), Iron = Hex("#4A4D55");
    static readonly Color Brass = Hex("#C9A24B"), GoldC = Hex("#E8B847"), Plaster = Hex("#EADBB6"), Brick = Hex("#A6604A");
    static readonly Color Leaf = Hex("#7A9150"), LeafDark = Hex("#5B7642"), FirGreen = Hex("#4E6B4A"), Grass = Hex("#97AE68");
    static readonly Color Dirt = Hex("#C8B083"), Hair = Hex("#4A3426"), Robe = Hex("#7E5A3C"), Cream = Hex("#EEE3C8");
    static readonly Color Glass = Hex("#A9BDB9"), Shutter = Hex("#5F7E58"), Hay = Hex("#D9BC6A"), Pink = Hex("#E2A3A0");
    static readonly Color StoneBlue = Hex("#A7A9A6"), StoneRed = Hex("#B3A08E"), Dark = Hex("#3A2E26");

    static Mesh quad;
    static Shader lit;
    static readonly Dictionary<string, PaperSprite> cache = new Dictionary<string, PaperSprite>();

    // cards painted per team, collected for the TeamTint of the object being built
    public static readonly List<Renderer> teamCards = new List<Renderer>();
    public static readonly List<Material> allyMats = new List<Material>();
    public static readonly List<Material> enemyMats = new List<Material>();

    public static void Begin()
    {
        cache.Clear();
        lit = Shader.Find("Universal Render Pipeline/Lit");
        Folder("Assets/Art");
        Folder(Dir);
        Folder(Dir + "/Materials");
        const string qp = Dir + "/PaperQuad.asset";
        quad = AssetDatabase.LoadAssetAtPath<Mesh>(qp);
        if (quad == null)
        {
            quad = new Mesh { name = "PaperQuad" };
            quad.vertices = new[] { new Vector3(-0.5f, -0.5f, 0), new Vector3(-0.5f, 0.5f, 0), new Vector3(0.5f, 0.5f, 0), new Vector3(0.5f, -0.5f, 0) };
            quad.uv = new[] { new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0) };
            quad.normals = new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back };
            quad.tangents = new[] { new Vector4(1, 0, 0, -1), new Vector4(1, 0, 0, -1), new Vector4(1, 0, 0, -1), new Vector4(1, 0, 0, -1) };
            quad.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quad.RecalculateBounds();
            AssetDatabase.CreateAsset(quad, qp);
        }
    }

    public static void BeginTeam()
    {
        teamCards.Clear();
        allyMats.Clear();
        enemyMats.Clear();
    }

    public static void ApplyTeam(TeamTint tint)
    {
        tint.cards = teamCards.ToArray();
        tint.allyCards = allyMats.ToArray();
        tint.enemyCards = enemyMats.ToArray();
    }

    static void Folder(string path)
    {
        if (AssetDatabase.IsValidFolder(path)) return;
        int i = path.LastIndexOf('/');
        Folder(path.Substring(0, i));
        AssetDatabase.CreateFolder(path.Substring(0, i), path.Substring(i + 1));
    }

    // ================================================================= assets
    // Pencil: paint everything as a pencil drawing on white paper instead of
    // inked and colored cut-outs (graphite hatching for color, sketchy outlines).
    // The pictures are saved next to the colored ones, as "<name>_Bleistift".
    public static bool Pencil;
    static readonly Color Graphite = Hex("#3B3B40");
    static readonly Color PencilPaper = Hex("#FAF8F2");

    public static PaperSprite Paint(string name, float wCu, float hCu, float pxPerUnit, Action<Sheet> paint, int border = 4)
    {
        if (Pencil) name += "_Bleistift";
        if (cache.TryGetValue(name, out var cached)) return cached;
        var s = new Sheet(wCu, hCu, pxPerUnit / 100f);
        paint(s);
        var tex = s.Finish(border);
        var sp = new PaperSprite { w = wCu / 100f, h = hCu / 100f, mat = SaveCard(name, tex, TextureWrapMode.Clamp) };
        cache[name] = sp;
        return sp;
    }

    // the same picture with blue and with red team parts
    public static (PaperSprite ally, PaperSprite enemy) PaintTeam(string name, float wCu, float hCu, float pxPerUnit, Action<Sheet, Color> paint, int border = 4) =>
        (Paint(name + "_Blue", wCu, hCu, pxPerUnit, s => paint(s, TeamBlue), border),
         Paint(name + "_Red", wCu, hCu, pxPerUnit, s => paint(s, TeamRed), border));

    static Material SaveCard(string name, Color32[] px, TextureWrapMode wrap, int w = 0, int h = 0)
    {
        var tex = SavePng(name, px, wrap, w, h);
        return CardMaterial(name, tex);
    }

    // Sheet.Finish stores its size on the side so SaveCard knows it
    static int lastW, lastH;

    static Texture2D SavePng(string name, Color32[] px, TextureWrapMode wrap, int w = 0, int h = 0)
    {
        if (w == 0) { w = lastW; h = lastH; }
        var t = new Texture2D(w, h, TextureFormat.RGBA32, false);
        t.SetPixels32(px);
        t.Apply();
        string path = $"{Dir}/{name}.png";
        File.WriteAllBytes(path, t.EncodeToPNG());
        UnityEngine.Object.DestroyImmediate(t);
        AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        var imp = (TextureImporter)AssetImporter.GetAtPath(path);
        imp.textureType = TextureImporterType.Default;
        imp.sRGBTexture = true;
        imp.alphaIsTransparency = true;
        imp.mipmapEnabled = true;
        imp.mipMapsPreserveCoverage = wrap == TextureWrapMode.Clamp;
        imp.alphaTestReferenceValue = 0.5f;
        imp.wrapMode = wrap;
        imp.filterMode = FilterMode.Trilinear;
        imp.anisoLevel = 4;
        imp.maxTextureSize = 2048;
        imp.textureCompression = TextureImporterCompression.CompressedHQ;
        imp.SaveAndReimport();
        return AssetDatabase.LoadAssetAtPath<Texture2D>(path);
    }

    static Material CardMaterial(string name, Texture2D tex, bool clip = true)
    {
        string path = $"{Dir}/Materials/{name}.mat";
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (m == null)
        {
            m = new Material(lit);
            AssetDatabase.CreateAsset(m, path);
        }
        m.shader = lit;
        m.SetTexture("_BaseMap", tex);
        m.SetColor("_BaseColor", Color.white);
        m.DisableKeyword("_EMISSION"); // BuildGame lights up the units' and buildings' own
        m.SetColor("_EmissionColor", Color.black);
        m.SetFloat("_Smoothness", 0.04f);
        m.SetFloat("_SpecularHighlights", 0f);
        m.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
        m.SetFloat("_EnvironmentReflections", 0f);
        m.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
        m.SetFloat("_Cull", 0f);
        if (clip)
        {
            m.SetFloat("_AlphaClip", 1f);
            m.SetFloat("_Cutoff", 0.5f);
            m.EnableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.AlphaTest;
        }
        else
        {
            m.SetFloat("_AlphaClip", 0f);
            m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = (int)RenderQueue.Geometry;
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    // ================================================================= cards
    // The picture plane: faces the camera and leans back a little. Children are
    // laid out with x to the right, y up and z away from the camera.
    public static Transform Plane(Transform parent, string name = "Paper")
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        t.rotation = PaperFacing.Facing;
        return t;
    }

    // A card whose picture point `pivot` (0..1) sits at `pos`.
    public static MeshRenderer Card(Transform parent, PaperSprite s, Vector3 pos, Vector2 pivot, float scale = 1f, string name = null)
    {
        var go = new GameObject(name ?? s.mat.name);
        go.transform.SetParent(parent, false);
        float w = s.w * scale, h = s.h * scale;
        go.transform.localPosition = pos + new Vector3((0.5f - pivot.x) * w, (0.5f - pivot.y) * h, 0f);
        go.transform.localScale = new Vector3(w, h, 1f);
        go.AddComponent<MeshFilter>().sharedMesh = quad;
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = s.mat;
        r.shadowCastingMode = ShadowCastingMode.On;
        return r;
    }

    public static MeshRenderer TeamCard(Transform parent, (PaperSprite ally, PaperSprite enemy) s, Vector3 pos, Vector2 pivot, float scale = 1f, string name = null)
    {
        var r = Card(parent, s.ally, pos, pivot, scale, name);
        teamCards.Add(r);
        allyMats.Add(s.ally.mat);
        enemyMats.Add(s.enemy.mat);
        return r;
    }

    // A joint: an empty that the unit scripts turn (about z), holding a card
    // whose picture point `pivot` is the joint.
    public static Transform Joint(Transform parent, string name, Vector3 pos, PaperSprite s, Vector2 pivot, float scale = 1f)
    {
        var j = new GameObject(name).transform;
        j.SetParent(parent, false);
        j.localPosition = pos;
        Card(j, s, Vector3.zero, pivot, scale);
        return j;
    }

    public static Transform TeamJoint(Transform parent, string name, Vector3 pos, (PaperSprite, PaperSprite) s, Vector2 pivot, float scale = 1f)
    {
        var j = new GameObject(name).transform;
        j.SetParent(parent, false);
        j.localPosition = pos;
        TeamCard(j, s, Vector3.zero, pivot, scale);
        return j;
    }

    // A googly eye: the white is painted on the card, the pupil is its own
    // little card that GooglyEyes rolls around (eye = 1 local unit across).
    public static void Eye(Transform parent, Vector3 center, float size, bool red = false)
    {
        var e = new GameObject("GooglyEye").transform;
        e.SetParent(parent, false);
        e.localPosition = center + new Vector3(0, 0, -0.01f);
        e.localScale = Vector3.one * size;
        var pupil = Card(e, red ? RedPupil() : Pupil(), new Vector3(0, -0.2f, -0.4f), new Vector2(0.5f, 0.5f), 0.55f / 0.4f, "Pupil");
        pupil.shadowCastingMode = ShadowCastingMode.Off;
    }

    static PaperSprite Pupil() => Paint("Pupil", 40, 40, 100, s => s.Ink(p => Circ(p, new Vector2(20, 20), 17)), 0);
    static PaperSprite RedPupil() => Paint("PupilRed", 40, 40, 100, s =>
    {
        s.Fill(p => Circ(p, new Vector2(20, 20), 17), Hex("#C0362C"), p => 0.2f, 0, 3.5f, 2f, 3f);
        s.Ink(p => Circ(p, new Vector2(20, 20), 7));
    }, 0);

    // ================================================================= units
    // pixels per local unit for units (their roots are scaled ~1.2)
    const float UnitPx = 150f;

    // Knecht: bare-chested, barefoot, in short trousers held up by a team rope
    public static (PaperSprite, PaperSprite) PeasantBody() => PaintTeam("Knecht", 100, 180, UnitPx, (s, team) =>
    {
        foreach (var x in new[] { 40f, 60f })
        {
            s.Fill(p => Cap(p, new Vector2(x, 54), new Vector2(x + 1, 12), 6), Skin, p => 0.2f + (p.x - x + 6) / 12f * 0.35f, 90f);
            s.Fill(p => Ell(p, new Vector2(x + 5, 7), new Vector2(10, 5)), Skin, p => 0.35f, 0f);
            foreach (var t in new[] { 0f, 3.5f, 7f })
                s.Ink(p => Cap(p, new Vector2(x + 9 + t * 0.4f, 4 + t * 0.6f), new Vector2(x + 11 + t * 0.4f, 4 + t * 0.6f), 0.5f));
        }
        // short trousers with a ragged hem and a patch
        var pants = new[] { new Vector2(28, 84), new Vector2(74, 84), new Vector2(76, 56), new Vector2(68, 50), new Vector2(60, 54), new Vector2(52, 66), new Vector2(46, 54), new Vector2(36, 50), new Vector2(26, 56) };
        var cloth = Color.Lerp(Hex("#8A6A48"), team, 0.55f);
        s.Fill(p => Poly(p, pants), cloth, p => 0.15f + 0.45f * (p.x - 26) / 50f, 60f);
        s.Fill(p => Box(p, new Vector2(64, 68), new Vector2(5, 5)), Straw, p => 0.35f, 45f, 3.5f, 2f, 3f);
        // bare torso: a round belly, a navel, a little chest hair
        var torso = new[] { new Vector2(28, 84), new Vector2(72, 84), new Vector2(76, 104), new Vector2(68, 120), new Vector2(32, 120), new Vector2(26, 104) };
        s.Fill(p => Mathf.Min(Poly(p, torso), Ell(p, new Vector2(53, 96), new Vector2(24, 17))), Skin, p => 0.12f + 0.45f * Mathf.Clamp01((p.x - 26) / 52f), 70f, 4.5f, 2.6f, 6f);
        s.Ink(p => Ell(p, new Vector2(56, 94), new Vector2(1.6f, 2.2f)));
        foreach (var (x, y) in new[] { (46f, 110f), (52f, 112f), (58f, 110f), (50f, 106f), (56f, 105f) })
            s.Ink(p => Cap(p, new Vector2(x, y), new Vector2(x + 1.5f, y + 3), 0.55f));
        s.Fill(p => Box(p, new Vector2(51, 85), new Vector2(25, 2.6f)), team, p => 0.3f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Cap(p, new Vector2(40, 84), new Vector2(37, 74), 1.6f), team, p => 0.3f, 0f, 3f, 1.6f, 1f);
        // the back arm hangs (the front one is its own pinned piece)
        s.Fill(p => Cap(p, new Vector2(31, 114), new Vector2(25, 78), 6.5f), Skin, p => 0.5f, 60f);
        s.Fill(p => Circ(p, new Vector2(24, 73), 6.5f), Skin, p => 0.45f, 40f);
        Head(s, new Vector2(50, 140), 28);
        // a scruffy mop of hair instead of a hat
        foreach (var (x, a) in new[] { (32f, -0.6f), (40f, -0.3f), (48f, 0f), (56f, 0.3f), (64f, 0.55f), (44f, -0.1f), (60f, 0.2f) })
        {
            var root = new Vector2(x, 160 + (1 - Mathf.Abs(a)) * 4);
            var tip = root + new Vector2(a * 10, 12 - Mathf.Abs(a) * 4);
            s.Fill(p => Cap(p, root, tip, 4.5f), Hair, p => 0.55f, 70f, 3.5f, 2f, 2f);
        }
        s.Fill(p => Mathf.Max(Circ(p, new Vector2(50, 140), 29), 156 - p.y), Hair, p => 0.5f, 70f, 3.5f);
    });

    // a big engraved head looking right: eye whites (pupils are cards), nose, moustache
    public static void Head(Sheet s, Vector2 c, float r, bool moustache = true, Color? skin = null)
    {
        s.Fill(p => Circ(p, c, r), skin ?? Skin, p => Mathf.Clamp01((p - c - new Vector2(-0.35f * r, 0.3f * r)).magnitude / r - 0.4f) * 0.85f, 35f, 4f, 2.6f, 6f);
        foreach (var dx in new[] { -0.45f, 0.45f })
            s.Fill(p => Ell(p, c + new Vector2(dx * r, -0.28f * r), new Vector2(0.2f * r, 0.13f * r)), Rosy, p => 0.05f, 0f, 4f, 0f, 2f);
        foreach (var dx in new[] { -0.27f, 0.33f })
        {
            s.Fill(p => Circ(p, c + new Vector2(dx * r, 0.2f * r), 0.27f * r), White, p => 0.05f, 0f, 4f, 2.2f, 3f);
            s.Ink(p => Cap(p, c + new Vector2(dx * r - 0.25f * r, 0.55f * r), c + new Vector2(dx * r + 0.22f * r, 0.5f * r + (dx < 0 ? 0.08f : -0.05f) * r), 0.07f * r));
        }
        s.Fill(p => Ell(p, c + new Vector2(0.28f * r, -0.12f * r), new Vector2(0.26f * r, 0.3f * r)), Hex("#D99A82"), p => Mathf.Clamp01((p - c).magnitude / r) * 0.6f, 35f, 3.5f, 2.4f, 4f);
        if (moustache)
            foreach (var sx in new[] { -1f, 1f })
                s.Fill(p => Ell(p, c + new Vector2(0.22f * r + sx * 0.26f * r, -0.44f * r), new Vector2(0.3f * r, 0.1f * r)), Hair, p => 0.6f, sx * 20f, 3f, 2f);
        s.Ink(p => Cap(p, c + new Vector2(0.05f * r, -0.62f * r), c + new Vector2(0.38f * r, -0.6f * r), 0.035f * r + 0.6f));
    }

    public static PaperSprite PeasantArm() => Paint("KnechtArm", 90, 62, UnitPx, s =>
    {
        s.Fill(p => Cap(p, new Vector2(15, 54), new Vector2(15, 22), 6.5f), Skin, p => 0.2f + (p.x - 8) / 14f * 0.35f, 60f);
        s.Fill(p => Cap(p, new Vector2(10, 17), new Vector2(76, 17), 2.6f), Wood, p => 0.35f, 0f, 3.5f, 2f, 2f);
        var head = new[] { new Vector2(66, 17), new Vector2(84, 14), new Vector2(88, 40), new Vector2(70, 34) };
        s.Fill(p => Poly(p, head), Steel, p => 0.2f + (p.y - 14) / 26f * 0.4f, -30f);
        s.Fill(p => Circ(p, new Vector2(15, 18), 7), Skin, p => Mathf.Clamp01((p - new Vector2(12, 21)).magnitude / 7f) * 0.6f, 40f);
        Pin(s, new Vector2(15, 54));
    });

    // the brass split pin at a joint
    static void Pin(Sheet s, Vector2 c)
    {
        s.Fill(p => Circ(p, c, 3.4f), Brass, p => Mathf.Clamp01((p - c + new Vector2(1, -1)).magnitude / 3.4f) * 0.5f, 45f, 3f, 1.6f, 2f);
    }

    public static PaperSprite GoldSack() => Paint("GoldSack", 44, 46, UnitPx, s =>
    {
        s.Fill(p => Ell(p, new Vector2(22, 19), new Vector2(18, 17)), Hay, p => Mathf.Clamp01((p - new Vector2(16, 24)).magnitude / 20f) * 0.8f, 70f);
        s.Fill(p => Box(p, new Vector2(22, 36), new Vector2(7, 4)), Hay, p => 0.4f, 70f);
        s.Fill(p => Ell(p, new Vector2(22, 42), new Vector2(9, 4)), GoldC, p => 0.15f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Circ(p, new Vector2(21, 18), 6), GoldC, p => 0.2f, 0f, 3.5f, 1.8f, 2f);
    });

    public static PaperSprite Log() => Paint("Log", 70, 22, UnitPx, s =>
    {
        s.Fill(p => Cap(p, new Vector2(10, 11), new Vector2(60, 11), 8), Bark, p => 0.3f + (16 - p.y) / 16f * 0.4f, 90f);
        s.Fill(p => Ell(p, new Vector2(61, 11), new Vector2(5, 8)), Hay, p => 0.1f, 0f, 3.5f, 2f, 2f);
        s.InkWhere(p => Ell(p, new Vector2(61, 11), new Vector2(3, 5)), p => Mathf.Abs(Ell(p, new Vector2(61, 11), new Vector2(3, 5))) < 0.6f ? 1f : 0f);
    });

    public static (PaperSprite, PaperSprite) RabbitBody() => PaintTeam("Hase", 100, 82, UnitPx, (s, team) =>
    {
        s.Fill(p => Circ(p, new Vector2(10, 36), 8), White, p => 0.2f, 30f);
        s.Fill(p => Ell(p, new Vector2(40, 32), new Vector2(31, 27)), White, p => Mathf.Clamp01((p - new Vector2(32, 46)).magnitude / 36f) * 0.7f, 40f);
        s.Fill(p => Ell(p, new Vector2(62, 8), new Vector2(15, 6)), White, p => 0.35f, 0f);
        s.Fill(p => Ell(p, new Vector2(30, 7), new Vector2(13, 6)), White, p => 0.45f, 0f);
        s.Fill(p => Ell(p, new Vector2(60, 37), new Vector2(13, 5)), team, p => 0.3f, 0f, 3.5f, 2.2f, 3f);
        s.Fill(p => Circ(p, new Vector2(70, 52), 21), White, p => Mathf.Clamp01((p - new Vector2(64, 62)).magnitude / 24f) * 0.6f, 35f);
        s.Fill(p => Ell(p, new Vector2(80, 44), new Vector2(12, 8)), White, p => 0.25f, 35f);
        // red, slightly mad eye whites (the pupils are cards)
        s.Fill(p => Circ(p, new Vector2(72, 58), 7.5f), Hex("#F2D9CF"), p => 0.05f, 0f, 4f, 2.2f, 3f);
        s.Fill(p => Circ(p, new Vector2(86, 57), 6f), Hex("#F2D9CF"), p => 0.05f, 0f, 4f, 2.2f, 3f);
        s.Fill(p => Ell(p, new Vector2(92, 47), new Vector2(4, 3.5f)), Pink, p => 0.2f, 0f, 3.5f, 2f, 2f);
        foreach (var x in new[] { 83f, 89f })
            s.Fill(p => Box(p, new Vector2(x, 35), new Vector2(2.6f, 4.5f)), White, p => 0.05f, 0f, 4f, 1.8f, 1f);
        s.Ink(p => Cap(p, new Vector2(80, 40), new Vector2(92, 41), 0.9f));
    });

    public static PaperSprite RabbitEar() => Paint("HaseOhr", 20, 50, UnitPx, s =>
    {
        s.Fill(p => Ell(p, new Vector2(10, 26), new Vector2(8, 23)), White, p => 0.15f, 40f);
        s.Fill(p => Ell(p, new Vector2(10.5f, 27), new Vector2(4, 16)), Pink, p => 0.25f, 40f, 3.5f, 0f, 3f);
    });

    public static (PaperSprite, PaperSprite) KnightTorso() => PaintTeam("Ritter", 100, 112, UnitPx, (s, team) =>
    {
        var armor = Hex("#4B4F58");
        var torso = new[] { new Vector2(26, 2), new Vector2(76, 2), new Vector2(82, 62), new Vector2(20, 62) };
        s.Fill(p => Poly(p, torso), armor, p => 0.35f + 0.4f * (p.x - 20) / 62f, 70f, 4f);
        s.InkWhere(p => Poly(p, torso) + 3, p => Mathf.Abs(Frac((p.y - 2) / 12f) - 0.5f) > 0.46f ? 0.8f : 0f);
        s.Fill(p => Box(p, new Vector2(51, 8), new Vector2(27, 4.5f)), team, p => 0.3f, 0f, 3.5f, 2.2f, 3f);
        s.Fill(p => Box(p, new Vector2(51, 8), new Vector2(4, 4)), Brass, p => 0.2f, 0f, 3f, 1.8f, 2f);
        foreach (var x in new[] { 22f, 80f })
            s.Fill(p => Ell(p, new Vector2(x, 60), new Vector2(14, 11)), armor, p => Mathf.Clamp01((p - new Vector2(x - 4, 64)).magnitude / 14f) * 0.7f, 30f);
        // bucket helm with a visor slit full of eyes
        var helm = new[] { new Vector2(30, 62), new Vector2(72, 62), new Vector2(74, 98), new Vector2(51, 108), new Vector2(28, 98) };
        s.Fill(p => Poly(p, helm), Hex("#5A5F69"), p => 0.2f + 0.5f * (p.x - 28) / 46f, 80f, 4f);
        s.Fill(p => Box(p, new Vector2(53, 84), new Vector2(18, 7)), Ink, p => 0.6f, 0f, 3f, 2f, 1f);
        foreach (var x in new[] { 45f, 62f })
            s.Fill(p => Circ(p, new Vector2(x, 84), 6.5f), White, p => 0.05f, 0f, 4f, 2f, 2f);
        for (int i = 0; i < 4; i++)
        {
            float y = 70 - i * 2.2f;
            float yy = y;
            s.Ink(p => Circ(p, new Vector2(60, yy), 1.2f));
        }
        s.Fill(p => Box(p, new Vector2(51, 104), new Vector2(3, 6)), Brass, p => 0.2f, 0f, 3f, 1.6f, 1f);
    });

    public static (PaperSprite, PaperSprite) KnightPlume() => PaintTeam("RitterFeder", 40, 34, UnitPx, (s, team) =>
        s.Fill(p => Mathf.Min(Ell(p, new Vector2(18, 16), new Vector2(15, 9)), Cap(p, new Vector2(6, 16), new Vector2(34, 28), 5)), team, p => 0.2f + (p.x - 4) / 34f * 0.4f, 120f, 3.5f));

    public static PaperSprite KnightLeg() => Paint("RitterBein", 34, 62, UnitPx, s =>
    {
        var armor = Hex("#4B4F58");
        s.Fill(p => Cap(p, new Vector2(14, 56), new Vector2(14, 14), 8), armor, p => 0.3f + (p.x - 6) / 16f * 0.45f, 90f, 4f);
        s.Fill(p => Circ(p, new Vector2(14, 34), 7), Hex("#5A5F69"), p => 0.3f, 45f);
        s.Fill(p => Ell(p, new Vector2(20, 7), new Vector2(13, 6.5f)), Shoe, p => 0.6f, 0f);
        Pin(s, new Vector2(14, 56));
    });

    public static (PaperSprite, PaperSprite) KnightShieldArm() => PaintTeam("RitterSchild", 64, 76, UnitPx, (s, team) =>
    {
        s.Fill(p => Cap(p, new Vector2(20, 68), new Vector2(22, 34), 7.5f), Hex("#4B4F58"), p => 0.45f, 80f, 4f);
        var shield = new[] { new Vector2(8, 58), new Vector2(56, 58), new Vector2(54, 30), new Vector2(32, 4), new Vector2(10, 30) };
        s.Fill(p => Poly(p, shield), team, p => 0.15f + 0.45f * (p.x - 8) / 48f, 60f);
        s.Fill(p => Box(p, new Vector2(32, 34), new Vector2(3.5f, 20)), GoldC, p => 0.2f, 0f, 3.5f, 1.8f, 2f);
        s.Fill(p => Box(p, new Vector2(32, 44), new Vector2(15, 3.5f)), GoldC, p => 0.2f, 0f, 3.5f, 1.8f, 2f);
        Pin(s, new Vector2(20, 68));
    });

    public static PaperSprite KnightSwordArm() => Paint("RitterSchwert", 120, 64, UnitPx, s =>
    {
        s.Fill(p => Cap(p, new Vector2(14, 56), new Vector2(14, 22), 7.5f), Hex("#4B4F58"), p => 0.3f + (p.x - 6) / 16f * 0.4f, 80f, 4f);
        var blade = new[] { new Vector2(26, 18), new Vector2(104, 18), new Vector2(116, 21.5f), new Vector2(104, 25), new Vector2(26, 25) };
        s.Fill(p => Poly(p, blade), Steel, p => 0.15f + (25 - p.y) / 7f * 0.4f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Box(p, new Vector2(24, 21.5f), new Vector2(2.6f, 11)), Brass, p => 0.2f, 90f, 3f, 1.8f, 2f);
        s.Fill(p => Circ(p, new Vector2(15, 21), 7), Hex("#5A5F69"), p => 0.4f, 40f);
        Pin(s, new Vector2(14, 56));
    });

    public static (PaperSprite, PaperSprite) RiderBody() => PaintTeam("Reiter", 100, 180, UnitPx, (s, team) =>
    {
        foreach (var x in new[] { 40f, 60f })
        {
            s.Fill(p => Box(p, new Vector2(x, 30), new Vector2(6, 22)), Hose, p => 0.5f, 90f);
            s.Fill(p => Ell(p, new Vector2(x + 5, 7), new Vector2(11, 6)), Shoe, p => 0.55f, 0f);
        }
        var mail = new[] { new Vector2(24, 46), new Vector2(78, 46), new Vector2(72, 118), new Vector2(30, 118) };
        s.Fill(p => Poly(p, mail), Steel, p => 0.25f + 0.4f * (p.x - 24) / 54f, 30f, 3.5f);
        s.InkWhere(p => Poly(p, mail), p => Frac(p.x / 4f + Frac(p.y / 8f) * 0.5f) < 0.12f && Frac(p.y / 4f) < 0.5f ? 0.6f : 0f);
        var tabard = new[] { new Vector2(34, 50), new Vector2(68, 50), new Vector2(65, 114), new Vector2(37, 114) };
        s.Fill(p => Poly(p, tabard), team, p => 0.12f + 0.4f * (p.x - 34) / 34f, 60f);
        s.Fill(p => Box(p, new Vector2(51, 76), new Vector2(18, 3)), Bark, p => 0.4f, 0f, 3.5f, 2f, 2f);
        Head(s, new Vector2(52, 140), 24, false);
        s.Fill(p => Mathf.Max(Ell(p, new Vector2(56, 124), new Vector2(18, 14)), p.y - 128), Hair, p => 0.55f, 75f, 3.5f);
        s.Fill(p => Mathf.Max(Ell(p, new Vector2(52, 158), new Vector2(25, 15)), 154 - p.y), Steel, p => 0.15f + (p.x - 27) / 50f * 0.45f, 80f);
        s.Fill(p => Box(p, new Vector2(52, 155), new Vector2(28, 3)), Steel, p => 0.35f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Ell(p, new Vector2(42, 172), new Vector2(12, 6)), team, p => 0.2f, 120f, 3.5f, 2f, 2f);
        // both hands clap coconut halves in front of the chest
        foreach (var (x, a) in new[] { (64f, 1f), (80f, -1f) })
        {
            s.Fill(p => Cap(p, new Vector2(a > 0 ? 34 : 70, 108), new Vector2(x, 96), 6.5f), Steel, p => 0.4f, 45f);
            s.Fill(p => Mathf.Max(Circ(p, new Vector2(x + a * 2, 96), 8), a * (x - p.x) - 1), Hex("#6B4A32"), p => 0.5f, 45f);
        }
    });

    public static PaperSprite HorseHead() => Paint("Steckenpferd", 110, 80, UnitPx, s =>
    {
        s.Fill(p => Cap(p, new Vector2(4, 6), new Vector2(66, 42), 3), Wood, p => 0.35f, 0f, 3.5f, 2f, 2f);
        var head = new[] { new Vector2(58, 40), new Vector2(76, 76), new Vector2(92, 72), new Vector2(106, 44), new Vector2(96, 38), new Vector2(84, 52), new Vector2(70, 36) };
        s.Fill(p => Poly(p, head), Bark, p => 0.25f + (p.x - 58) / 48f * 0.4f, 60f, 4f);
        s.Fill(p => Cap(p, new Vector2(62, 46), new Vector2(76, 76), 4.5f), Dark, p => 0.6f, 120f, 3f);
        s.Fill(p => Circ(p, new Vector2(86, 62), 6), White, p => 0.05f, 0f, 4f, 2f, 2f);
        for (int i = 0; i < 3; i++)
        {
            float x = 98 + i * 2.6f;
            s.Fill(p => Box(p, new Vector2(x, 42), new Vector2(1.1f, 2.5f)), White, p => 0f, 0f, 4f, 1f, 1f);
        }
        s.Fill(p => Cap(p, new Vector2(78, 50), new Vector2(98, 48), 1.6f), Brick, p => 0.3f, 0f, 3f, 1.4f, 1f);
    });

    public static (PaperSprite, PaperSprite) MonkBody() => PaintTeam("Moench", 92, 160, UnitPx, (s, team) =>
    {
        var robe = new[] { new Vector2(10, 2), new Vector2(82, 2), new Vector2(66, 112), new Vector2(26, 112) };
        s.Fill(p => Poly(p, robe), Robe, p => 0.15f + 0.45f * (p.x - 10) / 72f, 70f);
        s.InkWhere(p => Poly(p, robe) + 3, p => Mathf.Abs(Frac((p.x - (p.y * 0.15f)) / 14f) - 0.5f) > 0.47f && p.y < 80 ? 0.8f : 0f);
        s.Fill(p => Box(p, new Vector2(46, 74), new Vector2(26, 3)), team, p => 0.3f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Cap(p, new Vector2(56, 74), new Vector2(60, 50), 2.2f), team, p => 0.3f, 0f, 3.5f, 1.8f, 1f);
        // book in the back hand
        s.Fill(p => Box(p, new Vector2(24, 86), new Vector2(11, 13)), Bark, p => 0.45f, 30f);
        s.Fill(p => Box(p, new Vector2(24, 86), new Vector2(1.5f, 7)), GoldC, p => 0.1f, 0f, 3f, 1.4f, 1f);
        s.Fill(p => Box(p, new Vector2(24, 89), new Vector2(5, 1.5f)), GoldC, p => 0.1f, 0f, 3f, 1.4f, 1f);
        s.Fill(p => Ell(p, new Vector2(46, 132), new Vector2(26, 28)), Robe, p => Mathf.Clamp01((p - new Vector2(36, 146)).magnitude / 32f) * 0.8f, 70f);
        s.Fill(p => Ell(p, new Vector2(52, 128), new Vector2(17, 19)), Skin, p => Mathf.Clamp01((p - new Vector2(46, 136)).magnitude / 20f) * 0.6f, 35f);
        foreach (var x in new[] { 46f, 60f })
            s.Fill(p => Circ(p, new Vector2(x, 132), 5.5f), White, p => 0.05f, 0f, 4f, 2f, 2f);
        s.Fill(p => Ell(p, new Vector2(60, 122), new Vector2(6, 7)), Hex("#D99A82"), p => 0.3f, 35f, 3.5f, 2f, 2f);
        s.Ink(p => Cap(p, new Vector2(48, 113), new Vector2(60, 114), 1f));
        s.Fill(p => Cap(p, new Vector2(30, 150), new Vector2(18, 128), 7), Robe, p => 0.6f, 70f);
    });

    public static PaperSprite MonkArm() => Paint("MoenchArm", 34, 62, UnitPx, s =>
    {
        s.Fill(p => Cap(p, new Vector2(17, 54), new Vector2(17, 18), 8), Robe, p => 0.25f + (p.x - 9) / 16f * 0.4f, 70f);
        s.Fill(p => Circ(p, new Vector2(17, 12), 6.5f), Skin, p => 0.3f, 40f);
        Pin(s, new Vector2(17, 54));
    });

    public static PaperSprite Grenade() => Paint("Granate", 36, 44, UnitPx, s =>
    {
        s.Fill(p => Circ(p, new Vector2(18, 16), 14), GoldC, p => Mathf.Clamp01((p - new Vector2(13, 21)).magnitude / 15f) * 0.75f, 40f);
        s.Fill(p => Box(p, new Vector2(18, 16), new Vector2(14, 2)), Brass, p => 0.4f, 0f, 3f, 1.6f, 1f);
        s.Fill(p => Box(p, new Vector2(18, 35), new Vector2(2.2f, 7)), GoldC, p => 0.2f, 0f, 3f, 1.8f, 1f);
        s.Fill(p => Box(p, new Vector2(18, 37), new Vector2(6, 2.2f)), GoldC, p => 0.2f, 0f, 3f, 1.8f, 1f);
    });

    public static (PaperSprite, PaperSprite) ProphetBody() => PaintTeam("Prophet", 92, 170, UnitPx, (s, team) =>
    {
        var robe = new[] { new Vector2(12, 2), new Vector2(80, 2), new Vector2(64, 120), new Vector2(28, 120) };
        s.Fill(p => Poly(p, robe), Cream, p => 0.08f + 0.4f * (p.x - 12) / 68f, 75f);
        s.InkWhere(p => Poly(p, robe) + 3, p => Mathf.Abs(Frac((p.x + p.y * 0.12f) / 12f) - 0.5f) > 0.47f && p.y < 90 ? 0.7f : 0f);
        s.Fill(p => Box(p, new Vector2(46, 84), new Vector2(23, 3.5f)), team, p => 0.3f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Box(p, new Vector2(56, 60), new Vector2(4, 24)), team, p => 0.3f, 90f, 3.5f, 2f, 2f);
        Head(s, new Vector2(46, 140), 22, false);
        s.Fill(p => Mathf.Max(Circ(p, new Vector2(44, 146), 25), -Circ(p, new Vector2(48, 139), 20)), White, p => 0.2f, 60f, 4f);
        var beard = new[] { new Vector2(30, 130), new Vector2(66, 130), new Vector2(54, 94), new Vector2(46, 86), new Vector2(38, 96) };
        s.Fill(p => Poly(p, beard), White, p => 0.15f + (p.x - 30) / 36f * 0.3f, 100f, 4f);
        s.InkWhere(p => Poly(p, beard) + 2, p => Mathf.Abs(Frac((p.x - (130 - p.y) * 0.2f) / 6f) - 0.5f) > 0.43f ? 0.7f : 0f);
    });

    public static PaperSprite ProphetArm(bool staff) => Paint(staff ? "ProphetArmStab" : "ProphetArm", staff ? 44 : 30, staff ? 160 : 62, UnitPx, s =>
    {
        float x = staff ? 14 : 15, top = staff ? 114 : 54;
        if (staff) s.Fill(p => Mathf.Min(Cap(p, new Vector2(30, 2), new Vector2(30, 146), 2.8f), Mathf.Max(Circ(p, new Vector2(36, 146), 8), -Circ(p, new Vector2(36, 146), 4))), Wood, p => 0.35f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Cap(p, new Vector2(x, top), new Vector2(x + 2, top - 34), 7.5f), Cream, p => 0.2f + (p.x - x + 7) / 16f * 0.35f, 75f);
        s.Fill(p => Circ(p, new Vector2(staff ? 26 : 17, top - 40), 6.5f), Skin, p => 0.3f, 40f);
        Pin(s, new Vector2(x, top));
    });

    public static (PaperSprite, PaperSprite) TeamRing() => PaintTeam("Teamring", 100, 100, 160f, (s, team) =>
        s.Fill(p => Mathf.Abs(Circ(p, new Vector2(50, 50), 44)) - 3.2f, team, p => 0.1f, 0f, 3.5f, 1.6f, 1f), 0);

    public static PaperSprite Halo() => Paint("Heiligenschein", 70, 30, UnitPx, s =>
        s.Fill(p => Mathf.Abs(Ell(p, new Vector2(35, 15), new Vector2(30, 11))) - 3.5f, GoldC, p => 0.1f, 0f, 3.5f, 2f, 2f));

    public static (PaperSprite, PaperSprite) CatapultFrame() => PaintTeam("Katapult", 210, 130, UnitPx, (s, team) =>
    {
        s.Fill(p => Box(p, new Vector2(102, 34), new Vector2(92, 7)), Wood, p => 0.3f + (41 - p.y) / 14f * 0.3f, 0f);
        s.InkWhere(p => Box(p, new Vector2(102, 34), new Vector2(92, 7)), p => Mathf.Abs(Mathf.Sin(p.x * 0.3f + Mathf.Sin(p.y * 0.4f))) > 0.96f ? 0.6f : 0f);
        s.Fill(p => Cap(p, new Vector2(84, 38), new Vector2(110, 102), 5), Wood, p => 0.4f, 80f);
        s.Fill(p => Cap(p, new Vector2(140, 38), new Vector2(112, 102), 5), Wood, p => 0.5f, 80f);
        s.Fill(p => Box(p, new Vector2(112, 100), new Vector2(10, 4)), Iron, p => 0.5f, 0f);
        s.Fill(p => Box(p, new Vector2(150, 92), new Vector2(18, 4)), Wood, p => 0.35f, 0f);
        s.Fill(p => Cap(p, new Vector2(140, 92), new Vector2(160, 40), 4), Wood, p => 0.45f, 80f);
        // face plank with eyes, the front is to the right
        s.Fill(p => Box(p, new Vector2(190, 62), new Vector2(15, 22)), Hex("#9B6E45"), p => 0.2f + (p.x - 175) / 30f * 0.3f, 90f);
        s.Fill(p => Circ(p, new Vector2(184, 70), 8), White, p => 0.05f, 0f, 4f, 2f, 2f);
        s.Fill(p => Circ(p, new Vector2(198, 70), 7), White, p => 0.05f, 0f, 4f, 2f, 2f);
        s.Ink(p => Cap(p, new Vector2(182, 52), new Vector2(200, 50), 1.2f));
        s.Fill(p => Box(p, new Vector2(190, 32), new Vector2(15, 3)), team, p => 0.3f, 0f, 3.5f, 2f, 2f);
        // pole with a team flag at the back
        s.Fill(p => Cap(p, new Vector2(22, 40), new Vector2(22, 122), 2.2f), Wood, p => 0.4f, 0f, 3f, 1.8f, 1f);
        var flag = new[] { new Vector2(24, 122), new Vector2(54, 114), new Vector2(24, 104) };
        s.Fill(p => Poly(p, flag), team, p => 0.2f, 60f);
    });

    public static PaperSprite CatapultArm() => Paint("KatapultArm", 140, 40, UnitPx, s =>
    {
        s.Fill(p => Cap(p, new Vector2(24, 20), new Vector2(130, 20), 4.5f), Wood, p => 0.3f + (25 - p.y) / 10f * 0.3f, 0f);
        s.Fill(p => Mathf.Max(Circ(p, new Vector2(20, 26), 15), -Circ(p, new Vector2(20, 34), 12)), Bark, p => 0.5f, 60f);
        Pin(s, new Vector2(128, 20));
    });

    public static PaperSprite Boulder() => Paint("Felsbrocken", 40, 34, UnitPx, s =>
        s.Fill(p => Poly(p, new[] { new Vector2(4, 12), new Vector2(14, 3), new Vector2(30, 4), new Vector2(37, 16), new Vector2(30, 30), new Vector2(12, 30) }), StoneBlue,
            p => Mathf.Clamp01((p - new Vector2(14, 24)).magnitude / 26f) * 0.8f, 50f, 3.5f));

    public static PaperSprite Wheel() => Paint("Rad", 64, 64, UnitPx, s =>
    {
        var c = new Vector2(32, 32);
        s.Fill(p => Mathf.Abs(Circ(p, c, 25)) - 4.5f, Wood, p => 0.4f, 0f, 3.5f);
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI / 4f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * 22f;
            s.Fill(p => Cap(p, c - d, c + d, 2.6f), Wood, p => 0.45f, 0f, 3.5f, 2f, 1f);
        }
        s.Fill(p => Circ(p, c, 6), Iron, p => 0.4f, 0f, 3.5f, 2f, 2f);
    });

    public static PaperSprite Cow() => Paint("Kuh", 130, 90, UnitPx, s =>
    {
        foreach (var x in new[] { 30f, 46f, 84f, 98f })
            s.Fill(p => Box(p, new Vector2(x, 16), new Vector2(5, 14)), White, p => 0.4f, 90f);
        s.Fill(p => Ell(p, new Vector2(64, 46), new Vector2(46, 22)), White, p => Mathf.Clamp01((p - new Vector2(56, 60)).magnitude / 50f) * 0.6f, 30f);
        foreach (var (c, r) in new[] { (new Vector2(50, 50), 12f), (new Vector2(80, 40), 9f), (new Vector2(36, 38), 7f) })
            s.Fill(p => Ell(p, c, new Vector2(r * 1.3f, r)), Dark, p => 0.5f, 30f, 3.5f, 0f, 2f);
        s.Fill(p => Ell(p, new Vector2(110, 58), new Vector2(16, 14)), White, p => 0.3f, 30f);
        s.Fill(p => Ell(p, new Vector2(122, 52), new Vector2(8, 7)), Pink, p => 0.25f, 0f);
        s.Fill(p => Circ(p, new Vector2(108, 64), 5), White, p => 0f, 0f, 4f, 2f, 2f);
        s.Ink(p => Circ(p, new Vector2(110, 63), 2.2f));
        s.Fill(p => Cap(p, new Vector2(100, 70), new Vector2(96, 82), 2.2f), Hay, p => 0.2f, 0f, 3f, 1.6f, 1f);
        s.Fill(p => Cap(p, new Vector2(16, 52), new Vector2(8, 30), 1.8f), White, p => 0.4f, 0f, 3f, 1.6f, 1f);
    });

    // ================================================================= buildings
    const float HousePx = 92f;

    static void Roof(Sheet s, Vector2[] poly, Color c, float tileW = 30, float rowH = 22)
    {
        float y0 = Mathf.Min(poly[0].y, poly[1].y);
        s.Fill(p => Poly(p, poly), c, p => 0.15f + 0.4f * Mathf.InverseLerp(poly[0].x, poly[1].x, p.x), 70f, 4.5f);
        s.InkWhere(p => Poly(p, poly) + 3, p => Tiles(p, y0, rowH, tileW));
    }

    public static (PaperSprite, PaperSprite) Holzhuette() => PaintTeam("Holzhuette", 440, 360, HousePx, (s, team) =>
    {
        // log walls
        for (int i = 0; i < 6; i++)
        {
            float y = 30 + i * 26;
            s.Fill(p => Cap(p, new Vector2(70, y), new Vector2(330, y), 13), i % 2 == 0 ? Wood : Bark, p => 0.25f + Mathf.Clamp01((y + 6 - p.y) / 26f) * 0.4f, 0f, 4f, 2.6f, 4f);
            s.Fill(p => Ell(p, new Vector2(66, y), new Vector2(9, 12)), Hay, p => 0.1f, 0f, 4f, 2f, 2f);
            s.Fill(p => Ell(p, new Vector2(334, y), new Vector2(9, 12)), Hay, p => 0.25f, 0f, 4f, 2f, 2f);
        }
        s.Fill(p => Box(p, new Vector2(225, 70), new Vector2(30, 52)), Dark, p => 0.55f, 85f);
        s.Fill(p => Box(p, new Vector2(140, 104), new Vector2(26, 22)), Glass, p => 0.2f, -45f, 4f);
        s.InkWhere(p => Box(p, new Vector2(140, 104), new Vector2(26, 22)), p => Mathf.Abs(p.x - 140) < 1.5f || Mathf.Abs(p.y - 104) < 1.5f ? 1f : 0f);
        // stone chimney, then the team roof
        s.Fill(p => Box(p, new Vector2(290, 250), new Vector2(18, 50)), StoneBlue, p => 0.25f + (p.x - 272) / 36f * 0.35f, 30f);
        s.InkWhere(p => Box(p, new Vector2(290, 250), new Vector2(18, 50)), p => Bricks(p, 14, 20));
        Roof(s, new[] { new Vector2(40, 180), new Vector2(360, 180), new Vector2(290, 280), new Vector2(110, 280) }, team);
        // log pile and chopping block
        for (int i = 0; i < 6; i++)
        {
            int row = i < 3 ? 0 : i < 5 ? 1 : 2;
            float cx = 372 + (row == 0 ? (i - 1) * 22 : row == 1 ? (i - 3.5f) * 22 : 0), cy = 14 + row * 20;
            s.Fill(p => Circ(p, new Vector2(cx, cy), 11), Hay, p => 0.15f, 0f, 4f, 2.4f, 3f);
            s.InkWhere(p => Circ(p, new Vector2(cx, cy), 9), p => Mathf.Abs(Circ(p, new Vector2(cx, cy), 5)) < 0.8f ? 1f : 0f);
        }
        s.Fill(p => Box(p, new Vector2(30, 18), new Vector2(18, 16)), Bark, p => 0.45f, 90f);
        s.Fill(p => Cap(p, new Vector2(24, 34), new Vector2(46, 70), 2.4f), Wood, p => 0.3f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Poly(p, new[] { new Vector2(38, 70), new Vector2(54, 74), new Vector2(50, 58), new Vector2(42, 56) }), Steel, p => 0.3f, -30f);
        // pennant
        s.Fill(p => Cap(p, new Vector2(84, 180), new Vector2(84, 330), 2.6f), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Poly(p, new[] { new Vector2(86, 330), new Vector2(136, 316), new Vector2(86, 302) }), team, p => 0.2f, 60f);
    });

    public static (PaperSprite, PaperSprite) Goldmine() => PaintTeam("Goldmine", 480, 330, HousePx, (s, team) =>
    {
        Func<Vector2, float> hill = p => Mathf.Min(Ell(p, new Vector2(240, 40), new Vector2(220, 190)), Ell(p, new Vector2(110, 30), new Vector2(110, 140)));
        s.Fill(p => Mathf.Max(hill(p), -p.y), StoneBlue, p => Mathf.Clamp01((p - new Vector2(190, 210)).magnitude / 260f) * 0.75f + Noise(p * 0.03f) * 0.15f, 40f, 4.5f, 2.8f, 10f);
        s.InkWhere(p => hill(p) + 6, p => Cracks(p));
        foreach (var c in new[] { new Vector2(120, 140), new Vector2(330, 160), new Vector2(240, 200), new Vector2(90, 70), new Vector2(380, 80) })
            s.Fill(p => Poly(p, new[] { c + new Vector2(-8, -10), c + new Vector2(8, -10), c + new Vector2(11, 6), c + new Vector2(0, 16), c + new Vector2(-10, 5) }), GoldC, p => 0.15f, 30f, 3.5f, 2.2f, 2f);
        // timbered entrance
        s.Fill(p => Box(p, new Vector2(240, 60), new Vector2(46, 60)), Ink, p => 0.6f, 0f, 3f, 2f, 1f);
        foreach (var x in new[] { 190f, 290f })
            s.Fill(p => Box(p, new Vector2(x, 64), new Vector2(9, 64)), Wood, p => 0.4f, 90f);
        s.Fill(p => Box(p, new Vector2(240, 132), new Vector2(64, 10)), Wood, p => 0.35f, 0f);
        s.Fill(p => Box(p, new Vector2(240, 160), new Vector2(46, 15)), team, p => 0.2f, 0f);
        s.Fill(p => Circ(p, new Vector2(240, 160), 9), GoldC, p => 0.1f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Circ(p, new Vector2(300, 110), 7), GoldC, p => 0.05f, 0f, 3.5f, 2f, 2f);
        // rails and a cart full of gold
        foreach (var y in new[] { 6f, 14f })
            s.Fill(p => Box(p, new Vector2(330, y), new Vector2(110, 1.8f)), Iron, p => 0.4f, 0f, 3f, 1.6f, 1f);
        s.Fill(p => Box(p, new Vector2(360, 46), new Vector2(40, 22)), Wood, p => 0.3f + (p.x - 320) / 80f * 0.3f, 80f);
        foreach (var x in new[] { 334f, 386f })
            s.Fill(p => Circ(p, new Vector2(x, 20), 12), Iron, p => 0.4f, 0f, 3.5f, 2.4f, 2f);
        foreach (var (x, y) in new[] { (338f, 72f), (356f, 76f), (374f, 72f), (390f, 70f), (364f, 86f), (346f, 84f) })
            s.Fill(p => Circ(p, new Vector2(x, y), 10), GoldC, p => Mathf.Clamp01((p - new Vector2(x - 3, y + 3)).magnitude / 10f) * 0.6f, 40f, 3.5f, 2.2f, 2f);
        // a pick leaning on the hill
        s.Fill(p => Cap(p, new Vector2(110, 4), new Vector2(140, 90), 3), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Mathf.Max(Circ(p, new Vector2(140, 74), 30), -Circ(p, new Vector2(140, 64), 26), p.y - 104), Steel, p => 0.3f, -20f);
    });

    public static (PaperSprite, PaperSprite) Hasenbau() => PaintTeam("Hasenbau", 480, 320, HousePx, (s, team) =>
    {
        Func<Vector2, float> mound = p => Mathf.Min(Ell(p, new Vector2(240, 10), new Vector2(200, 170)), Ell(p, new Vector2(150, 10), new Vector2(110, 130)));
        s.Fill(p => Mathf.Max(mound(p), -p.y), Grass, p => Mathf.Clamp01((p - new Vector2(200, 170)).magnitude / 230f) * 0.7f, 30f, 4.5f, 2.8f, 10f);
        s.InkWhere(p => mound(p) + 4, p => GrassTufts(p, 0.55f));
        // the dark hole with glowing eyes and an arch of stones
        s.Fill(p => Mathf.Min(Ell(p, new Vector2(240, 40), new Vector2(56, 60)), Box(p, new Vector2(240, 20), new Vector2(56, 20))), Ink, p => 0f, 0f, 3f, 2f, 1f);
        for (int i = 0; i < 9; i++)
        {
            float a = Mathf.PI * i / 8f;
            var c = new Vector2(240 + Mathf.Cos(a) * 66, 40 + Mathf.Sin(a) * 70);
            s.Fill(p => Ell(p, c, new Vector2(15, 12)), StoneBlue, p => 0.25f + Noise(p * 0.1f) * 0.2f, 30f, 3.5f, 2.4f, 3f);
        }
        foreach (var (x, y) in new[] { (226f, 52f), (244f, 52f), (234f, 28f), (250f, 30f) })
            s.Fill(p => Ell(p, new Vector2(x, y), new Vector2(4.5f, 3)), Hex("#E04A3A"), p => 0f, 0f, 3f, 0f, 1f);
        // bones, a skull and carrots
        s.Fill(p => Cap(p, new Vector2(320, 12), new Vector2(360, 24), 4), White, p => 0.2f, 0f, 3.5f, 2.2f, 2f);
        s.Fill(p => Cap(p, new Vector2(120, 16), new Vector2(156, 8), 3.5f), White, p => 0.2f, 0f, 3.5f, 2.2f, 2f);
        s.Fill(p => Mathf.Min(Circ(p, new Vector2(390, 26), 16), Box(p, new Vector2(392, 12), new Vector2(9, 6))), White, p => Mathf.Clamp01((p - new Vector2(384, 32)).magnitude / 18f) * 0.5f, 30f);
        foreach (var x in new[] { 384f, 398f }) s.Ink(p => Circ(p, new Vector2(x, 26), 4));
        foreach (var x in new[] { 420f, 440f })
            s.Fill(p => Poly(p, new[] { new Vector2(x - 6, 30), new Vector2(x + 6, 30), new Vector2(x + 2, 4) }), Hex("#D8833A"), p => 0.2f, 0f, 3.5f, 2f, 2f);
        // warning sign "!!!" and a team pennant
        s.Fill(p => Box(p, new Vector2(60, 70), new Vector2(4, 70)), Wood, p => 0.4f, 90f);
        s.Fill(p => Box(p, new Vector2(60, 130), new Vector2(46, 24)), Hex("#B79068"), p => 0.2f, 0f);
        foreach (var x in new[] { 40f, 60f, 80f })
        {
            s.Ink(p => Cap(p, new Vector2(x, 146), new Vector2(x, 126), 3.2f));
            s.Ink(p => Circ(p, new Vector2(x, 116), 3.5f));
        }
        s.Fill(p => Cap(p, new Vector2(100, 120), new Vector2(100, 210), 2.4f), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Poly(p, new[] { new Vector2(102, 210), new Vector2(148, 198), new Vector2(102, 186) }), team, p => 0.2f, 60f);
    });

    public static (PaperSprite, PaperSprite) Stall() => PaintTeam("Stall", 480, 390, HousePx, (s, team) =>
    {
        var barn = new Vector2(240, 100);
        s.Fill(p => Box(p, barn, new Vector2(150, 100)), Hex("#9C6A44"), p => 0.15f + (p.x - 90) / 300f * 0.4f, 90f);
        s.InkWhere(p => Box(p, barn, new Vector2(150, 100)), p => Mathf.Abs(Frac(p.x / 22f) - 0.5f) > 0.46f ? 0.9f : 0f);
        s.Fill(p => Box(p, new Vector2(240, 76), new Vector2(60, 76)), Bark, p => 0.45f, 90f);
        s.Fill(p => Cap(p, new Vector2(184, 6), new Vector2(296, 146), 5), Wood, p => 0.3f, 0f, 3.5f);
        s.Fill(p => Cap(p, new Vector2(296, 6), new Vector2(184, 146), 5), Wood, p => 0.3f, 0f, 3.5f);
        var roof = new[] { new Vector2(70, 196), new Vector2(410, 196), new Vector2(240, 370) };
        Roof(s, roof, team, 34, 24);
        s.Fill(p => Box(p, new Vector2(240, 246), new Vector2(24, 18)), Dark, p => 0.5f, 0f);
        s.Fill(p => Ell(p, new Vector2(240, 240), new Vector2(20, 10)), Hay, p => 0.3f, 60f);
        // hay bales, coconuts on a barrel, two hobby horses
        foreach (var (x, y) in new[] { (420f, 22f), (450f, 22f), (436f, 56f) })
            s.Fill(p => Box(p, new Vector2(x, y), new Vector2(18, 16)), Hay, p => 0.25f + (p.x - x + 18) / 36f * 0.3f, 75f);
        s.Fill(p => Box(p, new Vector2(46, 32), new Vector2(22, 30)), Wood, p => 0.35f, 90f);
        foreach (var x in new[] { 36f, 56f })
            s.Fill(p => Mathf.Max(Circ(p, new Vector2(x, 66), 10), 64 - p.y), Hex("#6B4A32"), p => 0.5f, 45f);
        foreach (var x in new[] { 112f, 132f })
        {
            s.Fill(p => Cap(p, new Vector2(x, 2), new Vector2(x + 6, 120), 2.4f), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
            s.Fill(p => Poly(p, new[] { new Vector2(x + 2, 112), new Vector2(x + 26, 140), new Vector2(x + 34, 128), new Vector2(x + 12, 106) }), Bark, p => 0.4f, 60f);
        }
    });

    public static (PaperSprite, PaperSprite) Ritterhalle() => PaintTeam("Ritterhalle", 480, 430, HousePx, (s, team) =>
    {
        s.Fill(p => Box(p, new Vector2(410, 300), new Vector2(18, 70)), StoneBlue, p => 0.3f, 30f);
        s.InkWhere(p => Box(p, new Vector2(410, 300), new Vector2(18, 70)), p => Bricks(p, 14, 20));
        var wall = new Vector2(240, 104);
        s.Fill(p => Box(p, wall, new Vector2(170, 104)), StoneBlue, p => 0.15f + (p.x - 70) / 340f * 0.4f, 30f, 4.5f);
        s.InkWhere(p => Box(p, wall, new Vector2(170, 104)), p => Bricks(p, 24, 44));
        Roof(s, new[] { new Vector2(50, 208), new Vector2(430, 208), new Vector2(340, 330), new Vector2(140, 330) }, team);
        // arched door
        s.Fill(p => Mathf.Min(Box(p, new Vector2(240, 50), new Vector2(40, 50)), Circ(p, new Vector2(240, 100), 40)), Wood, p => 0.35f + (p.x - 200) / 80f * 0.3f, 90f);
        s.InkWhere(p => Mathf.Min(Box(p, new Vector2(240, 50), new Vector2(40, 50)), Circ(p, new Vector2(240, 100), 40)), p => Mathf.Abs(Frac((p.x - 200) / 20f) - 0.5f) > 0.45f ? 1f : 0f);
        s.Fill(p => Mathf.Abs(Circ(p, new Vector2(262, 70), 6)) - 2, Brass, p => 0.2f, 0f, 3f, 1.6f, 1f);
        // two banners with gold stripes
        foreach (var x in new[] { 130f, 350f })
        {
            s.Fill(p => Box(p, new Vector2(x, 186), new Vector2(34, 4)), Wood, p => 0.4f, 0f);
            s.Fill(p => Poly(p, new[] { new Vector2(x - 26, 182), new Vector2(x + 26, 182), new Vector2(x + 26, 78), new Vector2(x, 94), new Vector2(x - 26, 78) }), team, p => 0.15f + (p.x - x + 26) / 52f * 0.4f, 70f);
            s.Fill(p => Box(p, new Vector2(x, 136), new Vector2(5, 40)), GoldC, p => 0.15f, 0f, 3.5f, 1.8f, 2f);
        }
        // weapon rack and a training dummy
        foreach (var x in new[] { 444f, 456f, 468f })
        {
            s.Fill(p => Cap(p, new Vector2(x, 4), new Vector2(x - 4, 150), 2), Wood, p => 0.4f, 0f, 3f, 1.6f, 1f);
            s.Fill(p => Poly(p, new[] { new Vector2(x - 9, 146), new Vector2(x + 1, 146), new Vector2(x - 4, 168) }), Steel, p => 0.2f, 0f, 3f, 1.8f, 1f);
        }
        s.Fill(p => Cap(p, new Vector2(30, 2), new Vector2(30, 120), 3), Wood, p => 0.4f, 0f, 3f, 2f, 1f);
        s.Fill(p => Cap(p, new Vector2(6, 96), new Vector2(54, 96), 3), Wood, p => 0.4f, 0f, 3f, 2f, 1f);
        s.Fill(p => Ell(p, new Vector2(30, 100), new Vector2(18, 24)), Hay, p => 0.3f, 75f);
        s.Fill(p => Circ(p, new Vector2(30, 132), 13), Hay, p => 0.3f, 75f);
    });

    public static (PaperSprite, PaperSprite) Kapelle() => PaintTeam("Kapelle", 420, 600, HousePx, (s, team) =>
    {
        s.Fill(p => Box(p, new Vector2(280, 100), new Vector2(110, 100)), Cream, p => 0.1f + (p.x - 170) / 220f * 0.35f, 60f);
        foreach (var x in new[] { 240f, 320f })
        {
            s.Fill(p => Mathf.Min(Box(p, new Vector2(x, 100), new Vector2(14, 30)), Circ(p, new Vector2(x, 130), 14)), Glass, p => 0.2f, -45f, 4f);
            s.InkWhere(p => Mathf.Min(Box(p, new Vector2(x, 100), new Vector2(14, 30)), Circ(p, new Vector2(x, 130), 14)), p => Mathf.Abs(p.x - x) < 1.2f ? 1f : 0f);
        }
        Roof(s, new[] { new Vector2(160, 200), new Vector2(400, 200), new Vector2(370, 290), new Vector2(190, 290) }, team, 26, 18);
        // the tower in front with bell, rose window and spire
        s.Fill(p => Box(p, new Vector2(130, 180), new Vector2(64, 180)), Cream, p => 0.08f + (p.x - 66) / 128f * 0.4f, 60f);
        s.Fill(p => Mathf.Min(Box(p, new Vector2(130, 40), new Vector2(24, 40)), Circ(p, new Vector2(130, 80), 24)), Wood, p => 0.4f, 90f);
        s.Fill(p => Circ(p, new Vector2(130, 170), 22), Glass, p => 0.15f, 0f, 4f);
        s.InkWhere(p => Circ(p, new Vector2(130, 170), 22), p => Mathf.Abs(Mathf.Sin(Mathf.Atan2(p.y - 170, p.x - 130) * 4f)) < 0.12f || Mathf.Abs(Circ(p, new Vector2(130, 170), 9)) < 1f ? 1f : 0f);
        s.Fill(p => Mathf.Min(Box(p, new Vector2(130, 280), new Vector2(26, 30)), Circ(p, new Vector2(130, 310), 26)), Ink, p => 0f, 0f, 3f, 2f, 1f);
        s.Fill(p => Mathf.Max(Ell(p, new Vector2(130, 284), new Vector2(18, 24)), 268 - p.y), GoldC, p => Mathf.Clamp01((p.x - 112) / 36f) * 0.6f, 40f);
        var spire = new[] { new Vector2(56, 360), new Vector2(204, 360), new Vector2(130, 530) };
        Roof(s, spire, team, 22, 18);
        s.Fill(p => Box(p, new Vector2(130, 560), new Vector2(5, 32)), GoldC, p => 0.2f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Box(p, new Vector2(130, 568), new Vector2(18, 5)), GoldC, p => 0.2f, 0f, 3.5f, 2f, 2f);
        // graves
        foreach (var x in new[] { 220f, 300f, 370f })
            s.Fill(p => Mathf.Min(Box(p, new Vector2(x, 12), new Vector2(11, 12)), Circ(p, new Vector2(x, 24), 11)), StoneBlue, p => 0.3f, 30f, 3.5f, 2.4f, 3f);
    });

    public static (PaperSprite, PaperSprite) Werkstatt() => PaintTeam("Werkstatt", 500, 370, HousePx, (s, team) =>
    {
        s.Fill(p => Box(p, new Vector2(250, 100), new Vector2(170, 100)), Bark, p => 0.55f, 90f);
        s.InkWhere(p => Box(p, new Vector2(250, 100), new Vector2(170, 100)), p => Mathf.Abs(Frac(p.x / 24f) - 0.5f) > 0.45f ? 1f : 0f);
        // forge with a brick chimney and glowing embers
        s.Fill(p => Box(p, new Vector2(370, 230), new Vector2(18, 90)), Brick, p => 0.3f + (p.x - 352) / 36f * 0.3f, 30f);
        s.InkWhere(p => Box(p, new Vector2(370, 230), new Vector2(18, 90)), p => Bricks(p, 12, 18));
        s.Fill(p => Box(p, new Vector2(370, 56), new Vector2(40, 56)), Brick, p => 0.3f, 30f);
        s.InkWhere(p => Box(p, new Vector2(370, 56), new Vector2(40, 56)), p => Bricks(p, 14, 22));
        s.Fill(p => Ell(p, new Vector2(370, 70), new Vector2(22, 16)), Hex("#E8743A"), p => 0f, 0f, 4f, 2.4f, 2f);
        // awning on posts
        foreach (var x in new[] { 70f, 430f })
            s.Fill(p => Box(p, new Vector2(x, 110), new Vector2(8, 110)), Wood, p => 0.35f, 90f);
        var awn = new[] { new Vector2(40, 210), new Vector2(460, 210), new Vector2(440, 270), new Vector2(60, 270) };
        s.Fill(p => Poly(p, awn), team, p => 0.15f + (p.x - 40) / 420f * 0.4f, 60f);
        s.InkWhere(p => Poly(p, awn), p => Mathf.Abs(Frac(p.x / 40f) - 0.5f) > 0.46f ? 1f : 0f);
        for (int i = 0; i < 11; i++)
        {
            float x = 60 + i * 38;
            s.Fill(p => Mathf.Max(Circ(p, new Vector2(x, 210), 19), p.y - 210), team, p => 0.35f, 60f, 4f, 2.4f, 3f);
        }
        // half-built catapult, a wheel and logs
        s.Fill(p => Box(p, new Vector2(200, 30), new Vector2(80, 7)), Wood, p => 0.3f, 0f);
        s.Fill(p => Cap(p, new Vector2(180, 36), new Vector2(200, 110), 5), Wood, p => 0.4f, 80f);
        s.Fill(p => Cap(p, new Vector2(230, 36), new Vector2(204, 110), 5), Wood, p => 0.45f, 80f);
        s.Fill(p => Cap(p, new Vector2(120, 60), new Vector2(240, 130), 4.5f), Wood, p => 0.35f, 0f);
        s.Fill(p => Mathf.Abs(Circ(p, new Vector2(300, 30), 26)) - 4.5f, Bark, p => 0.4f, 0f, 3.5f);
        s.Fill(p => Cap(p, new Vector2(276, 30), new Vector2(324, 30), 2.5f), Bark, p => 0.4f, 0f, 3f, 1.8f, 1f);
        s.Fill(p => Cap(p, new Vector2(300, 6), new Vector2(300, 54), 2.5f), Bark, p => 0.4f, 0f, 3f, 1.8f, 1f);
        foreach (var (x, y) in new[] { (452f, 14f), (476f, 14f), (464f, 36f) })
            s.Fill(p => Circ(p, new Vector2(x, y), 12), Hay, p => 0.2f, 0f, 4f, 2.4f, 3f);
        // a stunned cow, waiting its turn
        foreach (var x in new[] { 40f, 70f })
            s.Fill(p => Box(p, new Vector2(x, 14), new Vector2(4, 14)), White, p => 0.4f, 90f, 4f, 2.2f, 2f);
        s.Fill(p => Ell(p, new Vector2(54, 40), new Vector2(34, 16)), White, p => 0.25f, 30f);
        s.Fill(p => Ell(p, new Vector2(44, 44), new Vector2(10, 7)), Dark, p => 0.5f, 30f, 3.5f, 0f, 2f);
        s.Fill(p => Ell(p, new Vector2(16, 50), new Vector2(12, 11)), White, p => 0.3f, 30f);
        s.Ink(p => Circ(p, new Vector2(12, 54), 2));
    });

    public static (PaperSprite, PaperSprite) Sternenstall() => PaintTeam("Sternenstall", 440, 340, HousePx, (s, team) =>
    {
        s.Fill(p => Box(p, new Vector2(220, 80), new Vector2(150, 80)), Ink, p => 0f, 0f, 3f, 2f, 1f);
        s.Fill(p => Box(p, new Vector2(220, 100), new Vector2(130, 60)), Hex("#3E3128"), p => 0.4f, 90f, 6f);
        foreach (var x in new[] { 76f, 364f })
            s.Fill(p => Box(p, new Vector2(x, 90), new Vector2(10, 90)), Bark, p => 0.4f, 90f);
        // thatched roof with a team ridge
        var roof = new[] { new Vector2(30, 176), new Vector2(410, 176), new Vector2(330, 290), new Vector2(110, 290) };
        s.Fill(p => Poly(p, roof), Hay, p => 0.15f + (p.x - 30) / 380f * 0.4f, 100f);
        s.InkWhere(p => Poly(p, roof), p => Mathf.Abs(Mathf.Sin(p.x * 0.35f + Mathf.Sin(p.y * 0.08f) * 3f)) > 0.94f ? 0.7f : 0f);
        s.Fill(p => Box(p, new Vector2(220, 292), new Vector2(112, 9)), team, p => 0.25f, 0f);
        // manger with hay, a sheep
        s.Fill(p => Poly(p, new[] { new Vector2(170, 10), new Vector2(270, 10), new Vector2(290, 60), new Vector2(150, 60) }), Wood, p => 0.35f, 80f);
        s.Fill(p => Ell(p, new Vector2(220, 64), new Vector2(64, 14)), Hay, p => 0.2f, 70f);
        s.Fill(p => Ell(p, new Vector2(330, 34), new Vector2(34, 24)), White, p => Mathf.Clamp01((p - new Vector2(320, 46)).magnitude / 34f) * 0.6f, 40f);
        s.InkWhere(p => Ell(p, new Vector2(330, 34), new Vector2(30, 20)), p => Mathf.Abs(Circ(new Vector2(Frac(p.x / 12f) * 12f, Frac(p.y / 10f) * 10f), new Vector2(6, 5), 4)) < 0.7f ? 0.7f : 0f);
        s.Fill(p => Ell(p, new Vector2(296, 40), new Vector2(11, 13)), Dark, p => 0.5f, 0f);
        s.Ink(p => Circ(p, new Vector2(292, 44), 0.1f));
        s.Fill(p => Circ(p, new Vector2(292, 44), 3), White, p => 0f, 0f, 3f, 0f, 1f);
        s.Fill(p => Cap(p, new Vector2(400, 176), new Vector2(400, 260), 2.4f), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Poly(p, new[] { new Vector2(402, 260), new Vector2(440, 250), new Vector2(402, 240) }), team, p => 0.2f, 60f);
    });

    public static PaperSprite Star() => Paint("Stern", 110, 110, HousePx * 1.4f, s =>
    {
        var c = new Vector2(55, 55);
        var pts = new Vector2[10];
        for (int i = 0; i < 10; i++)
        {
            float a = Mathf.PI / 2f + i * Mathf.PI / 5f;
            pts[i] = c + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * (i % 2 == 0 ? 50 : 22);
        }
        s.Fill(p => Poly(p, pts), GoldC, p => Mathf.Clamp01((p - c).magnitude / 50f) * 0.5f, 30f, 3.5f);
    });

    public static PaperSprite StarRay() => Paint("Sternstrahl", 150, 360, HousePx, s =>
    {
        var ray = new[] { new Vector2(60, 360), new Vector2(90, 360), new Vector2(150, 0), new Vector2(0, 0) };
        s.Fill(p => Poly(p, ray), Hex("#F2DE9A"), p => 0f, 0f, 4f, 0f, 1f);
        s.InkWhere(p => Poly(p, ray), p => Mathf.Abs(Frac((p.x - 75) / (8f + (360 - p.y) * 0.03f)) - 0.5f) > 0.44f ? 0.25f : 0f);
    }, 0);

    public static (PaperSprite, PaperSprite) Wachturm() => PaintTeam("Wachturm", 300, 800, HousePx, (s, team) =>
    {
        // plinth and round shaft: shaded like a cylinder
        Func<Vector2, float> cyl(float cx, float r) => p => 0.08f + Mathf.Pow(Mathf.Abs((p.x - cx) / r + 0.35f) / 1.35f, 1.6f) * 0.75f;
        s.Fill(p => Box(p, new Vector2(150, 30), new Vector2(130, 30)), StoneBlue, cyl(150, 130), 90f, 4.5f);
        s.InkWhere(p => Box(p, new Vector2(150, 30), new Vector2(130, 30)), p => Bricks(p, 20, 46));
        s.Fill(p => Box(p, new Vector2(150, 300), new Vector2(100, 250)), StoneBlue, cyl(150, 100), 90f, 4.5f);
        s.InkWhere(p => Box(p, new Vector2(150, 300), new Vector2(100, 250)), p => Bricks(p, 24, 50));
        s.Fill(p => Mathf.Min(Box(p, new Vector2(150, 90), new Vector2(26, 30)), Circ(p, new Vector2(150, 120), 26)), Wood, p => 0.4f, 90f);
        foreach (var y in new[] { 250f, 380f })
            s.Fill(p => Box(p, new Vector2(150, y), new Vector2(7, 26)), Ink, p => 0f, 0f, 3f, 2f, 1f);
        // team banners hanging from the shaft
        foreach (var x in new[] { 90f, 210f })
            s.Fill(p => Poly(p, new[] { new Vector2(x - 22, 420), new Vector2(x + 22, 420), new Vector2(x + 22, 300), new Vector2(x, 318), new Vector2(x - 22, 300) }), team, p => 0.2f + (p.x - x + 22) / 44f * 0.35f, 70f);
        // gallery with battlements, the crossbowman, posts and a pointed roof
        s.Fill(p => Box(p, new Vector2(150, 560), new Vector2(124, 14)), StoneBlue, cyl(150, 124), 90f);
        s.Fill(p => Mathf.Min(Ell(p, new Vector2(150, 620), new Vector2(28, 30)), Box(p, new Vector2(150, 590), new Vector2(26, 20))), team, p => 0.3f, 60f);
        s.Fill(p => Circ(p, new Vector2(150, 660), 20), Skin, p => Mathf.Clamp01((p - new Vector2(144, 666)).magnitude / 20f) * 0.6f, 35f);
        s.Fill(p => Mathf.Max(Ell(p, new Vector2(150, 672), new Vector2(26, 14)), 668 - p.y), Steel, p => 0.3f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Circ(p, new Vector2(156, 660), 5), White, p => 0f, 0f, 3f, 1.6f, 1f);
        s.Ink(p => Circ(p, new Vector2(158, 659), 2.2f));
        s.Fill(p => Box(p, new Vector2(186, 616), new Vector2(34, 3.5f)), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Mathf.Abs(Ell(p, new Vector2(214, 616), new Vector2(6, 22))) - 2.5f + Mathf.Max(0, 214 - p.x), Wood, p => 0.4f, 0f, 3f, 1.8f, 1f);
        for (int i = 0; i < 5; i++)
        {
            float x = 46 + i * 52;
            s.Fill(p => Box(p, new Vector2(x, 590), new Vector2(17, 20)), StoneBlue, cyl(150, 130), 90f);
        }
        foreach (var x in new[] { 60f, 240f })
            s.Fill(p => Box(p, new Vector2(x, 650), new Vector2(5, 60)), Wood, p => 0.4f, 90f, 3.5f, 2f, 1f);
        var roof = new[] { new Vector2(20, 706), new Vector2(280, 706), new Vector2(150, 798) };
        Roof(s, roof, team, 24, 18);
    });

    // ================================================================= walls
    // Walls are flat cut-outs like everything else: a strip with battlements
    // cut into its top edge for a run across the screen, facing the camera on a
    // wooden strut; a run into the screen is the same strip standing north-south
    // on the wall's line, tipped towards the camera; a little flat tower where
    // the wall turns or ends.
    static readonly Func<Vector2, float> WallShade = p => 0.14f;

    public static PaperSprite WallPost() => Paint("MauerPfosten", 136, 300, HousePx, s =>
    {
        Func<Vector2, float> body = p => Mathf.Min(Box(p, new Vector2(68, 120), new Vector2(62, 118)),
            Mathf.Min(Box(p, new Vector2(68, 244), new Vector2(66, 8)),
            Mathf.Min(Box(p, new Vector2(24, 270), new Vector2(18, 24)), Box(p, new Vector2(112, 270), new Vector2(18, 24)))));
        s.Fill(body, StoneBlue, p => 0.1f + Mathf.Pow(Mathf.Abs(p.x - 68f) / 68f, 1.6f) * 0.45f, 90f, 4.5f);
        s.InkWhere(p => Box(p, new Vector2(68, 120), new Vector2(58, 112)), p => Bricks(p, 22, 40));
        s.Fill(p => Box(p, new Vector2(68, 150), new Vector2(7, 22)), Ink, p => 0f, 0f, 3f, 2f, 1f);
    });

    // one strip, post to post (3 m): battlements along the top
    public static PaperSprite WallStrip() => Paint("MauerStreifen", 306, 220, HousePx, s =>
    {
        Func<Vector2, float> body = p =>
        {
            // runs past both ends: no paper edge where strips meet
            float d = Box(p, new Vector2(153, 82), new Vector2(170, 80));
            for (int k = 0; k < 5; k++)
                d = Mathf.Min(d, Box(p, new Vector2(30.6f + k * 61.2f, 184), new Vector2(19, 26)));
            return d;
        };
        s.Fill(body, StoneBlue, WallShade, 90f, 4.5f);
        s.InkWhere(p => Box(p, new Vector2(153, 82), new Vector2(170, 76)), p => Bricks(p, 22, 51));
        s.Fill(p => Box(p, new Vector2(153, 160), new Vector2(170, 5)), StoneBlue, p => 0.45f, 0f, 4.5f, 2.2f, 2f);
        foreach (var x in new[] { 40f, 140f, 250f })
            s.Fill(p => Ell(p, new Vector2(x, 8), new Vector2(16, 7)), Leaf, p => 0.3f, 60f, 3f, 2f, 2f);
    });

    // the walkway glued on top between the two wall sheets (and the lid of a post)
    public static PaperSprite WallWalk() => Paint("MauerGang", 306, 100, HousePx, s =>
    {
        Func<Vector2, float> body = p => Box(p, new Vector2(153, 50), new Vector2(170, 46));
        s.Fill(body, StoneBlue, p => 0.3f, 30f, 5f);
        s.InkWhere(p => Box(p, new Vector2(153, 50), new Vector2(170, 38)), p => Bricks(new Vector2(p.y, p.x), 51f, 38f) * 0.7f);
    });

    // the wooden strut a cut-out leans on: a lath with its grain along it and a
    // nail at the top. No paper border: this is wood, not paper.
    public static PaperSprite WallStrut() => Paint("MauerStuetze", 20, 240, HousePx, s =>
    {
        s.Fill(p => Box(p, new Vector2(10, 120), new Vector2(7, 116)), Wood, p => 0.35f + Mathf.Sin(p.y * 0.05f) * 0.1f, 0f, 3.5f, 2f, 1f);
        s.Ink(p => Circ(p, new Vector2(10, 226), 2.6f));
    }, 0);

    // the little crossbar the strut stands on
    public static PaperSprite WallFoot() => Paint("MauerFuss", 64, 16, HousePx, s =>
    {
        s.Fill(p => Box(p, new Vector2(32, 8), new Vector2(29, 5)), Wood, p => 0.5f, 90f, 3.5f, 2f, 1f);
        s.Ink(p => Circ(p, new Vector2(32, 8), 2.2f));
    }, 0);

    // The gate: a stone arch; its two wooden wings fold aside for friends.
    const float GateArchY = 112f, GateArchR = 86f, GateHalf = 86f;

    public static PaperSprite TorBogen() => Paint("TorBogen", 292, 300, HousePx, s =>
    {
        Func<Vector2, float> opening = p => Mathf.Min(Box(p, new Vector2(146, GateArchY * 0.5f - 2f), new Vector2(GateHalf, GateArchY * 0.5f + 2f)), Circ(p, new Vector2(146, GateArchY), GateArchR));
        Func<Vector2, float> body = p => Mathf.Max(Box(p, new Vector2(146, 118), new Vector2(144, 116)), -opening(p));
        Func<Vector2, float> sh = p => 0.12f + Mathf.Pow(Mathf.Abs(p.x - 146f) / 146f, 1.5f) * 0.4f;
        s.Fill(body, StoneBlue, sh, 90f, 4.5f);
        s.InkWhere(body, p => Bricks(p, 22, 46));
        s.Fill(p => Mathf.Max(Mathf.Abs(Circ(p, new Vector2(146, GateArchY), GateArchR + 11f)) - 11f, GateArchY - 4f - p.y), StoneBlue, p => 0.3f, 0f, 4.5f, 2.6f, 3f);
        for (int i = 0; i <= 8; i++)
        {
            float a = Mathf.PI * i / 8f;
            var d = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
            var c = new Vector2(146, GateArchY);
            s.InkWhere(p => Mathf.Abs(Circ(p, c, GateArchR + 11f)) - 11f, p => Mathf.Abs(Vector2.Dot(p - c, new Vector2(-d.y, d.x))) < 1.6f && Vector2.Dot(p - c, d) > 0 ? 1f : 0f);
        }
        foreach (var x in new[] { 40f, 146f, 252f })
        {
            s.Fill(p => Box(p, new Vector2(x, 260), new Vector2(34, 26)), StoneBlue, sh, 90f, 4.5f);
            s.InkWhere(p => Box(p, new Vector2(x, 260), new Vector2(34, 26)), p => Bricks(p, 22, 36));
        }
    });

    public static (PaperSprite, PaperSprite) TorFluegel(bool left) => PaintTeam(left ? "TorFluegelL" : "TorFluegelR", GateHalf, GateArchY + GateArchR, HousePx, (s, team) =>
    {
        float cx = left ? GateHalf : 0f;
        Func<Vector2, float> wing = p => Mathf.Min(Box(p, new Vector2(GateHalf * 0.5f, GateArchY * 0.5f), new Vector2(GateHalf * 0.5f, GateArchY * 0.5f)), Circ(p, new Vector2(cx, GateArchY), GateArchR)) + 3f;
        s.Fill(wing, Wood, p => 0.25f + Mathf.Repeat(p.x, 21f) / 21f * 0.3f, 90f, 4f, 2.6f, 3f);
        s.InkWhere(wing, p => Mathf.Repeat(p.x - (left ? 0f : 2f), 21f) < 1.8f ? 1f : 0f);
        foreach (var y in new[] { 34f, 128f })
            s.Fill(p => Mathf.Max(wing(p), Mathf.Abs(p.y - y) - 7f), Iron, p => 0.35f, 0f, 3f, 2f, 1.5f);
        s.Fill(p => Mathf.Max(wing(p) + 6f, Mathf.Abs(p.y - 82f) - 13f), team, p => 0.25f, 60f, 3.5f, 2f, 2f);
        s.Fill(p => Circ(p, new Vector2(left ? GateHalf - 16f : 16f, 70f), 6f), Iron, p => 0.2f, 0f, 3f, 2f, 1f);
    }, 3);

    // ================================================================= castles
    const float CastlePx = 62f;

    public static PaperSprite CastleBack(bool ally) => Paint(ally ? "BurgHintenBlau" : "BurgHintenRot", 1200, 1120, CastlePx, s =>
    {
        var team = ally ? TeamBlue : TeamRed;
        var stone = ally ? StoneBlue : StoneRed;
        Func<Vector2, float> cyl(float cx, float r) => p => 0.08f + Mathf.Pow(Mathf.Abs((p.x - cx) / r + 0.35f) / 1.35f, 1.6f) * 0.7f;
        // back wall with battlements
        s.Fill(p => Box(p, new Vector2(600, 200), new Vector2(470, 200)), stone, p => 0.25f + (p.x - 130) / 940f * 0.3f, 90f, 5f);
        s.InkWhere(p => Box(p, new Vector2(600, 200), new Vector2(470, 200)), p => Bricks(p, 34, 76));
        for (int i = 0; i < 12; i++)
        {
            float x = 160 + i * 80;
            s.Fill(p => Box(p, new Vector2(x, 420), new Vector2(22, 22)), stone, p => 0.3f, 90f, 5f);
        }
        // keep with roof, banner and the Holy Eel
        s.Fill(p => Box(p, new Vector2(600, 400), new Vector2(190, 400)), stone, p => 0.1f + (p.x - 410) / 380f * 0.45f, 90f, 5f);
        s.InkWhere(p => Box(p, new Vector2(600, 400), new Vector2(190, 400)), p => Bricks(p, 36, 80));
        foreach (var x in new[] { 520f, 680f })
            foreach (var y in new[] { 470f, 640f })
                s.Fill(p => Mathf.Min(Box(p, new Vector2(x, y), new Vector2(18, 34)), Circ(p, new Vector2(x, y + 34), 18)), Ink, p => 0f, 0f, 3f, 2.4f, 1f);
        s.Fill(p => Poly(p, new[] { new Vector2(540, 780), new Vector2(660, 780), new Vector2(660, 470), new Vector2(600, 500), new Vector2(540, 470) }), team, p => 0.15f + (p.x - 540) / 120f * 0.4f, 70f);
        Eel(s, new Vector2(600, 620), 1.6f);
        var roof = new[] { new Vector2(380, 790), new Vector2(820, 790), new Vector2(600, 1060) };
        Roof(s, roof, team, 50, 36);
        // rear corner towers
        foreach (var cx in new[] { 160f, 1040f })
        {
            s.Fill(p => Box(p, new Vector2(cx, 300), new Vector2(110, 300)), stone, cyl(cx, 110), 90f, 5f);
            s.InkWhere(p => Box(p, new Vector2(cx, 300), new Vector2(110, 300)), p => Bricks(p, 34, 64));
            s.Fill(p => Box(p, new Vector2(cx, 610), new Vector2(124, 14)), stone, cyl(cx, 124), 90f);
            s.Fill(p => Mathf.Min(Box(p, new Vector2(cx, 440), new Vector2(14, 34)), Circ(p, new Vector2(cx, 474), 14)), Ink, p => 0f, 0f, 3f, 2.4f, 1f);
            Roof(s, new[] { new Vector2(cx - 130, 624), new Vector2(cx + 130, 624), new Vector2(cx, 900) }, team, 40, 30);
        }
    }, 5);

    public static PaperSprite CastleFront(bool ally) => Paint(ally ? "BurgVorneBlau" : "BurgVorneRot", 1200, 620, CastlePx, s =>
    {
        var team = ally ? TeamBlue : TeamRed;
        var stone = ally ? StoneBlue : StoneRed;
        Func<Vector2, float> cyl(float cx, float r) => p => 0.08f + Mathf.Pow(Mathf.Abs((p.x - cx) / r + 0.35f) / 1.35f, 1.6f) * 0.7f;
        s.Fill(p => Box(p, new Vector2(600, 140), new Vector2(480, 140)), stone, p => 0.15f + (p.x - 120) / 960f * 0.35f, 90f, 5f);
        s.InkWhere(p => Box(p, new Vector2(600, 140), new Vector2(480, 140)), p => Bricks(p, 32, 70));
        for (int i = 0; i < 12; i++)
        {
            float x = 150 + i * 82;
            if (Mathf.Abs(x - 600) < 170) continue;
            s.Fill(p => Box(p, new Vector2(x, 300), new Vector2(22, 22)), stone, p => 0.3f, 90f, 5f);
        }
        // gatehouse: two towers, a lintel, the portcullis
        foreach (var gx in new[] { 470f, 730f })
        {
            s.Fill(p => Box(p, new Vector2(gx, 230), new Vector2(70, 230)), stone, cyl(gx, 70), 90f, 5f);
            s.InkWhere(p => Box(p, new Vector2(gx, 230), new Vector2(70, 230)), p => Bricks(p, 32, 56));
            for (int i = 0; i < 3; i++)
            {
                float x = gx - 50 + i * 50;
                s.Fill(p => Box(p, new Vector2(x, 476), new Vector2(15, 18)), stone, p => 0.3f, 90f);
            }
            s.Fill(p => Poly(p, new[] { new Vector2(gx - 44, 400), new Vector2(gx + 44, 400), new Vector2(gx + 44, 200), new Vector2(gx, 224), new Vector2(gx - 44, 200) }), team, p => 0.15f + (p.x - gx + 44) / 88f * 0.4f, 70f);
            Eel(s, new Vector2(gx, 310), 0.9f);
        }
        s.Fill(p => Box(p, new Vector2(600, 330), new Vector2(64, 60)), stone, p => 0.3f, 90f, 5f);
        s.InkWhere(p => Box(p, new Vector2(600, 330), new Vector2(64, 60)), p => Bricks(p, 30, 60));
        s.Fill(p => Mathf.Min(Box(p, new Vector2(600, 120), new Vector2(64, 120)), Circ(p, new Vector2(600, 240), 64)), Ink, p => 0f, 0f, 3f, 2.6f, 1f);
        s.Fill(p => Mathf.Max(Mathf.Min(Box(p, new Vector2(600, 130), new Vector2(58, 130)), Circ(p, new Vector2(600, 240), 58)),
                Mathf.Min((0.5f - Mathf.Abs(Frac((p.x - 542) / 24f) - 0.5f)) * 24f - 3.5f, (0.5f - Mathf.Abs(Frac(p.y / 30f) - 0.5f)) * 30f - 3.5f)), Iron, p => 0.4f, 0f, 3f, 1.8f, 1f);
        // front corner towers
        foreach (var cx in new[] { 100f, 1100f })
        {
            s.Fill(p => Box(p, new Vector2(cx, 220), new Vector2(96, 220)), stone, cyl(cx, 96), 90f, 5f);
            s.InkWhere(p => Box(p, new Vector2(cx, 220), new Vector2(96, 220)), p => Bricks(p, 32, 60));
            s.Fill(p => Box(p, new Vector2(cx, 450), new Vector2(108, 14)), stone, cyl(cx, 108), 90f);
            Roof(s, new[] { new Vector2(cx - 112, 462), new Vector2(cx + 112, 462), new Vector2(cx, 618) }, team, 36, 26);
        }
        // barrels and hay by the wall
        foreach (var x in new[] { 250f, 290f })
            s.Fill(p => Box(p, new Vector2(x, 34), new Vector2(20, 34)), Wood, p => 0.35f, 90f);
        s.Fill(p => Box(p, new Vector2(900, 30), new Vector2(40, 30)), Hay, p => 0.3f, 75f);
    }, 5);

    // the golden eel emblem
    static void Eel(Sheet s, Vector2 at, float k)
    {
        var pts = new List<Vector2>();
        for (int i = 0; i <= 12; i++)
        {
            float t = i / 12f;
            pts.Add(at + new Vector2(Mathf.Sin(t * Mathf.PI * 2f) * 16f * k, (0.5f - t) * 90f * k));
        }
        s.Fill(p =>
        {
            float d = 1e9f;
            for (int i = 0; i < pts.Count - 1; i++)
                d = Mathf.Min(d, Cap(p, pts[i], pts[i + 1], Mathf.Lerp(9f, 3f, i / 12f) * k));
            return d;
        }, GoldC, p => 0.15f, 30f, 3.5f, 2f, 2f);
        s.Ink(p => Circ(p, pts[0] + new Vector2(3 * k, 2 * k), 2.2f * k));
    }

    public static PaperSprite Flag(bool ally) => Paint(ally ? "FahneBlau" : "FahneRot", 130, 150, CastlePx * 1.3f, s =>
    {
        s.Fill(p => Cap(p, new Vector2(8, 2), new Vector2(8, 146), 4), Wood, p => 0.35f, 0f, 3.5f, 2f, 1f);
        s.Fill(p => Circ(p, new Vector2(8, 146), 6), GoldC, p => 0.2f, 0f, 3.5f, 2f, 1f);
        var flag = new[] { new Vector2(10, 140), new Vector2(124, 120), new Vector2(98, 106), new Vector2(124, 92), new Vector2(10, 84) };
        s.Fill(p => Poly(p, flag), ally ? TeamBlue : TeamRed, p => 0.15f + (p.x - 10) / 114f * 0.4f, 70f);
    });

    public static PaperSprite Archer(bool ally) => Paint(ally ? "SchuetzeBlau" : "SchuetzeRot", 60, 90, UnitPx * 0.8f, s =>
    {
        s.Fill(p => Mathf.Min(Ell(p, new Vector2(30, 30), new Vector2(18, 26)), Box(p, new Vector2(30, 12), new Vector2(18, 12))), ally ? TeamBlue : TeamRed, p => 0.3f, 60f);
        s.Fill(p => Circ(p, new Vector2(30, 66), 14), Skin, p => Mathf.Clamp01((p - new Vector2(26, 70)).magnitude / 14f) * 0.6f, 35f);
        s.Fill(p => Mathf.Max(Ell(p, new Vector2(30, 76), new Vector2(18, 10)), 72 - p.y), Steel, p => 0.3f, 0f, 3.5f, 2f, 2f);
        s.Fill(p => Circ(p, new Vector2(35, 66), 4), White, p => 0f, 0f, 3f, 1.4f, 1f);
        s.Ink(p => Circ(p, new Vector2(36, 65), 1.8f));
        s.Fill(p => Mathf.Abs(Ell(p, new Vector2(44, 40), new Vector2(8, 28))) - 2.2f + Mathf.Max(0, 44 - p.x), Wood, p => 0.4f, 0f, 3f, 1.6f, 1f);
    });

    public static PaperSprite Yard() => Paint("Burghof", 1400, 1400, 30f, s =>
    {
        var c = new Vector2(700, 700);
        s.Fill(p => Circ(p, c, 660 + Noise(p * 0.02f) * 30), Dirt, p => 0.1f + Noise(p * 0.01f) * 0.25f, 20f, 5f, 3f, 14f);
        s.InkWhere(p => Circ(p, c, 640), p => Stipple(p, 0.35f));
    }, 0);

    // ================================================================= nature
    const float TreePx = 72f;

    public static PaperSprite Tree(int variant) => Paint("Baum" + variant, 320, 470, TreePx, s =>
    {
        var trunk = new[] { new Vector2(136, 0), new Vector2(186, 0), new Vector2(174, 60), new Vector2(170, 220), new Vector2(150, 220), new Vector2(146, 60) };
        s.Fill(p => Poly(p, trunk), Bark, p => 0.3f + 0.45f * (p.x - 136) / 50f, 95f, 4f);
        s.InkWhere(p => Poly(p, trunk) + 2, p => Mathf.Abs(Mathf.Sin(p.x * 0.5f + Mathf.Sin(p.y * 0.08f) * 2f)) > 0.95f ? 0.9f : 0f);
        var rnd = new System.Random(variant * 17 + 3);
        float Rf(float a, float b) => a + (float)rnd.NextDouble() * (b - a);
        var blobs = new List<(Vector2 c, float r)>();
        int n = 7 + variant;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n + Rf(-0.3f, 0.3f);
            float rr = Rf(52, 80);
            blobs.Add((new Vector2(160 + Mathf.Cos(a) * Rf(60, 90), 330 + Mathf.Sin(a) * Rf(50, 80)), rr));
        }
        blobs.Add((new Vector2(160, 330), 95));
        blobs.Add((new Vector2(160, 250), 60));
        Func<Vector2, float> crown = p => { float d = 1e9f; foreach (var (c, r) in blobs) d = Mathf.Min(d, Circ(p, c, r)); return d; };
        var leaf = variant == 1 ? Hex("#8E9A50") : Leaf;
        s.Fill(crown, leaf, p => Mathf.Clamp01((p - new Vector2(110, 400)).magnitude / 300f) * 0.8f + Noise(p * 0.04f) * 0.15f, 40f, 4.5f, 2.8f, 12f);
        s.InkWhere(p => crown(p) + 3, p =>
        {
            foreach (var (c, r) in blobs)
            {
                float d = Circ(p, c, r * 0.72f);
                if (Mathf.Abs(d) < 0.9f && Vector2.Dot((p - c).normalized, new Vector2(0.6f, -0.8f)) > 0.25f) return 1f;
            }
            return 0f;
        });
    });

    public static PaperSprite Fir() => Paint("Tanne", 260, 500, TreePx, s =>
    {
        s.Fill(p => Box(p, new Vector2(130, 40), new Vector2(14, 40)), Bark, p => 0.5f, 90f);
        for (int i = 0; i < 4; i++)
        {
            float y0 = 50 + i * 100, w = 125 - i * 26;
            var tier = new[] { new Vector2(130 - w, y0), new Vector2(130 + w, y0), new Vector2(130, y0 + 170 - i * 14) };
            s.Fill(p => Poly(p, tier), FirGreen, p => 0.2f + Mathf.Clamp01((p.x - 130 + w * 0.3f) / (w * 1.6f)) * 0.6f, 60f + i * 10, 4.5f, 2.8f, 8f);
            s.InkWhere(p => Poly(p, tier) + 3, p => Mathf.Abs(Frac((p.x - 130) / 18f) - 0.5f) > 0.46f && p.y < y0 + 30 ? 1f : 0f);
        }
    });

    public static PaperSprite Bush() => Paint("Busch", 200, 120, TreePx * 1.2f, s =>
    {
        var blobs = new[] { (new Vector2(60, 50), 46f), (new Vector2(110, 64), 56f), (new Vector2(150, 46), 42f) };
        s.Fill(p => { float d = 1e9f; foreach (var (c, r) in blobs) d = Mathf.Min(d, Circ(p, c, r)); return Mathf.Max(d, -p.y); }, LeafDark,
            p => Mathf.Clamp01((p - new Vector2(80, 110)).magnitude / 160f) * 0.7f, 40f, 4.5f, 2.6f, 10f);
        foreach (var (x, y) in new[] { (70f, 70f), (120f, 90f), (150f, 60f), (96f, 46f) })
            s.Fill(p => Circ(p, new Vector2(x, y), 6), Hex("#C0453A"), p => 0.1f, 0f, 3.5f, 2f, 2f);
    });

    public static PaperSprite Rock() => Paint("Stein", 160, 100, TreePx * 1.2f, s =>
    {
        var rock = new[] { new Vector2(8, 4), new Vector2(150, 6), new Vector2(140, 60), new Vector2(96, 92), new Vector2(40, 84), new Vector2(14, 46) };
        s.Fill(p => Poly(p, rock), StoneBlue, p => Mathf.Clamp01((p - new Vector2(50, 80)).magnitude / 130f) * 0.8f, 40f, 4.5f);
        s.InkWhere(p => Poly(p, rock) + 4, Cracks);
    });

    public static PaperSprite Flowers(int variant) => Paint("Blumen" + variant, 90, 60, 110f, s =>
    {
        var petal = variant switch { 0 => Hex("#E7D1E8"), 1 => Hex("#F2D46A"), _ => Hex("#E8857A") };
        var rnd = new System.Random(variant * 5 + 1);
        for (int i = 0; i < 4; i++)
        {
            float x = 14 + i * 20 + (float)rnd.NextDouble() * 6, h = 26 + (float)rnd.NextDouble() * 22;
            s.Fill(p => Cap(p, new Vector2(x, 2), new Vector2(x + 3, h), 1.6f), LeafDark, p => 0.3f, 0f, 3f, 1.4f, 1f);
            for (int k = 0; k < 5; k++)
            {
                float a = k * Mathf.PI * 2f / 5f;
                var c = new Vector2(x + 3 + Mathf.Cos(a) * 5, h + Mathf.Sin(a) * 5);
                s.Fill(p => Circ(p, c, 4.2f), petal, p => 0.15f, 0f, 3f, 1.6f, 1f);
            }
            s.Fill(p => Circ(p, new Vector2(x + 3, h), 2.6f), GoldC, p => 0.2f, 0f, 3f, 1.4f, 1f);
        }
        for (int i = 0; i < 6; i++)
        {
            float x = 6 + i * 15;
            s.Fill(p => Poly(p, new[] { new Vector2(x - 4, 0), new Vector2(x + 4, 0), new Vector2(x + 2, 18) }), Grass, p => 0.35f, 0f, 3f, 1.4f, 1f);
        }
    });

    public static PaperSprite GoldRocks() => Paint("Goldader", 340, 170, HousePx, s =>
    {
        var rocks = new[] { (new Vector2(110, 60), new Vector2(100, 58)), (new Vector2(230, 50), new Vector2(96, 48)), (new Vector2(170, 90), new Vector2(80, 70)) };
        s.Fill(p => { float d = 1e9f; foreach (var (c, r) in rocks) d = Mathf.Min(d, Ell(p, c, r)); return Mathf.Max(d, -p.y); }, StoneBlue,
            p => Mathf.Clamp01((p - new Vector2(130, 150)).magnitude / 240f) * 0.8f + Noise(p * 0.05f) * 0.15f, 40f, 4.5f, 2.8f, 8f);
        s.InkWhere(p => { float d = 1e9f; foreach (var (c, r) in rocks) d = Mathf.Min(d, Ell(p, c, r)); return d + 4; }, Cracks);
    });

    public static PaperSprite GoldShard() => Paint("Goldkristall", 40, 70, HousePx * 1.4f, s =>
    {
        var shard = new[] { new Vector2(8, 2), new Vector2(32, 2), new Vector2(36, 44), new Vector2(20, 68), new Vector2(4, 44) };
        s.Fill(p => Poly(p, shard), GoldC, p => p.x > 20 ? 0.45f : 0.1f, 60f, 3.5f);
        s.Ink(p => Cap(p, new Vector2(20, 4), new Vector2(20, 66), 0.8f));
    });

    // ================================================================= ground
    // A tileable meadow: hand-tinted green with little ink tufts, no seams.
    public static Material Meadow(float worldSize)
    {
        const int N = 512;
        var px = new Color32[N * N];
        var rows = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                var p = new Vector2(x, y);
                float n = TileNoise(p, 64) * 0.6f + TileNoise(p, 16) * 0.4f;
                // a little darker and duller than the cut-outs, so units and buildings stand out
                var g = Color.Lerp(Grass, Color.gray * 0.9f, 0.3f) * 0.86f;
                var c = Color.Lerp(g * 0.94f, g * 1.04f, n);
                c = Color.Lerp(c, Hex("#B3BE78"), Mathf.Clamp01(TileNoise(p, 128) - 0.55f) * 1.2f);
                c *= 0.95f + 0.05f * Hash(x * 7 % N, y * 13 % N);
                rows[y * N + x] = c;
            }
        // ink tufts, one per cell, wrapping at the edges
        const int cw = 22, ch = 20;
        for (int cy = 0; cy < N / ch + 1; cy++)
            for (int cx = 0; cx < N / cw + 1; cx++)
            {
                float h = Hash(cx * 31 + 7, cy * 17 + 3);
                if (h < 0.62f) continue;
                var o = new Vector2(cx * cw + Hash(cy, cx) * 14f, cy * ch + Hash(cx + 5, cy + 9) * 8f);
                float len = 4 + h * 4;
                for (int k = -1; k <= 1; k++)
                {
                    var a = o + new Vector2(k * 2.2f, 0);
                    var b = a + new Vector2(k * 1.6f + 0.6f, len - Mathf.Abs(k) * 1.5f);
                    for (int yy = -2; yy <= (int)len + 2; yy++)
                        for (int xx = -6; xx <= 8; xx++)
                        {
                            var q = new Vector2(Mathf.Floor(o.x) + xx + 0.5f, Mathf.Floor(o.y) + yy + 0.5f);
                            float d = Cap(q, a, b, 0.55f);
                            float cov = Mathf.Clamp01(0.5f - d);
                            if (cov <= 0f) continue;
                            int ix = ((int)q.x % N + N) % N, iy = ((int)q.y % N + N) % N;
                            rows[iy * N + ix] = Color.Lerp(rows[iy * N + ix], Ink, cov * 0.25f);
                        }
                }
            }
        for (int i = 0; i < px.Length; i++) { var c = rows[i]; c.a = 1f; px[i] = c; }
        var tex = SavePng("Wiese", px, TextureWrapMode.Repeat, N, N);
        var m = CardMaterial("Wiese", tex, clip: false);
        m.SetTextureScale("_BaseMap", Vector2.one / worldSize);
        m.SetFloat("_Cull", 2f);
        return m;
    }

    // The sand of a Sammelplatz, lying on the meadow in front of a Haupthaus:
    // pale sand with pebbles and faint rake marks, its edges ragged and inked
    // like the road's. `wM` x `hM` world metres (x across the picture).
    public static Material SandYard(float wM, float hM)
    {
        const float k = 20f; // pixels per metre
        int W = Mathf.CeilToInt(wM * k), H = Mathf.CeilToInt(hM * k);
        var sand = Color.Lerp(Dirt, Straw, 0.35f);
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = new Vector2(x, y);
                // distance inside the ragged edge, in pixels
                float d = Mathf.Min(
                    Mathf.Min(x - (10 + TileNoise1(y, H, 36) * 14), (W - 1 - x) - (10 + TileNoise1(y + 300, H, 36) * 14)),
                    Mathf.Min(y - (10 + TileNoise1(x + 600, W, 36) * 14), (H - 1 - y) - (10 + TileNoise1(x + 900, W, 36) * 14)));
                Color c = sand * (0.93f + 0.07f * TileNoise(p, 32));
                c = Color.Lerp(c * 0.9f, c, Mathf.Clamp01(d / 30f)); // a little darker towards the rim
                if (Mathf.Abs(Mathf.Sin((x + TileNoise1(y, H, 48) * 10f) * 0.42f)) > 0.97f) c = Color.Lerp(c, Ink, 0.12f); // rake marks
                if (Hash(x, y) > 0.986f) c = Color.Lerp(c, Ink, 0.55f);
                if (Hash(x / 3, y / 3 + 51) > 0.992f) c = Color.Lerp(c, Ink, 0.45f);
                if (d > -0.5f && d < 2.4f) c = Color.Lerp(c, Ink, 0.85f);
                c.a = d > 0 ? 1f : 0f;
                px[y * W + x] = c;
            }
        var tex = SavePng("Sammelplatz", px, TextureWrapMode.Clamp, W, H);
        var m = CardMaterial("Sammelplatz", tex);
        m.SetFloat("_Cull", 0f);
        return m;
    }

    // The dirt road: u runs along it (tiles), v across it with ragged inked edges.
    public static Material Road()
    {
        const int W = 512, H = 256;
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                var p = new Vector2(x, y);
                float edge = 26 + TileNoise1(x, W, 40) * 26;
                float d = Mathf.Min(y - edge, (H - 1 - y) - (26 + TileNoise1(x + 200, W, 40) * 26));
                Color c = Dirt * (0.92f + 0.08f * TileNoise(p, 32));
                float k = Mathf.Clamp01(1f - Mathf.Abs(y - H * 0.5f) / (H * 0.5f));
                c = Color.Lerp(c * 0.86f, c, k);
                if (Hash(x, y) > 0.985f) c = Color.Lerp(c, Ink, 0.6f);
                if (Hash(x / 3, y / 3 + 77) > 0.993f) c = Color.Lerp(c, Ink, 0.5f);
                // wheel ruts
                foreach (var ry in new[] { H * 0.36f, H * 0.64f })
                    if (Mathf.Abs(y - ry + TileNoise1(x, W, 64) * 6) < 1.2f) c = Color.Lerp(c, Ink, 0.45f);
                float a = d > 0 ? 1f : 0f;
                if (d > -0.5f && d < 2.4f) c = Color.Lerp(c, Ink, 0.85f);
                c.a = a;
                px[y * W + x] = c;
            }
        var tex = SavePng("Weg", px, TextureWrapMode.Repeat, W, H);
        var m = CardMaterial("Weg", tex);
        m.SetFloat("_Cull", 2f);
        return m;
    }

    // ================================================================= painter
    public class Sheet
    {
        public readonly int w, h;
        readonly float k; // pixels per cu
        readonly Color[] col;
        readonly float[] cov;
        const int Block = 8;

        public Sheet(float wCu, float hCu, float pxPerCu)
        {
            k = pxPerCu;
            w = Mathf.Max(4, Mathf.CeilToInt(wCu * k));
            h = Mathf.Max(4, Mathf.CeilToInt(hCu * k));
            col = new Color[w * h];
            cov = new float[w * h];
        }

        Vector2 Cu(int x, int y) => new Vector2((x + 0.5f) / k, (y + 0.5f) / k);

        // every pixel whose (pixel) distance to the shape is below `reach`
        void Each(Func<Vector2, float> sdf, float reach, Action<int, int, Vector2, float> f)
        {
            float skip = Block * 0.7072f + reach + 1f;
            for (int by = 0; by < h; by += Block)
                for (int bx = 0; bx < w; bx += Block)
                {
                    var c = new Vector2((bx + Block * 0.5f) / k, (by + Block * 0.5f) / k);
                    if (sdf(c) * k > skip) continue;
                    int ex = Mathf.Min(bx + Block, w), ey = Mathf.Min(by + Block, h);
                    for (int y = by; y < ey; y++)
                        for (int x = bx; x < ex; x++)
                        {
                            var p = Cu(x, y);
                            float d = sdf(p) * k;
                            if (d > reach) continue;
                            f(x, y, p, d);
                        }
                }
        }

        // Ink outline, hatching whose density follows shade (0 light .. 1 dark,
        // plus darker towards the edge) over a pale wash of `tint`.
        public void Fill(Func<Vector2, float> sdf, Color tint, Func<Vector2, float> shade, float angle = 45f, float spacing = 4.5f, float outline = 2.6f, float edge = 8f)
        {
            if (PaperArt.Pencil) { PencilFill(sdf, tint, shade, angle, spacing, outline, edge); return; }
            var d1 = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            var d2 = new Vector2(Mathf.Cos((angle + 72f) * Mathf.Deg2Rad), Mathf.Sin((angle + 72f) * Mathf.Deg2Rad));
            Each(sdf, 1f, (x, y, p, d) =>
            {
                var q = new Vector2(x + 0.5f, y + 0.5f);
                float a = Mathf.Clamp01(0.5f - d);
                float s = Mathf.Clamp01(shade(p) + (edge > 0 ? Mathf.Clamp01(1f + d / edge) * 0.3f : 0f));
                float wob = Mathf.Sin(q.x * 0.09f + q.y * 0.06f) * 1.1f + Mathf.Sin(q.y * 0.21f) * 0.3f;
                float ink = Line(Frac((Vector2.Dot(q, d1) + wob) / spacing), s * 0.6f, spacing);
                if (s > 0.5f) ink = Mathf.Max(ink, Line(Frac((Vector2.Dot(q, d2) + wob) / spacing), (s - 0.5f) * 0.85f, spacing));
                if (outline > 0f && -d < outline + 0.5f) ink = Mathf.Max(ink, Mathf.Clamp01(outline + 0.5f + d));
                var c = tint * (0.93f + 0.07f * Noise(q * 0.35f));
                c = Color.Lerp(c, PaperArt.Ink, ink * 0.88f);
                int i = y * w + x;
                col[i] = cov[i] > 0f ? Color.Lerp(col[i], c, a) : c;
                cov[i] = Mathf.Max(cov[i], a);
            });
        }

        // The same shape drawn in pencil: white paper, graphite hatching whose
        // density follows how dark the color is plus the shade, a second
        // direction for the darkest parts, a sketchy doubled outline, grain.
        void PencilFill(Func<Vector2, float> sdf, Color tint, Func<Vector2, float> shade, float angle, float spacing, float outline, float edge)
        {
            float dark = 1f - (tint.r * 0.299f + tint.g * 0.587f + tint.b * 0.114f);
            float gap = Mathf.Max(2.6f, spacing * 0.8f);
            var d1 = new Vector2(Mathf.Cos(angle * Mathf.Deg2Rad), Mathf.Sin(angle * Mathf.Deg2Rad));
            var d2 = new Vector2(Mathf.Cos((angle + 62f) * Mathf.Deg2Rad), Mathf.Sin((angle + 62f) * Mathf.Deg2Rad));
            var jitter = new Vector2(1.3f, -0.9f); // the second, slightly missed outline
            Each(sdf, 2f, (x, y, p, d) =>
            {
                var q = new Vector2(x + 0.5f, y + 0.5f);
                float a = Mathf.Clamp01(0.5f - d);
                float s = Mathf.Clamp01(dark * 0.95f + shade(p) * 0.5f + (edge > 0 ? Mathf.Clamp01(1f + d / edge) * 0.2f : 0f));
                float wob = Mathf.Sin(q.x * 0.07f + q.y * 0.05f) * 1.4f + (Noise(q * 0.08f) - 0.5f) * 2f;
                // strokes: lines along d1, broken where the pencil lifts
                float t1 = Vector2.Dot(q, d1) + wob;
                float lift = Mathf.Clamp01(Noise(new Vector2(Vector2.Dot(q, new Vector2(-d1.y, d1.x)) * 0.018f, Mathf.Floor(t1 / gap) * 3.1f)) * 2.4f - 0.2f);
                float ink = Line(Frac(t1 / gap), 0.08f + s * 0.45f, gap) * lift * Mathf.Clamp01(s * 3f) * (0.55f + 0.45f * s);
                if (s > 0.55f) ink = Mathf.Max(ink, Line(Frac((Vector2.Dot(q, d2) + wob) / (gap * 1.2f)), 0.08f + (s - 0.55f) * 0.8f, gap * 1.2f) * (0.5f + 0.5f * s));
                ink = Mathf.Max(ink, s * s * 0.45f); // graphite rubbed into the paper
                if (outline > 0f)
                {
                    float o1 = Mathf.Clamp01(outline * 0.7f + 0.5f - Mathf.Abs(d + outline * 0.35f)) * (0.8f + 0.2f * Noise(q * 0.3f));
                    float dj = sdf(p + jitter / k) * k;
                    float o2 = Mathf.Clamp01(0.9f - Mathf.Abs(dj + 0.6f)) * 0.45f * Noise(q * 0.05f + new Vector2(7f, 3f));
                    ink = Mathf.Max(ink, Mathf.Max(o1, o2));
                }
                float grain = 0.7f + 0.3f * Noise(q * 0.9f);
                var c = Color.Lerp(PencilPaper, Graphite, Mathf.Clamp01(ink * grain));
                int i = y * w + x;
                if (d > 0.5f)
                {
                    // the outline overshooting the shape: on the paper round it
                    if (cov[i] <= 0f) return;
                    col[i] = Color.Lerp(col[i], Graphite, Mathf.Clamp01(ink * grain) * 0.6f);
                    return;
                }
                col[i] = cov[i] > 0f ? Color.Lerp(col[i], c, a) : c;
                cov[i] = Mathf.Max(cov[i], a);
            });
        }

        // solid ink (pupils, strokes, exclamation marks)
        public void Ink(Func<Vector2, float> sdf)
        {
            var ink = PaperArt.Pencil ? Graphite : PaperArt.Ink;
            Each(sdf, 1f, (x, y, p, d) =>
            {
                float a = Mathf.Clamp01(0.5f - d);
                int i = y * w + x;
                col[i] = cov[i] > 0f ? Color.Lerp(col[i], ink, a) : ink;
                cov[i] = Mathf.Max(cov[i], a);
            });
        }

        // extra ink lines (joints, planks, tiles) inside a shape
        public void InkWhere(Func<Vector2, float> mask, Func<Vector2, float> amount)
        {
            Each(mask, 0f, (x, y, p, d) =>
            {
                float v = amount(p);
                if (v <= 0f) return;
                int i = y * w + x;
                if (PaperArt.Pencil) { col[i] = Color.Lerp(col[i], Graphite, v * 0.6f * (0.6f + 0.4f * Noise(new Vector2(x, y) * 0.9f))); return; }
                col[i] = Color.Lerp(col[i], PaperArt.Ink, v * 0.85f);
            });
        }

        // White scissor-cut border of `border` px with a ragged edge.
        public Color32[] Finish(int border)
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
            var px = new Color32[w * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    var p = new Vector2(x, y);
                    float edgeAt = border + (Noise(p * 0.15f) - 0.5f) * border * 0.7f;
                    bool inPaper = border > 0 && dist[i] <= edgeAt;
                    var paper = (Pencil ? PencilPaper : PaperColor) * (0.95f + 0.05f * Noise(p * 0.4f));
                    if (border > 0 && dist[i] > edgeAt - 1.2f && dist[i] <= edgeAt) paper = Color.Lerp(paper, Hex("#B9AC8E"), 0.7f);
                    Color c = cov[i] > 0f ? Color.Lerp(paper, col[i], cov[i]) : paper;
                    c.a = cov[i] > 0.5f || inPaper ? 1f : 0f;
                    px[i] = c;
                }
            // the transparent rim takes its neighbor's color, so mipmaps don't bleed dark
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (px[i].a > 0) continue;
                    px[i] = new Color32(PaperColor32.r, PaperColor32.g, PaperColor32.b, 0);
                }
            lastW = w;
            lastH = h;
            return px;
        }
    }

    static readonly Color32 PaperColor32 = (Color32)Hex("#F3EAD3");

    static float Line(float t, float width, float spacing)
    {
        float dist = Mathf.Min(t, 1f - t) * spacing;
        return Mathf.Clamp01(width * spacing * 0.5f - dist + 0.5f);
    }

    static float Bricks(Vector2 p, float rowH, float brickW)
    {
        float row = Mathf.Floor(p.y / rowH);
        float yy = p.y - row * rowH;
        float xx = Mathf.Repeat(p.x + (row % 2) * brickW * 0.5f, brickW);
        return yy < 1.6f || xx < 1.6f ? 1f : 0f;
    }

    static float Tiles(Vector2 p, float y0, float rowH, float tileW)
    {
        float row = Mathf.Floor((p.y - y0) / rowH);
        float yy = p.y - y0 - row * rowH;
        float xx = Mathf.Repeat(p.x + (row % 2) * tileW * 0.5f, tileW) - tileW * 0.5f;
        float arc = Mathf.Abs(new Vector2(xx, (yy - rowH * 0.15f) * 1.7f).magnitude - tileW * 0.5f);
        return (arc < 1.3f && yy < rowH * 0.6f) || yy < 1.2f ? 1f : 0f;
    }

    static float Cracks(Vector2 p)
    {
        float n = Noise(p * 0.035f) + 0.5f * Noise(p * 0.08f + new Vector2(5, 3));
        return Mathf.Abs(Frac(n * 3f) - 0.5f) < 0.018f ? 1f : 0f;
    }

    static float GrassTufts(Vector2 p, float k)
    {
        int cx = Mathf.FloorToInt(p.x / 16f), cy = Mathf.FloorToInt(p.y / 14f);
        if (Hash(cx, cy) < 0.45f) return 0f;
        var o = new Vector2(cx * 16f + 3 + Hash(cy, cx) * 9f, cy * 14f + 2);
        float d = Mathf.Min(Cap(p, o, o + new Vector2(-2, 8), 0.7f), Cap(p, o + new Vector2(3, 0), o + new Vector2(5, 7), 0.7f));
        return d < 0 ? k : 0f;
    }

    static float Stipple(Vector2 p, float k) => Hash(Mathf.FloorToInt(p.x / 5f), Mathf.FloorToInt(p.y / 5f)) > 0.94f && Circ(new Vector2(Frac(p.x / 5f), Frac(p.y / 5f)), new Vector2(0.5f, 0.5f), 0.3f) < 0 ? k : 0f;

    // ================================================================= shapes (cu)
    public static float Circ(Vector2 p, Vector2 c, float r) => (p - c).magnitude - r;
    public static float Ell(Vector2 p, Vector2 c, Vector2 r)
    {
        var q = new Vector2((p.x - c.x) / r.x, (p.y - c.y) / r.y);
        return (q.magnitude - 1f) * Mathf.Min(r.x, r.y);
    }
    public static float Box(Vector2 p, Vector2 c, Vector2 half)
    {
        Vector2 q = new Vector2(Mathf.Abs(p.x - c.x), Mathf.Abs(p.y - c.y)) - half;
        return Vector2.Max(q, Vector2.zero).magnitude + Mathf.Min(Mathf.Max(q.x, q.y), 0f);
    }
    public static float Cap(Vector2 p, Vector2 a, Vector2 b, float r)
    {
        Vector2 pa = p - a, ba = b - a;
        float t = Mathf.Clamp01(Vector2.Dot(pa, ba) / Mathf.Max(1e-5f, ba.sqrMagnitude));
        return (pa - ba * t).magnitude - r;
    }
    public static float Poly(Vector2 p, Vector2[] v)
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
    public static float Hash(int x, int y)
    {
        uint h = (uint)(x * 374761393 + y * 668265263);
        h = (h ^ (h >> 13)) * 1274126177u;
        return (h ^ (h >> 16)) / (float)uint.MaxValue;
    }
    public static float Noise(Vector2 p)
    {
        int x = Mathf.FloorToInt(p.x), y = Mathf.FloorToInt(p.y);
        float fx = p.x - x, fy = p.y - y;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        return Mathf.Lerp(Mathf.Lerp(Hash(x, y), Hash(x + 1, y), fx), Mathf.Lerp(Hash(x, y + 1), Hash(x + 1, y + 1), fx), fy);
    }
    // value noise that repeats every 512 px, cells of `cell` px
    static float TileNoise(Vector2 p, int cell)
    {
        int n = 512 / cell;
        float gx = p.x / cell, gy = p.y / cell;
        int x = Mathf.FloorToInt(gx), y = Mathf.FloorToInt(gy);
        float fx = gx - x, fy = gy - y;
        fx = fx * fx * (3 - 2 * fx); fy = fy * fy * (3 - 2 * fy);
        float H(int a, int b) => Hash(((a % n) + n) % n + cell * 1000, ((b % n) + n) % n);
        return Mathf.Lerp(Mathf.Lerp(H(x, y), H(x + 1, y), fx), Mathf.Lerp(H(x, y + 1), H(x + 1, y + 1), fx), fy);
    }
    static float TileNoise1(float x, int period, int cell)
    {
        int n = period / cell;
        float g = x / cell;
        int i = Mathf.FloorToInt(g);
        float f = g - i;
        f = f * f * (3 - 2 * f);
        float H(int a) => Hash(((a % n) + n) % n, cell * 31);
        return Mathf.Lerp(H(i), H(i + 1), f);
    }
    public static Color Hex(string hex) { ColorUtility.TryParseHtmlString(hex, out var c); return c; }
}
