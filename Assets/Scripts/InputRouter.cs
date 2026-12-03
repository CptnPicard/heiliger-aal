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
    public float progress = -1f;       // 0..1 shown as a bar (training), -1 = none
    public bool active;                // highlighted (e.g. the mode it started)
    public Action run;
    public bool Enabled => reason == null;
}

// Warcraft-3 controls:
//   Left click: select (Shift adds, double click = all of that kind on screen),
//   left drag: select with a box. Right click, two-finger tap or Ctrl/Cmd+click:
//   order (move, attack, gather gold at a mine, chop a tree, help build, set
//   the rally point of a building). A + click: attack-move, S: stop. The command
//   card works with the grid keys Q W E R / A S D F / Y X C V. Ctrl+1..9 stores a
//   group, 1..9 recalls it (twice: camera jumps there). Space: camera to the
//   selection. Esc: cancel, else pause. Any key starts, R restarts.
public class InputRouter : MonoBehaviour
{
    public Camera cam;
    public LayerMask clickMask = ~0;
    public Material ghostMaterial;
    public GameObject rallyFlag; // a paper flag standee, shown at the selected building's rally point

    public static InputRouter Instance { get; private set; }

    public readonly List<Unit> Units = new List<Unit>();   // own units selected
    public Health Focus { get; private set; }               // a single building, tower or enemy unit
    public GoldDeposit Deposit { get; private set; }
    public readonly Command[] Card = new Command[12];
    public bool Dragging { get; private set; }
    public Rect DragRect { get; private set; }
    public string ModeHint { get; private set; }
    public BuildingDef Placing => mode == Mode.Place ? placeDef : null;

    static readonly Key[] SlotKeys = { Key.Q, Key.W, Key.E, Key.R, Key.A, Key.S, Key.D, Key.F, Key.Z, Key.X, Key.C, Key.V };
    static readonly Key[] DigitKeys = { Key.Digit1, Key.Digit2, Key.Digit3, Key.Digit4, Key.Digit5, Key.Digit6, Key.Digit7, Key.Digit8, Key.Digit9 };

    enum Mode { None, AttackMove, Place, Rally }
    Mode mode;
    BuildingDef placeDef;
    readonly Dictionary<BuildingDef, GameObject> ghosts = new Dictionary<BuildingDef, GameObject>();
    GameObject ghost, ghostHolder;
    MaterialPropertyBlock ghostBlock;

    Vector2 pressPos;
    bool pressed;
    float lastClickTime;
    UnitKind lastClickKind;
    Unit lastClickUnit;
    readonly List<Unit>[] groups = new List<Unit>[9];
    float lastGroupTime;
    int lastGroup = -1;

    Material lineMat;
    readonly List<LineRenderer> rings = new List<LineRenderer>();
    LineRenderer footprint, rallyRing, rallyLine;
    GameObject rallyFlagInst;
    int ringsUsed;

    public static string KeyLabel(int slot)
    {
        var kb = Keyboard.current;
        if (kb == null) return SlotKeys[slot].ToString();
        string s = kb[SlotKeys[slot]].displayName;
        return string.IsNullOrEmpty(s) ? SlotKeys[slot].ToString() : s.ToUpperInvariant();
    }

    void Awake()
    {
        Instance = this;
        for (int i = 0; i < groups.Length; i++) groups[i] = new List<Unit>();
    }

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
                if ((kb != null && kb.anyKey.wasPressedThisFrame) ||
                    (mouse != null && (mouse.leftButton.wasPressedThisFrame || mouse.rightButton.wasPressedThisFrame)))
                {
                    Sfx.Play("click", 0.6f, 0f);
                    loop.StartRun();
                    var castle = loop.CastleOf(Team.Ally);
                    if (castle) Select(castle.Health);
                }
                break;
            case RunState.Running:
                Cleanup();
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
    }

    void Cleanup()
    {
        Units.RemoveAll(u => u == null || u.Health.IsDead || u.Team != Team.Ally || !u.isActiveAndEnabled);
        if (Focus != null && (Focus.IsDead || !Focus.isActiveAndEnabled)) Focus = null;
        if (Focus != null && !Focus.isStructure && Focus.team == Team.Ally)
        {
            // a converted enemy is ours now: treat it as a selected unit
            var u = Focus.GetComponent<Unit>();
            Focus = null;
            if (u) Units.Add(u);
        }
        foreach (var g in groups) g.RemoveAll(u => u == null || u.Health.IsDead || u.Team != Team.Ally);
        if (mode == Mode.Place && !HasPeasant()) SetMode(Mode.None);
        if (mode == Mode.AttackMove && Units.Count == 0) SetMode(Mode.None);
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
    }

    void SelectUnits(IEnumerable<Unit> list, bool add)
    {
        if (!add) ClearSelection();
        Focus = null;
        Deposit = null;
        foreach (var u in list) if (u && !Units.Contains(u)) Units.Add(u);
        if (Units.Count > 0)
        {
            Units[0].OnSelected();
            Sfx.Play("click", 0.45f, 0.1f);
        }
    }

    bool HasPeasant()
    {
        foreach (var u in Units) if (u is Peasant) return true;
        return false;
    }

    Vector3 SelectionCenter()
    {
        if (Units.Count > 0)
        {
            Vector3 c = Vector3.zero;
            foreach (var u in Units) c += u.transform.position;
            return c / Units.Count;
        }
        if (Focus) return Focus.transform.position;
        if (Deposit) return Deposit.transform.position;
        var castle = GameLoop.Instance.CastleOf(Team.Ally);
        return castle ? castle.transform.position : Vector3.zero;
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

    // The unit or structure under the pointer. Units win over buildings.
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

    WoodTree PickTree(Vector2 mp)
    {
        WoodTree best = null;
        float bestS = 1f;
        foreach (var t in WoodTree.All)
        {
            if (t.Felled) continue;
            float s = Mathf.Min(ScreenScore(mp, t.CrownCenter, 1.3f * t.transform.lossyScale.x, 20f),
                                ScreenScore(mp, t.transform.position + Vector3.up * 0.6f, 0.8f, 16f));
            if (s < bestS) { bestS = s; best = t; }
        }
        return best;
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
    static bool CtrlHeld(Keyboard kb) => kb != null && (kb.ctrlKey.isPressed || kb.leftMetaKey.isPressed || kb.rightMetaKey.isPressed);
    static bool ShiftHeld(Keyboard kb) => kb != null && kb.shiftKey.isPressed;

    void HandleMouse(Mouse mouse, Keyboard kb)
    {
        if (mouse == null || cam == null) return;
        Vector2 mp = mouse.position.ReadValue();
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        bool ctrl = CtrlHeld(kb);
        bool shift = ShiftHeld(kb);

        if (mode == Mode.Place) UpdateGhost(mp, overUI);
        UpdateHover(mp, overUI);

        // ---- order: right click, two-finger tap, Ctrl/Cmd + click ----
        bool orderClick = mouse.rightButton.wasPressedThisFrame || (ctrl && mouse.leftButton.wasPressedThisFrame);
        if (orderClick)
        {
            pressed = false;
            Dragging = false;
            if (mode != Mode.None) { SetMode(Mode.None); return; }
            if (!overUI) Order(mp, shift);
            return;
        }

        // ---- left button: modes, click select, box select ----
        if (mouse.leftButton.wasPressedThisFrame && !overUI)
        {
            if (mode == Mode.Place) { TryPlace(mp, shift); return; }
            if (mode == Mode.AttackMove) { AttackMoveAt(mp); if (!shift) SetMode(Mode.None); return; }
            if (mode == Mode.Rally) { SetRallyAt(mp); SetMode(Mode.None); return; }
            pressed = true;
            pressPos = mp;
        }
        if (pressed && mouse.leftButton.isPressed)
        {
            if (!Dragging && (mp - pressPos).magnitude > 10f) Dragging = true;
            if (Dragging) DragRect = Rect.MinMaxRect(Mathf.Min(mp.x, pressPos.x), Mathf.Min(mp.y, pressPos.y), Mathf.Max(mp.x, pressPos.x), Mathf.Max(mp.y, pressPos.y));
        }
        if (pressed && mouse.leftButton.wasReleasedThisFrame)
        {
            pressed = false;
            if (Dragging)
            {
                Dragging = false;
                BoxSelect(DragRect, shift);
            }
            else ClickSelect(mp, shift);
        }
    }

    void ClickSelect(Vector2 mp, bool shift)
    {
        var own = PickHealth(mp, h => h.team == Team.Ally && !h.isStructure);
        var unit = own ? own.GetComponent<Unit>() : null;
        if (unit)
        {
            bool dbl = Time.unscaledTime - lastClickTime < 0.35f && lastClickUnit != null && lastClickKind == unit.kind;
            lastClickTime = Time.unscaledTime;
            lastClickKind = unit.kind;
            lastClickUnit = unit;
            if (dbl)
            {
                var all = new List<Unit>();
                foreach (var u in Unit.All)
                    if (u.Team == Team.Ally && u.kind == unit.kind && !u.Health.IsDead && OnScreen(u.transform.position)) all.Add(u);
                SelectUnits(all, shift);
                return;
            }
            if (shift && Units.Contains(unit)) { Units.Remove(unit); return; }
            SelectUnits(new[] { unit }, shift);
            return;
        }
        lastClickUnit = null;
        if (shift && Units.Count > 0) return; // Shift+click on nothing keeps the group
        var any = PickHealth(mp, null);
        if (any)
        {
            Select(any);
            Sfx.Play("click", 0.4f, 0.1f);
            return;
        }
        var dep = PickDeposit(mp);
        if (dep)
        {
            ClearSelection();
            Deposit = dep;
            return;
        }
        ClearSelection();
    }

    bool OnScreen(Vector3 p)
    {
        Vector3 sp = cam.WorldToScreenPoint(p);
        return sp.z > 0f && sp.x >= 0f && sp.y >= 0f && sp.x <= Screen.width && sp.y <= Screen.height;
    }

    void BoxSelect(Rect r, bool shift)
    {
        var list = new List<Unit>();
        foreach (var u in Unit.All)
        {
            if (u.Team != Team.Ally || u.Health.IsDead) continue;
            Vector3 sp = cam.WorldToScreenPoint(u.transform.position + Vector3.up * 0.6f);
            if (sp.z > 0f && r.Contains(new Vector2(sp.x, sp.y))) list.Add(u);
        }
        // fighters first: a box over an army and its workers takes the army
        bool anyFighter = list.Exists(u => !(u is Peasant));
        if (anyFighter) list.RemoveAll(u => u is Peasant);
        if (list.Count > 0) SelectUnits(list, shift);
        else if (!shift) ClearSelection();
    }

    // ------------------------------------------------------------------ orders
    void Order(Vector2 mp, bool shift)
    {
        if (!Ground(mp, out var ground)) return;
        var loop = GameLoop.Instance;

        if (Units.Count == 0)
        {
            // a selected building of ours: set its rally point
            SetRallyAt(mp);
            return;
        }

        var enemy = PickHealth(mp, h => h.team == Team.Enemy);
        if (enemy)
        {
            foreach (var u in Units) u.CommandAttack(enemy);
            Fx.Instance?.MarkClick(enemy.transform.position);
            Sfx.Play("click", 0.5f, 0f);
            return;
        }

        var peasants = new List<Peasant>();
        var others = new List<Unit>();
        foreach (var u in Units) { if (u is Peasant p) peasants.Add(p); else others.Add(u); }

        var ownH = PickHealth(mp, h => h.team == Team.Ally && h.isStructure);
        var ownB = ownH ? ownH.GetComponent<Building>() : null;
        var dep = ownB == null ? PickDeposit(mp) : null;
        if (ownB == null && dep != null && dep.Mine != null && dep.Mine.Team == Team.Ally) ownB = dep.Mine;

        bool handled = false;
        if (peasants.Count > 0)
        {
            if (ownB && ownB.UnderConstruction) { foreach (var p in peasants) p.OrderHelpBuild(ownB); handled = true; }
            else if (ownB && ownB.IsMine) { foreach (var p in peasants) p.OrderGold(ownB); handled = true; }
            else if (dep != null && dep.Mine == null)
            {
                Hud.Instance?.Notice("Erst eine Goldmine auf das Vorkommen bauen", Palette.Enemy);
                Sfx.Play("deny", 0.6f, 0f);
                return;
            }
            else if (ownB == null)
            {
                var tree = PickTree(mp);
                if (tree) { foreach (var p in peasants) p.OrderWood(tree); handled = true; }
            }
        }
        if (handled)
        {
            Fx.Instance?.MarkClick(ownB ? ownB.transform.position : ground);
            Sfx.Play("click", 0.5f, 0f);
            if (others.Count > 0) Formation(others, ground, attack: false);
            return;
        }
        Formation(Units, ground, attack: false);
        if (NavMesh.SamplePosition(ground, out var nav, 3f, NavMesh.AllAreas)) Fx.Instance?.MarkClick(nav.position);
        Sfx.Play("click", 0.5f, 0f);
    }

    void AttackMoveAt(Vector2 mp)
    {
        var enemy = PickHealth(mp, h => h.team == Team.Enemy);
        if (enemy)
        {
            foreach (var u in Units) u.CommandAttack(enemy);
            Fx.Instance?.MarkClick(enemy.transform.position);
        }
        else if (Ground(mp, out var g))
        {
            Formation(Units, g, attack: true);
            Fx.Instance?.MarkClick(g);
        }
        Sfx.Play("click", 0.5f, 0f);
    }

    // Spread a group over a small grid around the target, in selection order.
    static void Formation<T>(List<T> list, Vector3 point, bool attack) where T : Unit
    {
        int n = list.Count;
        int cols = Mathf.CeilToInt(Mathf.Sqrt(n));
        float spacing = 1.5f;
        for (int i = 0; i < n; i++)
        {
            int r = i / cols, c = i % cols;
            Vector3 off = n == 1 ? Vector3.zero : new Vector3((c - (cols - 1) * 0.5f) * spacing, 0f, -(r - (Mathf.CeilToInt((float)n / cols) - 1) * 0.5f) * spacing);
            if (attack) list[i].CommandAttackMove(point + off);
            else list[i].CommandMove(point + off);
        }
    }

    // ------------------------------------------------------------------ keys
    void HandleKeys(Keyboard kb)
    {
        if (kb == null) return;
        bool ctrl = CtrlHeld(kb);

        for (int i = 0; i < DigitKeys.Length; i++)
        {
            if (!kb[DigitKeys[i]].wasPressedThisFrame) continue;
            if (ctrl)
            {
                groups[i].Clear();
                groups[i].AddRange(Units);
                if (Units.Count > 0) Hud.Instance?.Notice($"Gruppe {i + 1}: {Units.Count} Einheiten", Palette.Ally);
            }
            else if (groups[i].Count > 0)
            {
                bool twice = lastGroup == i && Time.unscaledTime - lastGroupTime < 0.4f;
                SelectUnits(groups[i], false);
                if (twice) RtsCamera.Instance?.JumpTo(SelectionCenter());
                lastGroup = i;
                lastGroupTime = Time.unscaledTime;
            }
            return;
        }

        if (kb.spaceKey.wasPressedThisFrame) { RtsCamera.Instance?.JumpTo(SelectionCenter()); return; }
        if (ctrl) return;

        for (int s = 0; s < SlotKeys.Length; s++)
        {
            if (!kb[SlotKeys[s]].wasPressedThisFrame) continue;
            Run(Card[s]);
            return;
        }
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
            if (ghost) ghost.SetActive(false);
            ghost = null;
        }
        ModeHint = m == Mode.Rally ? "SAMMELPUNKT: KLICK AUF BODEN, MINE, BAUM ODER FEIND · RECHTSKLICK/ESC: ABBRECHEN"
                 : m == Mode.AttackMove ? "ANGRIFF: KLICK AUF ZIEL ODER BODEN · RECHTSKLICK/ESC: ABBRECHEN"
                 : m == Mode.Place ? "BAUEN: KLICK ZUM PLATZIEREN · SHIFT: MEHRERE · RECHTSKLICK/ESC: ABBRECHEN"
                 : null;
    }

    // ------------------------------------------------------------------ command card
    static Command Cmd(int slot, string name, string blurb, Color icon, Action run, int gold = 0, int wood = 0, string reason = null, Sprite sprite = null)
        => new Command { slot = slot, name = name, blurb = blurb, icon = icon, run = run, gold = gold, wood = wood, reason = reason, sprite = sprite };

    static HudArt Art => Hud.Instance != null ? Hud.Instance.art : null;
    static Sprite ArtOr(Func<HudArt, Sprite> pick) => Art != null ? pick(Art) : null;

    static readonly int[] BuildSlots = { 0, 1, 2, 3, 8, 9, 10, 11, 7 };

    void BuildCard(GameLoop loop)
    {
        Array.Clear(Card, 0, Card.Length);
        if (Units.Count > 0)
        {
            bool peasants = HasPeasant();
            if (peasants && loop.buildings != null)
            {
                for (int i = 0; i < loop.buildings.Length && i < BuildSlots.Length; i++)
                {
                    var def = loop.buildings[i];
                    var c = Cmd(BuildSlots[i], def.name, def.blurb, def.iconColor, () => BeginPlace(def), def.gold, def.wood,
                        loop.Shortfall(Team.Ally, def.gold, def.wood), def.icon);
                    c.active = mode == Mode.Place && placeDef == def;
                    Card[c.slot] = c;
                }
            }
            var atk = Cmd(4, "Angriff", "Klick auf ein Ziel oder auf den Boden: hingehen und alles bekämpfen, was im Weg steht.", Palette.Enemy, () => SetMode(Mode.AttackMove), sprite: ArtOr(a => a.attack));
            atk.active = mode == Mode.AttackMove;
            Card[4] = atk;
            Card[5] = Cmd(5, "Stopp", "Stehen bleiben und die Stelle verteidigen.", Palette.Stone, () => { foreach (var u in Units) u.CommandStop(); }, sprite: ArtOr(a => a.stop));
            if (peasants)
                Card[6] = Cmd(6, "An die Arbeit", "Untätige Knechte gehen Gold schürfen oder Holz hacken.", Palette.Hay, SendToWork, sprite: ArtOr(a => a.work));
            return;
        }

        if (Focus == null || Focus.team != Team.Ally) return;
        var b = Focus.GetComponent<Building>();
        if (b != null && b.UnderConstruction)
        {
            Card[11] = Cmd(11, "Bau abbrechen", "Drei Viertel der Kosten kommen zurück.", Palette.Enemy, () => b.CancelConstruction(), sprite: ArtOr(a => a.cancel));
            return;
        }
        var tr = Focus.GetComponent<Trainer>();
        if (tr == null || tr.options == null) return;
        for (int i = 0; i < tr.options.Length && i < 4; i++)
        {
            var def = tr.options[i];
            string why = loop.Shortfall(Team.Ally, def.gold, def.wood);
            if (why == null && tr.Queue.Count >= Trainer.MaxQueue) why = "Warteschlange voll";
            var c = Cmd(i, def.name, def.blurb, def.iconColor, () =>
            {
                string err = tr.Enqueue(def);
                if (err != null) { Hud.Instance?.Notice(err, Palette.Enemy); Sfx.Play("deny", 0.6f, 0f); }
            }, def.gold, def.wood, why, def.icon);
            if (tr.Queue.Count > 0 && tr.Queue[0] == def) c.progress = tr.Progress;
            Card[i] = c;
        }
        var rally = Cmd(8, "Sammelpunkt", "Wohin neue Einheiten laufen. Auf eine Mine oder einen Baum gesetzt, gehen neue Knechte gleich an die Arbeit. Auch: Rechtsklick.", Palette.Ally, () => SetMode(Mode.Rally), sprite: ArtOr(a => a.rally));
        rally.active = mode == Mode.Rally;
        Card[8] = rally;
        if (tr.Queue.Count > 0)
            Card[11] = Cmd(11, "Abbrechen", "Die zuletzt bestellte Einheit abbestellen (volle Erstattung).", Palette.Stone, tr.CancelLast, sprite: ArtOr(a => a.cancel));
    }

    void SendToWork()
    {
        foreach (var u in Units)
        {
            if (!(u is Peasant p) || !p.IsIdleWorker) continue;
            Building mine = null;
            float best = float.MaxValue;
            foreach (var d in GoldDeposit.All)
            {
                if (d.Mine == null || d.Mine.Team != Team.Ally || !d.Mine.Ready || d.Empty) continue;
                float dist = (d.transform.position - p.transform.position).sqrMagnitude;
                if (dist < best) { best = dist; mine = d.Mine; }
            }
            if (mine) { p.OrderGold(mine); continue; }
            var tree = WoodTree.Nearest(p.transform.position, 60f);
            if (tree) p.OrderWood(tree);
        }
    }

    // ------------------------------------------------------------------ placement
    void BeginPlace(BuildingDef def)
    {
        SetMode(Mode.Place);
        placeDef = def;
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

    bool ghostValid;
    Vector3 ghostPos;
    string ghostReason;

    void UpdateGhost(Vector2 mp, bool overUI)
    {
        if (ghost == null || placeDef == null) return;
        if (!Ground(mp, out var p) || overUI) { ghost.SetActive(false); return; }
        ghost.SetActive(true);
        ghostValid = Placement.Check(placeDef, p, out ghostPos, out _, out ghostReason);
        ghost.transform.SetPositionAndRotation(ghostPos, Peasant.Facing(ghostPos));
        ghostBlock ??= new MaterialPropertyBlock();
        Color c = ghostValid ? new Color(0.35f, 1f, 0.45f, 0.42f) : new Color(1f, 0.3f, 0.25f, 0.42f);
        ghostBlock.SetColor("_BaseColor", c);
        foreach (var r in ghost.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(ghostBlock);
    }

    void TryPlace(Vector2 mp, bool shift)
    {
        var loop = GameLoop.Instance;
        if (placeDef == null) return;
        if (!Ground(mp, out var p)) return;
        if (!Placement.Check(placeDef, p, out var snapped, out _, out var reason))
        {
            Sfx.Play("deny", 0.6f, 0f);
            Hud.Instance?.Notice(reason, Palette.Enemy);
            return;
        }
        string why = loop.Shortfall(Team.Ally, placeDef.gold, placeDef.wood);
        if (why != null)
        {
            Sfx.Play("deny", 0.6f, 0f);
            Hud.Instance?.Notice(why, Palette.Enemy);
            SetMode(Mode.None);
            return;
        }
        // the nearest selected Knecht who isn't already on his way to build
        Peasant builder = null;
        float best = float.MaxValue;
        foreach (var u in Units)
        {
            if (!(u is Peasant pz)) continue;
            float d = (pz.transform.position - snapped).sqrMagnitude + (pz.PendingBuild != null ? 10000f : 0f);
            if (d < best) { best = d; builder = pz; }
        }
        if (builder == null) { SetMode(Mode.None); return; }
        loop.TrySpend(Team.Ally, placeDef.gold, placeDef.wood);
        builder.OrderBuild(placeDef, snapped);
        Fx.Instance?.MarkClick(snapped);
        Sfx.Play("build", 0.4f, 0.05f);
        if (!shift) SetMode(Mode.None);
    }

    // ------------------------------------------------------------------ world indicators
    void EnsureLines()
    {
        if (lineMat || Fx.Instance == null || Fx.Instance.clickMarker == null || Fx.Instance.clickMarker.childCount == 0) return;
        var src = Fx.Instance.clickMarker.GetChild(0).GetComponent<Renderer>();
        lineMat = new Material(src.sharedMaterial) { mainTexture = null, color = Color.white };
        footprint = Circle("Footprint", lineMat, Color.white, 0.12f);
        rallyRing = Circle("Rally", lineMat, Hud.BlueInk, 0.08f);
        var lineGo = new GameObject("RallyLine");
        rallyLine = lineGo.AddComponent<LineRenderer>();
        rallyLine.sharedMaterial = lineMat;
        rallyLine.useWorldSpace = true;
        rallyLine.positionCount = 2;
        rallyLine.widthMultiplier = 0.07f;
        rallyLine.startColor = Palette.WithAlpha(Hud.BlueInk, 0.25f);
        rallyLine.endColor = Palette.WithAlpha(Hud.BlueInk, 0.9f);
        rallyLine.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        rallyLine.alignment = LineAlignment.TransformZ;
        lineGo.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        lineGo.SetActive(false);
        if (rallyFlag) { rallyFlagInst = Instantiate(rallyFlag); rallyFlagInst.name = "RallyFlag"; rallyFlagInst.SetActive(false); }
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
            foreach (var u in Units)
                Ring(u.transform.position, u.Agent.radius * u.transform.lossyScale.x + 0.3f, SelGreen);
            if (Focus)
                Ring(Focus.transform.position, Focus.radius + (Focus.isStructure ? 0.4f : 0.3f), Focus.team == Team.Ally ? SelGreen : Palette.WithAlpha(Palette.Enemy, 0.95f));
            if (Deposit)
                Ring(Deposit.transform.position, 2.2f, Palette.WithAlpha(Palette.Gold, 0.95f));
        }
        for (int i = ringsUsed; i < rings.Count; i++) rings[i].gameObject.SetActive(false);

        bool placing = show && mode == Mode.Place && ghost && ghost.activeSelf;
        footprint.gameObject.SetActive(placing);
        if (placing)
        {
            footprint.startColor = footprint.endColor = ghostValid ? SelGreen : Palette.Enemy;
            SetCircle(footprint, ghostPos + Vector3.up * 0.08f, placeDef.radius);
        }

        var tr = show && Focus && Focus.team == Team.Ally ? Focus.GetComponent<Trainer>() : null;
        var rp = tr ? tr.RallyPoint : null;
        bool rally = rp.HasValue;
        rallyRing.gameObject.SetActive(rally);
        rallyLine.gameObject.SetActive(rally);
        if (rallyFlagInst) rallyFlagInst.SetActive(rally);
        if (rally)
        {
            var at = rp.Value;
            SetCircle(rallyRing, at + Vector3.up * 0.08f, 0.6f + 0.1f * Mathf.Sin(Time.unscaledTime * 6f));
            var from = tr.door ? tr.door.position : tr.transform.position;
            rallyLine.SetPosition(0, new Vector3(from.x, 0.09f, from.z));
            rallyLine.SetPosition(1, new Vector3(at.x, 0.09f, at.z));
            if (rallyFlagInst)
            {
                rallyFlagInst.transform.position = new Vector3(at.x, 0f, at.z);
                rallyFlagInst.transform.rotation = Quaternion.Euler(0f, 0f, Mathf.Sin(Time.unscaledTime * 3f) * 3f);
            }
        }
    }

    // ------------------------------------------------------------------ rally points
    // On a mine, a gold deposit with our mine, a tree or an enemy the rally point
    // sticks to it; anywhere else it is a spot on the ground.
    void SetRallyAt(Vector2 mp)
    {
        var tr = Focus ? Focus.GetComponent<Trainer>() : null;
        if (tr == null || Focus.team != Team.Ally || !Ground(mp, out var ground)) return;
        Component target = null;
        var enemy = PickHealth(mp, h => h.team == Team.Enemy);
        var own = PickHealth(mp, h => h.team == Team.Ally && h.isStructure);
        var ownB = own ? own.GetComponent<Building>() : null;
        if (enemy) target = enemy;
        else if (ownB && ownB.IsMine) target = ownB;
        else
        {
            var dep = PickDeposit(mp);
            if (dep && dep.Mine && dep.Mine.Team == Team.Ally) target = dep.Mine;
            else if (dep) target = dep;
            else if (!own) { var tree = PickTree(mp); if (tree) target = tree; }
        }
        Vector3 at = target ? target.transform.position : ground;
        if (!target && NavMesh.SamplePosition(ground, out var nav, 3f, NavMesh.AllAreas)) at = nav.position;
        tr.SetRally(at, target);
        Fx.Instance?.MarkClick(at);
        Sfx.Play("click", 0.5f, 0f);
    }

    // ------------------------------------------------------------------ hover
    // Warcraft-style: whatever the pointer is over lights up a little: units,
    // buildings, gold veins, and trees when Knechte are selected.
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
                else if (HasPeasant() || mode == Mode.Rally) { var tree = PickTree(mp); if (tree) t = tree; }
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
}
