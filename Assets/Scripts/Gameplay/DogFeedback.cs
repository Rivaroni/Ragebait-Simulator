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

    // The player swatted the lunge away.
    public void OnBlocked()
    {
        if (barkOnBlock) PlayBark();
    }

    // The dog made off with the treat.
    public void OnStolen()
    {
        if (eatOnSteal) PlayEat();
    }

    // ---- Animation Event entry points ---------------------------------------
    //
    // Public and parameterless so a clip can fire them on an exact frame. Pair
    // with barkOnBlock / eatOnSteal switched off if you'd rather drive them that
    // way than have the events above do it.

    // The frustrated yelp, plus the hop that sells it. Both together, always.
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
