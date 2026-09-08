using UnityEngine;

// Runtime settings that have to be identical everywhere the game runs, applied
// before the first scene loads. No GameObject, no scene wiring — it just happens.
//
// This exists because of one specific trap: Unity does NOT run mobile builds at
// the display's refresh rate by default. On phones the default target is 30fps,
// while the editor happily runs at whatever your desktop can manage. For a game
// judged in tens of milliseconds that means the editor and the device are
// playing two different games — a block window that feels generous on a Mac is
// four frames on a handset.
//
// Locking the rate makes input sampling — and therefore the block window — feel
// the same on a cheap Android, a 120Hz iPhone, and in play mode.
public static class AppBootstrap
{
    // 60 is the sweet spot for this game: double the input granularity of the
    // mobile default, cheap enough for low-end hardware to actually hold, and
    // identical on a 120Hz panel so nobody gets an advantage from their phone.
    //
    // Raising this to 120 would shave a few ms of input latency on high-refresh
    // devices, but then the block window is measurably easier for players who
    // own one — which is exactly the inconsistency this is here to prevent.
    public const int TargetFrameRate = 60;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
    static void Init()
    {
        // targetFrameRate is IGNORED while vSync is on, and this project's
        // Medium+ quality levels ship with vSyncCount: 1 — so the cap has to
        // come off first or the line below does nothing.
        QualitySettings.vSyncCount = 0;
        Application.targetFrameRate = TargetFrameRate;

        // Hyper-casual sessions have long gaps between taps; without this the
        // screen dims mid-round on the default system timeout.
        Screen.sleepTimeout = SleepTimeout.NeverSleep;
    }
}
