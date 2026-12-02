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
        allyFill = Bar(bars, "DEINE BURG", new Vector2(0, -32), Palette.Ally);
        enemyFill = Bar(bars, "FEINDESBURG", new Vector2(0, -74), Palette.Enemy);
        heroFill = Bar(bars, "HELD", new Vector2(0, -116), Palette.AllyLight);

        var hintBack = Img(hudGroup.transform, "HintBack", new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1280, 46), Palette.WithAlpha(Palette.Shadow, 0.6f));
        hintBack.raycastTarget = false;
        hintText = Text(hudGroup.transform, "Hint", "KLICK AUF DEN BODEN: LAUFEN   ·   KLICK AUF GOLDENEN BAUPLATZ: GEBÄUDE WÄHLEN   ·   ESC: PAUSE",
            20, Palette.WithAlpha(Palette.TextLight, 0.85f), TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1500, 36));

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
        yield return Line("ROTE RITTER:  „Gebt uns den Heiligen Gral!“", Palette.Enemy, 2.4f);
        yield return Line("DEINE WACHE:  „Die wollen unseren Heiligen Aal!“", Palette.Ally, 2.6f);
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

        troopsText.text = $"<color=#{ColorUtility.ToHtmlStringRGB(Palette.Ally)}>DEINE TRUPPEN {loop.UnitCount(Team.Ally)}</color>   ·   <color=#{ColorUtility.ToHtmlStringRGB(Palette.Enemy)}>FEINDE {loop.UnitCount(Team.Enemy)}</color>";
        timeText.text = $"Zeit {FormatTime(loop.RunTime)}";

        float k = 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime);
        if (loop.playerCastle) allyShown = Mathf.Lerp(allyShown, loop.playerCastle.Health.Fraction, k);
        if (loop.enemyCastle) enemyShown = Mathf.Lerp(enemyShown, loop.enemyCastle.Health.Fraction, k);
        if (loop.hero) heroShown = Mathf.Lerp(heroShown, loop.hero.Health.Fraction, k);
        allyFill.fillAmount = allyShown;
        enemyFill.fillAmount = enemyShown;
        heroFill.fillAmount = heroShown;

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
