using UnityEngine;

// Everything the dog SOUNDS and LOOKS like when something happens to him.
// No timing, no state, no idea what a block window is — DogAttack tells it that
// an event occurred and this decides how loud and how bouncy.
//
// Sound and juice live together on purpose. A bark isn't a clip, it's a clip
// AND the enraged little hop that sells it; splitting them would mean every
// caller had to remember to fire both, and one day someone wouldn't.
//
// Must live on the same GameObject as DogAttack and the Animator. Unity's
// Animation Events resolve by method name against every component on the
// animated GameObject, so keeping this here is what leaves the door open for a
// clip to fire PlayBark / PlayEat on an exact frame later. Today nothing does —
// audio is driven from barkOnBlock / eatOnSteal — but move this component off
// the dog and that option quietly disappears.
[RequireComponent(typeof(ScaleJuice))]
public class DogFeedback : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Defaults to the AudioSource on this GameObject.")]
    public AudioSource audioSource;
    [Tooltip("Defaults to the ScaleJuice on this GameObject.")]
    public ScaleJuice juice;

    [Header("Pitch")]
    // Shared by every sound the dog makes, so repeated hits never sound like the
    // same copy-paste sample. These defaults are the values that were tuned on
    // DogAttack before the split — kept identical so RequireComponent adding
    // this component to the dog reproduces the old mix exactly.
    public float minPitch = 0.95f;
    public float maxPitch = 1.05f;

    [Header("Bark (on block)")]
    [Tooltip("Clip name in AudioManager's SFX list.")]
    public string barkSfx = "AWURRR-badquality";
    [Tooltip("Fallback clip, played directly if there's no AudioManager in the scene.")]
    public AudioClip barkClip;
    [Range(0f, 1f)] public float barkVolume = 0.5f;
    [Tooltip("Bark the instant a block lands. Turn off to drive it from an " +
             "Animation Event on the bark animation instead (call PlayBark).")]
    public bool barkOnBlock = true;

    [Header("Eat (on steal)")]
    [Tooltip("Clip name in AudioManager's SFX list.")]
    public string eatSfx = "eating-treat";
    [Tooltip("Fallback clip, played directly if there's no AudioManager in the scene.")]
    public AudioClip eatClip;
    [Range(0f, 1f)] public float eatVolume = 0.5f;
    [Tooltip("Chomp the moment the steal resolves. Turn off to drive it from an " +
             "Animation Event on the eat animation instead (call PlayEat).")]
    public bool eatOnSteal = true;

    [Header("Lunge Juice")]
    // A forward pop as the dog commits to the attack.
    public Vector3 lungeStrength = new Vector3(0.25f, 0.25f, 0f);
    public float lungeDuration = 0.25f;

    [Header("Bark Hop")]
    // The enraged little jump when the player swats the lunge away. We're looking
    // at the dog head-on, so the jump is faked in scale — he swells toward the
    // camera and bounces on landing rather than sliding up the Y axis.
    [Tooltip("Peak size, as a multiple of the dog's resting scale.")]
    public Vector3 hopScale = new Vector3(1.22f, 1.22f, 1f);
    [Tooltip("Time to reach the peak — keep it snappy, this is the takeoff.")]
    public float hopRiseDuration = 0.09f;
    [Tooltip("Time to fall back and squash. Longer than the rise so it lands heavy.")]
    public float hopLandDuration = 0.24f;
    [Tooltip("Hop whenever the dog barks.")]
    public bool hopOnBark = true;

    [Header("Camera Shake")]
    // The grade is the shake. This is the loudest thing the game can say about
    // how well you just played, so the three shakes are built to be told apart
    // with your eyes shut — they differ in duration and frequency, not only in
    // size. Turning one of them into "the other one but bigger" is how a scoring
    // distinction stops being felt and starts merely being read off a popup.
    //
    // Played through ScreenShake, which needs to exist in the scene; without it
    // these do nothing and nothing breaks.
    //
    // Note there is deliberately NO shake for tapping at nothing from the dog's
    // side — as far as he's concerned no window was open, so nothing happened to
    // him. The hand owns that reaction, because the hand is what made the
    // mistake. See whiffShake on HandTap.

    [Tooltip("Blocked in the last moment of the window. A hard, fast, high-frequency " +
             "snap — this is the biggest hit in the normal run of play and it " +
             "should be the one the player chases.")]
    public ShakeProfile perfectShake = new ShakeProfile(0.22f, 0.55f, 65f);

    [Tooltip("Blocked, but early. Short and soft: enough that the block registers " +
             "in the body, nowhere near enough to be mistaken for a Perfect. " +
             "Keep this well under a third of the Perfect amplitude — if the two " +
             "are close, neither reads.")]
    public ShakeProfile weakShake = new ShakeProfile(0.12f, 0.09f, 40f);

    [Tooltip("The dog got the treat and the run is over. Long, heavy and slow — a " +
             "low frequency at a big amplitude reads as weight rather than as " +
             "impact, which is the difference between a punch and a collapse. " +
             "This one is allowed to overstay; the run has ended and there's " +
             "nothing left to obscure.")]
    public ShakeProfile stealShake = new ShakeProfile(0.5f, 0.65f, 22f);

    [Tooltip("Shake the instant a block is graded. Turn off to drive it from an " +
             "Animation Event instead (call PlayPerfectShake / PlayWeakShake).\n\n" +
             "On by default because a shake is a response to the INPUT, and the " +
             "player is still feeling their own tap for about a tenth of a second " +
             "after they make it. Land it in that window and the shake feels " +
             "caused by them; land it a few frames later, on an animation pose, " +
             "and it feels like something the game did on its own.")]
    public bool shakeOnBlock = true;

    [Tooltip("Shake when the dog makes off with the treat.")]
    public bool shakeOnSteal = true;

    void Awake()
    {
        if (juice == null) juice = GetComponent<ScaleJuice>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
    }

    // ---- Events DogAttack reports -------------------------------------------
    //
    // These say WHAT happened. Whether that produces a sound is this script's
    // business, which is why the barkOnBlock / eatOnSteal switches live here and
    // not on the thing doing the timing.

    // The lunge frame: the dog has visually committed.
    public void OnLunge()
    {
        if (juice != null) juice.Punch(lungeStrength, lungeDuration);
    }

    // The player swatted the lunge away, and HOW WELL they did it.
    //
    // The grade is passed in rather than read back off DogAttack because this
    // has to work from an Animation Event too, and an event fires a frame or
    // more after the judgment — by which point LastBlockResult may already
    // belong to the next exchange. A value handed over at the moment of
    // judgment can't go stale.
    public void OnBlocked(BlockResult result)
    {
        if (barkOnBlock) PlayBark();
        if (shakeOnBlock) ShakeFor(result);
    }

    // The dog made off with the treat.
    public void OnStolen()
    {
        if (eatOnSteal) PlayEat();
        if (shakeOnSteal) ScreenShake.Play(stealShake);
    }

    // Which shake a verdict earns.
    //
    // Weak is the fallback rather than Perfect on purpose: a new BlockResult
    // added later should default to the quiet, forgettable shake, not to the one
    // the whole scoring system is built around making special.
    void ShakeFor(BlockResult result)
    {
        ScreenShake.Play(result == BlockResult.Perfect ? perfectShake : weakShake);
    }

    // ---- Animation Event entry points ---------------------------------------
    //
    // Public and parameterless so a clip can fire them on an exact frame. Pair
    // with barkOnBlock / eatOnSteal switched off if you'd rather drive them that
    // way than have the events above do it.

    // The frustrated yelp, plus the hop that sells it. Both together, always.
    //
    // The camera shake used to live in here and no longer does. A bark is one
    // dog making a noise; a shake is the whole world reacting, and the two want
    // different timing — the bark can sit on whatever animation frame reads best,
    // while the shake has to land on the tap. Tying them together also meant the
    // shake couldn't know the grade, since this method is parameterless so that
    // an Animation Event can call it.
    public void PlayBark()
    {
        Play(barkSfx, barkClip, barkVolume);
        if (hopOnBark && juice != null)
            juice.Hop(hopScale, hopRiseDuration, hopLandDuration);
    }

    // The chomp when the dog actually gets the treat.
    public void PlayEat()
    {
        Play(eatSfx, eatClip, eatVolume);
    }

    // Shake entry points for Animation Events, for when you'd rather the jolt
    // landed on a pose than on the tap. Pair with shakeOnBlock / shakeOnSteal
    // switched off, or you'll get both.
    [ContextMenu("Test Perfect Shake")]
    public void PlayPerfectShake() => ScreenShake.Play(perfectShake);

    [ContextMenu("Test Weak Shake")]
    public void PlayWeakShake() => ScreenShake.Play(weakShake);

    [ContextMenu("Test Steal Shake")]
    public void PlayStealShake() => ScreenShake.Play(stealShake);

    // One place the dog's sounds go out, so every clip gets the same pitch
    // jitter. Prefers the AudioManager so volume/mixing stays centralised, and
    // falls back to the assigned clip so the dog still makes noise in a scene
    // that doesn't have one.
    void Play(string sfxName, AudioClip fallback, float volume)
    {
        if (audioSource == null) return;

        if (AudioManager.Instance != null && !string.IsNullOrEmpty(sfxName))
        {
            AudioManager.Instance.PlaySFXFromSourcePitch(
                sfxName, audioSource, volume, minPitch, maxPitch);
            return;
        }

        if (fallback != null)
        {
            audioSource.pitch = Random.Range(minPitch, maxPitch);
            audioSource.PlayOneShot(fallback, volume);
        }
    }
}
