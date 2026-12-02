using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem.UI;
using UnityEngine.UI;

// The game shell and HUD, built in code with uGUI + TextMeshPro, palette-styled.
// Screens follow GameLoop's state: Ready = title, Running = HUD, Paused = pause
// menu, Won/Lost = end screen.
public class Hud : MonoBehaviour
{
    public static Hud Instance { get; private set; }
    public Camera worldCamera;

    RectTransform root;
    Sprite white;
    TMP_FontAsset font;

    CanvasGroup hudGroup, titleGroup, pauseGroup, endGroup;
    TMP_Text goldText, waveText, timerText, hintText, heroDownText, bannerText;
    TMP_Text titlePrompt, endTitle, endStats, endBest;
    Image baseFill, heroFill, flash, fade, hitEdge;
    RectTransform goldPanel;
    float goldShown, baseShown = 1f, heroShown = 1f;
    float heroDownUntil;

    readonly List<(TMP_Text text, Vector3 world, float age)> floaters = new List<(TMP_Text, Vector3, float)>();
    readonly Stack<TMP_Text> floaterPool = new Stack<TMP_Text>();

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
        loop.WaveStarted += OnWave;
        goldShown = loop.Gold;
        OnState(loop.State);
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

        Color panel = Palette.WithAlpha(Palette.Shadow, 0.78f);

        // ---- HUD ----
        hudGroup = Group("HUD");
        goldPanel = Panel(hudGroup.transform, "Gold", new Vector2(0, 1), new Vector2(30, -26), new Vector2(250, 74), panel);
        var gem = Img(goldPanel, "Gem", new Vector2(0, 0.5f), new Vector2(42, 0), new Vector2(26, 26), Palette.Gold);
        gem.rectTransform.localEulerAngles = new Vector3(0, 0, 45);
        goldText = Text(goldPanel, "Value", "60", 40, Palette.Gold, TextAlignmentOptions.Left, new Vector2(0, 0.5f), new Vector2(150, 0), new Vector2(150, 60));

        var wavePanel = Panel(hudGroup.transform, "Wave", new Vector2(0.5f, 1), new Vector2(0, -26), new Vector2(430, 92), panel);
        waveText = Text(wavePanel, "Wave", "WELLE 0 / 8", 36, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 1), new Vector2(0, -28), new Vector2(420, 44));
        timerText = Text(wavePanel, "Timer", "", 24, Palette.WithAlpha(Palette.TextLight, 0.8f), TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 22), new Vector2(420, 32));

        var barsPanel = Panel(hudGroup.transform, "Bars", new Vector2(1, 1), new Vector2(-30, -26), new Vector2(380, 110), panel);
        baseFill = Bar(barsPanel, "BASIS", new Vector2(0, -32), Palette.Ally);
        heroFill = Bar(barsPanel, "HELD", new Vector2(0, -76), Palette.AllyLight);

        hintText = Text(hudGroup.transform, "Hint", "RECHTSKLICK: LAUFEN   ·   LINKSKLICK AUF GOLDENEN PLATZ: TURM (50)   ·   ESC: PAUSE",
            20, Palette.WithAlpha(Palette.TextLight, 0.85f), TextAlignmentOptions.Center, new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1500, 36));
        var hintBack = Img(hudGroup.transform, "HintBack", new Vector2(0.5f, 0), new Vector2(0, 36), new Vector2(1180, 46), Palette.WithAlpha(Palette.Shadow, 0.6f));
        hintBack.transform.SetSiblingIndex(hintText.transform.GetSiblingIndex());

        heroDownText = Text(hudGroup.transform, "HeroDown", "", 34, Palette.Enemy, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -160), new Vector2(900, 50));
        bannerText = Text(hudGroup.transform, "Banner", "", 96, Palette.Enemy, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 170), new Vector2(1200, 130));
        bannerText.transform.localScale = Vector3.zero;

        hitEdge = Img(root, "HitEdge", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Enemy, 0f), stretch: true);
        hitEdge.raycastTarget = false;

        // ---- Title ----
        titleGroup = Group("Title");
        var scrim = Img(titleGroup.transform, "Scrim", new Vector2(0.5f, 0.5f), new Vector2(0, 110), new Vector2(1920, 420), Palette.WithAlpha(Palette.Shadow, 0.55f));
        scrim.raycastTarget = false;
        var title = Text(titleGroup.transform, "Name", "LANE DEFENSE", 150, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.6f), new Vector2(0, 40), new Vector2(1600, 190));
        title.characterSpacing = 8;
        Text(titleGroup.transform, "Sub", "Sammle Gold · Baue Türme · Halte die Lane", 34, Palette.AllyLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.6f), new Vector2(0, -60), new Vector2(1400, 50));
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
        endTitle = Text(endGroup.transform, "Title", "SIEG!", 140, Palette.Gold, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 200), new Vector2(1600, 170));
        endStats = Text(endGroup.transform, "Stats", "", 36, Palette.TextLight, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, 50), new Vector2(1500, 120));
        endBest = Text(endGroup.transform, "Best", "", 28, Palette.WithAlpha(Palette.AllyLight, 0.85f), TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), new Vector2(0, -30), new Vector2(1400, 44));
        Button(endGroup.transform, "NOCHMAL (R)", new Vector2(0, -140), Palette.Ally, () => GameLoop.Instance.Restart());

        // ---- Overlays ----
        flash = Img(root, "Flash", Vector2.zero, Vector2.zero, Vector2.zero, Palette.WithAlpha(Palette.Gold, 0f), stretch: true);
        flash.raycastTarget = false;
        fade = Img(root, "Fade", Vector2.zero, Vector2.zero, Vector2.zero, Palette.Shadow, stretch: true);
        fade.raycastTarget = false;
        StartCoroutine(Ease.Tween(0.5f, t => fade.color = Palette.WithAlpha(Palette.Shadow, 1f - t), Ease.OutCubic));
    }

    // ------------------------------------------------------------------ state
    void OnState(RunState s)
    {
        StartCoroutine(Ease.Tween(0.3f, t => fade.color = Palette.WithAlpha(Palette.Shadow, 0.5f * (1f - t)), Ease.OutCubic));
        Show(titleGroup, s == RunState.Ready);
        Show(hudGroup, s == RunState.Running || s == RunState.Paused);
        Show(pauseGroup, s == RunState.Paused);
        Show(endGroup, s == RunState.Won || s == RunState.Lost);

        if (s == RunState.Won || s == RunState.Lost)
        {
            var loop = GameLoop.Instance;
            bool won = s == RunState.Won;
            endTitle.text = won ? "SIEG!" : "BASIS ZERSTÖRT";
            endTitle.color = won ? Palette.Gold : Palette.Enemy;
            int survived = won ? loop.wavesToWin : Mathf.Max(0, loop.Wave - 1);
            endStats.text = $"Wellen überstanden: {survived} / {loop.wavesToWin}\nBesiegte Bots: {loop.Kills}   ·   Türme gebaut: {loop.TowersBuilt}";
            endBest.text = "";
            StartCoroutine(Milestone(endTitle.transform, won ? Palette.Gold : Palette.Enemy));
            Sfx.Play(won ? "win" : "lose", 0.9f, 0f);
            if (won) Fx.Instance?.Burst(loop.playerBase.transform.position + Vector3.up * 5f, Palette.Gold, 50, 7f, 0.4f);
        }
    }

    void OnWave(int wave)
    {
        bannerText.text = $"WELLE {wave}";
        StartCoroutine(Milestone(bannerText.transform, Palette.Enemy, hold: 1.1f, flashAlpha: 0.18f));
        Sfx.Play("wave", 0.8f, 0f);
    }

    // flash -> banner in (OutBack) -> hold -> banner out
    IEnumerator Milestone(Transform banner, Color flashColor, float hold = 99f, float flashAlpha = 0.45f)
    {
        StartCoroutine(Ease.Tween(0.12f, t => flash.color = Palette.WithAlpha(flashColor, flashAlpha * (1f - t)), Ease.OutCubic));
        yield return new WaitForSecondsRealtime(0.05f);
        yield return Ease.Tween(0.35f, t => banner.localScale = Vector3.one * Ease.OutBack(t), x => x);
        if (hold > 50f) yield break;
        yield return new WaitForSecondsRealtime(hold);
        yield return Ease.Tween(0.2f, t => banner.localScale = Vector3.one * (1f - t), Ease.OutCubic);
    }

    // ------------------------------------------------------------------ per frame
    void Update()
    {
        var loop = GameLoop.Instance;
        if (loop == null) return;

        goldShown = Mathf.MoveTowards(goldShown, loop.Gold, Mathf.Max(30f, Mathf.Abs(loop.Gold - goldShown) * 6f) * Time.unscaledDeltaTime);
        goldText.text = Mathf.RoundToInt(goldShown).ToString();
        goldText.color = loop.Gold >= loop.towerCost ? Palette.Gold : Palette.WithAlpha(Palette.Gold, 0.6f);

        waveText.text = $"WELLE {loop.Wave} / {loop.wavesToWin}";
        if (loop.Wave >= loop.wavesToWin) timerText.text = $"Letzte Welle · noch {loop.Minions.Count} Bots";
        else if (loop.Minions.Count > 0 && loop.NextWaveIn > loop.waveInterval - 6f) timerText.text = $"{loop.Minions.Count} Bots auf der Lane";
        else timerText.text = $"Nächste Welle in {Mathf.CeilToInt(Mathf.Max(0f, loop.NextWaveIn))} s";

        if (loop.playerBase) baseShown = Mathf.Lerp(baseShown, loop.playerBase.Health.Fraction, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
        if (loop.hero) heroShown = Mathf.Lerp(heroShown, loop.hero.Health.Fraction, 1f - Mathf.Exp(-10f * Time.unscaledDeltaTime));
        baseFill.fillAmount = baseShown;
        heroFill.fillAmount = heroShown;

        if (heroDownUntil > 0f)
        {
            float left = heroDownUntil - Time.time;
            heroDownText.text = left > 0f ? $"HELD BESIEGT · ZURÜCK IN {Mathf.CeilToInt(left)} S" : "";
        }

        if (titleGroup.alpha > 0.5f)
            titlePrompt.alpha = Mathf.Lerp(0.5f, 1f, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2f * Mathf.PI / 1.6f));

        var c = hitEdge.color;
        c.a = Mathf.MoveTowards(c.a, 0f, Time.unscaledDeltaTime * 0.8f);
        hitEdge.color = c;

        UpdateFloaters();
    }

    // ------------------------------------------------------------------ feedback API
    public void FloatText(Vector3 world, string text, Color color)
    {
        var t = floaterPool.Count > 0 ? floaterPool.Pop() : Text(root, "Float", "", 34, color, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(400, 50));
        t.gameObject.SetActive(true);
        t.text = text;
        t.color = color;
        t.raycastTarget = false;
        floaters.Add((t, world, 0f));
    }

    void UpdateFloaters()
    {
        var cam = worldCamera ? worldCamera : Camera.main;
        for (int i = floaters.Count - 1; i >= 0; i--)
        {
            var f = floaters[i];
            f.age += Time.unscaledDeltaTime;
            float k = f.age / 0.8f;
            if (k >= 1f || cam == null)
            {
                f.text.gameObject.SetActive(false);
                floaterPool.Push(f.text);
                floaters.RemoveAt(i);
                continue;
            }
            Vector3 sp = cam.WorldToScreenPoint(f.world + Vector3.up * 0.9f * Ease.OutCubic(k));
            RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, null, out var local);
            var rt = f.text.rectTransform;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = local;
            f.text.alpha = 1f - k * k;
            rt.localScale = Vector3.one * (k < 0.15f ? Ease.OutBack(k / 0.15f) : 1f);
            floaters[i] = f;
        }
    }

    public void PopGold()
    {
        StartCoroutine(Ease.Tween(0.15f, t => goldPanel.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(t * Mathf.PI)), x => x));
    }

    public void FlashBaseHit()
    {
        var c = hitEdge.color;
        c.a = Mathf.Max(c.a, 0.22f);
        hitEdge.color = c;
    }

    public void FlashHeroHit()
    {
        var c = hitEdge.color;
        c.a = Mathf.Max(c.a, 0.08f);
        hitEdge.color = c;
    }

    public void SetHeroDown(bool down, float seconds)
    {
        heroDownUntil = down ? Time.time + seconds : 0f;
        if (!down) heroDownText.text = "";
    }

    public void SetBest(int bestWave, bool newBest, bool? saved)
    {
        string state = saved == null ? "wird gespeichert…" : (saved.Value ? "in der Cloud gespeichert" : "nur lokal (offline)");
        endBest.text = (newBest ? "NEUER REKORD! " : "") + $"Bestwert: {bestWave} Wellen · {state}";
    }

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
        Text(parent, label, label, 22, Palette.TextLight, TextAlignmentOptions.Left, new Vector2(0, 1), new Vector2(80, pos.y), new Vector2(120, 34));
        var back = Img(parent, label + "Back", new Vector2(0, 1), new Vector2(240, pos.y), new Vector2(230, 22), Palette.WithAlpha(Palette.EnemyDark, 0.9f));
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
