using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

// An online match. The one who opened the game (host) runs the whole battle,
// exactly as against the bot, with the other player in place of the bot (the
// server has drawn who plays the English and who the French). Ten times a second it sends the other player (guest) what there is:
// buildings, units, gold, the army's orders. The guest's game only shows that
// (NetClient.Puppet: its units, trainers, towers and economy stand still) and
// sends back what its player does: build, tear down, Sammeln/Angriff,
// formation.
// Both see the board the same way: the English on the left, the French on
// the right.
//
// Host -> guest, one line per thing:
//   S gold stance formation            the guest's stock and army orders
//   C team hp                          the two castles
//   B id def team x z hp progress train
//   U id def team x z yaw hp
//   D x z amount                       the gold veins
// Guest -> host:
//   b def x z   build      x id   tear down      s stance      f formation
public class NetGame : MonoBehaviour
{
    public static NetGame Instance { get; private set; }

    const float SendEvery = 0.1f;
    static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    bool host;
    float sendTimer;
    bool over;

    // host: ids it gave out
    readonly Dictionary<Health, int> ids = new Dictionary<Health, int>();
    readonly Dictionary<int, Health> byId = new Dictionary<int, Health>();
    int nextId = 1;

    // guest: the puppets
    readonly Dictionary<int, Unit> units = new Dictionary<int, Unit>();
    readonly Dictionary<int, Building> buildings = new Dictionary<int, Building>();
    readonly Dictionary<Building, int> buildingIds = new Dictionary<Building, int>();
    readonly HashSet<int> seen = new HashSet<int>();
    readonly List<int> gone = new List<int>();
    readonly StringBuilder sb = new StringBuilder(4096);

    public static void Begin(MatchMode mode)
    {
        if (mode == MatchMode.Bot || GameLoop.Instance == null) return;
        var ng = GameLoop.Instance.gameObject.AddComponent<NetGame>();
        ng.host = mode == MatchMode.Host;
        if (EnemyAI.Instance) Destroy(EnemyAI.Instance); // the other player takes its place
    }

    void Awake() => Instance = this;

    void OnEnable()
    {
        var net = NetClient.Instance;
        net.Received += OnReceived;
        net.Gone += OnGone;
    }

    void OnDisable()
    {
        if (Instance == this) Instance = null;
        var net = NetClient.Existing;
        if (net == null) return;
        net.Received -= OnReceived;
        net.Gone -= OnGone;
    }

    void OnGone()
    {
        if (over) return;
        over = true;
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Running) return;
        Hud.Instance?.Notice($"{NetClient.FoeName} hat das Spiel verlassen", Palette.Gold);
        loop.Win();
    }

    void LateUpdate()
    {
        if (!host) return;
        sendTimer -= Time.unscaledDeltaTime;
        if (sendTimer > 0f) return;
        sendTimer = SendEvery;
        NetClient.Instance.SendGame(Snapshot());
    }

    void OnReceived(string text)
    {
        if (host) Command(text);
        else Apply(text);
    }

    static string F(float v) => v.ToString("0.##", Inv);
    static float P(string s) => float.Parse(s, Inv);
    static int I(string s) => int.Parse(s, Inv);

    // ------------------------------------------------------------------ host
    // trainers hold copies of the unit definitions: found by name
    readonly Dictionary<UnitDef, int> unitIndex = new Dictionary<UnitDef, int>();
    int UnitIndex(GameLoop loop, UnitDef d)
    {
        if (unitIndex.TryGetValue(d, out int i)) return i;
        i = System.Array.FindIndex(loop.units, x => x.name == d.name);
        unitIndex[d] = i;
        return i;
    }

    int IdOf(Health h)
    {
        if (!ids.TryGetValue(h, out int id))
        {
            id = nextId++;
            ids[h] = id;
            byId[id] = h;
        }
        return id;
    }

    string Snapshot()
    {
        var loop = GameLoop.Instance;
        var army = Army.Instance;
        sb.Clear();
        var guest = Side.Foe;
        sb.Append("S ").Append(loop.Gold(guest))
          .Append(' ').Append(army ? (int)army.Of(guest) : 0)
          .Append(' ').Append(army ? (int)army.FormationOf(guest) : 1).Append('\n');
        foreach (var t in new[] { Team.Ally, Team.Enemy })
        {
            var c = loop.CastleOf(t);
            if (c) sb.Append("C ").Append((int)t).Append(' ').Append(F(c.Health.Current)).Append('\n');
        }
        foreach (var b in Building.All)
        {
            if (!b || b.Def == null) continue;
            int def = System.Array.IndexOf(loop.buildings, b.Def);
            if (def < 0) continue;
            var p = b.transform.position;
            var tr = b.Trainer;
            sb.Append("B ").Append(IdOf(b.Health)).Append(' ').Append(def).Append(' ').Append((int)b.Team)
              .Append(' ').Append(F(p.x)).Append(' ').Append(F(p.z))
              .Append(' ').Append(F(b.Health.Current)).Append(' ').Append(F(b.Progress))
              .Append(' ').Append(F(tr ? tr.Progress : 0f)).Append('\n');
        }
        foreach (var u in Unit.All)
        {
            if (!u || u.Def == null || u.Health.IsDead) continue;
            int def = UnitIndex(loop, u.Def);
            if (def < 0) continue;
            var p = u.transform.position;
            sb.Append("U ").Append(IdOf(u.Health)).Append(' ').Append(def).Append(' ').Append((int)u.Team)
              .Append(' ').Append(F(p.x)).Append(' ').Append(F(p.z))
              .Append(' ').Append(Mathf.RoundToInt(u.transform.eulerAngles.y))
              .Append(' ').Append(F(u.Health.Current)).Append('\n');
        }
        foreach (var d in GoldDeposit.All)
        {
            var p = d.transform.position;
            sb.Append("D ").Append(F(p.x)).Append(' ').Append(F(p.z)).Append(' ').Append(d.amount).Append('\n');
        }
        // forget what is gone for good
        gone.Clear();
        foreach (var kv in byId) if (kv.Value == null) gone.Add(kv.Key);
        foreach (var id in gone) byId.Remove(id);
        if (gone.Count > 0)
        {
            var dead = new List<Health>();
            foreach (var kv in ids) if (kv.Key == null) dead.Add(kv.Key);
            foreach (var h in dead) ids.Remove(h);
        }
        return sb.ToString();
    }

    // what the guest did, for its side
    void Command(string text)
    {
        var loop = GameLoop.Instance;
        var guest = Side.Foe;
        if (loop == null || loop.State != RunState.Running) return;
        var a = text.Split(' ');
        try
        {
            switch (a[0])
            {
                case "b":
                {
                    int def = I(a[1]);
                    if (def < 0 || def >= loop.buildings.Length) return;
                    var d = loop.buildings[def];
                    var p = new Vector3(P(a[2]), 0f, P(a[3]));
                    if (Placement.Check(d, guest, p, out var spot, out _) && loop.CanAfford(guest, d.gold, d.wood))
                        Building.Construct(d, guest, spot);
                    break;
                }
                case "x":
                    if (byId.TryGetValue(I(a[1]), out var h) && h && h.team == guest)
                        h.GetComponent<Building>()?.Demolish();
                    break;
                case "s":
                {
                    var s = (Stance)Mathf.Clamp(I(a[1]), 0, 1);
                    if (Army.Instance == null || Army.Instance.Of(guest) == s) return;
                    Army.Instance.Set(guest, s);
                    if (s == Stance.Attack) Hud.Instance?.Notice($"{NetClient.FoeName} greift an!", Palette.Enemy);
                    break;
                }
                case "f":
                    Army.Instance?.SetFormation(guest, (Formation)Mathf.Clamp(I(a[1]), 0, 2));
                    break;
            }
        }
        catch (System.FormatException) { }
        catch (System.IndexOutOfRangeException) { }
    }

    // ------------------------------------------------------------------ guest: orders
    public void Build(BuildingDef def, Vector3 at)
    {
        int i = System.Array.IndexOf(GameLoop.Instance.buildings, def);
        if (i >= 0) NetClient.Instance.SendGame($"b {i} {F(at.x)} {F(at.z)}");
    }

    public void Demolish(Building b)
    {
        if (b && buildingIds.TryGetValue(b, out int id)) NetClient.Instance.SendGame("x " + id);
    }

    public void Order(Stance s)
    {
        NetClient.Instance.SendGame("s " + (int)s);
        Army.Instance?.Show(Side.Me, s, Army.Instance.FormationOf(Side.Me));
    }

    public void Order(Formation f)
    {
        NetClient.Instance.SendGame("f " + (int)f);
        Army.Instance?.Show(Side.Me, Army.Instance.Of(Side.Me), f);
    }

    // ------------------------------------------------------------------ guest: what there is
    void Apply(string text)
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State == RunState.Ready) return;
        var lines = text.Split('\n');
        seen.Clear();
        // buildings first, so a gate replaces its wall piece before it is placed
        for (int pass = 0; pass < 2; pass++)
        {
            if (pass == 1) RemoveMissingBuildings();
            foreach (var line in lines)
            {
                if (line.Length < 2) continue;
                var a = line.Split(' ');
                try
                {
                    if (pass == 0 && a[0] == "B") seen.Add(I(a[1]));
                    if (pass == 0) continue;
                    switch (a[0])
                    {
                        case "S":
                            loop.SetStock(Side.Me, I(a[1]), loop.Wood(Side.Me));
                            Army.Instance?.Show(Side.Me, (Stance)I(a[2]), (Formation)I(a[3]));
                            break;
                        case "C":
                        {
                            var c = loop.CastleOf((Team)I(a[1]));
                            if (c) SyncHealth(c.Health, P(a[2]));
                            break;
                        }
                        case "B": ApplyBuilding(loop, a); break;
                        case "U": ApplyUnit(loop, a); break;
                        case "D": ApplyVein(a); break;
                    }
                }
                catch (System.FormatException) { }
                catch (System.IndexOutOfRangeException) { }
            }
        }
        RemoveMissingUnits(lines);
    }

    void RemoveMissingBuildings()
    {
        gone.Clear();
        foreach (var kv in buildings) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (var id in gone)
        {
            var b = buildings[id];
            buildings.Remove(id);
            if (b == null) continue;
            buildingIds.Remove(b);
            if (b.Health.IsDead) continue; // collapsing already
            BuildGrid.Release(b);
            Destroy(b.gameObject);
        }
    }

    void RemoveMissingUnits(string[] lines)
    {
        seen.Clear();
        foreach (var line in lines)
            if (line.StartsWith("U ")) { var a = line.Split(' '); if (a.Length > 1 && int.TryParse(a[1], NumberStyles.Integer, Inv, out int id)) seen.Add(id); }
        gone.Clear();
        foreach (var kv in units) if (!seen.Contains(kv.Key)) gone.Add(kv.Key);
        foreach (var id in gone)
        {
            var u = units[id];
            units.Remove(id);
            // units only ever leave the field by dying
            if (u && !u.Health.IsDead) u.Health.TakeDamage(u.Health.Current + 1f, siege: true);
        }
    }

    void ApplyBuilding(GameLoop loop, string[] a)
    {
        int id = I(a[1]);
        float hp = P(a[6]), progress = P(a[7]), train = P(a[8]);
        if (!buildings.TryGetValue(id, out var b) || b == null)
        {
            if (hp <= 0f) return;
            var def = loop.buildings[I(a[2])];
            var team = (Team)I(a[3]);
            var p = new Vector3(P(a[4]), 0f, P(a[5]));
            int n = Mathf.Max(1, def.cells);
            var spot = new Placement.Spot { center = p, cells = n };
            if (def.kind == BuildingKind.Mine)
            {
                spot.deposit = GoldDeposit.Nearest(p, 1.5f);
                if (spot.deposit) spot.cells = n = 2;
            }
            spot.min = BuildGrid.Snap(p, n, out _);
            // whatever stands there locally has gone on the host (a wall piece under a new gate)
            for (int x = 0; x < n; x++)
                for (int y = 0; y < n; y++)
                {
                    var old = BuildGrid.At(new Vector2Int(spot.min.x + x, spot.min.y + y));
                    if (old && !buildingIds.ContainsKey(old)) { BuildGrid.Release(old); Destroy(old.gameObject); }
                }
            b = Building.Spawn(def, team, spot);
            if (b == null) return;
            buildings[id] = b;
            buildingIds[b] = id;
        }
        b.NetProgress(progress);
        if (b.Trainer) b.Trainer.NetProgress(train);
        SyncHealth(b.Health, hp);
    }

    void ApplyUnit(GameLoop loop, string[] a)
    {
        int id = I(a[1]);
        var p = new Vector3(P(a[4]), 0f, P(a[5]));
        float yaw = P(a[6]), hp = P(a[7]);
        if (!units.TryGetValue(id, out var u) || u == null)
        {
            var def = loop.units[I(a[2])];
            u = Instantiate(def.template, p, Quaternion.Euler(0f, yaw, 0f));
            u.gameObject.SetActive(true);
            u.Def = def;
            u.Init((Team)I(a[3]));
            u.MakePuppet();
            units[id] = u;
            Fx.Instance?.Dust(p, 0.5f);
        }
        u.PuppetTo(p, yaw);
        SyncHealth(u.Health, hp);
    }

    static void ApplyVein(string[] a)
    {
        var d = GoldDeposit.Nearest(new Vector3(P(a[1]), 0f, P(a[2])), 1.5f);
        int amount = I(a[3]);
        if (d && amount < d.amount) d.Take(d.amount - amount);
    }

    // hit points as the host has them; a loss shows as a hit, zero is death
    static void SyncHealth(Health h, float hp)
    {
        if (h == null || h.IsDead) return;
        if (hp <= 0f) { h.TakeDamage(h.Current + 1f, siege: true); return; }
        float d = hp - h.Current;
        if (d < -0.05f) h.TakeDamage(-d, siege: true);
        else if (d > 0.05f) h.Heal(d);
    }
}
