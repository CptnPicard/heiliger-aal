using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

// The lobby on the title screen, under the title and the eel: one's name, "Spiel eröffnen"
// (then wait until someone takes it on), the games others have opened (click
// one to play against that player) and "Gegen Bots". The sides are drawn by lot.
public partial class Hud
{
    static readonly Vector2 EelHome = new Vector2(0f, 92f);
    const int LobbyRows = 3;

    TMP_InputField nameField;
    TMP_Text lobbyStatus, hostLabel, noGames;
    Button hostButton;
    readonly List<(Button button, TMP_Text label)> gameRows = new List<(Button, TMP_Text)>();
    bool lobbyDirty = true;

    void BuildLobby()
    {
        var p = Panel(titleGroup.transform, "Lobby", new Vector2(0.5f, 0.5f), new Vector2(0, -283), new Vector2(700, 452), PaperC);
        var top = new Vector2(0.5f, 1f);
        Text(p, "Head", "Zum Kampf", 54, Rubric, TextAlignmentOptions.Center, top, new Vector2(0, -48), new Vector2(640, 64));

        Text(p, "NameLabel", "Dein Name", 30, InkC, TextAlignmentOptions.Left, top, new Vector2(-195, -110), new Vector2(200, 44));
        nameField = InputField(p, top, new Vector2(95, -110), new Vector2(400, 54));
        nameField.text = NetClient.Instance.Name;
        nameField.onEndEdit.AddListener(v => NetClient.Instance.Name = v);

        hostButton = LobbyButton(p, "Spiel eröffnen", top, new Vector2(-165, -180), new Vector2(320, 66), Palette.Ally, ToggleHost, out hostLabel);
        LobbyButton(p, "Gegen Bots", top, new Vector2(165, -180), new Vector2(320, 66), Palette.Stone, PlayBots, out _);

        lobbyStatus = Text(p, "Status", "", 26, Faded(0.85f), TextAlignmentOptions.Center, top, new Vector2(0, -238), new Vector2(660, 36));
        lobbyStatus.fontStyle |= FontStyles.Italic;
        Text(p, "GamesHead", "Offene Spiele", 32, Sepia, TextAlignmentOptions.Center, top, new Vector2(0, -282), new Vector2(640, 40));
        for (int i = 0; i < LobbyRows; i++)
        {
            int row = i;
            var b = LobbyButton(p, "", top, new Vector2(0, -322 - i * 48), new Vector2(560, 44), Palette.Enemy, () => JoinRow(row), out var label);
            label.fontSize = 28;
            gameRows.Add((b, label));
        }
        noGames = Text(p, "None", "Noch hat niemand ein Spiel eröffnet", 26, Faded(0.6f), TextAlignmentOptions.Center, top, new Vector2(0, -322), new Vector2(640, 36));
    }

    TMP_InputField InputField(Transform parent, Vector2 anchor, Vector2 pos, Vector2 size)
    {
        var go = TMP_DefaultControls.CreateInputField(new TMP_DefaultControls.Resources());
        var rt = (RectTransform)go.transform;
        rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor;
        rt.sizeDelta = size;
        rt.anchoredPosition = pos;
        var back = go.GetComponent<Image>();
        back.sprite = art.bar ? art.bar : white;
        back.type = art.bar && art.bar.border.sqrMagnitude > 0f ? Image.Type.Sliced : Image.Type.Simple;
        back.color = art.bar ? Color.white : Palette.WithAlpha(PaperC, 0.9f);
        var field = go.GetComponent<TMP_InputField>();
        field.characterLimit = 20;
        field.lineType = TMP_InputField.LineType.SingleLine;
        foreach (var t in go.GetComponentsInChildren<TextMeshProUGUI>(true))
        {
            if (font) t.font = font;
            t.fontSize = 30;
            t.alignment = TextAlignmentOptions.MidlineLeft;
            t.color = t == field.placeholder ? Faded(0.45f) : InkC;
        }
        if (field.placeholder is TMP_Text ph) ph.text = "Sir …";
        field.caretColor = InkC;
        field.selectionColor = Palette.WithAlpha(Palette.Gold, 0.4f);
        return field;
    }

    Button LobbyButton(Transform parent, string label, Vector2 anchor, Vector2 pos, Vector2 size, Color c, System.Action onClick, out TMP_Text text)
    {
        var img = Spr(parent, "Button", art.button, anchor, pos, size, Color.Lerp(Color.white, c, 0.35f));
        var b = img.gameObject.AddComponent<Button>();
        var colors = b.colors;
        colors.normalColor = Color.white;
        colors.highlightedColor = new Color(1f, 0.93f, 0.8f, 1f);
        colors.pressedColor = new Color(0.8f, 0.72f, 0.6f, 1f);
        colors.selectedColor = Color.white;
        colors.disabledColor = new Color(1f, 1f, 1f, 0.45f);
        b.colors = colors;
        b.onClick.AddListener(() => { Sfx.Play("click", 0.7f, 0f); onClick(); });
        text = Text(img.transform, "Label", label, 32, InkC, TextAlignmentOptions.Center, new Vector2(0.5f, 0.5f), Vector2.zero, size - new Vector2(30, 8));
        return b;
    }

    void StartLobby()
    {
        var net = NetClient.Instance;
        net.LobbyChanged += MarkLobby;
        net.Started += OnMatchStarted;
        net.Connect();
        lobbyDirty = true;
    }

    void StopLobby()
    {
        var net = NetClient.Existing;
        if (net == null) return;
        net.LobbyChanged -= MarkLobby;
        net.Started -= OnMatchStarted;
    }

    void MarkLobby() => lobbyDirty = true;

    // someone took on our game, or we took on theirs
    void OnMatchStarted(MatchMode mode)
    {
        var loop = GameLoop.Instance;
        if (loop == null || loop.State != RunState.Ready) return;
        Sfx.Play("horn", 0.7f, 0f);
        loop.StartRun();
        Notice($"{NetClient.FoeName} tritt gegen dich an! Du führst die {Side.Name(Side.Me)}.", Palette.Gold);
    }

    void TakeName()
    {
        if (nameField && nameField.text.Trim() != NetClient.Instance.Name) NetClient.Instance.Name = nameField.text;
    }

    void ToggleHost()
    {
        var net = NetClient.Instance;
        if (net.State != NetClient.Link.Open) return;
        TakeName();
        if (net.Hosting) net.Unhost();
        else net.Host();
    }

    void PlayBots()
    {
        var net = NetClient.Instance;
        TakeName();
        if (net.Hosting) net.Unhost();
        NetClient.Mode = MatchMode.Bot;
        Side.Me = Random.value < 0.5f ? Team.Ally : Team.Enemy; // by lot
        GameLoop.Instance?.StartRun();
    }

    readonly List<NetClient.Game> others = new List<NetClient.Game>();

    void JoinRow(int row)
    {
        if (row >= others.Count) return;
        TakeName();
        var net = NetClient.Instance;
        if (net.Hosting) net.Unhost();
        net.Join(others[row].id);
    }

    void UpdateLobby()
    {
        if (!lobbyDirty || lobbyStatus == null) return;
        lobbyDirty = false;
        var net = NetClient.Instance;
        others.Clear();
        foreach (var g in net.Games) if (g.id != net.MyId) others.Add(g);
        bool open = net.State == NetClient.Link.Open;
        lobbyStatus.text =
            net.State == NetClient.Link.Connecting ? "Verbinde mit dem Server …" :
            !open ? "Kein Server erreichbar · gegen Bots geht es immer" :
            net.Hosting ? "Dein Spiel ist offen · warte auf einen Gegner …" :
            !string.IsNullOrEmpty(net.LastError) ? net.LastError :
            "Eröffne ein Spiel oder fordere jemanden heraus";
        hostButton.interactable = open;
        hostLabel.text = net.Hosting ? "Warten abbrechen" : "Spiel eröffnen";
        for (int i = 0; i < gameRows.Count; i++)
        {
            bool on = open && i < others.Count;
            gameRows[i].button.gameObject.SetActive(on);
            if (on) gameRows[i].label.text = $"{others[i].name} herausfordern";
        }
        noGames.gameObject.SetActive(open && others.Count == 0);
    }
}
