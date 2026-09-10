using UnityEngine;
using MoreMountains.Feedbacks;

// One shake, described as data.
//
// Feel's MMF_CameraShake is authored in the inspector, which means one player is
// one shake — and this game needs several that differ in kind, not just in
// volume. A Perfect block is a hard fast snap; a Weak block is a soft bump; the
// dog taking the treat is a slow sickening roll. Scaling a single authored shake
// by an intensity multiplier can only ever give you the same shake louder or
// quieter, and "louder" is not what makes a Perfect feel earned.
//
// So the shake is a value the caller owns, and ScreenShake is the thing that
// plays it. A system that fires a shake keeps its own profiles next to its own
// tuning — the dog's shakes live on DogFeedback, the hand's on HandTap — for the
// same reason their scale numbers already do: they're that system's feel.
[System.Serializable]
public class ShakeProfile
{
    [Tooltip("How long the shake runs, in seconds. Short reads as an impact, " +
             "long reads as a rumble. Past ~0.5s on a hit it stops feeling like " +
             "a consequence of the hit and starts feeling like a broken camera.")]
    [Min(0f)] public float duration = 0.2f;

    [Tooltip("How far the camera is thrown, in WORLD UNITS — so what counts as " +
             "big depends on your orthographic size, not on any 0-1 scale. This " +
             "is the master intensity knob; zero it to switch this shake off.")]
    [Min(0f)] public float amplitude = 0.3f;

    [Tooltip("How fast it rattles, in Hz. High reads as sharp and electric, low " +
             "reads as heavy and structural. A big amplitude at a low frequency " +
             "is a shockwave; the same amplitude high is a buzz.")]
    [Min(0f)] public float frequency = 45f;

    [Tooltip("Per-axis SHAPE, as a multiple of Amplitude. Leave at (0,0,0) for an " +
             "even shake in every direction.\n\n" +
             "Set it to bias the motion: (1, 0.25, 0) is a mostly-horizontal " +
             "wobble, (0.2, 1, 0) is a vertical punch. The camera is orthographic, " +
             "so Z does nothing visible — leave it at 0.")]
    public Vector3 axisBias = Vector3.zero;

    public ShakeProfile() { }

    public ShakeProfile(float duration, float amplitude, float frequency)
    {
        this.duration = duration;
        this.amplitude = amplitude;
        this.frequency = frequency;
    }

    public ShakeProfile(float duration, float amplitude, float frequency, Vector3 axisBias)
        : this(duration, amplitude, frequency)
    {
        this.axisBias = axisBias;
    }

    // Nothing to see. Zeroing either field is how a shake is turned off, so this
    // is checked before anything is broadcast rather than letting a 0-amplitude
    // event go out and make the shaker do nothing loudly.
    public bool IsSilent => amplitude <= 0f || duration <= 0f;
}

// The single door every camera shake in the game goes through.
//
// Put this on the GameObject that already carries your MMF_Player with a Camera
// Shake feedback on it (the "CameraShakeFeedback" object) — it finds the player
// and the feedback itself. The MMCameraShaker on the camera rig is untouched and
// still does the actual shaking; nothing about that setup changes.
//
// Why route through the MMF_Player at all, when this could raise the shake event
// directly? Because the player is where the rest of the impact will eventually
// live. The day a Perfect block also wants a screen flash, a haptic buzz and a
// frame of hitstop, those get dropped onto that one player and every shake this
// script fires picks them up for free. Bypassing it would mean coming back here
// to add them by hand.
//
// The profile is written onto the feedback immediately before playing, so the
// values in the Feel inspector are only ever a starting point — whatever is
// showing there will be overwritten the first time anything shakes. Tune the
// shakes on DogFeedback and HandTap, not on the feedback.
[DisallowMultipleComponent]
public class ScreenShake : MonoBehaviour
{
    // Callers reach this statically. There is one camera, so there is one of
    // these, and threading a reference through every script that wants to shake
    // buys nothing but four more fields to forget to assign.
    //
    // Deliberately NOT DontDestroyOnLoad, unlike AudioManager: this one owns a
    // player pointed at THIS scene's camera rig, and carrying it into the menu
    // scene would leave a live shaker aimed at a camera that no longer exists.
    public static ScreenShake Instance { get; private set; }

    // Whether we've already complained that there's nothing to shake with.
    // Static so the complaint is once per RUN, not once per caller — otherwise
    // the dog and the hand would each get their own copy of the same warning.
    static bool warnedNoInstance;

    // Statics survive a domain reload that never happens. With Enter Play Mode
    // Options on (domain reload disabled), a stale Instance from the last run
    // would be a destroyed object that isn't null yet, and the warning above
    // would stay suppressed from a session you've since fixed. Both get wiped
    // before the scene loads — the same guard Feel puts on its own event structs.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Instance = null;
        warnedNoInstance = false;
    }

    [Header("References")]
    [Tooltip("The MMF_Player holding a Camera Shake feedback. Defaults to one on " +
             "this GameObject.")]
    public MMF_Player shakePlayer;

    [Header("Tuning")]
    [Tooltip("Multiplies every shake in the game. The knob to reach for when the " +
             "whole thing is a bit much (or not enough) — it keeps the balance " +
             "between the shakes and only changes how hard they all hit.\n\n" +
             "This is also the field an accessibility setting would drive: 0 " +
             "turns camera shake off entirely without disabling anything else.")]
    [Range(0f, 3f)] public float masterScale = 1f;

    [Header("Debug")]
    [Tooltip("Log every shake that goes out, with its numbers. Useful when a " +
             "shake isn't landing and you need to know whether it was never " +
             "fired or fired too small to see.")]
    public bool verboseLogging = false;

    // The feedback the profile is written onto, found once by TYPE rather than
    // by list index — so reordering the feedbacks on the player, or adding a
    // flash above the shake, can't quietly point this at the wrong one.
    MMF_CameraShake shakeFeedback;

    // The missing-setup warning is a once-per-run thing. A shake that can't play
    // is a scene wiring mistake, and a mistake that logs on every block buries
    // itself in its own output.
    bool warnedNoFeedback;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[ScreenShake] There's already a ScreenShake in the scene — " +
                             "the first one wins and this one will do nothing. There should " +
                             "be exactly one, on the object holding the camera shake " +
                             "MMF_Player.", this);
            enabled = false;
            return;
        }

        Instance = this;

        if (shakePlayer == null) shakePlayer = GetComponent<MMF_Player>();
        if (shakePlayer != null) shakeFeedback = shakePlayer.GetFeedbackOfType<MMF_CameraShake>();
    }

    // Clearing this matters more than it looks. Instance is static, so a
    // reference left behind survives the scene it belonged to — and Unity's
    // fake-null makes the leftover compare as null from managed code only
    // AFTER destruction has been processed, which is exactly the window a
    // scene load runs in.
    void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    // ---- The way in ----------------------------------------------------------

    // Fire a shake, if there's anything in the scene to fire it. Safe to call
    // from a scene with no ScreenShake at all (the menu) — it does nothing.
    //
    // Static because the alternative is a serialized reference on every caller,
    // and a caller that forgets to assign it fails silently at the worst
    // possible moment: the one frame of the game you were trying to make feel
    // good. One null check here covers everyone.
    public static void Play(ShakeProfile profile)
    {
        if (Instance != null)
        {
            Instance.Shake(profile);
            return;
        }

        // Nothing is listening. In the menu that's correct and expected; in the
        // game scene it means the component was never added, or its GameObject
        // is switched off — and the symptom of that is a game that simply feels
        // slightly worse, with nothing in the console to explain why. Which is
        // the hardest kind of bug to notice, so it says something.
        if (!warnedNoInstance)
        {
            warnedNoInstance = true;
            Debug.LogWarning("[ScreenShake] Something asked for a camera shake and there's no " +
                             "ScreenShake in the scene (or its GameObject is inactive). Every " +
                             "shake this run will be silently skipped. Add the component to the " +
                             "object holding your camera shake MMF_Player.");
        }
    }

    // Same, for a caller that already holds this component.
    public void Shake(ShakeProfile profile)
    {
        if (profile == null || profile.IsSilent) return;

        float amplitude = profile.amplitude * masterScale;
        if (amplitude <= 0f) return;   // masterScale 0 = shake disabled

        // The bias is a multiple of amplitude rather than a raw size, so
        // Amplitude stays the one number that means "how hard" and the bias only
        // ever describes the shape. Zero means "don't bias" — MMCameraShaker
        // reads per-axis amplitudes only when at least one of them is non-zero,
        // and falls back to an even shake otherwise.
        Vector3 axis = profile.axisBias * amplitude;

        if (verboseLogging)
            Debug.Log($"[ScreenShake] {profile.duration * 1000f:F0}ms, amp {amplitude:F2}, " +
                      $"{profile.frequency:F0}Hz" +
                      (axis == Vector3.zero ? "" : $", biased {profile.axisBias}"), this);

        if (shakeFeedback != null && shakePlayer != null)
        {
            // Written straight onto the serialized struct, which is a field
            // rather than a property, so this mutates in place. Play mode
            // changes to an MMF_Player are discarded on exit (KeepPlayModeChanges
            // is off), so scribbling on it here can't dirty the scene.
            shakeFeedback.CameraShakeProperties.Duration = profile.duration;
            shakeFeedback.CameraShakeProperties.Amplitude = amplitude;
            shakeFeedback.CameraShakeProperties.Frequency = profile.frequency;
            shakeFeedback.CameraShakeProperties.AmplitudeX = axis.x;
            shakeFeedback.CameraShakeProperties.AmplitudeY = axis.y;
            shakeFeedback.CameraShakeProperties.AmplitudeZ = axis.z;

            // The player has Can Play While Already Playing ticked, which is what
            // lets a second shake interrupt the first. It's worth keeping that
            // way: two blocks in quick succession should land as two hits, not as
            // one hit and one swallowed input.
            shakePlayer.PlayFeedbacks();
            return;
        }

        // No player wired, or no camera shake feedback on it. Talk to the shaker
        // directly rather than going quiet — a missing MMF_Player should cost
        // you the extra feedbacks you'd have stacked on it, not the shake itself.
        //
        // A null channel matches every listening shaker, which is the right
        // default when there's no feedback to read a channel off.
        if (!warnedNoFeedback)
        {
            warnedNoFeedback = true;
            Debug.LogWarning("[ScreenShake] No MMF_Player with a Camera Shake feedback found. " +
                             "Shaking the camera directly instead — this works, but any other " +
                             "feedbacks you meant to play alongside the shake won't fire. " +
                             "Assign Shake Player, or put this component on the object that " +
                             "has it.", this);
        }

        MMCameraShakeEvent.Trigger(profile.duration, amplitude, profile.frequency,
                                   axis.x, axis.y, axis.z,
                                   infinite: false, channelData: null, useUnscaledTime: false);
    }
}
