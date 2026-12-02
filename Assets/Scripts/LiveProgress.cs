using UnityEngine;

// Live floor: the player's best result persists in Cloud Save (anonymous
// account, on this device while signed in). Gated by the Remote Config
// kill switch "liveops_enabled", re-read at every run start (scene load).
public class LiveProgress : MonoBehaviour
{
    [System.Serializable]
    public class Progress
    {
        public int bestWave;
        public int runs;
        public int wins;
    }

    public static Progress Current = new Progress();
    public static bool LiveEnabled = true;
    public static bool Loaded;

    async void Start()
    {
        var loop = GameLoop.Instance;
        loop.StateChanged += OnState;

        LiveEnabled = await LiveOps.IsEnabledAsync();
        if (this == null) return;
        if (LiveEnabled)
        {
            var loaded = await PlayerSave.LoadAsync(Current);
            if (this == null) return;
            if (loaded != null) Current = loaded;
        }
        Loaded = true;
    }

    void OnDestroy()
    {
        if (GameLoop.Instance) GameLoop.Instance.StateChanged -= OnState;
    }

    async void OnState(RunState s)
    {
        if (s != RunState.Won && s != RunState.Lost) return;
        var loop = GameLoop.Instance;
        int survived = s == RunState.Won ? loop.wavesToWin : Mathf.Max(0, loop.Wave - 1);
        Current.runs++;
        if (s == RunState.Won) Current.wins++;
        bool newBest = survived > Current.bestWave;
        Current.bestWave = Mathf.Max(Current.bestWave, survived);
        Hud.Instance?.SetBest(Current.bestWave, newBest, saved: null);

        bool ok = LiveEnabled && await PlayerSave.SaveAsync(Current);
        if (this == null) return;
        Hud.Instance?.SetBest(Current.bestWave, newBest, saved: ok);
    }
}
