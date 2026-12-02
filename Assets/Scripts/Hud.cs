using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// The game shell and HUD, built in code with uGUI + TextMeshPro, palette-styled.
// Screens follow GameLoop's state: Ready = title, Running = HUD, Paused = pause
// menu, Won/Lost = end screen. Also: build menu, speech bubbles, notices.
public class Hud : MonoBehaviour
{
    public static Hud Instance { get; private set; }
    public Camera worldCamera;

    RectTransform root;
    Sprite white;
    TMP_FontAsset font;

    CanvasGroup hudGroup, titleGroup, pauseGroup, endGroup, menuGroup;
    Image grenadeCd, grenadeFrame;
    TMP_Text grenadeCdText;
    TMP_Text goldText, troopsText, timeText, hintText, heroDownText, noticeText, dialogText;
    TMP_Text titlePrompt, endTitle, endSub, endStats, endRecord, menuGoldText;
    Image allyFill, enemyFill, heroFill, flash, fade, hitEdge;
    RectTransform goldPanel;
    float goldShown, allyShown = 1f, enemyShown = 1f, heroShown = 1f;
    float heroDownUntil, noticeUntil;

    Plot menuPlot;
    readonly List<(Button button, Image back, TMP_Text cost, BuildingDef def)> cards = new List<(Button, Image, TMP_Text, BuildingDef)>();

    class Floater { public TMP_Text text; public Image back, edge; public Vector3 world; public Transform follow; public float age, life; public bool rise; }
    readonly List<Floater> floaters = new List<Floater>();

    class HpBar { public RectTransform rt; public Image fill, trail, frame; public Image[] ticks; public float trail01 = 1f; public int seen; }
    readonly Dictionary<Health, HpBar> hpBars = new Dictionary<Health, HpBar>();
    readonly Dictionary<Health, Vector2> barHeights = new Dictionary<Health, Vector2>(); // (height, measured at)
    readonly Stack<HpBar> hpBarPool = new Stack<HpBar>();
    readonly List<Health> hpBarGone = new List<Health>();
    Transform barLayer;
    readonly HashSet<Health> measuredStable = new HashSet<Health>();
    int barFrame;
    const float HpPerTick = 25f;
    static readonly Color HeroGreen = Color.Lerp(Palette.Meadow, Palette.Hay, 0.25f) * 1.35f;
    readonly Stack<Floater> floaterPool = new Stack<Floater>();

    public bool BuildMenuOpen => menuGroup != null && menuGroup.alpha > 0.5f;

    void Awake()
    {
        Instance = this;
        var tex = new Texture2D(4, 4);
        var px = new Color[16];
        for (int i = 0; i < 16; i++) px[i] = Color.white;
        tex.SetPixels(px);
        tex.Apply();
        white = Sprite.Create(tex, new Rect(0, 0, 4, 4), new Vector2(0.5f, 0.5f));
        font = TMP_Settings.defaultFontAsset;
        Build();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    void Start()
    {
        var loop = GameLoop.Instance;
        loop.StateChanged += OnState;
        goldShown = loop.Gold;
        BuildMenuCards(loop.buildings);
        OnState(loop.State);
    }

    public static string FormatTime(float seconds)
    {
        int s = Mathf.FloorToInt(seconds);
        return $"{s / 60}:{s % 60:00}";
    }

    // ------------------------------------------------------------------ build
    void Build()
    {
        if (EventSystem.current == null)
        {
            var es = new GameObject("EventSystem", typeof(EventSystem), typeof(InputSystemUIInputModule));
            es.transform.SetParent(transform, false);
        }

        var canvasGo = new GameObject("HUD Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        canvasGo.transform.SetParent(transform, false);
        var canvas = canvasGo.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = canvasGo.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)canvasGo.transform;

        Color panel = Palette.WithAlpha(Palette.Shadow, 0.8f);

        // ---- LoL-style health bars over enemies, below the speech bubbles ----
        var barGroup = Group("HealthBars");
        barGroup.blocksRaycasts = false;
        barLayer = barGroup.transform;

        // ---- speech / floaters live under everything else ----
        var floatLayer = Group("Floaters");
        floatLayer.blocksRaycasts = false;
        floaterLayer = floatLayer.transform;

        // ---- HUD ----
        hudGroup = Group("HUD");
        goldPanel = Panel(hudGroup.transform, "Gold", new Vector2(0, 1), new Vector2(30, -26), new Vector2(250, 74), panel);
        var gem = Img(goldPanel, "Gem", new Vector2(0, 0.5f), new Vector2(42, 0), new Vector2(26, 26), Palette.Gold);
        gem.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
        goldText = Text(goldPanel, "Value", "150", 40, Palette.Gold, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(150, 0), new Vector2(150, 60));

        var mid = Panel(hudGroup.transform, "Troops", new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(560, 92), panel);
        troopsText = Text(mid, "Troops", "", 30, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(540, 44));
        timeText = Text(mid, "Time", "", 22, Palette.WithAlpha(Palette.TextLight, 0.75f), TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(540, 30));

        var bars = Panel(hudGroup.transform, "Bars", new Vector2(1, 1), new Vector2(-30, -26), new Vector2(420, 150), panel);
        allyFill = Bar(bars, "ENGLÄNDER", new Vector2(0, -32), Palette.Ally);
        enemyFill = Bar(bars, "FRANZOSEN", new Vector2(0, -74), Palette.Enemy);
        heroFill = Bar(bars, "HELD", new Vector2(0, -116), Palette.AllyLight);

        var hintBack = Img(hudGroup.transform, "HintBack", new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1280, 46), Palette.WithAlpha(Palette.Shadow, 0.6f));
        hintBack.raycastTarget = false;
        hintText = Text(hudGroup.transform, "Hint", "KLICK: LAUFEN   ·   KLICK AUF GEGNER: ANGREIFEN   ·   GOLDENER BAUPLATZ: BAUEN   ·   Q: GRANATE   ·   ESC: PAUSE",
            20, Palette.WithAlpha(Palette.TextLight, 0.85f), TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1500, 36));

        // ---- Hero ability: Heilige Handgranate ----
        var gb = Img(hudGroup.transform, "GrenadeButton", new Vector2(1, 0), new Vector2(-175, 140), new Vector2(290, 116), panel);
        var gbtn = gb.gameObject.AddComponent<Button>();
        gbtn.onClick.AddListener(() => { UnityEngine.EventSystems.EventSystem.current?.SetSelectedGameObject(null); InputRouter.Instance?.BeginAim(); });
        var nav = gbtn.navigation; nav.mode = Navigation.Mode.None; gbtn.navigation = nav;
        grenadeFrame = Img(gb.transform, "Frame", new Vector2(0.5f, 1), new Vector2(0, -3), new Vector2(290, 6), Palette.Gold);
        grenadeFrame.raycastTarget = false;
        var orb = Img(gb.transform, "Orb", new Vector2(0, 0.5f), new Vector2(56, -6), new Vector2(46, 46), Palette.Gold);
        orb.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
        orb.raycastTarget = false;
        var crossV = Img(gb.transform, "CrossV", new Vector2(0, 0.5f), new Vector2(56, 30), new Vector2(7, 26), Palette.Gold);
        var crossH = Img(gb.transform, "CrossH", new Vector2(0, 0.5f), new Vector2(56, 34), new Vector2(20, 7), Palette.Gold);
        crossV.raycastTarget = crossH.raycastTarget = false;
        Text(gb.transform, "Name", "HEILIGE\nHANDGRANATE", 20, Palette.TextLight, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(190, 10), new Vector2(180, 60));
        Text(gb.transform, "Key", "Q, DANN KLICK", 14, Palette.WithAlpha(Palette.TextLight, 0.6f), TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(190, -36), new Vector2(180, 24));
        grenadeCd = Img(gb.transform, "Cooldown", new Vector2(0, 0.5f), new Vector2(56, 0), new Vector2(96, 96), Palette.WithAlpha(Palette.Shadow, 0.78f));
        grenadeCd.type = Image.Type.Filled;
        grenadeCd.fillMethod = Image.FillMethod.Radial360;
        grenadeCd.fillOrigin = (int)Image.Origin360.Top;
        grenadeCd.fillClockwise = false;
        grenadeCd.raycastTarget = false;
        grenadeCdText = Text(gb.transform, "CdText", "", 40, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0, 0.5f), new Vector2(56, 0), new Vector2(110, 60));

        dialogText = Text(hudGroup.transform, "Dialog", "", 34, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 130), new Vector2(1600, 60));
        noticeText = Text(hudGroup.transform, "Notice", "", 26, Palette.Enemy, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -150), new Vector2(1200, 40));
        heroDownText = Text(hudGroup.transform, "HeroDown", "", 32, Palette.Enemy, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -170), new Vector2(900, 50));

        hitEdge = Img(root, "HitEdge", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Enemy, 0f), stretch: true);
        hitEdge.raycastTarget = false;

        // ---- Build menu ----
        menuGroup = Group("BuildMenu");
        var mp = Panel(menuGroup.transform, "Panel", new Vector2(0.5f, 0), new Vector2(0, 100), new Vector2(1240, 470), Palette.WithAlpha(Palette.Shadow, 0.94f));
        Text(mp, "Title", "BAUPLATZ · WÄHLE EIN GEBÄUDE", 34, Palette.Gold, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(330, -40), new Vector2(620, 50));
        Text(mp, "Sub", "Die Wahl ist endgültig.", 22, Palette.WithAlpha(Palette.TextLight, 0.7f), TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(330, -76), new Vector2(620, 30));
        menuGoldText = Text(mp, "Gold", "", 28, Palette.Gold, TextAlignmentOptions.Right, new Vector2(1, 1), new Vector2(-260, -44), new Vector2(300, 40));
        var close = Img(mp, "Close", new Vector2(1, 1), new Vector2(-50, -46), new Vector2(56, 56), Palette.WithAlpha(Palette.Stone, 0.9f));
        var closeBtn = close.gameObject.AddComponent<Button>();
        closeBtn.onClick.AddListener(() => { Sfx.Play("click", 0.6f, 0f); CloseBuildMenu(); });
        Text(close.transform, "X", "X", 30, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(50, 50));
        menuPanel = mp;

        // ---- Title ----
        titleGroup = Group("Title");
        var scrim = Img(titleGroup.transform, "Scrim", new Vector2(0.5f, 0.5f), new Vector2(0, 120), new Vector2(1920, 430), Palette.WithAlpha(Palette.Shadow, 0.55f));
        scrim.raycastTarget = false;
        var title = Text(titleGroup.transform, "Name", "HEILIGER AAL", 160, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.6f), new Vector2(0, 50), new Vector2(1700, 200));
        title.characterSpacing = 8;
        Text(titleGroup.transform, "Sub", "Baue deine Burg aus · Schick deine Truppen · Hol dir den Aal", 34, Palette.AllyLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.6f), new Vector2(0, -60), new Vector2(1500, 50));
        titlePrompt = Text(titleGroup.transform, "Prompt", "BELIEBIGE TASTE ZUM STARTEN", 30, Palette.WithAlpha(Palette.TextLight, 0.7f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.25f), Vector2.zero, new Vector2(1200, 50));
        titlePrompt.characterSpacing = 12;

        // ---- Pause ----
        pauseGroup = Group("Pause");
        Img(pauseGroup.transform, "Dim", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Shadow, 0.65f), stretch: true);
        var pp = Panel(pauseGroup.transform, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(620, 520), Palette.WithAlpha(Palette.Shadow, 0.92f));
        Text(pp, "Title", "PAUSE", 72, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(600, 90));
        Slider(pp, "MUSIK", new Vector2(0, 90), Sfx.MusicGain, v => Sfx.MusicGain = v);
        Slider(pp, "EFFEKTE", new Vector2(0, 20), Sfx.SfxGain, v => { Sfx.SfxGain = v; Sfx.Play("blip", 0.6f); });
        Button(pp, "WEITER (ESC)", new Vector2(0, -85), Palette.Ally, () => GameLoop.Instance.TogglePause());
        Button(pp, "NEUSTART", new Vector2(0, -175), Palette.Stone, () => GameLoop.Instance.Restart());

        // ---- End ----
        endGroup = Group("End");
        Img(endGroup.transform, "Dim", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Shadow, 0.6f), stretch: true);
        endTitle = Text(endGroup.transform, "Title", "", 120, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 230), new Vector2(1800, 150));
        endSub = Text(endGroup.transform, "Sub", "", 34, Palette.AllyLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 130), new Vector2(1600, 50));
        endStats = Text(endGroup.transform, "Stats", "", 32, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(1500, 50));
        endRecord = Text(endGroup.transform, "Record", "", 26, Palette.WithAlpha(Palette.AllyLight, 0.85f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(1500, 40));
        Button(endGroup.transform, "NOCHMAL (R)", new Vector2(0, -130), Palette.Ally, () => GameLoop.Instance.Restart());

        // ---- Overlays ----
        flash = Img(root, "Flash", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Gold, 0f), stretch: true);
        flash.raycastTarget = false;
        fade = Img(root, "Fade", Vector2.zero, Vector2.zero, Vector2.zero, Palette.Shadow, stretch: true);
        fade.raycastTarget = false;
        StartCoroutine(Ease.Tween(0.6f, t => fade.color = Palette.WithAlpha(Palette.Shadow, 1f - t), Ease.OutCubic));
    }

    Transform floaterLayer;
    RectTransform menuPanel;

    void BuildMenuCards(BuildingDef[] defs)
    {
        if (defs == null) return;
        const float w = 380, h = 160;
        for (int i = 0; i < defs.Length; i++)
        {
            var def = defs[i];
            int col = i % 3, row = i / 3;
            var pos = new Vector2(-400 + col * 400, -190 - row * 180);
            var back = Img(menuPanel, def.name, new Vector2(0.5f, 1), pos, new Vector2(w, h), Color.Lerp(Palette.Shadow, Palette.Stone, 0.3f));
            back.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            var icon = Img(back.transform, "Icon", new Vector2(0, 0.5f), new Vector2(50, 18), new Vector2(54, 54), def.iconColor);
            icon.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
            Text(back.transform, "Name", def.name.ToUpperInvariant(), 26, Palette.TextLight, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(240, -30), new Vector2(280, 36));
            Text(back.transform, "Unit", "→ " + def.unitName, 22, Palette.Gold, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(240, -62), new Vector2(280, 30));
            var blurb = Text(back.transform, "Blurb", def.blurb, 17, Palette.WithAlpha(Palette.TextLight, 0.75f), TextAlignmentOptions.TopLeft, new Vector2(0, 1), new Vector2(240, -108), new Vector2(280, 56));
            blurb.textWrappingMode = TextWrappingModes.Normal;
            blurb.outlineWidth = 0f;
            var cost = Text(back.transform, "Cost", def.cost.ToString(), 26, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0, 0), new Vector2(50, 30), new Vector2(90, 34));
            var b = back.gameObject.AddComponent<Button>();
            var colors = b.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = Color.Lerp(Color.white, Palette.Gold, 0.35f);
            colors.pressedColor = Color.Lerp(Color.white, Palette.Shadow, 0.3f);
            colors.disabledColor = Palette.WithAlpha(Palette.Shadow, 0.6f);
            b.colors = colors;
            b.onClick.AddListener(() => Choose(def));
            cards.Add((b, back, cost, def));
        }
    }

    // ------------------------------------------------------------------ build menu
    public void OpenBuildMenu(Plot plot)
    {
        menuPlot = plot;
        Show(menuGroup, true);
        StartCoroutine(Ease.Tween(0.2f, k => menuPanel.localScale = Vector3.one * Mathf.Lerp(0.9f, 1f, Ease.OutBack(k)), x => x));
    }

    public void CloseBuildMenu()
    {
        menuPlot = null;
        if (menuGroup) Show(menuGroup, false);
    }

    void Choose(BuildingDef def)
    {
        var loop = GameLoop.Instance;
        if (menuPlot == null || !menuPlot.CanBuild) { CloseBuildMenu(); return; }
        if (!loop.TrySpend(def.cost))
        {
            Sfx.Play("deny", 0.6f, 0f);
            Notice("Zu wenig Gold", Palette.Enemy);
            return;
        }
        var plot = menuPlot;
        CloseBuildMenu();
        if (plot.Build(def))
        {
            loop.OnPlayerBuilt();
            FloatText(plot.transform.position + Vector3.up * 3f, def.name + "!", Palette.Gold);
        }
        else loop.AddGold(def.cost);
    }

    // ------------------------------------------------------------------ state
    void OnState(RunState s)
    {
        StartCoroutine(Ease.Tween(0.3f, t => fade.color = Palette.WithAlpha(Palette.Shadow, 0.5f * (1f - t)), Ease.OutCubic));
        Show(titleGroup, s == RunState.Ready);
        Show(hudGroup, s == RunState.Running || s == RunState.Paused);
        Show(pauseGroup, s == RunState.Paused);
        Show(endGroup, s == RunState.Won || s == RunState.Lost);
        if (s != RunState.Running) CloseBuildMenu();

        if (s == RunState.Won || s == RunState.Lost)
        {
            var loop = GameLoop.Instance;
            bool won = s == RunState.Won;
            endTitle.text = won ? "DER AAL IST UNSER!" : "SIE IST EINE EX-BURG.";
            endTitle.color = won ? Palette.Gold : Palette.Enemy;
            endSub.text = won ? "Die Feindesburg liegt in Trümmern. Halleluja!" : "Hinüber. Ganz und gar. Da hilft auch kein Rütteln mehr.";
            endStats.text = $"Zeit {FormatTime(loop.RunTime)}   ·   Besiegte Feinde: {loop.Kills}   ·   Gebäude gebaut: {loop.BuildingsBuilt}";
            endRecord.text = "";
            StartCoroutine(Milestone(endTitle.transform, won ? Palette.Gold : Palette.Enemy));
            Sfx.Play(won ? "fanfare" : "horn", 0.9f, 0f);
            if (won) Fx.Instance?.Burst(loop.enemyCastle.transform.position + Vector3.up * 5f, Palette.Gold, 60, 8f, 0.4f);
        }
    }

    public void PlayOpeningDialog() => StartCoroutine(Opening());

    IEnumerator Opening()
    {
        yield return new WaitForSeconds(0.6f);
        yield return Line("ENGLÄNDER:  „Gebt uns den Heiligen Gral!“", Palette.Ally, 2.4f);
        yield return Line("FRANZOSEN:  „Die wollen unseren Heiligen Aal!“", Palette.Enemy, 2.6f);
    }

    IEnumerator Line(string text, Color color, float seconds)
    {
        dialogText.text = text;
        dialogText.color = color;
        yield return Ease.Tween(0.25f, k => dialogText.alpha = k, Ease.OutCubic);
        yield return new WaitForSeconds(seconds);
        yield return Ease.Tween(0.25f, k => dialogText.alpha = 1f - k, Ease.OutCubic);
    }

    // flash -> banner in (OutBack) -> hold
    IEnumerator Milestone(Transform banner, Color flashColor)
    {
        StartCoroutine(Ease.Tween(0.12f, t => flash.color = Palette.WithAlpha(flashColor, 0.45f * (1f - t)), Ease.OutCubic));
        banner.localScale = Vector3.zero;
        yield return new WaitForSecondsRealtime(0.05f);
        yield return Ease.Tween(0.35f, t => banner.localScale = Vector3.one * Ease.OutBack(t), x => x);
    }

    // ------------------------------------------------------------------ per frame
    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null) return;

        goldShown = Mathf.MoveTowards(goldShown, loop.Gold, Mathf.Max(30f, Mathf.Abs(loop.Gold - goldShown) * 6f) * Time.unscaledDeltaTime);
        goldText.text = Mathf.RoundToInt(goldShown).ToString();

        troopsText.text = $"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Ally)}>ENGLÄNDER {loop.UnitCount(Team.Ally)}</color>   ·   <color=#{ColorUtility.ToHtmlStringRGB(Palette.Enemy)}>FRANZOSEN {loop.UnitCount(Team.Enemy)}</color>";
        timeText.text = $"Zeit {FormatTime(loop.RunTime)}";

        float k = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
        if (loop.playerCastle) allyShown = Mathf.Lerp(allyShown, loop.playerCastle.Health.Fraction, k);
        if (loop.enemyCastle) enemyShown = Mathf.Lerp(enemyShown, loop.enemyCastle.Health.Fraction, k);
        if (loop.hero) heroShown = Mathf.Lerp(heroShown, loop.hero.Health.Fraction, k);
        allyFill.fillAmount = allyShown;
        enemyFill.fillAmount = enemyShown;
        heroFill.fillAmount = heroShown;

        if (loop.hero)
        {
            var h = loop.hero;
            float cd = h.GrenadeCooldownLeft;
            bool aiming = InputRouter.Instance != null && InputRouter.Instance.Aiming;
            grenadeCd.fillAmount = h.IsDead ? 1f : h.Throwing ? 1f : cd / Mathf.Max(0.01f, h.grenadeCooldown);
            grenadeCdText.text = h.Throwing || aiming ? "" : cd > 0f ? Mathf.CeilToInt(cd).ToString() : "";
            float pulse = h.GrenadeReady ? 0.65f + 0.35f * Mathf.Sin(Time.unscaledTime * 5f) : 0.25f;
            grenadeFrame.color = Palette.WithAlpha(Palette.Gold, aiming ? 1f : pulse);
        }

        if (heroDownUntil > 0f)
        {
            float left = heroDownUntil - Time.time;
            heroDownText.text = left > 0f ? $"HELD BESIEGT · ZURÜCK IN {Mathf.CeilToInt(left)} S" : "";
        }
        noticeText.alpha = Mathf.Clamp01((noticeUntil - Time.unscaledTime) / 0.4f);

        if (titleGroup.alpha > 0.5f)
            titlePrompt.alpha = Mathf.Lerp(0.5f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2f * Mathf.PI / 1.6f));

        if (BuildMenuOpen)
        {
            menuGoldText.text = $"GOLD {loop.Gold}";
            foreach (var c in cards) c.button.interactable = loop.Gold >= c.def.cost;
            if (menuPlot == null || !menuPlot.CanBuild) CloseBuildMenu();
        }

        var e = hitEdge.color;
        e.a = Mathf.MoveTowards(e.a, 0f, Time.unscaledDeltaTime * 0.8f);
        hitEdge.color = e;

        UpdateHealthBars();
        UpdateFloaters();
    }

    // ------------------------------------------------------------------ feedback API
    public void FloatText(Vector3 world, string text, Color color) => AddFloater(world, null, text, color, 0.9f, rise: true, bubble: false);

    // A speech bubble that follows a unit for a moment.
    public void Say(Transform who, string text, Color teamColor) => AddFloater(who.position, who, text, teamColor, 1.9f, rise: false, bubble: true);

    public void Notice(string text, Color color)
    {
        noticeText.text = text;
        noticeText.color = color;
        noticeUntil = Time.unscaledTime + 2.4f;
    }

    void AddFloater(Vector3 world, Transform follow, string text, Color color, float life, bool rise, bool bubble)
    {
        if (bubble && follow != null)
            foreach (var old in floaters)
                if (old.follow == follow && old.back.enabled) old.age = Mathf.Max(old.age, old.life);
        var f = floaterPool.Count > 0 ? floaterPool.Pop() : NewFloater();
        f.world = world;
        f.follow = follow;
        f.age = 0f;
        f.life = life;
        f.rise = rise;
        f.text.text = text;
        f.text.fontSize = bubble ? 26 : 34;
        f.text.color = bubble ? Palette.Shadow : color;
        f.text.outlineWidth = bubble ? 0f : 0.18f;
        f.back.enabled = bubble;
        if (bubble)
        {
            f.back.color = Palette.WithAlpha(Palette.Snow, 0.95f);
            f.back.rectTransform.sizeDelta = new Vector2(f.text.GetPreferredValues(text).x + 30f, 44f);
            f.edge.enabled = true;
            f.edge.color = color;
            f.edge.rectTransform.sizeDelta = new Vector2(f.back.rectTransform.sizeDelta.x, 6f);
        }
        else f.edge.enabled = false;
        f.text.gameObject.SetActive(true);
        floaters.Add(f);
    }

    Floater NewFloater()
    {
        var holder = new GameObject("Floater", typeof(RectTransform));
        var rt = (RectTransform)holder.transform;
        rt.SetParent(floaterLayer, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        var back = Img(rt, "Back", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(100, 44), Palette.Snow);
        back.raycastTarget = false;
        var edge = Img(rt, "Edge", new Vector2(0.5f, 0.5f), new Vector2(0, -22), new Vector2(100, 6), Palette.Ally);
        edge.raycastTarget = false;
        var text = Text(rt, "Text", "", 30, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 50));
        return new Floater { text = text, back = back, edge = edge };
    }

    // One bar over everything alive that can be hit: units, buildings, towers,
    // castles and the hero. English blue, French red, the hero green and larger
    // (as in LoL). Dark frame, a pale trail that drains after a hit, a tick per
    // 25 HP on units, and a gold frame on the hero's current target.
    void UpdateHealthBars()
    {
        var loop = GameLoop.Instance;
        var cam = worldCamera ? worldCamera : Camera.main;
        var st = loop ? loop.State : RunState.Ready;
        bool show = cam != null && (st == RunState.Running || st == RunState.Paused);
        barLayer.gameObject.SetActive(show);
        if (!show) return;
        barFrame++;
        var target = loop.hero ? loop.hero.AttackTarget : null;
        var heroH = loop.hero ? loop.hero.Health : null;
        foreach (var h in Health.All)
        {
            if (h.IsDead) continue;
            bool isHero = h == heroH;
            bool isCastle = h.isStructure && h.radius >= 4f;
            if (!hpBars.TryGetValue(h, out var b)) { b = hpBarPool.Count > 0 ? hpBarPool.Pop() : NewHpBar(); hpBars[h] = b; b.trail01 = h.Fraction; SetupTicks(b, h); }
            b.seen = barFrame;
            Vector3 sp = cam.WorldToScreenPoint(h.transform.position + Vector3.up * BarHeight(h));
            if (sp.z <= 0f) { b.rt.gameObject.SetActive(false); continue; }
            b.rt.gameObject.SetActive(true);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var local);
            b.rt.anchoredPosition = local;
            float w = isHero ? 104f : isCastle ? 170f : h.isStructure ? 120f : 70f;
            b.rt.sizeDelta = new Vector2(w, isHero ? 15f : h.isStructure ? 13f : 11f);
            float f = h.Fraction;
            b.trail01 = f >= b.trail01 ? f : Mathf.MoveTowards(b.trail01, f, Time.deltaTime * 0.8f);
            b.fill.fillAmount = f;
            b.trail.fillAmount = b.trail01;
            b.fill.color = isHero ? HeroGreen : Palette.TeamColor(h.team);
            b.frame.color = h == target ? Palette.Gold : Palette.WithAlpha(Palette.Shadow, 0.9f);
            for (int i = 0; i < b.ticks.Length; i++)
                if (b.ticks[i].enabled)
                    b.ticks[i].rectTransform.anchoredPosition = new Vector2(((i + 1) * HpPerTick / h.max - 0.5f) * (w - 4f), 0f);
        }
        hpBarGone.Clear();
        foreach (var kv in hpBars) if (kv.Value.seen != barFrame || kv.Key == null) hpBarGone.Add(kv.Key);
        foreach (var h in hpBarGone)
        {
            var b = hpBars[h];
            b.rt.gameObject.SetActive(false);
            hpBars.Remove(h);
            barHeights.Remove(h);
            measuredStable.Remove(h);
            hpBarPool.Push(b);
        }
    }

    float BarHeight(Health h)
    {
        // structures rise out of the ground when built: re-measure them every
        // half second until two measurements agree
        if (barHeights.TryGetValue(h, out var c) && (!h.isStructure || measuredStable.Contains(h) || Time.time - c.y < 0.5f)) return c.x;
        float y;
        float top = h.transform.position.y + 1.6f;
        bool any = false;
        foreach (var r in h.GetComponentsInChildren<Renderer>())
        {
            if (r is ParticleSystemRenderer || r is LineRenderer || r.name == "Hull") continue;
            top = any ? Mathf.Max(top, r.bounds.max.y) : r.bounds.max.y;
            any = true;
        }
        y = Mathf.Clamp(top - h.transform.position.y + 0.45f, 1.2f, 13f);
        if (barHeights.TryGetValue(h, out var prev) && Mathf.Abs(prev.x - y) < 0.05f) measuredStable.Add(h);
        barHeights[h] = new Vector2(y, Time.time);
        return y;
    }

    HpBar NewHpBar()
    {
        var b = new HpBar();
        b.frame = Img(barLayer, "HpBar", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70, 11), Palette.Shadow);
        b.frame.raycastTarget = false;
        b.rt = b.frame.rectTransform;
        var back = Img(b.rt, "Back", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Iron, 0.95f), stretch: true);
        back.rectTransform.offsetMin = new Vector2(2, 2); back.rectTransform.offsetMax = new Vector2(-2, -2);
        b.trail = Img(back.transform, "Trail", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Snow, 0.85f), stretch: true);
        b.fill = Img(back.transform, "Fill", Vector2.zero, Vector2.zero, Vector2.zero, Palette.Enemy, stretch: true);
        foreach (var im in new[] { back, b.trail, b.fill }) im.raycastTarget = false;
        b.trail.type = b.fill.type = Image.Type.Filled;
        b.trail.fillMethod = b.fill.fillMethod = Image.FillMethod.Horizontal;
        b.ticks = new Image[8];
        for (int i = 0; i < b.ticks.Length; i++)
        {
            var t = Img(back.transform, "Tick", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1.5f, 6f), Palette.WithAlpha(Palette.Shadow, 0.8f));
            t.raycastTarget = false;
            b.ticks[i] = t;
        }
        return b;
    }

    void SetupTicks(HpBar b, Health h)
    {
        int n = Mathf.Clamp(Mathf.CeilToInt(h.max / HpPerTick) - 1, 0, b.ticks.Length);
        if (h.isStructure) n = 0;
        for (int i = 0; i < b.ticks.Length; i++) b.ticks[i].enabled = i < n;
    }

    void UpdateFloaters()
    {
        var cam = worldCamera ? worldCamera : Camera.main;
        var st = GameLoop.Instance ? GameLoop.Instance.State : RunState.Ready;
        floaterLayer.gameObject.SetActive(st == RunState.Running || st == RunState.Paused);
        for (int i = floaters.Count - 1; i >= 0; i--)
        {
            var f = floaters[i];
            f.age += Time.unscaledDeltaTime;
            float k = f.age / f.life;
            if (f.follow) f.world = f.follow.position;
            var holder = (RectTransform)f.text.transform.parent;
            if (k >= 1f || cam == null || (f.follow == null && !f.rise))
            {
                holder.gameObject.SetActive(false);
                floaters.RemoveAt(i);
                floaterPool.Push(f);
                continue;
            }
            holder.gameObject.SetActive(true);
            float lift = f.rise ? 0.9f * Ease.OutCubic(k) : 0f;
            Vector3 sp = cam.WorldToScreenPoint(f.world + Vector3.up * ((f.rise ? 0.9f : 2.9f) + lift));
            if (sp.z < 0f) { holder.gameObject.SetActive(false); continue; }
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var local);
            holder.anchoredPosition = local;
            float alpha = f.rise ? 1f - k * k : Mathf.Clamp01((1f - k) / 0.2f);
            f.text.alpha = alpha;
            if (f.back.enabled) f.back.color = Palette.WithAlpha(Palette.Snow, 0.95f * alpha);
            if (f.edge.enabled) f.edge.color = Palette.WithAlpha(f.edge.color, alpha);
            holder.localScale = Vector3.one * (k < 0.12f ? Ease.OutBack(k / 0.12f) : 1f);
        }
    }

    public void PopGold()
    {
        StartCoroutine(Ease.Tween(0.15f, t => goldPanel.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(t * Mathf.PI)), x => x));
    }

    public void FlashBaseHit()
    {
        var c = hitEdge.color;
        c.a = Mathf.Max(c.a, 0.18f);
        hitEdge.color = c;
    }

    public void FlashHeroHit()
    {
        var c = hitEdge.color;
        c.a = Mathf.Max(c.a, 0.06f);
        hitEdge.color = c;
    }

    public void SetHeroDown(bool down, float seconds)
    {
        heroDownUntil = down ? Time.time + seconds : 0f;
        if (!down) heroDownText.text = "";
    }

    public void SetRecord(string text) => endRecord.text = text;

    // ------------------------------------------------------------------ widgets
    CanvasGroup Group(string name)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(CanvasGroup));
        var rt = (RectTransform)go.transform;
        rt.SetParent(root, false);
        rt.anchorMin = Vector2.zero;
        rt.anchorMax = Vector2.one;
        rt.offsetMin = rt.offsetMax = Vector2.zero;
        return go.GetComponent<CanvasGroup>();
    }

    void Show(CanvasGroup g, bool on)
    {
        g.alpha = on ? 1f : 0f;
        g.interactable = on;
        g.blocksRaycasts = on;
    }

    RectTransform Panel(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color c)
    {
        var img = Img(parent, name, anchor, pos, size, c);
        img.rectTransform.pivot = anchor;
        img.rectTransform.anchoredPosition = pos;
        // thin gold rule along the top edge: a deliberate frame, not a default box
        var rule = Img(img.transform, "Rule", new Vector2(0.5f, 1), new Vector2(0, -2), new Vector2(size.x, 4), Palette.WithAlpha(Palette.Gold, 0.8f));
        rule.raycastTarget = false;
        return img.rectTransform;
    }

    Image Img(Transform parent, string name, Vector2 anchor, Vector2 pos, Vector2 size, Color c, bool stretch = false)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(Image));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        if (stretch)
        {
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
        }
        else
        {
            rt.anchorMin = rt.anchorMax = anchor;
            rt.sizeDelta = size;
            rt.anchoredPosition = pos;
        }
        var img = go.GetComponent<Image>();
        img.sprite = white;
        img.color = c;
        return img;
    }

    TMP_Text Text(Transform parent, string name, string value, float size, Color c, TextAlignmentOptions align, Vector2 anchor, Vector2 pos, Vector2 box)
    {
        var go = new GameObject(name, typeof(RectTransform), typeof(TextMeshProUGUI));
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.sizeDelta = box;
        rt.anchoredPosition = pos;
        var t = go.GetComponent<TextMeshProUGUI>();
        if (font) t.font = font;
        t.text = value;
        t.fontSize = size;
        t.color = c;
        t.alignment = align;
        t.fontStyle = FontStyles.Bold;
        t.characterSpacing = 3;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.18f;
        t.outlineColor = Palette.Shadow;
        return t;
    }

    Image Bar(RectTransform parent, string label, Vector2 pos, Color fillColor)
    {
        Text(parent, label, label, 20, Palette.TextLight, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(100, pos.y), new Vector2(170, 34));
        var back = Img(parent, label + "Back", new Vector2(0, 1), new Vector2(295, pos.y), new Vector2(220, 22), Palette.WithAlpha(Palette.Iron, 0.95f));
        var fill = Img(back.transform, "Fill", Vector2.zero, Vector2.zero, Vector2.zero, fillColor, stretch: true);
        fill.type = Image.Type.Filled; // needs a sprite, which Img sets
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillAmount = 1f;
        return fill;
    }

    void Button(Transform parent, string label, Vector2 pos, Color c, System.Action onClick)
    {
        var img = Img(parent, label, new Vector2(0.5f, 0.5f), pos, new Vector2(380, 72), c);
        var b = img.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = Color.Lerp(Color.white, Palette.Gold, 0.35f);
        colors.pressedColor = Color.Lerp(Color.white, Palette.Shadow, 0.3f);
        colors.selectedColor = Color.white;
        b.colors = colors;
        b.onClick.AddListener(() => { Sfx.Play("click", 0.7f, 0f); onClick(); });
        Text(img.transform, "Label", label, 30, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(370, 60));
    }

    void Slider(RectTransform parent, string label, Vector2 pos, float value, System.Action<float> onChange)
    {
        Text(parent, label, label, 24, Palette.TextLight, TextAlignmentOptions.Left, new Vector2(0.5f, 0.5f), pos + new Vector2(-170, 0), new Vector2(180, 36));
        var go = DefaultControls.CreateSlider(new DefaultControls.Resources());
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(300, 22);
        rt.anchoredPosition = pos + new Vector2(90, 0);
        foreach (var img in go.GetComponentsInChildren<Image>(true))
        {
            img.sprite = white;
            img.color = img.name == "Fill" ? Palette.Gold : img.name == "Handle" ? Palette.AllyLight : Palette.WithAlpha(Palette.Stone, 0.9f);
        }
        var s = go.GetComponent<Slider>();
        s.value = value;
        s.onValueChanged.AddListener(v => onChange(v));
    }
}
