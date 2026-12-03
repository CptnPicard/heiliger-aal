using UnityEngine;

// Knecht: the worker. Carries gold from a Goldmine to the Haupthaus, chops trees
// and carries the wood to a Holzhütte, and puts up buildings. Not much of a
// fighter. Grumbles now and then when he's ordered about.
public class Peasant : Unit
{
    public enum Job { None, Gold, Wood, Build }
    enum Step { ToSite, Work, Return }

    [Header("Knecht")]
    public Transform toolArm;
    public GameObject goldSack, log;
    public float mineSeconds = 1.6f;
    public float chopInterval = 0.7f;
    public int chopsPerLoad = 5;
    public string[] selectLines = { "Ja?", "Schon wieder Arbeit?", "Ich hab heut schon genug Dreck geschaufelt.", "Wer hat Euch eigentlich gewählt?" };
    public string[] workLines = { "Na gut.", "Wenn's sein muss.", "Ich geh ja schon." };

    public Job CurrentJob { get; private set; }
    public int CarryGold { get; private set; }
    public int CarryWood { get; private set; }
    public Building Site => site;
    public Building MineTarget => mine;
    public WoodTree TreeTarget => tree;
    public BuildingDef PendingBuild => pendingDef;

    Step step;
    Building mine, site;
    WoodTree tree;
    Vector3 lastTreePos;
    float workTimer;
    int chops;
    bool hidden, warnedHut;
    Renderer[] renderers;

    BuildingDef pendingDef;
    Vector3 pendingPos;
    bool pendingPaid;

    // the bot sends a worker off to build and wants him back at work afterwards
    Job resumeJob;
    Building resumeMine;
    WoodTree resumeTree;

    protected override void Awake()
    {
        base.Awake();
        renderers = GetComponentsInChildren<Renderer>(true);
        UpdateCargo();
    }

    public string Status
    {
        get
        {
            if (pendingDef != null) return $"Geht bauen: {pendingDef.name}";
            switch (CurrentJob)
            {
                case Job.Build: return site ? $"Baut: {site.Def.name} {Mathf.RoundToInt(site.Progress * 100f)} %" : "Baut";
                case Job.Gold: return CarryGold > 0 ? $"Bringt {CarryGold} Gold heim" : step == Step.Work ? "Schürft in der Mine" : "Geht zur Goldmine";
                case Job.Wood: return CarryWood > 0 ? $"Bringt {CarryWood} Holz zur Hütte" : step == Step.Work ? "Hackt Holz" : "Geht zum Wald";
            }
            if (CarryGold > 0) return $"Trägt {CarryGold} Gold";
            if (CarryWood > 0) return $"Trägt {CarryWood} Holz";
            return "Faulenzt";
        }
    }

    public bool IsIdleWorker => CurrentJob == Job.None && pendingDef == null && Order == OrderType.Idle;

    // ------------------------------------------------------------------ orders
    protected override void OnNewOrder()
    {
        if (pendingDef != null && pendingPaid)
            GameLoop.Instance?.Add(Team, pendingDef.gold, pendingDef.wood);
        pendingDef = null;
        pendingPaid = false;
        CurrentJob = Job.None;
        site = null;
        resumeJob = Job.None;
        Hide(false);
    }

    public void OrderGold(Building m)
    {
        if (m == null || !m.IsMine || m.Team != Team) return;
        OnNewOrder();
        GoIdle();
        CurrentJob = Job.Gold;
        mine = m;
        step = CarryGold > 0 ? Step.Return : Step.ToSite;
        if (Team == Team.Ally) Say(workLines, 0.15f);
    }

    public void OrderWood(WoodTree t)
    {
        if (t == null || t.Felled) return;
        OnNewOrder();
        GoIdle();
        CurrentJob = Job.Wood;
        tree = t;
        lastTreePos = t.transform.position;
        step = CarryWood > 0 ? Step.Return : Step.ToSite;
        if (Team == Team.Ally) Say(workLines, 0.15f);
    }

    public void OrderHelpBuild(Building b)
    {
        if (b == null || !b.UnderConstruction || b.Team != Team) return;
        OnNewOrder();
        GoIdle();
        CurrentJob = Job.Build;
        site = b;
    }

    // Already paid by the caller; refunded if the order is replaced before the
    // first stone is laid. resume: go back to the current job afterwards.
    public void OrderBuild(BuildingDef def, Vector3 pos, bool resume = false)
    {
        var keepJob = CurrentJob;
        var keepMine = mine;
        var keepTree = tree;
        OnNewOrder();
        GoIdle();
        pendingDef = def;
        pendingPos = pos;
        pendingPaid = true;
        if (resume && (keepJob == Job.Gold || keepJob == Job.Wood))
        {
            resumeJob = keepJob;
            resumeMine = keepMine;
            resumeTree = keepTree;
        }
        if (Team == Team.Ally) Say(workLines, 0.2f);
    }

    public override void OnSelected()
    {
        if (Team == Team.Ally) Say(selectLines, 0.25f);
    }

    // ------------------------------------------------------------------ jobs
    protected override bool UpdateJob()
    {
        if (pendingDef != null) { UpdatePending(); return true; }
        switch (CurrentJob)
        {
            case Job.Build: UpdateBuild(); return true;
            case Job.Gold: UpdateGold(); return true;
            case Job.Wood: UpdateWood(); return true;
        }
        return false;
    }

    void UpdatePending()
    {
        var def = pendingDef;
        if ((transform.position - pendingPos).Flat().magnitude > def.radius + 1.2f)
        {
            SetDestination(pendingPos);
            return;
        }
        Agent.isStopped = true;
        if (!Placement.Check(def, pendingPos, out var snapped, out var deposit, out var reason))
        {
            GameLoop.Instance?.Add(Team, def.gold, def.wood);
            pendingDef = null;
            pendingPaid = false;
            if (Team == Team.Ally) { Hud.Instance?.Notice(reason, Palette.Enemy); Sfx.Play("deny", 0.6f, 0f); }
            AfterBuild(null);
            return;
        }
        var b = Instantiate(def.template, snapped, Facing(snapped));
        b.gameObject.SetActive(true);
        b.Init(Team, def, deposit, constructed: false);
        pendingDef = null;
        pendingPaid = false;
        CurrentJob = Job.Build;
        site = b;
    }

    // Doors face the path (the middle of the map).
    public static Quaternion Facing(Vector3 p)
    {
        if (Mathf.Abs(p.z) > 3f) return Quaternion.LookRotation(new Vector3(0f, 0f, -Mathf.Sign(p.z)));
        return Quaternion.LookRotation(new Vector3(-Mathf.Sign(p.x == 0f ? 1f : p.x), 0f, 0f));
    }

    void UpdateBuild()
    {
        if (site == null || site.Health.IsDead) { AfterBuild(null); return; }
        if (!site.UnderConstruction) { AfterBuild(site); return; }
        if (site.Health.EdgeDistance(transform.position) <= 1.3f)
        {
            Agent.isStopped = true;
            Face(site.transform.position);
            site.Work(Time.deltaTime);
            SwingTool(2.4f);
        }
        else MoveToward(site.Health, 0.5f);
    }

    // Finished (or lost) a building: a Goldmine or Holzhütte puts him straight
    // to work there; the bot's workers go back to what they did before.
    void AfterBuild(Building done)
    {
        CurrentJob = Job.None;
        site = null;
        var job = resumeJob;
        var m = resumeMine;
        var t = resumeTree;
        resumeJob = Job.None;
        if (done != null && done.IsMine) { OrderGold(done); return; }
        if (done != null && done.IsLumberHut)
        {
            var near = WoodTree.Nearest(done.transform.position, done.Def.radius + Placement.HutReach + 4f);
            if (near) { OrderWood(near); return; }
        }
        if (job == Job.Gold && m != null && m.Ready) { OrderGold(m); return; }
        if (job == Job.Wood)
        {
            var near = t != null && !t.Felled ? t : WoodTree.Nearest(transform.position, 25f);
            if (near) { OrderWood(near); return; }
        }
        GoIdle();
    }

    void UpdateGold()
    {
        var loop = GameLoop.Instance;
        if (CarryGold > 0 && step != Step.Return) step = Step.Return;
        switch (step)
        {
            case Step.ToSite:
                if (!UsableMine(mine)) mine = NearestMine();
                if (mine == null) { StopJob(); return; }
                if (mine.Health.EdgeDistance(transform.position) <= 1.3f)
                {
                    step = Step.Work;
                    workTimer = mineSeconds;
                    Agent.isStopped = true;
                    Hide(true);
                }
                else MoveToward(mine.Health, 0.4f);
                break;
            case Step.Work:
                Agent.isStopped = true;
                workTimer -= Time.deltaTime;
                if (workTimer > 0f) return;
                Hide(false);
                if (!UsableMine(mine)) { step = Step.ToSite; return; }
                CarryGold = mine.Deposit.Take(loop.goldPerTrip);
                UpdateCargo();
                step = CarryGold > 0 ? Step.Return : Step.ToSite;
                break;
            case Step.Return:
                var castle = loop.CastleOf(Team);
                if (castle == null || castle.Health.IsDead) { StopJob(); return; }
                if (castle.Health.EdgeDistance(transform.position) <= 2.2f)
                {
                    loop.Add(Team, CarryGold, 0);
                    if (Team == Team.Ally) Hud.Instance?.FloatText(transform.position + Vector3.up * 1.8f, "+" + CarryGold, Palette.Gold);
                    CarryGold = 0;
                    UpdateCargo();
                    step = Step.ToSite;
                }
                else MoveToward(castle.Health, 0.6f);
                break;
        }
    }

    bool UsableMine(Building m) => m != null && m.Ready && m.IsMine && m.Team == Team && m.Deposit && !m.Deposit.Empty;

    Building NearestMine()
    {
        Building best = null;
        float bestD = float.MaxValue;
        foreach (var d in GoldDeposit.All)
        {
            var m = d.Mine;
            if (!UsableMine(m)) continue;
            float dist = (m.transform.position - transform.position).sqrMagnitude;
            if (dist < bestD) { bestD = dist; best = m; }
        }
        return best;
    }

    void UpdateWood()
    {
        var loop = GameLoop.Instance;
        if (CarryWood > 0 && step != Step.Return) step = Step.Return;
        switch (step)
        {
            case Step.ToSite:
                if (tree == null || tree.Felled) tree = WoodTree.Nearest(lastTreePos, 14f);
                if (tree == null) { StopJob(); return; }
                lastTreePos = tree.transform.position;
                Vector3 toMe = (transform.position - tree.transform.position).Flat();
                if (toMe.magnitude <= tree.Radius + 1.1f)
                {
                    step = Step.Work;
                    workTimer = chopInterval;
                    chops = 0;
                    Agent.isStopped = true;
                }
                else
                {
                    if (toMe.sqrMagnitude < 0.01f) toMe = Vector3.back;
                    SetDestination(tree.transform.position + toMe.normalized * (tree.Radius + 0.6f));
                }
                break;
            case Step.Work:
                if (tree == null || tree.Felled) { step = Step.ToSite; return; }
                Agent.isStopped = true;
                Face(tree.transform.position);
                SwingTool(1f / chopInterval);
                workTimer -= Time.deltaTime;
                if (workTimer > 0f) return;
                workTimer = chopInterval;
                tree.Chop();
                Sfx.PlayAt("thunk", tree.transform.position, Team == Team.Ally ? 0.3f : 0.15f, 0.25f);
                if (++chops < chopsPerLoad) return;
                CarryWood = tree.Take(loop.woodPerTrip);
                UpdateCargo();
                step = Step.Return;
                break;
            case Step.Return:
                var hut = NearestHut();
                if (hut == null)
                {
                    if (Team == Team.Ally && !warnedHut)
                    {
                        warnedHut = true;
                        Hud.Instance?.Notice("Holz kommt in eine Holzhütte. Baut eine am Waldrand!", Palette.Enemy);
                    }
                    StopJob();
                    return;
                }
                warnedHut = false;
                if (hut.Health.EdgeDistance(transform.position) <= 1.3f)
                {
                    loop.Add(Team, 0, CarryWood);
                    if (Team == Team.Ally) Hud.Instance?.FloatText(transform.position + Vector3.up * 1.8f, "+" + CarryWood, Palette.Wood);
                    CarryWood = 0;
                    UpdateCargo();
                    step = Step.ToSite;
                }
                else MoveToward(hut.Health, 0.4f);
                break;
        }
    }

    Building NearestHut()
    {
        Building best = null;
        float bestD = float.MaxValue;
        foreach (var h in Health.All)
        {
            if (!h.isStructure || h.team != Team || h.IsDead) continue;
            var b = h.GetComponent<Building>();
            if (b == null || !b.IsLumberHut || !b.Ready) continue;
            float d = (h.transform.position - transform.position).sqrMagnitude;
            if (d < bestD) { bestD = d; best = b; }
        }
        return best;
    }

    void StopJob()
    {
        CurrentJob = Job.None;
        Hide(false);
        GoIdle();
    }

    // ------------------------------------------------------------------ looks
    void Hide(bool h)
    {
        if (hidden == h) return;
        hidden = h;
        foreach (var r in renderers) if (r) r.enabled = !h;
        if (!h) UpdateCargo();
    }

    void UpdateCargo()
    {
        if (goldSack) goldSack.SetActive(CarryGold > 0);
        if (log) log.SetActive(CarryWood > 0);
    }

    float toolPhase;
    void SwingTool(float rate)
    {
        toolPhase += Time.deltaTime * rate;
        if (toolArm) toolArm.localRotation = Quaternion.Euler(0f, 0f, 110f - 120f * Mathf.Abs(Mathf.Sin(toolPhase * Mathf.PI)));
    }

    protected override void Animate(float speedN)
    {
        base.Animate(speedN);
        bool working = (CurrentJob == Job.Build && site != null && Agent.isStopped) || (CurrentJob == Job.Wood && step == Step.Work);
        if (!working && toolArm)
            toolArm.localRotation = Quaternion.Slerp(toolArm.localRotation, Quaternion.Euler(0f, 0f, 20f - Mathf.Sin(phase * Mathf.PI * 2f) * 25f * speedN), Time.deltaTime * 8f);
    }

    protected override void OnTeamChanged()
    {
        CarryGold = CarryWood = 0;
        UpdateCargo();
        base.OnTeamChanged();
    }
}
