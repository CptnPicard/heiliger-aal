using System;
using System.Collections.Generic;
using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#else
using System.Collections.Concurrent;
using System.Net.WebSockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
#endif

public enum MatchMode { Bot, Host, Guest }

// The line to the lobby server (server/server.py) and, during a match, to the
// other player. Lives across scene reloads. In the browser it uses the page's
// WebSocket (Plugins/WebGL/NetSocket.jslib) on the server the game came from;
// in the Editor .NET's, on localhost:8080.
// Lobby messages are JSON; game traffic is plain text that the server passes
// on unchanged to the other player (NetGame).
public class NetClient : MonoBehaviour
{
    public const string EditorUrl = "ws://localhost:8080/ws";

    // what kind of game the next or current run is: against the bot, or online
    // as the one who opened the game (runs the battle) or the one who joined
    public static MatchMode Mode = MatchMode.Bot;
    public static bool Online => Mode != MatchMode.Bot;
    public static bool Puppet => Mode == MatchMode.Guest; // this side only shows what the host sends
    public static string FoeName = "";

    public enum Link { Connecting, Open, Closed }

    [Serializable] public class Game { public int id; public string name; }
    [Serializable] class Msg { public string t; public string role; public string side; public string foe; public string msg; public int me; public Game[] games; }
    [Serializable] class Out { public string t; public string name; public int id; }

    static NetClient instance;
    public static NetClient Instance
    {
        get
        {
            if (instance == null)
            {
                var go = new GameObject("NetClient");
                DontDestroyOnLoad(go);
                instance = go.AddComponent<NetClient>();
            }
            return instance;
        }
    }

    // the client if there is one (does not make one: safe while shutting down)
    public static NetClient Existing => instance;

    public Link State { get; private set; } = Link.Closed;
    public Game[] Games { get; private set; } = new Game[0];
    public int MyId { get; private set; }
    public bool Hosting { get; private set; }
    public string LastError { get; private set; }

    public string Name
    {
        get => PlayerPrefs.GetString("PlayerName", "");
        set
        {
            value = (value ?? "").Trim();
            if (value.Length > 20) value = value.Substring(0, 20);
            PlayerPrefs.SetString("PlayerName", value);
            if (value.Length > 0) SendJson(new Out { t = "name", name = value });
        }
    }

    public event Action LobbyChanged;        // Games, Hosting or State changed
    public event Action<MatchMode> Started;  // a match begins
    public event Action Gone;                // the other player left
    public event Action<string> Received;    // game traffic from the other player

    float retry;
    Link lastState = Link.Closed;

    void Awake()
    {
        if (instance != null && instance != this) { Destroy(gameObject); return; }
        instance = this;
    }

    public void Connect()
    {
        if (State != Link.Closed) return;
        State = Link.Connecting;
        LastError = null;
        Open(Application.isEditor ? EditorUrl : "");
    }

    void Update()
    {
        var s = Poll(out var messages);
        State = s;
        if (s != lastState)
        {
            if (s == Link.Open)
            {
                var n = Name;
                if (n.Length > 0) SendJson(new Out { t = "name", name = n });
            }
            if (s == Link.Closed)
            {
                Hosting = false;
                Games = new Game[0];
                if (lastState == Link.Open && Online) Gone?.Invoke();
                retry = 4f;
            }
            lastState = s;
            LobbyChanged?.Invoke();
        }
        foreach (var m in messages) Dispatch(m);
        // keep trying while someone sits in the lobby
        if (State == Link.Closed && !Online)
        {
            retry -= Time.unscaledDeltaTime;
            if (retry <= 0f) { retry = 4f; Connect(); }
        }
    }

    void Dispatch(string text)
    {
        if (string.IsNullOrEmpty(text)) return;
        if (text[0] != '{') { Received?.Invoke(text); return; }
        Msg m;
        try { m = JsonUtility.FromJson<Msg>(text); } catch { return; }
        switch (m.t)
        {
            case "lobby":
                Games = m.games ?? new Game[0];
                MyId = m.me;
                LobbyChanged?.Invoke();
                break;
            case "start":
                Hosting = false;
                FoeName = string.IsNullOrEmpty(m.foe) ? "Gegner" : m.foe;
                Mode = m.role == "host" ? MatchMode.Host : MatchMode.Guest;
                Side.Me = m.side == "fr" ? Team.Enemy : Team.Ally;
                Started?.Invoke(Mode);
                break;
            case "gone":
                if (Online) Gone?.Invoke();
                break;
            case "err":
                LastError = m.msg;
                LobbyChanged?.Invoke();
                break;
        }
    }

    // ---- lobby
    public void Host() { Hosting = true; SendJson(new Out { t = "host" }); LobbyChanged?.Invoke(); }
    public void Unhost() { Hosting = false; SendJson(new Out { t = "unhost" }); LobbyChanged?.Invoke(); }
    public void Join(int id) => SendJson(new Out { t = "join", id = id });

    // back to the lobby after a match (or to play against the bot)
    public void Leave()
    {
        if (Online) SendJson(new Out { t = "leave" });
        Mode = MatchMode.Bot;
        FoeName = "";
    }

    public void SendGame(string text)
    {
        if (!string.IsNullOrEmpty(text) && text[0] != '{') Send(text);
    }

    void SendJson(Out o) => Send(JsonUtility.ToJson(o));

    // ------------------------------------------------------------------ transport
#if UNITY_WEBGL && !UNITY_EDITOR
    [DllImport("__Internal")] static extern void NetOpen(string url);
    [DllImport("__Internal")] static extern int NetState();
    [DllImport("__Internal")] static extern void NetSend(string text);
    [DllImport("__Internal")] static extern void NetClose();
    [DllImport("__Internal")] static extern string NetPoll();

    static readonly List<string> inbox = new List<string>();

    void Open(string url) => NetOpen(url);

    void Send(string text)
    {
        if (State == Link.Open) NetSend(text);
    }

    Link Poll(out List<string> messages)
    {
        inbox.Clear();
        for (string m = NetPoll(); m != null; m = NetPoll()) inbox.Add(m);
        messages = inbox;
        int s = NetState();
        return s == 1 ? Link.Open : s == 0 ? Link.Connecting : Link.Closed;
    }

    void OnDestroy() { if (instance == this) NetClose(); }
#else
    ClientWebSocket socket;
    CancellationTokenSource cancel;
    readonly ConcurrentQueue<string> queue = new ConcurrentQueue<string>();
    readonly ConcurrentQueue<string> outbox = new ConcurrentQueue<string>();
    readonly List<string> inbox = new List<string>();
    volatile int linkState = 2; // 0 connecting, 1 open, 2 closed
    int sending;

    void Open(string url)
    {
        Shutdown();
        cancel = new CancellationTokenSource();
        socket = new ClientWebSocket();
        linkState = 0;
        var ws = socket;
        var token = cancel.Token;
        Task.Run(async () =>
        {
            try
            {
                await ws.ConnectAsync(new Uri(url), token);
                linkState = 1;
                var buf = new byte[1 << 16];
                var sb = new StringBuilder();
                while (ws.State == WebSocketState.Open && !token.IsCancellationRequested)
                {
                    var r = await ws.ReceiveAsync(new ArraySegment<byte>(buf), token);
                    if (r.MessageType == WebSocketMessageType.Close) break;
                    sb.Append(Encoding.UTF8.GetString(buf, 0, r.Count));
                    if (!r.EndOfMessage) continue;
                    queue.Enqueue(sb.ToString());
                    sb.Clear();
                }
            }
            catch (Exception) { }
            linkState = 2;
        });
    }

    void Send(string text)
    {
        if (linkState != 1) return;
        outbox.Enqueue(text);
        Pump();
    }

    // one send at a time, in order
    void Pump()
    {
        if (Interlocked.CompareExchange(ref sending, 1, 0) != 0) return;
        var ws = socket;
        var token = cancel.Token;
        Task.Run(async () =>
        {
            try
            {
                while (outbox.TryDequeue(out var text))
                    await ws.SendAsync(new ArraySegment<byte>(Encoding.UTF8.GetBytes(text)), WebSocketMessageType.Text, true, token);
            }
            catch (Exception) { linkState = 2; }
            Interlocked.Exchange(ref sending, 0);
            if (!outbox.IsEmpty && linkState == 1) Pump();
        });
    }

    Link Poll(out List<string> messages)
    {
        inbox.Clear();
        while (queue.TryDequeue(out var m)) inbox.Add(m);
        messages = inbox;
        int s = linkState;
        return s == 1 ? Link.Open : s == 0 ? Link.Connecting : Link.Closed;
    }

    void Shutdown()
    {
        try { cancel?.Cancel(); } catch (Exception) { }
        try { socket?.Dispose(); } catch (Exception) { }
        socket = null;
        while (outbox.TryDequeue(out _)) { }
        linkState = 2;
    }

    void OnDestroy() { if (instance == this) Shutdown(); }
#endif
}
