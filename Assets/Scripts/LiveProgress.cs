using UnityEngine;

// Live floor: the player's record persists in Cloud Save (anonymous account,
// on this device while signed in). Gated by the Remote Config kill switch
// "liveops_enabled", re-read at every run start (scene load).
public class LiveProgress : MonoBehaviour
{
    [System.Serializable]
    public class Progress
    {
        public int runs;
        public int wins;
        public float fastestWinSeconds; // 0 = no win yet
    }

    public static Progress Current = new Progress();
    public static bool LiveEnabled = true;

    async void Start()
    {
        GameLoop.Instance.StateChanged += OnState;
        LiveEnabled = await LiveOps.IsEnabledAsync();
        if (this == null) return;
        if (LiveEnabled)
        {
            var loaded = await PlayerSave.LoadAsync(Current);
            if (this == null) return;
            if (loaded != null) Current = loaded;
        }
    }

    void OnDestroy()
    {
        if (GameLoop.Instance) GameLoop.Instance.StateChanged -= OnState;
    }

    async void OnState(RunState s)
    {
        if (s != RunState.Won && s != RunState.Lost) return;
        var loop = GameLoop.Instance;
        Current.runs++;
        bool record = false;
        if (s == RunState.Won)
        {
            Current.wins++;
            if (Current.fastestWinSeconds <= 0f || loop.RunTime < Current.fastestWinSeconds)
            {
                Current.fastestWinSeconds = loop.RunTime;
                record = true;
            }
        }
        Hud.Instance?.SetRecord(Summary(record, null));
        bool ok = LiveEnabled && await PlayerSave.SaveAsync(Current);
        if (this == null) return;
        Hud.Instance?.SetRecord(Summary(record, ok));
    }

    static string Summary(bool record, bool? saved)
    {
        string state = saved == null ? "wird gespeichert…" : (saved.Value ? "in der Cloud gespeichert" : "nur lokal (offline)");
        string best = Current.fastestWinSeconds > 0f ? $"schnellster Sieg {Hud.FormatTime(Current.fastestWinSeconds)}" : "noch kein Sieg";
        return (record ? "NEUER REKORD! " : "") + $"Siege: {Current.wins} von {Current.runs} · {best} · {state}";
    }
}
