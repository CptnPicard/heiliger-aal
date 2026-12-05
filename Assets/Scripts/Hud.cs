using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// Sprites for the HUD, made by AgentScripts/BuildGame.cs: 9-slice frames and the
// painted command and resource icons. Unit and building icons sit on their defs.
[System.Serializable]
public class HudArt
{
    public Sprite panel, slot, highlight, bar, barFill, button, badge, bubble, banner, eel;
    public Sprite attack, stop, work, cancel, rally, gold, wood, food, castle, deposit, minimap;
}

// The game shell and HUD, built in code with uGUI + TextMeshPro, palette-styled.
// Screens follow GameLoop's state: Ready = title, Running = HUD, Paused = pause
// menu, Won/Lost = end screen. In the game: resources on top, selection info and
// the command card at the bottom (Warcraft style), speech bubbles, notices.
public partial class Hud : MonoBehaviour
{
    public static Hud Instance { get; private set; }
    public Camera worldCamera;
    public HudArt art = new HudArt();
    public Font paperFont; // IM FELL English (OFL), set by the scene builder
    public Texture2D cursor; // a little paper pointing finger
    public Vector4 mapRect;  // the minimap's world area: min x, min z, max x, max z
    public Vector2 cursorHotspot;

    // the printed-paper look: ink on cream, red rubric headings, dark ochre gold
    public static readonly Color InkC = new Color(0.141f, 0.098f, 0.059f);
    public static readonly Color PaperC = new Color(0.953f, 0.918f, 0.827f);
    public static readonly Color Rubric = new Color(0.56f, 0.16f, 0.1f);
    public static readonly Color Ochre = new Color(0.55f, 0.38f, 0.07f);
    public static readonly Color BlueInk = new Color(0.17f, 0.3f, 0.55f);
    public static readonly Color RedInk = new Color(0.62f, 0.18f, 0.13f);
    public static readonly Color Sepia = new Color(0.23f, 0.16f, 0.1f);
    static Color Faded(float a) => Palette.WithAlpha(InkC, a);
    // the game's bright palette colours, as printing inks
    static Color Inked(Color c)
    {
        if (c == Palette.Enemy) return RedInk;
        if (c == Palette.Ally) return BlueInk;
        if (c == Palette.Gold) return Ochre;
        if (c == Palette.Wood) return Sepia;
        if (c == Palette.Snow) return InkC;
        return c;
    }

    RectTransform root;
    Sprite white;
    TMP_FontAsset font;

    CanvasGroup hudGroup, titleGroup, pauseGroup, endGroup;
    TMP_Text goldText, woodText, foodText, troopsText, timeText, hintText, noticeText, dialogText;
    TMP_Text endTitle, endSub, endStats, endRecord;
    RectTransform titleEel;
    Image flash, fade, hitEdge, dragBox, tipIcon;
    RectTransform goldPanel;
    float goldShown;
    float noticeUntil;

    // ---- bottom: selection info + command card ----
    RectTransform infoPanel, cardPanel, tipPanel;
    TMP_Text infoName, infoSub, infoHp, infoStatus, tipName, tipCost, tipBlurb, tipReason;
    Image infoHpFill, infoIcon, infoProgressBack, infoProgressFill, portraitSlot;
    class Slot { public Image back, icon, frame, progress, dim, costBack, badge; public TMP_Text name, key, cost; public Button button; public Command cmd; }
    readonly Slot[] slots = new Slot[12];
    class Mini { public Image back, icon, hp; public TMP_Text label; public Button button; public Unit unit; }
    readonly List<Mini> minis = new List<Mini>();
    readonly List<Image> queueIcons = new List<Image>();
    readonly List<Image> queuePics = new List<Image>();
    readonly List<TMP_Text> queueLabels = new List<TMP_Text>();

    class Floater { public TMP_Text text; public Image back, edge; public Vector3 world; public Transform follow; public float age, life; public bool rise; }
    readonly List<Floater> floaters = new List<Floater>();

    class HpBar { public RectTransform rt; public Image fill, trail, frame; public Image[] ticks; public CanvasGroup group; public float trail01 = 1f; public int seen; }
    // health bars only show while the health changes: last value and when it changed
    readonly Dictionary<Health, Vector2> hpChanged = new Dictionary<Health, Vector2>();
    readonly List<Health> hpStale = new List<Health>();
    const float BarShowFor = 2.5f, BarFade = 0.6f;
    readonly Dictionary<Health, HpBar> hpBars = new Dictionary<Health, HpBar>();
    readonly Dictionary<Health, Vector2> barHeights = new Dictionary<Health, Vector2>(); // (height, measured at)
    readonly Stack<HpBar> hpBarPool = new Stack<HpBar>();
    readonly List<Health> hpBarGone = new List<Health>();
    Transform barLayer;
    readonly HashSet<Health> measuredStable = new HashSet<Health>();
    readonly HashSet<Health> selectedSet = new HashSet<Health>();
    int barFrame;
    const float HpPerTick = 25f;
    readonly Stack<Floater> floaterPool = new Stack<Floater>();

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
        if (paperFont)
        {
            var fa = TMP_FontAsset.CreateFontAsset(paperFont);
            if (fa)
            {
                fa.name = "IM FELL English (dynamic)";
                if (font) fa.fallbackFontAssetTable = new List<TMP_FontAsset> { font };
                font = fa;
            }
        }
        Build();
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;
        StopLobby();
    }

    void Start()
    {
        if (cursor) Cursor.SetCursor(cursor, cursorHotspot, CursorMode.Auto);
        var loop = GameLoop.Instance;
        loop.StateChanged += OnState;
        StartLobby();
        goldShown = loop.Gold(Side.Me);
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

        Color panel = art.panel ? Color.white : Palette.WithAlpha(Palette.Shadow, 0.8f);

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
        goldPanel = Panel(hudGroup.transform, "Resources", new Vector2(0, 1), new Vector2(22, -18), new Vector2(600, 86), panel);
        Icon(goldPanel, art.gold, new Vector2(58, 0), 54);
        goldText = Text(goldPanel, "Gold", "0", 38, Ochre, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(155, 0), new Vector2(110, 50));
        woodText = Text(goldPanel, "Income", "", 30, Ochre, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(305, 0), new Vector2(170, 50));
        Icon(goldPanel, art.food, new Vector2(422, 0), 54);
        foodText = Text(goldPanel, "Food", "0/0", 34, BlueInk, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(520, 0), new Vector2(120, 50));

        var mid = Panel(hudGroup.transform, "Troops", new Vector2(0.5f, 1), new Vector2(0, -18), new Vector2(560, 96), panel);
        troopsText = Text(mid, "Troops", "", 30, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -34), new Vector2(520, 40));
        timeText = Text(mid, "Time", "", 23, Faded(0.75f), TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 27), new Vector2(520, 30));

        hintText = Text(hudGroup.transform, "Hint", "", 20, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -136), new Vector2(1700, 28));
        hintText.outlineWidth = 0.3f;
        dialogText = Text(hudGroup.transform, "Dialog", "", 38, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 290), new Vector2(1600, 60));
        noticeText = Text(hudGroup.transform, "Notice", "", 32, RedInk, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -178), new Vector2(1400, 40));

        BuildInfoPanel(panel);
        BuildMinimap(panel);
        BuildArmy(panel);
        BuildCard(panel);

        dragBox = Img(hudGroup.transform, "DragBox", new Vector2(0, 0), Vector2.zero, Vector2.zero, Palette.WithAlpha(PaperC, 0.18f));
        dragBox.rectTransform.pivot = Vector2.zero;
        dragBox.raycastTarget = false;
        var outline = dragBox.gameObject.AddComponent<Outline>();
        outline.effectColor = Palette.WithAlpha(InkC, 0.85f);
        outline.effectDistance = new Vector2(2, -2);

        hitEdge = Img(root, "HitEdge", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Enemy, 0f), stretch: true);
        hitEdge.raycastTarget = false;

        // ---- Title ----
        titleGroup = Group("Title");
        var scrim = Spr(titleGroup.transform, "Scrim", art.banner ? art.banner : art.panel, new Vector2(0.5f, 0.5f), new Vector2(0, 335), new Vector2(1400, 300), Color.white);
        scrim.raycastTarget = false;
        var title = Text(titleGroup.transform, "Name", "Heiliger Aal", 170, Rubric, TextAlignmentOptions.Center, new Vector2(0.5f, 0.6f), new Vector2(0, 262), new Vector2(1700, 200));
        title.characterSpacing = 2;
        Text(titleGroup.transform, "Sub", "Minen graben · Mauern ziehen · Truppen marschieren lassen · den Aal holen", 38, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.6f), new Vector2(0, 158), new Vector2(1500, 50));
        if (art.eel)
        {
            titleEel = Spr(titleGroup.transform, "Aal", art.eel, new Vector2(0.5f, 0.5f), EelHome, new Vector2(1150, 391) * 0.6f, Color.white).rectTransform;
            titleEel.GetComponent<Image>().raycastTarget = false;
        }
        BuildLobby();

        // ---- Pause ----
        pauseGroup = Group("Pause");
        Img(pauseGroup.transform, "Dim", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Sepia, 0.55f), stretch: true);
        var pp = Panel(pauseGroup.transform, "Panel", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(640, 660), panel);
        Text(pp, "Title", "Pause", 80, Rubric, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -70), new Vector2(600, 90));
        Slider(pp, "Musik", new Vector2(0, 150), Sfx.MusicGain, v => Sfx.MusicGain = v);
        Slider(pp, "Effekte", new Vector2(0, 80), Sfx.SfxGain, v => { Sfx.SfxGain = v; Sfx.Play("blip", 0.6f); });
        Button(pp, "Weiter (Esc)", new Vector2(0, -30), Palette.Ally, () => GameLoop.Instance.TogglePause());
        Button(pp, "Neustart", new Vector2(0, -120), Palette.Stone, () => GameLoop.Instance.Restart());
        Button(pp, "Spiel beenden", new Vector2(0, -210), Palette.Enemy, Quit);

        // ---- End ----
        endGroup = Group("End");
        Img(endGroup.transform, "Dim", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Sepia, 0.5f), stretch: true);
        Spr(endGroup.transform, "Sheet", art.banner ? art.banner : art.panel, new Vector2(0.5f, 0.5f), new Vector2(0, 90), new Vector2(1500, 600), Color.white).raycastTarget = false;
        endTitle = Text(endGroup.transform, "Title", "", 120, Rubric, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 230), new Vector2(1800, 150));
        endSub = Text(endGroup.transform, "Sub", "", 38, BlueInk, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 130), new Vector2(1600, 50));
        endStats = Text(endGroup.transform, "Stats", "", 34, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(1500, 50));
        endRecord = Text(endGroup.transform, "Record", "", 30, Faded(0.8f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -10), new Vector2(1500, 40));
        Button(endGroup.transform, "Nochmal (R)", new Vector2(0, -150), Palette.Ally, () => GameLoop.Instance.Restart());

        // ---- Overlays ----
        flash = Img(root, "Flash", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Gold, 0f), stretch: true);
        flash.raycastTarget = false;
        fade = Img(root, "Fade", Vector2.zero, Vector2.zero, Vector2.zero, PaperC, stretch: true);
        fade.raycastTarget = false;
        StartCoroutine(Ease.Tween(0.6f, t => fade.color = Palette.WithAlpha(PaperC, 1f - t), Ease.OutCubic));
    }

    Transform floaterLayer;

    // ------------------------------------------------------------------ bottom panels
    const float InfoScale = 0.68f;
    const float MiniW = 330f;        // the minimap's width (the Army panel matches it)

    void BuildInfoPanel(Color panel)
    {
        infoPanel = Panel(hudGroup.transform, "Info", new Vector2(0.5f, 0), new Vector2(-30, 14), new Vector2(920, 240), panel);
        infoPanel.localScale = Vector3.one * InfoScale; // laid out at full size, shown smaller
        var portrait = Spr(infoPanel, "Portrait", art.slot, new Vector2(0, 0.5f), new Vector2(128, 0), new Vector2(186, 186), Color.white);
        portrait.raycastTarget = false;
        portraitSlot = portrait;
        infoIcon = Img(portrait.transform, "Icon", Vector2.zero, Vector2.zero, Vector2.zero, Color.white, stretch: true);
        Inset(infoIcon, 9);
        infoIcon.raycastTarget = false;
        infoName = Text(infoPanel, "Name", "", 36, Rubric, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(510, -42), new Vector2(520, 44));
        infoSub = Text(infoPanel, "Sub", "", 23, Faded(0.7f), TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(510, -74), new Vector2(520, 30));
        infoHpFill = BarWidget(infoPanel, new Vector2(0, 1), new Vector2(430, -108), new Vector2(360, 26), Palette.Ally);
        infoHp = Text(infoPanel, "Hp", "", 23, InkC, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(720, -108), new Vector2(200, 30));
        infoStatus = Text(infoPanel, "Status", "", 24, InkC, TextAlignmentOptions.TopLeft, new Vector2(0, 1), new Vector2(530, -158), new Vector2(560, 60));
        infoStatus.textWrappingMode = TextWrappingModes.Normal;
        infoProgressFill = BarWidget(infoPanel, new Vector2(0, 0), new Vector2(430, 34), new Vector2(360, 18), Palette.Gold);
        infoProgressBack = (Image)infoProgressFill.transform.parent.GetComponent<Image>();
        for (int i = 0; i < 1; i++)
        {
            var q = Spr(infoPanel, "Queue", art.slot, new Vector2(0, 0), new Vector2(650 + i * 54, 40), new Vector2(50, 50), Color.white);
            q.raycastTarget = false;
            queueIcons.Add(q);
            var pic = Img(q.transform, "Pic", Vector2.zero, Vector2.zero, Vector2.zero, Color.white, stretch: true);
            Inset(pic, 4);
            pic.raycastTarget = false;
            queuePics.Add(pic);
            queueLabels.Add(Text(q.transform, "L", "", 18, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(50, 50)));
        }
        // multi-selection: one small card per unit (click = select only that one)
        for (int i = 0; i < 24; i++)
        {
            int col = i % 12, row = i / 12;
            var back = Spr(infoPanel, "Mini", art.slot, new Vector2(0, 1), new Vector2(64 + col * 72, -66 - row * 98), new Vector2(66, 66), Color.white);
            var m = new Mini { back = back };
            m.icon = Img(back.transform, "Pic", Vector2.zero, Vector2.zero, Vector2.zero, Color.white, stretch: true);
            Inset(m.icon, 4);
            m.icon.raycastTarget = false;
            m.label = Text(back.transform, "L", "", 20, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(60, 40));
            m.hp = BarWidget(back.transform, new Vector2(0.5f, 0), new Vector2(0, -10), new Vector2(64, 12), Palette.Ally);
            m.button = back.gameObject.AddComponent<Button>();
            var nav = m.button.navigation; nav.mode = Navigation.Mode.None; m.button.navigation = nav;
            var mm = m;
            m.button.onClick.AddListener(() =>
            {
                EventSystem.current?.SetSelectedGameObject(null);
                var ir = InputRouter.Instance;
                if (ir == null || mm.unit == null) return;
                ir.Units.Clear();
                ir.Units.Add(mm.unit);
            });
            minis.Add(m);
        }
    }

    void BuildCard(Color panel)
    {
        const float size = 102f, gap = 8f;
        float w = 4 * size + 3 * gap + 44, h = 3 * size + 2 * gap + 44;
        cardPanel = Panel(hudGroup.transform, "Card", new Vector2(1, 0), new Vector2(-14, 14), new Vector2(w, h), panel);
        for (int i = 0; i < 12; i++)
        {
            int col = i % 4, row = i / 4;
            var pos = new Vector2(22 + size / 2 + col * (size + gap), -(22 + size / 2 + row * (size + gap)));
            var back = Spr(cardPanel, "Slot", art.slot, new Vector2(0, 1), pos, new Vector2(size, size), Color.white);
            var sl = new Slot { back = back };
            sl.icon = Img(back.transform, "Icon", Vector2.zero, Vector2.zero, Vector2.zero, Color.white, stretch: true);
            Inset(sl.icon, 6);
            sl.icon.raycastTarget = false;
            sl.name = Text(back.transform, "Name", "", 17, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(92, 40));
            sl.name.textWrappingMode = TextWrappingModes.Normal;
            sl.name.characterSpacing = 0;
            sl.costBack = Img(back.transform, "CostBack", new Vector2(0.5f, 0), new Vector2(0, 18), new Vector2(size - 14, 26), Palette.WithAlpha(PaperC, 0.95f));
            sl.costBack.raycastTarget = false;
            sl.cost = Text(sl.costBack.transform, "Cost", "", 21, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(size - 12, 26));
            sl.cost.fontStyle = FontStyles.Bold;
            sl.cost.enableAutoSizing = true; sl.cost.fontSizeMin = 13; sl.cost.fontSizeMax = 21;
            sl.cost.characterSpacing = 0;
            sl.cost.outlineWidth = 0f;
            sl.progress = Spr(back.transform, "Progress", art.barFill, new Vector2(0, 0), new Vector2(7, 7), new Vector2(size - 14, 9), Palette.Gold);
            sl.progress.rectTransform.pivot = new Vector2(0, 0);
            sl.progress.raycastTarget = false;
            sl.dim = Img(back.transform, "Dim", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(PaperC, 0.62f), stretch: true);
            Inset(sl.dim, 6);
            sl.dim.raycastTarget = false;
            sl.frame = Spr(back.transform, "Frame", art.highlight, Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Color.white, 0f), stretch: true);
            sl.frame.raycastTarget = false;
            sl.badge = Spr(back.transform, "Badge", art.badge, new Vector2(0, 1), new Vector2(18, -18), new Vector2(30, 30), Color.white);
            sl.badge.raycastTarget = false;
            sl.key = Text(sl.badge.transform, "Key", "", 18, PaperC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(30, 30));
            sl.key.characterSpacing = 0;
            sl.button = back.gameObject.AddComponent<Button>();
            var nav = sl.button.navigation; nav.mode = Navigation.Mode.None; sl.button.navigation = nav;
            var colors = sl.button.colors;
            colors.normalColor = Color.white;
            colors.highlightedColor = new Color(1f, 0.93f, 0.8f, 1f);
            colors.pressedColor = new Color(0.8f, 0.72f, 0.6f, 1f);
            colors.selectedColor = Color.white;
            colors.disabledColor = new Color(0.75f, 0.75f, 0.75f, 1f);
            sl.button.colors = colors;
            var s2 = sl;
            sl.button.onClick.AddListener(() =>
            {
                EventSystem.current?.SetSelectedGameObject(null);
                if (s2.cmd != null) { Sfx.Play("click", 0.4f, 0.05f); InputRouter.Instance?.Run(s2.cmd); }
            });
            slots[i] = sl;
        }

        tipPanel = Panel(hudGroup.transform, "Tooltip", new Vector2(1, 0), new Vector2(-14, 14 + h + 10), new Vector2(w, 196), panel);
        var tipSlot = Spr(tipPanel, "IconSlot", art.slot, new Vector2(0, 1), new Vector2(74, -74), new Vector2(96, 96), Color.white);
        tipSlot.raycastTarget = false;
        tipIcon = Img(tipSlot.transform, "Icon", Vector2.zero, Vector2.zero, Vector2.zero, Color.white, stretch: true);
        Inset(tipIcon, 6);
        tipIcon.raycastTarget = false;
        tipName = Text(tipPanel, "Name", "", 28, Rubric, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(290, -40), new Vector2(300, 34));
        tipName.textWrappingMode = TextWrappingModes.Normal;
        tipCost = Text(tipPanel, "Cost", "", 23, InkC, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(290, -74), new Vector2(300, 28));
        tipBlurb = Text(tipPanel, "Blurb", "", 21, InkC, TextAlignmentOptions.TopLeft, new Vector2(0, 1), new Vector2(w / 2, -150), new Vector2(w - 48, 66));
        tipBlurb.textWrappingMode = TextWrappingModes.Normal;
        tipBlurb.outlineWidth = 0f;
        tipBlurb.characterSpacing = 0;
        tipReason = Text(tipPanel, "Reason", "", 21, RedInk, TextAlignmentOptions.Right, new Vector2(1, 1), new Vector2(-170, -74), new Vector2(300, 26));
        tipPanel.gameObject.SetActive(false);
    }

    // Long form for the tooltip ("100 Gold  40 Holz"), short for the slots ("100G 40H").
    static string CostText(int gold, int wood, bool brief = false)
    {
        string gl = brief ? "G" : " Gold", wl = brief ? "H" : " Holz";
        string g = gold > 0 ? $"<color=#{ColorUtility.ToHtmlStringRGB(Ochre)}>{gold}{gl}</color>" : "";
        string w = wood > 0 ? $"<color=#{ColorUtility.ToHtmlStringRGB(Sepia)}>{wood}{wl}</color>" : "";
        return g.Length > 0 && w.Length > 0 ? g + (brief ? " " : "  ") + w : g + w;
    }

    static string Initials(string name)
    {
        var parts = name.Split(' ', '-');
        if (parts.Length >= 2) return (parts[0].Substring(0, 1) + parts[parts.Length - 1].Substring(0, 1)).ToUpperInvariant();
        return name.Length >= 2 ? name.Substring(0, 2).ToUpperInvariant() : name.ToUpperInvariant();
    }

    public static Color KindColor(Unit u)
    {
        if (u.Def != null) return u.Def.iconColor;
        switch (u.kind)
        {
            case UnitKind.Rabbit: return Palette.Snow;
            case UnitKind.BlackKnight: return Palette.StoneCool;
            case UnitKind.Rider: return Palette.Hay;
            case UnitKind.Monk: return Palette.Gold;
            case UnitKind.Catapult: return Palette.Wood;
            case UnitKind.Prophet: return Palette.Flower2;
            default: return Palette.Skin;
        }
    }

    void UpdateBottom(GameLoop loop)
    {
        var ir = InputRouter.Instance;
        // ---- command card ----
        Command hovered = null;
        var mouse = UnityEngine.InputSystem.Mouse.current;
        Vector2 mp = mouse != null ? mouse.position.ReadValue() : Vector2.zero;
        for (int i = 0; i < 12; i++)
        {
            var sl = slots[i];
            var c = ir != null ? ir.Card[i] : null;
            sl.cmd = c;
            bool on = c != null;
            bool pic = on && c.sprite != null;
            sl.icon.enabled = on;
            if (on)
            {
                sl.icon.sprite = pic ? c.sprite : white;
                sl.icon.color = pic ? (c.Enabled ? Color.white : new Color(0.8f, 0.76f, 0.68f, 1f)) : c.icon;
            }
            sl.name.text = on && !pic ? c.name : "";
            sl.key.text = on ? InputRouter.KeyLabel(i) : "";
            sl.badge.enabled = on;
            string cost = on ? CostText(c.gold, c.wood, brief: true) : "";
            sl.cost.text = cost;
            sl.costBack.enabled = cost.Length > 0;
            sl.button.interactable = on;
            sl.dim.enabled = on && !c.Enabled;
            sl.progress.enabled = on && c.progress >= 0f;
            if (sl.progress.enabled) sl.progress.rectTransform.sizeDelta = new Vector2(Mathf.Max(12f, (sl.back.rectTransform.sizeDelta.x - 14f) * c.progress), 9f);
            bool hover = on && RectTransformUtility.RectangleContainsScreenPoint(sl.back.rectTransform, mp, null);
            if (hover) hovered = c;
            float glow = on && c.active ? 1f : hover ? 0.6f : 0f;
            sl.frame.color = Palette.WithAlpha(Color.white, glow);
        }
        tipPanel.gameObject.SetActive(hovered != null);
        if (hovered != null)
        {
            tipName.text = hovered.name;
            tipCost.text = CostText(hovered.gold, hovered.wood);
            tipBlurb.text = hovered.blurb ?? "";
            tipReason.text = hovered.reason ?? "";
            tipIcon.sprite = hovered.sprite ? hovered.sprite : white;
            tipIcon.color = hovered.sprite ? Color.white : hovered.icon;
        }

        // ---- selection info ----
        foreach (var m in minis) { m.back.gameObject.SetActive(false); m.unit = null; }
        foreach (var q in queueIcons) q.gameObject.SetActive(false);
        Sprite portrait = null;
        infoProgressBack.gameObject.SetActive(false);
        bool single = false;
        Health h = null;
        string name = "", sub = "", status = "";
        Color icon = Palette.Gold;
        if (ir != null && ir.Units.Count > 1)
        {
            SetSingle(false);
            for (int i = 0; i < ir.Units.Count && i < minis.Count; i++)
            {
                var u = ir.Units[i];
                var m = minis[i];
                m.unit = u;
                m.back.gameObject.SetActive(true);
                var sp = u.Def != null ? u.Def.icon : null;
                m.icon.sprite = sp ? sp : white;
                m.icon.color = sp ? Color.white : KindColor(u);
                m.label.text = sp ? "" : Initials(u.displayName);
                SetFill(m.hp, u.Health.Fraction);
            }
            return;
        }
        if (ir != null && ir.Units.Count == 1)
        {
            var u = ir.Units[0];
            single = true; h = u.Health; name = u.displayName; icon = KindColor(u);
            if (u.Def != null) portrait = u.Def.icon;
            sub = Side.Name(u.Team);
            status = u.Order == OrderType.Move ? "Marschiert" : u.Order == OrderType.AttackMove ? "Greift an (Marsch)" : u.Order == OrderType.Attack ? "Greift an" : "Bereit";
            status += $"\nSchaden {u.damage:0} · Reichweite {u.attackRange:0.#}";
        }
        else if (ir != null && ir.Focus != null)
        {
            h = ir.Focus;
            single = true;
            string side = h.team == Team.Ally ? "Engländer" : "Franzosen";
            sub = side;
            var b = h.GetComponent<Building>();
            var castle = h.GetComponent<Castle>();
            var unit = h.GetComponent<Unit>();
            var tr = h.GetComponent<Trainer>();
            if (castle) { name = "Haupthaus"; icon = Palette.TeamColor(h.team); portrait = art.castle; status = h.team == Side.Me ? $"Bringt {GameLoop.Instance.castleIncome} Gold alle {GameLoop.Instance.incomeInterval:0} s. Fällt es, ist alles verloren." : "Fällt es, ist der Aal unser."; }
            else if (b && b.Def != null)
            {
                name = b.Def.name; icon = b.Def.iconColor; portrait = b.Def.icon;
                if (b.UnderConstruction)
                {
                    status = $"Im Bau: {Mathf.RoundToInt(b.Progress * 100f)} %";
                    infoProgressBack.gameObject.SetActive(true);
                    SetFill(infoProgressFill, b.Progress);
                }
                else if (b.IsMine)
                {
                    var gl = GameLoop.Instance;
                    bool vein = b.Deposit && !b.Deposit.Empty;
                    status = $"Gräbt {(vein ? gl.mineIncome * 2 : gl.mineIncome)} Gold alle {gl.incomeInterval:0} s." + (vein ? $"\nGoldader, noch im Berg: {b.Deposit.amount}" : "");
                }
                else status = b.Def.blurb;
            }
            else if (unit)
            {
                name = unit.displayName; icon = KindColor(unit); if (unit.Def != null) portrait = unit.Def.icon;
                status = (unit.Order == OrderType.Attack || unit.Target ? "Kämpft" : "Marschiert auf die " + (h.team == Team.Ally ? "Franzosen" : "Engländer"))
                         + $"\nSchaden {unit.damage:0} · Reichweite {unit.attackRange:0.#}";
            }
            else if (h.GetComponent<Tower>()) { name = "Wehrturm"; icon = Palette.Stone; status = "Nur Katapulte richten hier wirklich etwas aus."; }
            if (tr != null && h.team == Side.Me && (b == null || !b.UnderConstruction))
            {
                var next = tr.Unit;
                if (next != null && queueIcons.Count > 0)
                {
                    queueIcons[0].gameObject.SetActive(true);
                    queuePics[0].sprite = next.icon ? next.icon : white;
                    queuePics[0].color = next.icon ? Color.white : next.iconColor;
                    queueLabels[0].text = next.icon ? "" : Initials(next.name);
                    infoProgressBack.gameObject.SetActive(true);
                    SetFill(infoProgressFill, tr.Progress);
                    status = tr.Blocked ? $"Sammelplatz voll ({loop.maxUnitsPerTeam} Einheiten). Wartet." : $"Schickt alle {tr.Interval:0} s: {next.name}\nNächster in {Mathf.CeilToInt(tr.SecondsLeft)} s";
                }
            }
        }
        else if (ir != null && ir.Deposit != null)
        {
            single = true; name = "Goldvorkommen"; icon = Palette.Gold; sub = "Neutral"; portrait = art.deposit;
            var d = ir.Deposit;
            status = $"Gold: {d.amount}\n" + (d.Mine ? (d.Mine.Team == Side.Me ? "Unsere Mine steht hier." : $"Die {Side.Name(d.Mine.Team)} schürfen hier.") : "Eine Goldmine hier gräbt doppelt so viel.");
        }
        SetSingle(single);
        if (!single) return;
        infoName.text = name;
        infoSub.text = sub;
        infoIcon.sprite = portrait ? portrait : white;
        infoIcon.color = portrait ? Color.white : icon;
        infoStatus.text = status;
        if (h != null)
        {
            SetFill(infoHpFill, h.Fraction);
            infoHpFill.color = Palette.TeamColor(h.team);
            infoHp.text = $"{Mathf.CeilToInt(h.Current)} / {Mathf.CeilToInt(h.max)}";
        }
        infoHpFill.transform.parent.gameObject.SetActive(h != null);
        infoHp.gameObject.SetActive(h != null);
    }

    void SetSingle(bool on)
    {
        portraitSlot.gameObject.SetActive(on);
        infoIcon.gameObject.SetActive(on);
        infoName.gameObject.SetActive(on);
        infoSub.gameObject.SetActive(on);
        infoStatus.gameObject.SetActive(on);
        infoHp.gameObject.SetActive(on);
        infoHpFill.transform.parent.gameObject.SetActive(on);
    }

    // ------------------------------------------------------------------ state
    void OnState(RunState s)
    {
        StartCoroutine(Ease.Tween(0.3f, t => fade.color = Palette.WithAlpha(PaperC, 0.5f * (1f - t)), Ease.OutCubic));
        Show(titleGroup, s == RunState.Ready);
        Show(hudGroup, s == RunState.Running || s == RunState.Paused);
        Show(pauseGroup, s == RunState.Paused);
        Show(endGroup, s == RunState.Won || s == RunState.Lost);

        if (s == RunState.Won || s == RunState.Lost)
        {
            var loop = GameLoop.Instance;
            bool won = s == RunState.Won;
            endTitle.text = won ? "DER AAL IST UNSER!" : "SIE IST EINE EX-BURG.";
            endTitle.color = won ? Ochre : Rubric;
            endSub.text = won ? $"Das Haupthaus der {Side.Name(Side.Foe)} liegt in Trümmern. Halleluja!" : "Hinüber. Ganz und gar. Da hilft auch kein Rütteln mehr.";
            endStats.text = $"Zeit {FormatTime(loop.RunTime)}   ·   Besiegte Feinde: {loop.Kills}   ·   Gebäude gebaut: {loop.BuildingsBuilt}";
            endRecord.text = "";
            StartCoroutine(Milestone(endTitle.transform, won ? PaperC : Palette.Enemy));
            Sfx.Play(won ? "fanfare" : "horn", 0.9f, 0f);
            if (won) Fx.Instance?.Burst(loop.enemyCastle.transform.position + Vector3.up * 5f, Palette.Gold, 60, 8f, 0.4f);
        }
    }

    public void PlayOpeningDialog() => StartCoroutine(Opening());

    IEnumerator Opening()
    {
        yield return new WaitForSeconds(0.6f);
        yield return Line("Engländer:  „Gebt uns den Heiligen Gral!“", BlueInk, 2.4f);
        yield return Line("Franzosen:  „Die wollen unseren Heiligen Aal!“", RedInk, 2.6f);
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

        int g = loop.Gold(Side.Me);
        goldShown = Mathf.MoveTowards(goldShown, g, Mathf.Max(30f, Mathf.Abs(g - goldShown) * 6f) * Time.unscaledDeltaTime);
        goldText.text = Mathf.RoundToInt(goldShown).ToString();
        woodText.text = $"+{loop.Income(Side.Me):0.#}/s";
        int units = loop.UnitCount(Side.Me);
        foodText.text = $"{units}/{loop.maxUnitsPerTeam}";
        foodText.color = units >= loop.maxUnitsPerTeam ? RedInk : Side.Me == Team.Ally ? BlueInk : RedInk;

        troopsText.text = $"<color=#{ColorUtility.ToHtmlStringRGB(BlueInk)}>Engländer {loop.UnitCount(Team.Ally)}</color>   ·   <color=#{ColorUtility.ToHtmlStringRGB(RedInk)}>Franzosen {loop.UnitCount(Team.Enemy)}</color>";
        timeText.text = $"Zeit {FormatTime(loop.RunTime)}";

        noticeText.alpha = Mathf.Clamp01((noticeUntil - Time.unscaledTime) / 0.4f);
        UpdateArmy();

        if (titleGroup.alpha > 0.5f)
        {
            UpdateLobby();
            if (titleEel)
            {
                // the eel wriggles like a cut-out pushed about on a stick
                float t = Time.unscaledTime;
                titleEel.localRotation = Quaternion.Euler(0f, 0f, Mathf.Sin(t * 1.7f) * 2.5f);
                titleEel.anchoredPosition = EelHome + new Vector2(Mathf.Sin(t * 0.6f) * 18f, Mathf.Sin(t * 2.3f) * 7f);
                titleEel.localScale = new Vector3(1f + Mathf.Sin(t * 2.9f) * 0.015f, 1f - Mathf.Sin(t * 2.9f) * 0.02f, 1f);
            }
        }

        var ir = InputRouter.Instance;
        if (hudGroup.alpha > 0.5f)
        {
            UpdateBottom(loop);
            UpdateMinimap();
            hintText.text = ir != null && ir.ModeHint != null ? ir.ModeHint : "";
            hintText.color = Rubric;
            bool drag = ir != null && ir.Dragging;
            dragBox.enabled = drag;
            if (drag)
            {
                var r = ir.DragRect;
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, r.min, null, out var a);
                RectTransformUtility.ScreenPointToLocalPointInRectangle(root, r.max, null, out var b2);
                dragBox.rectTransform.anchorMin = dragBox.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
                dragBox.rectTransform.anchoredPosition = a;
                dragBox.rectTransform.sizeDelta = b2 - a;
            }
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
        noticeText.color = Inked(color);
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
        f.text.color = bubble ? InkC : Inked(color);
        f.text.outlineWidth = bubble ? 0f : 0.22f;
        f.back.enabled = bubble;
        if (bubble)
        {
            f.back.color = Color.white;
            f.back.rectTransform.sizeDelta = new Vector2(f.text.GetPreferredValues(text).x + 40f, 58f);
            f.edge.enabled = true;
            f.edge.color = Inked(color);
            f.edge.rectTransform.sizeDelta = new Vector2(f.back.rectTransform.sizeDelta.x - 36f, 3f);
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
        var back = Spr(rt, "Back", art.bubble ? art.bubble : art.barFill, new Vector2(0.5f, 0.5f), new Vector2(0, 4), new Vector2(100, 58), Color.white);
        back.raycastTarget = false;
        var edge = Img(rt, "Edge", new Vector2(0.5f, 0.5f), new Vector2(0, -15), new Vector2(100, 3), Palette.Ally);
        edge.raycastTarget = false;
        var text = Text(rt, "Text", "", 30, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(600, 50));
        return new Floater { text = text, back = back, edge = edge };
    }

    // One bar over everything alive that can be hit: English blue, French red.
    // Units and buildings show theirs only when hurt or selected (red-pencil frame);
    // a building site, whose hit points are still growing, only when selected.
    // A pale trail drains after a hit, a tick marks every 25 HP on units.
    void UpdateHealthBars()
    {
        var loop = GameLoop.Instance;
        var cam = worldCamera ? worldCamera : Camera.main;
        var st = loop ? loop.State : RunState.Ready;
        bool show = cam != null && (st == RunState.Running || st == RunState.Paused);
        barLayer.gameObject.SetActive(show);
        if (!show) return;
        barFrame++;
        selectedSet.Clear();
        var ir = InputRouter.Instance;
        if (ir != null)
        {
            foreach (var u in ir.Units) if (u) selectedSet.Add(u.Health);
            if (ir.Focus) selectedSet.Add(ir.Focus);
        }
        if (barFrame % 600 == 0)
        {
            hpStale.Clear();
            foreach (var kv in hpChanged) if (kv.Key == null || kv.Key.IsDead) hpStale.Add(kv.Key);
            foreach (var h in hpStale) hpChanged.Remove(h);
        }
        foreach (var h in Health.All)
        {
            if (h.IsDead) continue;
            bool selected = selectedSet.Contains(h);
            if (h.isStructure && h.TryGetComponent<Building>(out var site) && site.UnderConstruction) continue;
            // only while it is being hurt or healed, then it fades away
            if (!hpChanged.TryGetValue(h, out var seenHp)) seenHp = new Vector2(h.Fraction, -99f);
            if (Mathf.Abs(seenHp.x - h.Fraction) > 0.0005f) seenHp = new Vector2(h.Fraction, Time.time);
            hpChanged[h] = seenHp;
            float age = Time.time - seenHp.y;
            if (age > BarShowFor) continue;
            bool isCastle = h.isStructure && h.radius >= 4f;
            if (!hpBars.TryGetValue(h, out var b)) { b = hpBarPool.Count > 0 ? hpBarPool.Pop() : NewHpBar(); hpBars[h] = b; b.trail01 = h.Fraction; SetupTicks(b, h); }
            b.seen = barFrame;
            Vector3 sp = cam.WorldToScreenPoint(h.transform.position + Vector3.up * BarHeight(h));
            if (sp.z <= 0f) { b.rt.gameObject.SetActive(false); continue; }
            b.rt.gameObject.SetActive(true);
            b.group.alpha = Mathf.Clamp01((BarShowFor - age) / BarFade);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var local);
            b.rt.anchoredPosition = local;
            float w = isCastle ? 110f : h.isStructure ? 72f : 40f;
            b.rt.sizeDelta = new Vector2(w, h.isStructure ? 9f : 7f);
            float f = h.Fraction;
            b.trail01 = f >= b.trail01 ? f : Mathf.MoveTowards(b.trail01, f, Time.deltaTime * 0.8f);
            b.fill.fillAmount = f;
            b.trail.fillAmount = b.trail01;
            b.fill.color = Palette.TeamColor(h.team);
            b.frame.color = selected ? Rubric : Palette.WithAlpha(InkC, 0.92f);
            for (int i = 0; i < b.ticks.Length; i++)
                if (b.ticks[i].enabled)
                    b.ticks[i].rectTransform.anchoredPosition = new Vector2(((i + 1) * HpPerTick / h.max - 0.5f) * (w - 3f), 0f);
        }
        hpBarGone.Clear();
        foreach (var kv in hpBars) if (kv.Value.seen != barFrame || kv.Key == null) hpBarGone.Add(kv.Key);
        foreach (var h in hpBarGone)
        {
            var b = hpBars[h];
            b.rt.gameObject.SetActive(false);
            hpBars.Remove(h);
            if (h == null || h.IsDead) { barHeights.Remove(h); measuredStable.Remove(h); }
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
        b.frame = Img(barLayer, "HpBar", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(70, 11), InkC);
        b.frame.raycastTarget = false;
        b.rt = b.frame.rectTransform;
        b.group = b.frame.gameObject.AddComponent<CanvasGroup>();
        b.group.blocksRaycasts = false;
        b.group.interactable = false;
        var back = Img(b.rt, "Back", Vector2.zero, Vector2.zero, Vector2.zero, new Color(0.88f, 0.82f, 0.7f, 1f), stretch: true);
        back.rectTransform.offsetMin = new Vector2(1.5f, 1.5f); back.rectTransform.offsetMax = new Vector2(-1.5f, -1.5f);
        b.trail = Img(back.transform, "Trail", Vector2.zero, Vector2.zero, Vector2.zero, new Color(0.72f, 0.62f, 0.45f, 1f), stretch: true);
        b.fill = Img(back.transform, "Fill", Vector2.zero, Vector2.zero, Vector2.zero, Palette.Enemy, stretch: true);
        foreach (var im in new[] { back, b.trail, b.fill }) im.raycastTarget = false;
        b.trail.type = b.fill.type = Image.Type.Filled;
        b.trail.fillMethod = b.fill.fillMethod = Image.FillMethod.Horizontal;
        b.ticks = new Image[8];
        for (int i = 0; i < b.ticks.Length; i++)
        {
            var t = Img(back.transform, "Tick", new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(1.2f, 4f), Palette.WithAlpha(InkC, 0.75f));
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
            if (f.back.enabled) f.back.color = Palette.WithAlpha(Color.white, alpha);
            if (f.edge.enabled) f.edge.color = Palette.WithAlpha(f.edge.color, alpha);
            holder.localScale = Vector3.one * (k < 0.12f ? Ease.OutBack(k / 0.12f) : 1f);
        }
    }

    public void FlashBaseHit()
    {
        var c = hitEdge.color;
        c.a = Mathf.Max(c.a, 0.18f);
        hitEdge.color = c;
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
        var img = art.panel ? Spr(parent, name, art.panel, anchor, pos, size, Color.white) : Img(parent, name, anchor, pos, size, c);
        img.rectTransform.pivot = anchor;
        img.rectTransform.anchoredPosition = pos;
        return img.rectTransform;
    }

    // An image with one of the HUD sprites; frames with a border are 9-sliced.
    Image Spr(Transform parent, string name, Sprite sprite, Vector2 anchor, Vector2 pos, Vector2 size, Color c, bool stretch = false)
    {
        var img = Img(parent, name, anchor, pos, size, c, stretch);
        if (sprite)
        {
            img.sprite = sprite;
            if (sprite.border.sqrMagnitude > 0f) { img.type = Image.Type.Sliced; img.pixelsPerUnitMultiplier = 1f; }
        }
        return img;
    }

    static void Inset(Image img, float px)
    {
        img.rectTransform.offsetMin = new Vector2(px, px);
        img.rectTransform.offsetMax = new Vector2(-px, -px);
    }

    void Icon(RectTransform parent, Sprite sprite, Vector2 pos, float size)
    {
        var img = Img(parent, "Icon", new Vector2(0, 0.5f), pos, new Vector2(size, size), sprite ? Color.white : Palette.Gold);
        if (sprite) img.sprite = sprite;
        img.raycastTarget = false;
    }

    // Rounded track with a sliced fill that is sized by its anchors (a filled
    // Image would squash the rounded ends).
    Image BarWidget(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size, Color fillColor)
    {
        var track = Spr(parent, "BarTrack", art.bar, anchor, pos, size, art.bar ? Color.white : Palette.WithAlpha(Palette.Iron, 0.95f));
        track.raycastTarget = false;
        var fill = Spr(track.transform, "Fill", art.barFill, Vector2.zero, Vector2.zero, Vector2.zero, fillColor, stretch: true);
        float pad = Mathf.Clamp(size.y * 0.14f, 2f, 4f);
        Inset(fill, pad);
        fill.raycastTarget = false;
        return fill;
    }

    static void SetFill(Image fill, float f)
    {
        f = Mathf.Clamp01(f);
        var rt = fill.rectTransform;
        rt.anchorMax = new Vector2(f, 1f);
        fill.enabled = f > 0.002f;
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
        t.fontStyle = paperFont ? FontStyles.Normal : FontStyles.Bold;
        t.characterSpacing = 1;
        t.raycastTarget = false;
        t.textWrappingMode = TextWrappingModes.NoWrap;
        t.outlineWidth = 0.14f;
        t.outlineColor = PaperC;
        return t;
    }

    static void Quit()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#else
        Application.Quit();
#endif
    }

    void Button(Transform parent, string label, Vector2 pos, Color c, System.Action onClick)
    {
        var img = Spr(parent, label, art.button, new Vector2(0.5f, 0.5f), pos, new Vector2(400, 78), Color.Lerp(Color.white, c, 0.35f));
        var b = img.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 0.93f, 0.8f, 1f);
        colors.pressedColor = new Color(0.8f, 0.72f, 0.6f, 1f);
        colors.selectedColor = Color.white;
        b.colors = colors;
        b.onClick.AddListener(() => { Sfx.Play("click", 0.7f, 0f); onClick(); });
        Text(img.transform, "Label", label, 34, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(370, 60));
    }

    void Slider(RectTransform parent, string label, Vector2 pos, float value, System.Action<float> onChange)
    {
        Text(parent, label, label, 28, InkC, TextAlignmentOptions.Left, new Vector2(0.5f, 0.5f), pos + new Vector2(-170, 0), new Vector2(180, 36));
        var go = DefaultControls.CreateSlider(new DefaultControls.Resources());
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
        rt.sizeDelta = new Vector2(300, 22);
        rt.anchoredPosition = pos + new Vector2(90, 0);
        foreach (var img in go.GetComponentsInChildren<Image>(true))
        {
            bool handle = img.name == "Handle", fillPart = img.name == "Fill";
            var sp = handle ? art.badge : fillPart ? art.barFill : art.bar;
            img.sprite = sp ? sp : white;
            img.type = sp && sp.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
            img.color = fillPart ? Rubric : Color.white;
        }
        var s = go.GetComponent<Slider>();
        s.value = value;
        s.onValueChanged.AddListener(v => onChange(v));
    }

    // ------------------------------------------------------------------ minimap
    // Bottom left, Warcraft style: the painted field with a dot for every unit,
    // a square for every building, gold veins and the camera's view. Left click
    // or drag jumps there; right click orders the selection (or sets the rally
    // point of a selected building).
    RectTransform miniMap, miniDots;

    // ------------------------------------------------------------------ army orders
    // Toggles above the minimap: "Sammeln" (the army lines up on the
    // Sammelplatz) and "Angriff!" (it marches on the enemy), keys 1 and 2; below
    // them the formation on the Sammelplatz: Speerspitze, Reihen, Chaos (3 4 5).
    class Toggle { public Image back, icon; public TMP_Text label; public System.Func<bool> on; public Color tint, ink; public List<Image> dots; }
    readonly List<Toggle> toggles = new List<Toggle>();

    void BuildArmy(Color panel)
    {
        const float w = 448f, h = 168f;
        var p = Panel(hudGroup.transform, "Army", new Vector2(0, 0), new Vector2(14, 14), new Vector2(w, h), panel);
        p.localScale = Vector3.one * ((MiniW + 28f) / w); // as wide as the minimap was
        for (int i = 0; i < 2; i++)
        {
            var stance = i == 0 ? Stance.Gather : Stance.Attack;
            var t = ArmyToggle(p, i == 0 ? "Sammeln" : "Angriff!", (i + 1).ToString(), new Vector2(22 + 101 + i * 210, 38), new Vector2(202, 64), 30,
                i == 0 ? art.rally : art.attack, () => Army.Instance != null && Army.Instance.Of(Side.Me) == stance,
                i == 0 ? Palette.Ally : Palette.Enemy, i == 0 ? BlueInk : RedInk, () => InputRouter.Instance?.OrderArmy(stance));
            toggles.Add(t);
        }
        // the formations as little dot pictures, seen from above, front to the right
        for (int i = 0; i < 3; i++)
        {
            var f = (Formation)i;
            var t = ArmyToggle(p, f.ToString(), (i + 3).ToString(), new Vector2(22 + 66 + i * 136, -40), new Vector2(132, 52), 22, null,
                () => Army.Instance != null && Army.Instance.FormationOf(Side.Me) == f, Palette.Gold, Ochre, () => InputRouter.Instance?.OrderFormation(f));
            t.label.text = "";
            t.dots = new List<Image>();
            foreach (var d in FormationDots(f))
            {
                var dot = Img(t.back.transform, "Dot", new Vector2(0.5f, 0.5f), d + new Vector2(4f, 0f), new Vector2(10f, 10f), InkC);
                dot.sprite = DotSprite();
                dot.raycastTarget = false;
                t.dots.Add(dot);
            }
            toggles.Add(t);
        }
    }

    // where the dots of a formation's picture go (pixels from the middle)
    static Vector2[] FormationDots(Formation f)
    {
        var d = new List<Vector2>();
        switch (f)
        {
            case Formation.Spearhead: // a wedge, its tip towards the enemy
                for (int r = 0; r < 4; r++)
                    for (int i = 0; i <= r; i++)
                        d.Add(new Vector2(22f - r * 15f, (i - r * 0.5f) * 12f));
                break;
            case Formation.Rows: // three rows of four
                for (int r = 0; r < 3; r++)
                    for (int i = 0; i < 3; i++)
                        d.Add(new Vector2(18f - r * 18f, (i - 1f) * 13f));
                break;
            default: // everybody anywhere
                d.AddRange(new[] { new Vector2(-24, 11), new Vector2(-6, 15), new Vector2(13, 9), new Vector2(27, 14), new Vector2(-15, -2),
                    new Vector2(3, -1), new Vector2(21, -6), new Vector2(-27, -14), new Vector2(-5, -15), new Vector2(12, -17) });
                break;
        }
        return d.ToArray();
    }

    Sprite dotSprite;
    Sprite DotSprite()
    {
        if (dotSprite) return dotSprite;
        const int n = 32;
        var tex = new Texture2D(n, n, TextureFormat.RGBA32, true) { filterMode = FilterMode.Trilinear, wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[n * n];
        for (int y = 0; y < n; y++)
            for (int x = 0; x < n; x++)
            {
                float r = new Vector2(x + 0.5f - n * 0.5f, y + 0.5f - n * 0.5f).magnitude;
                px[y * n + x] = new Color32(255, 255, 255, (byte)(Mathf.Clamp01(n * 0.5f - 1f - r) * 255));
            }
        tex.SetPixels32(px);
        tex.Apply(true); // mipmaps: still round when drawn small
        dotSprite = Sprite.Create(tex, new Rect(0, 0, n, n), new Vector2(0.5f, 0.5f), 100f);
        return dotSprite;
    }

    Toggle ArmyToggle(RectTransform p, string label, string key, Vector2 pos, Vector2 size, float fontSize, Sprite icon, System.Func<bool> on, Color tint, Color ink, System.Action click)
    {
        var t = new Toggle { on = on, tint = tint, ink = ink };
        t.back = Spr(p, label, art.button, new Vector2(0, 0.5f), pos, size, Color.white);
        float iconW = 0f;
        if (icon)
        {
            iconW = size.y * 0.7f;
            t.icon = Img(t.back.transform, "Icon", new Vector2(0, 0.5f), new Vector2(10 + iconW * 0.5f, 0), new Vector2(iconW, iconW), Color.white);
            t.icon.sprite = icon;
            t.icon.raycastTarget = false;
        }
        t.label = Text(t.back.transform, "Label", label, fontSize, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(iconW * 0.5f, 1), new Vector2(size.x - iconW - 12, size.y - 10));
        t.label.characterSpacing = 0;
        t.label.enableAutoSizing = true; t.label.fontSizeMin = 14; t.label.fontSizeMax = fontSize;
        var badge = Spr(t.back.transform, "Badge", art.badge, new Vector2(0, 1), new Vector2(6, -6), new Vector2(24, 24), Color.white);
        badge.raycastTarget = false;
        var k = Text(badge.transform, "Key", key, 15, PaperC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 1), new Vector2(24, 24));
        k.characterSpacing = 0;
        var b = t.back.gameObject.AddComponent<Button>();
        var nav = b.navigation; nav.mode = Navigation.Mode.None; b.navigation = nav;
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 0.93f, 0.8f, 1f);
        colors.pressedColor = new Color(0.8f, 0.72f, 0.6f, 1f);
        colors.selectedColor = Color.white;
        b.colors = colors;
        b.onClick.AddListener(() => { EventSystem.current?.SetSelectedGameObject(null); click(); });
        return t;
    }

    // the order in force is pressed in: coloured ink on a tinted button
    void UpdateArmy()
    {
        foreach (var t in toggles)
        {
            bool on = t.on();
            t.back.color = on ? Color.Lerp(Color.white, t.tint, 0.45f) : Color.white;
            t.label.color = on ? t.ink : Faded(0.55f);
            t.label.fontStyle = on ? FontStyles.Bold : FontStyles.Normal;
            if (t.icon) t.icon.color = on ? Color.white : Palette.WithAlpha(Color.white, 0.5f);
            if (t.dots != null) foreach (var d in t.dots) d.color = on ? t.ink : Faded(0.5f);
        }
    }
    readonly List<Image> miniPool = new List<Image>();
    readonly Image[] miniView = new Image[4];
    int miniUsed;

    void BuildMinimap(Color panel)
    {
        if (art.minimap == null || mapRect.z <= mapRect.x) return;
        const float w = MiniW;
        float h = Mathf.Round(w * (mapRect.w - mapRect.y) / (mapRect.z - mapRect.x));
        var frame = Panel(hudGroup.transform, "Minimap", new Vector2(1, 1), new Vector2(-22, -18), new Vector2(w + 28, h + 28), panel); // top right
        var map = Spr(frame, "Map", art.minimap, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, h), Color.white);
        map.raycastTarget = true;
        miniMap = map.rectTransform;
        map.gameObject.AddComponent<MinimapInput>().hud = this;
        var dots = new GameObject("Dots", typeof(RectTransform));
        miniDots = (RectTransform)dots.transform;
        miniDots.SetParent(miniMap, false);
        miniDots.anchorMin = miniDots.anchorMax = Vector2.zero;
        miniDots.pivot = Vector2.zero;
        miniDots.sizeDelta = new Vector2(w, h);
        for (int i = 0; i < 4; i++)
        {
            miniView[i] = Img(miniMap, "View", Vector2.zero, Vector2.zero, new Vector2(10, 2), Palette.WithAlpha(PaperC, 0.95f));
            miniView[i].rectTransform.pivot = new Vector2(0f, 0.5f);
            miniView[i].raycastTarget = false;
        }
    }

    Vector2 MiniPos(Vector3 world)
    {
        var size = miniMap.rect.size;
        return new Vector2((world.x - mapRect.x) / (mapRect.z - mapRect.x) * size.x, (world.z - mapRect.y) / (mapRect.w - mapRect.y) * size.y);
    }

    public Vector3 MiniToWorld(Vector2 local01) =>
        new Vector3(Mathf.Lerp(mapRect.x, mapRect.z, local01.x), 0f, Mathf.Lerp(mapRect.y, mapRect.w, local01.y));

    void MiniDot(Vector3 world, float size, Color c, float angle = 0f)
    {
        if (miniUsed >= miniPool.Count)
        {
            var img = Img(miniDots, "Dot", Vector2.zero, Vector2.zero, new Vector2(4, 4), Color.white);
            img.raycastTarget = false;
            miniPool.Add(img);
        }
        var d = miniPool[miniUsed++];
        d.enabled = true;
        d.color = c;
        var rt = d.rectTransform;
        rt.anchoredPosition = MiniPos(world);
        rt.sizeDelta = new Vector2(size, size);
        rt.localRotation = Quaternion.Euler(0f, 0f, angle);
    }

    void UpdateMinimap()
    {
        if (miniMap == null) return;
        miniUsed = 0;
        foreach (var d in GoldDeposit.All)
            if (d && !d.Empty) MiniDot(d.transform.position, 10f, Ochre, 45f);
        // structures under units, ink rim round each building
        foreach (var h in Health.All)
        {
            if (h.IsDead || !h.isActiveAndEnabled || !h.isStructure) continue;
            float s = h.radius >= 4f ? 18f : 10f;
            MiniDot(h.transform.position, s + 3f, InkC);
            MiniDot(h.transform.position, s, h.team == Team.Ally ? Palette.Ally : Palette.Enemy);
        }
        var ir = InputRouter.Instance;
        foreach (var h in Health.All)
        {
            if (h.IsDead || !h.isActiveAndEnabled || h.isStructure) continue;
            bool sel = ir != null && h.TryGetComponent<Unit>(out var u) && ir.Units.Contains(u);
            MiniDot(h.transform.position, sel ? 7f : 5f, sel ? PaperC : h.team == Team.Ally ? BlueInk : RedInk);
        }
        for (int i = miniUsed; i < miniPool.Count; i++) miniPool[i].enabled = false;

        // the camera's view as a paper-white outline
        var cam = worldCamera ? worldCamera : Camera.main;
        if (cam == null) return;
        var ground = new Plane(Vector3.up, Vector3.zero);
        var corners = new Vector2[4];
        var screen = new[] { new Vector2(0, 0), new Vector2(Screen.width, 0), new Vector2(Screen.width, Screen.height), new Vector2(0, Screen.height) };
        var size = miniMap.rect.size;
        for (int i = 0; i < 4; i++)
        {
            var ray = cam.ScreenPointToRay(screen[i]);
            Vector3 hit = ground.Raycast(ray, out float t) && t < 500f ? ray.GetPoint(t) : ray.origin + Vector3.ProjectOnPlane(ray.direction, Vector3.up).normalized * 200f;
            var m = MiniPos(hit);
            corners[i] = new Vector2(Mathf.Clamp(m.x, 0f, size.x), Mathf.Clamp(m.y, 0f, size.y));
        }
        for (int i = 0; i < 4; i++)
        {
            Vector2 a = corners[i], b = corners[(i + 1) % 4], d = b - a;
            var rt = miniView[i].rectTransform;
            rt.anchoredPosition = a;
            rt.sizeDelta = new Vector2(d.magnitude, 2f);
            rt.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }
    }
}

// Clicks on the minimap: left jumps the camera (drag to scroll), right orders.
public class MinimapInput : MonoBehaviour, IPointerDownHandler, IDragHandler
{
    public Hud hud;

    bool World(PointerEventData e, out Vector3 world)
    {
        world = default;
        var rt = (RectTransform)transform;
        if (!RectTransformUtility.ScreenPointToLocalPointInRectangle(rt, e.position, e.pressEventCamera, out var local)) return false;
        var r = rt.rect;
        var n = new Vector2(Mathf.Clamp01((local.x - r.xMin) / r.width), Mathf.Clamp01((local.y - r.yMin) / r.height));
        world = hud.MiniToWorld(n);
        return true;
    }

    public void OnPointerDown(PointerEventData e)
    {
        if (!World(e, out var w)) return;
        var ir = InputRouter.Instance;
        if (e.button == PointerEventData.InputButton.Right) { ir?.MinimapOrder(w); return; }
        if (e.button != PointerEventData.InputButton.Left) return;
        if (ir != null && ir.MinimapClick(w)) return;
        RtsCamera.Instance?.JumpTo(w);
    }

    public void OnDrag(PointerEventData e)
    {
        if (e.button != PointerEventData.InputButton.Left || !World(e, out var w)) return;
        RtsCamera.Instance?.JumpTo(w);
    }
}
