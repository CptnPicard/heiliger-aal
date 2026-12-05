using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.AI;

// One-off exporter from the old Unity project (LaneDefense) to the web game:
// writes web/data/scene.json (every template, both castles, gold veins and the
// world as node trees, plus the content definitions) for Three.js.
// Coordinates are converted to Three.js (right-handed): z is mirrored.
// Run in the Unity project:
//   unity command --project-path <unity project> script run --file <this file> --entry ExportWeb.Run --args '["<out dir>"]'
public static class ExportWeb
{
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    static StringBuilder sb;

    public static string Run(string outDir)
    {
        EditorSceneManager.OpenScene("Assets/Scenes/Main.unity");
        var loop = Object.FindAnyObjectByType<GameLoop>(FindObjectsInactive.Include);
        sb = new StringBuilder();
        sb.Append("{");

        // ---- content
        Key("units"); sb.Append("[");
        for (int i = 0; i < loop.units.Length; i++)
        {
            var u = loop.units[i];
            if (i > 0) sb.Append(",");
            sb.Append("{");
            Str("name", u.name); Str("blurb", u.blurb); Num("trainTime", u.trainTime);
            Col("iconColor", u.iconColor); Str("icon", u.icon ? u.icon.name : ""); Str("template", u.template.name, last: true);
            sb.Append("}");
        }
        sb.Append("],");
        Key("buildings"); sb.Append("[");
        for (int i = 0; i < loop.buildings.Length; i++)
        {
            var b = loop.buildings[i];
            if (i > 0) sb.Append(",");
            sb.Append("{");
            Str("name", b.name); Str("blurb", b.blurb); Num("gold", b.gold); Num("buildTime", b.buildTime);
            Str("kind", b.kind.ToString()); Num("radius", b.radius); Num("cells", b.cells); Num("trains", b.trains);
            Col("iconColor", b.iconColor); Str("icon", b.icon ? b.icon.name : ""); Str("template", b.template.name, last: true);
            sb.Append("}");
        }
        sb.Append("],");

        // ---- templates (units and buildings)
        var templates = GameObject.Find("Gameplay").transform.Find("Templates");
        Key("templates"); sb.Append("{");
        bool first = true;
        foreach (Transform t in templates)
        {
            if (!first) sb.Append(",");
            first = false;
            Key(t.name);
            sb.Append("{");
            Key("stats"); Stats(t.gameObject); sb.Append(",");
            Key("root"); Node(t, true);
            sb.Append("}");
        }
        sb.Append("},");

        // ---- castles, veins, world
        Key("castles"); sb.Append("[");
        Node(loop.playerCastle.transform, true); sb.Append(",");
        Node(loop.enemyCastle.transform, true);
        sb.Append("],");
        Key("castleStats"); Stats(loop.playerCastle.gameObject); sb.Append(",");
        Key("deposits"); sb.Append("[");
        first = true;
        foreach (var d in Object.FindObjectsByType<GoldDeposit>(FindObjectsInactive.Include))
        {
            if (!first) sb.Append(",");
            first = false;
            sb.Append("{");
            Num("amount", d.amount);
            Key("root"); Node(d.transform, true);
            sb.Append("}");
        }
        sb.Append("],");
        Key("world"); Node(GameObject.Find("World").transform, true); sb.Append(",");
        Key("clouds"); Node(GameObject.Find("CloudShadows").transform, true); sb.Append(",");

        // ---- the road mesh (in Three.js coordinates)
        var road = GameObject.Find("World").transform.Find("Road").GetComponent<MeshFilter>().sharedMesh;
        Key("roadMesh"); sb.Append("{");
        Key("pos"); sb.Append("[" + string.Join(",", road.vertices.Select(v => F(v.x) + "," + F(v.y) + "," + F(-v.z))) + "],");
        Key("uv"); sb.Append("[" + string.Join(",", road.uv.Select(v => F(v.x) + "," + F(v.y))) + "],");
        Key("index"); sb.Append("[" + string.Join(",", road.triangles) + "]");
        sb.Append("},");

        // ---- HUD sprites: 9-slice borders
        var hud = Object.FindAnyObjectByType<Hud>(FindObjectsInactive.Include);
        Key("hudSprites"); sb.Append("{");
        first = true;
        foreach (var f in typeof(HudArt).GetFields())
        {
            var sp = f.GetValue(hud.art) as Sprite;
            if (sp == null) continue;
            if (!first) sb.Append(",");
            first = false;
            Key(f.Name);
            sb.Append("{");
            Str("file", System.IO.Path.GetFileName(AssetDatabase.GetAssetPath(sp.texture)));
            Key("size"); sb.Append("[" + F(sp.rect.width) + "," + F(sp.rect.height) + "],");
            Key("border"); sb.Append("[" + F(sp.border.x) + "," + F(sp.border.y) + "," + F(sp.border.z) + "," + F(sp.border.w) + "]");
            sb.Append("}");
        }
        sb.Append("},");
        Key("mapRect"); sb.Append("[" + F(hud.mapRect.x) + "," + F(hud.mapRect.y) + "," + F(hud.mapRect.z) + "," + F(hud.mapRect.w) + "],");
        Key("cursorHotspot"); sb.Append("[" + F(hud.cursorHotspot.x) + "," + F(hud.cursorHotspot.y) + "]");

        sb.Append("}");
        Directory.CreateDirectory(outDir);
        File.WriteAllText(System.IO.Path.Combine(outDir, "scene.json"), sb.ToString());
        return "wrote " + System.IO.Path.Combine(outDir, "scene.json") + " (" + sb.Length / 1024 + " KB)";
    }

    // numeric fields of the gameplay components (Unit and subclasses, Health, Tower, ...)
    static void Stats(GameObject go)
    {
        sb.Append("{");
        bool first = true;
        foreach (var c in go.GetComponents<Component>())
        {
            if (c is Transform || c is Renderer || c is MeshFilter || c is Collider) continue;
            var fields = new List<string>();
            if (c is NavMeshAgent a)
            {
                fields.Add("\"speed\":" + F(a.speed));
                fields.Add("\"radius\":" + F(a.radius));
            }
            else if (c is NavMeshObstacle o)
            {
                fields.Add("\"size\":[" + F(o.size.x) + "," + F(o.size.y) + "," + F(o.size.z) + "]");
                fields.Add("\"radius\":" + F(o.radius));
                fields.Add("\"shape\":\"" + o.shape + "\"");
            }
            else
            {
                for (var type = c.GetType(); type != null && type != typeof(MonoBehaviour); type = type.BaseType)
                    foreach (var f in type.GetFields(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.DeclaredOnly))
                    {
                        var v = f.GetValue(c);
                        string s = v switch
                        {
                            float fl => F(fl),
                            int i => i.ToString(Inv),
                            bool bo => bo ? "true" : "false",
                            string st => "\"" + Esc(st) + "\"",
                            string[] arr => "[" + string.Join(",", arr.Select(x => "\"" + Esc(x) + "\"")) + "]",
                            System.Enum e => "\"" + e + "\"",
                            Transform tr => "\"" + PathOf(tr, go.transform) + "\"",
                            Vector3 v3 => "[" + F(v3.x) + "," + F(v3.y) + "," + F(-v3.z) + "]",
                            _ => null,
                        };
                        if (s != null) fields.Add("\"" + f.Name + "\":" + s);
                    }
            }
            if (fields.Count == 0) continue;
            if (!first) sb.Append(",");
            first = false;
            sb.Append("\"" + c.GetType().Name + "\":{" + string.Join(",", fields) + "}");
        }
        sb.Append("}");
    }

    static string PathOf(Transform t, Transform root)
    {
        var parts = new List<string>();
        for (var x = t; x != null && x != root; x = x.parent) parts.Insert(0, x.name);
        return string.Join("/", parts);
    }

    // One node: name, local transform (Three.js coordinates), what it draws, children.
    static void Node(Transform t, bool root)
    {
        sb.Append("{");
        Str("n", t.name);
        var p = t.localPosition; var q = t.localRotation; var s = t.localScale;
        if (p != Vector3.zero) { Key("p"); sb.Append("[" + F(p.x) + "," + F(p.y) + "," + F(-p.z) + "],"); }
        if (q != Quaternion.identity) { Key("q"); sb.Append("[" + F(-q.x) + "," + F(-q.y) + "," + F(q.z) + "," + F(q.w) + "],"); }
        if (s != Vector3.one) { Key("s"); sb.Append("[" + F(s.x) + "," + F(s.y) + "," + F(s.z) + "],"); }
        if (!t.gameObject.activeSelf && !root) { Key("off"); sb.Append("1,"); }
        var face = t.GetComponent<PaperFacing>();
        if (face) { Key("face"); sb.Append(face.flip ? "2," : "1,"); }
        var spin = t.GetComponent<Spinner>();
        if (spin) { Key("spin"); sb.Append("[" + F(spin.degreesPerSecond.z) + "," + F(spin.bobAmplitude) + "," + F(spin.bobSpeed) + "],"); }
        var mr = t.GetComponent<MeshRenderer>();
        var mf = t.GetComponent<MeshFilter>();
        if (mr && mf && mf.sharedMesh)
        {
            var m = mr.sharedMaterial;
            Key("mesh"); sb.Append("\"" + mf.sharedMesh.name + "\",");
            if (m)
            {
                var tex = m.HasProperty("_BaseMap") ? m.GetTexture("_BaseMap") : m.mainTexture;
                if (tex) Str("tex", System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(tex)));
                Str("mat", m.name);
                if (m.HasProperty("_BaseColor")) Col("color", m.GetColor("_BaseColor"));
                else if (m.HasProperty("_Color")) Col("color", m.GetColor("_Color"));
                if (m.HasProperty("_BaseMap"))
                {
                    var ts = m.GetTextureScale("_BaseMap");
                    if (ts != Vector2.one) { Key("tile"); sb.Append("[" + F(ts.x) + "," + F(ts.y) + "],"); }
                }
                if (m.IsKeywordEnabled("_EMISSION")) { Key("glow"); sb.Append("1,"); }
                if (m.renderQueue >= 3000) { Key("blend"); sb.Append("1,"); }
            }
            Key("shadow"); sb.Append(mr.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off ? "0," : "1,");
        }
        // team cards: which picture each team shows
        var tint = t.GetComponent<TeamTint>();
        if (tint && tint.cards != null && tint.cards.Length > 0)
        {
            Key("team"); sb.Append("[");
            for (int i = 0; i < tint.cards.Length; i++)
            {
                if (i > 0) sb.Append(",");
                sb.Append("[\"" + PathOf(tint.cards[i].transform, t) + "\",\"" + TexName(tint.allyCards[i]) + "\",\"" + TexName(tint.enemyCards[i]) + "\"]");
            }
            sb.Append("],");
        }
        Key("k"); sb.Append("[");
        bool first = true;
        foreach (Transform c in t)
        {
            if (c.GetComponent<ParticleSystem>() || c.GetComponent<LineRenderer>() || c.GetComponent<Light>()) continue;
            if (!first) sb.Append(",");
            first = false;
            Node(c, false);
        }
        sb.Append("]}");
    }

    static string TexName(Material m)
    {
        var tex = m ? m.GetTexture("_BaseMap") : null;
        return tex ? System.IO.Path.GetFileNameWithoutExtension(AssetDatabase.GetAssetPath(tex)) : "";
    }

    static string F(float f) => System.Math.Round(f, 4).ToString("0.####", Inv);
    static string Esc(string s) => (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"").Replace("\n", "\\n");
    static void Key(string k) => sb.Append("\"" + Esc(k) + "\":");
    static void Str(string k, string v, bool last = false) { Key(k); sb.Append("\"" + Esc(v) + "\"" + (last ? "" : ",")); }
    static void Num(string k, float v) { Key(k); sb.Append(F(v) + ","); }
    static void Col(string k, Color c) { Key(k); sb.Append("[" + F(c.r) + "," + F(c.g) + "," + F(c.b) + "," + F(c.a) + "],"); }
}
