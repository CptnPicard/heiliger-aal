using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// One button of the command card (bottom right of the HUD).
public class Command
{
    public int slot;
    public string name, blurb;
    public int gold, wood;
    public Color icon = Palette.Gold;
    public Sprite sprite;              // the picture in the slot; null = a coloured diamond
    public string reason;              // why it is greyed out; null = usable
    public float progress = -1f;       // 0..1 shown as a bar, -1 = none
    public bool active;                // highlighted (e.g. the building being placed)
    public Action run;
    public bool Enabled => reason == null;
}

// Controls of a building game: the units fight on their own, the player builds.
//   The command card always offers every building (keys Q W E R / A S D F / Y X C V).
//   Choosing one shows the chessboard of our half; left click places it (Shift:
//   more of the same, drag with a Mauer: a whole row of wall). Right click / Esc
//   cancel. Left click on anything shows it in the info panel; on one of our
//   buildings the card offers "Abreißen". Space: camera to the Haupthaus.
//   1 / 2 (or the toggles above the minimap): the army gathers on the
//   Sammelplatz in front of the Haupthaus / attacks the enemy Haupthaus;
//   3 / 4 / 5: its formation there: Speerspitze, Reihen, Chaos.
//   Esc pauses, any key starts, R restarts.
public class InputRouter : MonoBehaviour
{
    public Camera cam;
    public LayerMask clickMask = ~0;
    public Material ghostMaterial;
    public Material boardMaterial; // unlit, vertex coloured: the chessboard

    public static InputRouter Instance { get; private set; }

    public readonly List<Unit> Units = new List<Unit>();   // nobody commands units any more: stays empty
    public Health Focus { get; private set; }               // the one thing shown in the info panel
    public GoldDeposit Deposit { get; private set; }
    public readonly Command[] Card = new Command[12];
    public bool Dragging => false;
    public Rect DragRect => default;
    public string ModeHint { get; private set; }
    public BuildingDef Placing => mode == Mode.Place ? placeDef : null;

    static readonly Key[] SlotKeys = { Key.Q, Key.W, Key.E, Key.R, Key.A, Key.S, Key.D, Key.F, Key.Z, Key.X, Key.C, Key.V };

    enum Mode { None, Place }
    Mode mode;
    BuildingDef placeDef;
    readonly Dictionary<BuildingDef, GameObject> ghosts = new Dictionary<BuildingDef, GameObject>();
    GameObject ghost, ghostHolder;
    MaterialPropertyBlock ghostBlock;
    bool ghostValid;
    Placement.Spot ghostSpot;
    bool painting;            // left button held while placing walls
    Vector2Int lastPainted = new Vector2Int(-99, -99);

    Material lineMat;
    readonly List<LineRenderer> rings = new List<LineRenderer>();
    int ringsUsed;

    public static string KeyLabel(int slot)
    {
        var kb = Keyboard.current;
        if (kb == null) return SlotKeys[slot].ToString();
        string s = kb[SlotKeys[slot]].displayName;
        return string.IsNullOrEmpty(s) ? SlotKeys[slot].ToString() : s.ToUpperInvariant();
    }

    void Awake() => Instance = this;

    // ------------------------------------------------------------------ frame
    void Update()
    {
        var loop = GameLoop.Instance;
        var kb = Keyboard.current;
        var mouse = Mouse.current;
        if (loop == null) return;

        switch (loop.State)
        {
            case RunState.Ready:
                break; // the lobby on the title screen starts the game
            case RunState.Running:
                if (Focus != null && (Focus.IsDead || !Focus.isActiveAndEnabled)) Focus = null;
                if (kb != null && kb.escapeKey.wasPressedThisFrame)
                {
                    Sfx.Play("click", 0.6f, 0f);
                    if (mode != Mode.None) SetMode(Mode.None);
                    else loop.TogglePause();
                    break;
                }
                BuildCard(loop);
                HandleKeys(kb);
                HandleMouse(mouse, kb);
                break;
            case RunState.Paused:
                if (kb != null && kb.escapeKey.wasPressedThisFrame) { Sfx.Play("click", 0.6f, 0f); loop.TogglePause(); }
                break;
            case RunState.Won:
            case RunState.Lost:
                if (kb != null && (kb.rKey.wasPressedThisFrame || kb.enterKey.wasPressedThisFrame)) loop.Restart();
                break;
        }
        if (loop.State != RunState.Running && mode != Mode.None) SetMode(Mode.None);
        if (loop.State != RunState.Running) SetHover(null);
        DrawIndicators(loop.State == RunState.Running || loop.State == RunState.Paused);
        DrawBoard(loop.State == RunState.Running || loop.State == RunState.Paused, loop.State == RunState.Running && mode == Mode.Place);
    }

    // ------------------------------------------------------------------ selection
    public void ClearSelection()
    {
        Units.Clear();
        Focus = null;
        Deposit = null;
    }

    void Select(Health h)
    {
        ClearSelection();
        Focus = h;
        if (h && h.TryGetComponent<Unit>(out var u)) u.OnSelected();
    }

    // ------------------------------------------------------------------ picking
    bool Ground(Vector2 mp, out Vector3 point)
    {
        point = default;
        if (cam == null) return false;
        Ray ray = cam.ScreenPointToRay(mp);
        var plane = new Plane(Vector3.up, Vector3.zero);
        if (!plane.Raycast(ray, out float enter)) return false;
        point = ray.GetPoint(enter);
        return true;
    }

    float ScreenScore(Vector2 mp, Vector3 center, float worldRadius, float minPx)
    {
        Vector3 sp = cam.WorldToScreenPoint(center);
        if (sp.z <= 0f) return float.MaxValue;
        Vector3 edge = cam.WorldToScreenPoint(center + cam.transform.right * worldRadius);
        float pr = Mathf.Max(minPx * Screen.height / 1080f, Vector2.Distance(sp, edge));
        return Vector2.Distance(mp, sp) / pr;
    }

    Health PickHealth(Vector2 mp, Func<Health, bool> filter)
    {
        Ground(mp, out var g);
        Health bestUnit = null, bestStruct = null;
        float bu = 1f, bs = 1f;
        foreach (var h in Health.All)
        {
            if (h.IsDead || !h.isActiveAndEnabled || (filter != null && !filter(h))) continue;
            if (h.isStructure)
            {
                float s = Mathf.Min(ScreenScore(mp, h.transform.position + Vector3.up * 1.6f, h.radius * 0.9f, 30f),
                                    (g - h.transform.position).Flat().magnitude / (h.radius * 0.95f));
                if (s < bs) { bs = s; bestStruct = h; }
            }
            else
            {
                float s = ScreenScore(mp, h.transform.position + Vector3.up * 0.8f, h.radius + 0.55f, 22f);
                if (s < bu) { bu = s; bestUnit = h; }
            }
        }
        return bestUnit != null ? bestUnit : bestStruct;
    }

    GoldDeposit PickDeposit(Vector2 mp)
    {
        Ground(mp, out var g);
        foreach (var d in GoldDeposit.All)
            if ((g - d.transform.position).Flat().magnitude < 2.4f || ScreenScore(mp, d.transform.position + Vector3.up * 0.6f, 1.8f, 20f) < 1f)
                return d;
        return null;
    }

    // ------------------------------------------------------------------ mouse
    void HandleMouse(Mouse mouse, Keyboard kb)
    {
        if (mouse == null || cam == null) return;
        Vector2 mp = mouse.position.ReadValue();
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool shift = kb != null && kb.shiftKey.isPressed;

        if (mode == Mode.Place) UpdateGhost(mp, overUI);
        UpdateHover(mp, overUI);

        if (mouse.rightButton.wasPressedThisFrame)
        {
            painting = false;
            if (mode != Mode.None) SetMode(Mode.None);
            else if (!overUI) ClearSelection();
            return;
        }

        if (mode == Mode.Place)
        {
            if (mouse.leftButton.wasPressedThisFrame && !overUI)
            {
                painting = placeDef != null && placeDef.kind == BuildingKind.Wall;
                lastPainted = new Vector2Int(-99, -99);
                TryPlace(mp, keepGoing: shift || painting, quiet: false);
            }
            else if (painting && mouse.leftButton.isPressed && !overUI && ghostSpot.min != lastPainted)
                TryPlace(mp, keepGoing: true, quiet: true);
            if (painting && mouse.leftButton.wasReleasedThisFrame)
            {
                painting = false;
                if (!shift) SetMode(Mode.None);
            }
            return;
        }

        if (mouse.leftButton.wasPressedThisFrame && !overUI) ClickSelect(mp);
    }

    void ClickSelect(Vector2 mp)
    {
        var any = PickHealth(mp, null);
        if (any)
        {
            Select(any);
            Sfx.Play("click", 0.4f, 0.1f);
            return;
        }
        var dep = PickDeposit(mp);
        ClearSelection();
        if (dep) Deposit = dep;
    }

    // ------------------------------------------------------------------ keys
    void HandleKeys(Keyboard kb)
    {
        if (kb == null) return;
        if (kb.spaceKey.wasPressedThisFrame)
        {
            var castle = GameLoop.Instance.CastleOf(Side.Me);
            if (castle) RtsCamera.Instance?.JumpTo(castle.transform.position + new Vector3(BuildGrid.Ahead(castle.transform.position) * 10f, 0f, 0f));
            return;
        }
        if (kb.ctrlKey.isPressed || kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed) return;
        if (kb.digit1Key.wasPressedThisFrame) { OrderArmy(Stance.Gather); return; }
        if (kb.digit2Key.wasPressedThisFrame) { OrderArmy(Stance.Attack); return; }
        if (kb.digit3Key.wasPressedThisFrame) { OrderFormation(Formation.Spearhead); return; }
        if (kb.digit4Key.wasPressedThisFrame) { OrderFormation(Formation.Rows); return; }
        if (kb.digit5Key.wasPressedThisFrame) { OrderFormation(Formation.Chaos); return; }
        for (int s = 0; s < SlotKeys.Length; s++)
        {
            if (!kb[SlotKeys[s]].wasPressedThisFrame) continue;
            Run(Card[s]);
            return;
        }
    }

    // the two army toggles: "Sammeln" (1) and "Angriff!" (2)
    public void OrderArmy(Stance s)
    {
        var army = Army.Instance;
        var loop = GameLoop.Instance;
        if (army == null || loop == null || loop.State != RunState.Running) return;
        if (army.Of(Side.Me) == s) { Sfx.Play("click", 0.4f, 0.05f); return; }
        if (NetClient.Puppet) NetGame.Instance?.Order(s);
        else army.Set(Side.Me, s);
        Sfx.Play(s == Stance.Attack ? "horn" : "click", 0.7f, 0f);
        string foe = NetClient.Online ? "von " + NetClient.FoeName : "der " + Side.Name(Side.Foe);
        Hud.Instance?.Notice(s == Stance.Attack ? $"Angriff! Auf die Burg {foe}!" : "Sammeln vor der Burg!", s == Stance.Attack ? Palette.Enemy : Palette.Ally);
    }

    // the formation on the Sammelplatz: Speerspitze (3), Reihen (4), Chaos (5)
    public void OrderFormation(Formation f)
    {
        var army = Army.Instance;
        var loop = GameLoop.Instance;
        if (army == null || loop == null || loop.State != RunState.Running) return;
        Sfx.Play("click", 0.6f, 0.05f);
        if (NetClient.Puppet) NetGame.Instance?.Order(f);
        else army.SetFormation(Side.Me, f);
    }

    public void Run(Command c)
    {
        if (c == null) return;
        if (!c.Enabled)
        {
            Sfx.Play("deny", 0.6f, 0f);
            Hud.Instance?.Notice(c.reason, Palette.Enemy);
            return;
        }
        Sfx.Play("click", 0.6f, 0f);
        c.run?.Invoke();
    }

    void SetMode(Mode m)
    {
        mode = m;
        if (m != Mode.Place)
        {
            placeDef = null;
            painting = false;
            if (ghost) ghost.SetActive(false);
            ghost = null;
        }
        ModeHint = m == Mode.Place
            ? (placeDef != null && placeDef.kind == BuildingKind.Wall ? "MAUER: KLICKEN ODER ZIEHEN FÜR EINE REIHE · RECHTSKLICK/ESC: ABBRECHEN"
               : placeDef != null && placeDef.kind == BuildingKind.Gate ? "TOR: IN EINE EIGENE MAUER SETZEN · SHIFT: MEHRERE · RECHTSKLICK/ESC: ABBRECHEN"
               : "BAUEN: KLICK AUFS BRETT · SHIFT: MEHRERE · RECHTSKLICK/ESC: ABBRECHEN")
            : null;
    }

    // ------------------------------------------------------------------ command card
    static Command Cmd(int slot, string name, string blurb, Color icon, Action run, int gold = 0, int wood = 0, string reason = null, Sprite sprite = null)
        => new Command { slot = slot, name = name, blurb = blurb, icon = icon, run = run, gold = gold, wood = wood, reason = reason, sprite = sprite };

    static HudArt Art => Hud.Instance != null ? Hud.Instance.art : null;
    static Sprite ArtOr(Func<HudArt, Sprite> pick) => Art != null ? pick(Art) : null;

    void BuildCard(GameLoop loop)
    {
        Array.Clear(Card, 0, Card.Length);
        if (loop.buildings != null)
            for (int i = 0; i < loop.buildings.Length && i < 11; i++)
            {
                var def = loop.buildings[i];
                var c = Cmd(i, def.name, def.blurb, def.iconColor, () => BeginPlace(def), def.gold, def.wood,
                    loop.Shortfall(Side.Me, def.gold, def.wood), def.icon);
                c.active = mode == Mode.Place && placeDef == def;
                Card[i] = c;
            }
        var b = Focus && Focus.team == Side.Me ? Focus.GetComponent<Building>() : null;
        if (b != null && b.Def != null)
        {
            int back = Mathf.RoundToInt(b.Def.gold * (b.UnderConstruction ? 0.75f : 0.5f));
            Card[11] = Cmd(11, b.UnderConstruction ? "Bau abbrechen" : "Abreißen", $"{b.Def.name} abreißen. {back} Gold kommen zurück.", Palette.Enemy,
                () => { if (NetClient.Puppet) NetGame.Instance?.Demolish(b); else b.Demolish(); Focus = null; }, sprite: ArtOr(a => a.cancel));
        }
    }

    // ------------------------------------------------------------------ placement
    void BeginPlace(BuildingDef def)
    {
        placeDef = def;
        SetMode(Mode.Place);
        ghost = Ghost(def);
        if (ghost) ghost.SetActive(true);
    }

    GameObject Ghost(BuildingDef def)
    {
        if (ghosts.TryGetValue(def, out var g) && g) return g;
        if (def.template == null) return null;
        // cloned under an inactive holder, so none of the building's scripts wake up
        if (ghostHolder == null) { ghostHolder = new GameObject("Ghosts"); ghostHolder.SetActive(false); }
        g = Instantiate(def.template.gameObject, ghostHolder.transform);
        g.name = "Ghost " + def.name;
        foreach (var ps in g.GetComponentsInChildren<ParticleSystem>(true))
            if (ps) DestroyImmediate(ps.gameObject);
        // reverse order: dependents (Building, DamageVisuals) go before Health
        var comps = g.GetComponentsInChildren<Component>(true);
        for (int i = comps.Length - 1; i >= 0; i--)
        {
            var c = comps[i];
            if (c == null || c is Transform || c is MeshFilter || c is MeshRenderer) continue;
            if (c is Behaviour || c is Collider) DestroyImmediate(c);
        }
        foreach (var r in g.GetComponentsInChildren<Renderer>(true))
        {
            if (r.name == "Hull") { r.enabled = false; continue; }
            var mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++)
            {
                // paper cut-outs keep their picture's outline: see-through, clipped to the paper
                var src = r.sharedMaterials[i];
                var tex = src && src.HasProperty("_BaseMap") ? src.GetTexture("_BaseMap") : null;
                if (tex == null) { mats[i] = ghostMaterial; continue; }
                var m = new Material(ghostMaterial);
                m.SetTexture("_BaseMap", tex);
                m.SetFloat("_AlphaClip", 1f);
                m.SetFloat("_Cutoff", 0.12f);
                m.SetFloat("_Cull", 0f);
                m.EnableKeyword("_ALPHATEST_ON");
                mats[i] = m;
            }
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        g.SetActive(false);
        g.transform.SetParent(null, false);
        ghosts[def] = g;
        return g;
    }

    void UpdateGhost(Vector2 mp, bool overUI)
    {
        if (ghost == null || placeDef == null) return;
        if (!Ground(mp, out var p) || overUI) { ghost.SetActive(false); ghostValid = false; return; }
        ghost.SetActive(true);
        ghostValid = Placement.Check(placeDef, Side.Me, p, out ghostSpot, out _);
        if (!ghostValid)
        {
            // still show where it would sit
            int n = Mathf.Max(1, placeDef.cells);
            ghostSpot.min = BuildGrid.Snap(p, n, out ghostSpot.center);
            ghostSpot.cells = n;
        }
        ghost.transform.SetPositionAndRotation(ghostSpot.center, Building.FacingAt(ghostSpot.center));
        ghostBlock ??= new MaterialPropertyBlock();
        Color c = ghostValid ? new Color(0.35f, 1f, 0.45f, 0.42f) : new Color(1f, 0.3f, 0.25f, 0.42f);
        ghostBlock.SetColor("_BaseColor", c);
        foreach (var r in ghost.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(ghostBlock);
    }

    void TryPlace(Vector2 mp, bool keepGoing, bool quiet)
    {
        var loop = GameLoop.Instance;
        if (placeDef == null || !Ground(mp, out var p)) return;
        if (!Placement.Check(placeDef, Side.Me, p, out var spot, out var reason))
        {
            if (quiet) return;
            Sfx.Play("deny", 0.6f, 0f);
            Hud.Instance?.Notice(reason, Palette.Enemy);
            return;
        }
        string why = loop.Shortfall(Side.Me, placeDef.gold, placeDef.wood);
        if (why != null)
        {
            Sfx.Play("deny", 0.6f, 0f);
            Hud.Instance?.Notice(why, Palette.Enemy);
            SetMode(Mode.None);
            return;
        }
        if (NetClient.Puppet) NetGame.Instance?.Build(placeDef, spot.center); // the host builds it, we see it a moment later
        else if (Building.Construct(placeDef, Side.Me, spot) == null) return;
        lastPainted = spot.min;
        if (!quiet) Fx.Instance?.MarkClick(spot.center);
        Sfx.Play("build", quiet ? 0.25f : 0.4f, 0.05f);
        if (!keepGoing) SetMode(Mode.None);
    }

    // ------------------------------------------------------------------ the chessboard
    // The whole board in faint light and dark squares, always (the Sammelplatz
    // is marked by its sand). While placing, our half shows up stronger: taken
    // squares are tinted red, the squares under the building green or red, our
    // Sammelplatz blue.
    Mesh board;
    GameObject boardGo;
    Color[] boardColors;
    Vector2Int[] boardCells;

    static readonly Color FaintDark = new Color(0.24f, 0.17f, 0.1f, 0.055f), FaintLight = new Color(1f, 0.97f, 0.88f, 0.065f);
    static readonly Color PlaceDark = new Color(0.24f, 0.17f, 0.1f, 0.2f), PlaceLight = new Color(1f, 0.97f, 0.88f, 0.26f);

    void DrawBoard(bool show, bool placing)
    {
        if (!show) { if (boardGo) boardGo.SetActive(false); return; }
        if (boardGo == null) MakeBoard();
        if (boardGo == null) return;
        boardGo.SetActive(true);
        int n = Mathf.Max(1, ghostSpot.cells);
        for (int i = 0; i < boardCells.Length; i++)
        {
            var c = boardCells[i];
            bool dark = ((c.x + c.y) & 1) == 0;
            bool ours = placing && BuildGrid.InHalf(Side.Me, c);
            Color col = ours ? (dark ? PlaceDark : PlaceLight) : (dark ? FaintDark : FaintLight);
            if (ours && BuildGrid.RallyYard(c))
                col = Palette.WithAlpha(Color.Lerp(Palette.Ally, Color.white, dark ? 0f : 0.35f), 0.34f);
            if (ours)
            {
                var occ = BuildGrid.At(c);
                bool wallSlot = occ && occ.IsWall && occ.Team == Side.Me && placeDef != null && (placeDef.kind == BuildingKind.Gate || placeDef.kind == BuildingKind.Tower) && placeDef.cells == 1;
                if (BuildGrid.CastleYard(c) || (occ && !wallSlot) || (placeDef != null && placeDef.kind != BuildingKind.Mine && BuildGrid.VeinAt(c)))
                    col = new Color(0.7f, 0.22f, 0.15f, 0.22f);
                else if (wallSlot) col = new Color(0.95f, 0.8f, 0.3f, 0.35f);
                if (ghost && ghost.activeSelf && c.x >= ghostSpot.min.x && c.x < ghostSpot.min.x + n && c.y >= ghostSpot.min.y && c.y < ghostSpot.min.y + n)
                    col = ghostValid ? new Color(0.35f, 0.85f, 0.35f, 0.55f) : new Color(0.9f, 0.25f, 0.2f, 0.55f);
            }
            for (int k = 0; k < 4; k++) boardColors[i * 4 + k] = col;
        }
        board.colors = boardColors;
    }

    void MakeBoard()
    {
        if (boardMaterial == null) return;
        var cells = new List<Vector2Int>();
        for (int x = 0; x < BuildGrid.W; x++)
            for (int y = 0; y < BuildGrid.H; y++)
            {
                cells.Add(new Vector2Int(x, y));
            }
        boardCells = cells.ToArray();
        var verts = new Vector3[cells.Count * 4];
        var tris = new int[cells.Count * 6];
        const float inset = 0.08f, h = BuildGrid.Cell * 0.5f - inset;
        for (int i = 0; i < cells.Count; i++)
        {
            var m = BuildGrid.Center(cells[i]) + Vector3.up * 0.06f;
            verts[i * 4] = m + new Vector3(-h, 0, -h);
            verts[i * 4 + 1] = m + new Vector3(-h, 0, h);
            verts[i * 4 + 2] = m + new Vector3(h, 0, h);
            verts[i * 4 + 3] = m + new Vector3(h, 0, -h);
            int t = i * 6, v = i * 4;
            tris[t] = v; tris[t + 1] = v + 1; tris[t + 2] = v + 2; tris[t + 3] = v; tris[t + 4] = v + 2; tris[t + 5] = v + 3;
        }
        board = new Mesh { name = "Chessboard" };
        board.indexFormat = UnityEngine.Rendering.IndexFormat.UInt32;
        board.vertices = verts;
        board.triangles = tris;
        boardColors = new Color[verts.Length];
        board.colors = boardColors;
        board.RecalculateBounds();
        boardGo = new GameObject("Chessboard");
        boardGo.AddComponent<MeshFilter>().sharedMesh = board;
        var mr = boardGo.AddComponent<MeshRenderer>();
        mr.sharedMaterial = boardMaterial;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;
    }

    // ------------------------------------------------------------------ world indicators
    void EnsureLines()
    {
        if (lineMat || Fx.Instance == null || Fx.Instance.clickMarker == null || Fx.Instance.clickMarker.childCount == 0) return;
        var src = Fx.Instance.clickMarker.GetChild(0).GetComponent<Renderer>();
        lineMat = new Material(src.sharedMaterial) { mainTexture = null, color = Color.white };
    }

    static LineRenderer Circle(string name, Material mat, Color c, float width)
    {
        var go = new GameObject(name);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = mat;
        lr.useWorldSpace = true;
        lr.loop = true;
        lr.positionCount = 40;
        lr.widthMultiplier = width;
        lr.startColor = lr.endColor = c;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.receiveShadows = false;
        lr.alignment = LineAlignment.TransformZ;
        go.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        go.SetActive(false);
        return lr;
    }

    static void SetCircle(LineRenderer lr, Vector3 center, float radius)
    {
        int n = lr.positionCount;
        for (int i = 0; i < n; i++)
        {
            float a = i * Mathf.PI * 2f / n;
            lr.SetPosition(i, center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius));
        }
    }

    void Ring(Vector3 center, float radius, Color c)
    {
        if (ringsUsed >= rings.Count) rings.Add(Circle("SelectRing", lineMat, c, 0.09f));
        var lr = rings[ringsUsed++];
        lr.gameObject.SetActive(true);
        lr.startColor = lr.endColor = c;
        SetCircle(lr, new Vector3(center.x, 0.07f, center.z), radius);
    }

    static readonly Color SelGreen = new Color(0.45f, 1f, 0.45f, 0.95f);

    void DrawIndicators(bool show)
    {
        EnsureLines();
        if (!lineMat) return;
        ringsUsed = 0;
        if (show)
        {
            if (Focus)
                Ring(Focus.transform.position, Focus.radius + (Focus.isStructure ? 0.4f : 0.3f), Focus.team == Side.Me ? SelGreen : Palette.WithAlpha(Palette.Enemy, 0.95f));
            if (Deposit)
                Ring(Deposit.transform.position, 2.2f, Palette.WithAlpha(Palette.Gold, 0.95f));
        }
        for (int i = ringsUsed; i < rings.Count; i++) rings[i].gameObject.SetActive(false);
    }

    // ------------------------------------------------------------------ hover
    // Warcraft-style: whatever the pointer is over lights up a little: units,
    // buildings and gold veins.
    Component hover;
    readonly List<Renderer> hoverRenderers = new List<Renderer>();
    MaterialPropertyBlock hoverBlock;

    void UpdateHover(Vector2 mp, bool overUI)
    {
        Component t = null;
        if (!overUI && mode != Mode.Place && !Dragging)
        {
            var h = PickHealth(mp, null);
            if (h) t = h;
            else
            {
                var d = PickDeposit(mp);
                if (d) t = d.Mine ? (Component)d.Mine : d;
            }
        }
        SetHover(t);
        if (hover == null) return;
        hoverBlock ??= new MaterialPropertyBlock();
        float k = 1.22f + 0.07f * Mathf.Sin(Time.unscaledTime * 7f);
        hoverBlock.SetColor("_BaseColor", new Color(k, k * 0.97f, k * 0.86f, 1f));
        foreach (var r in hoverRenderers) if (r) r.SetPropertyBlock(hoverBlock);
    }

    void SetHover(Component t)
    {
        if (t == hover) return;
        foreach (var r in hoverRenderers) if (r) r.SetPropertyBlock(null);
        hoverRenderers.Clear();
        hover = t;
        if (t == null) return;
        foreach (var r in t.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || !r.enabled) continue;
            var m = r.sharedMaterial;
            if (m && m.HasProperty("_BaseColor")) hoverRenderers.Add(r);
        }
    }

    // ------------------------------------------------------------------ minimap
    // Units are not ours to command: a right click on the minimap only cancels.
    public void MinimapOrder(Vector3 p)
    {
        if (mode != Mode.None) SetMode(Mode.None);
    }

    // Left click on the minimap: always a camera jump.
    public bool MinimapClick(Vector3 p) => false;
}
