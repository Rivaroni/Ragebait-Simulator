using System.Collections;
using UnityEngine;

// Attach this to your dog GameObject (the one with the Animator).
// Drives the "isAttacking" / "isSuccessful" parameters so the dog lunges
// at random intervals and the player has to block in time.
//
// Owns timing and state only — the visual feel comes from the shared
// ScaleJuice component, same one the hand uses.
[RequireComponent(typeof(ScaleJuice))]
public class DogAttack : MonoBehaviour
{
    [Header("References")]
    public Animator animator; // the dog's Animator (isAttacking, isSuccessful)

    [Header("Attack Timing")]
    // Random delay between attacks. Tuned as a sweet spot for a hyper-casual
    // mobile game: fast enough to stay tense, slow enough to stay fair.
    public float minDelay = 1.2f;   // shortest gap before the next lunge
    public float maxDelay = 2.5f;   // longest gap before the next lunge

    [Header("Block Window")]
    // The player's reaction window, counted from the lunge frame (see
    // StartAttackWindow). Keep it short for a snappy, mobile-friendly feel.
    public float attackWindow = 0.6f;

    [Header("Audio")]
    [Tooltip("Defaults to the AudioSource on this GameObject.")]
    public AudioSource audioSource;
    // Pitch jitter, shared by every sound the dog makes, so repeated hits never
    // sound like the same copy-paste sample.
    public float minPitch = 0.9f;
    public float maxPitch = 1.15f;

    [Header("Bark (on block)")]
    [Tooltip("Clip name in AudioManager's SFX list.")]
    public string barkSfx = "AWURRR-badquality";
    [Tooltip("Fallback clip, played directly if there's no AudioManager in the scene.")]
    public AudioClip barkClip;
    [Range(0f, 1f)] public float barkVolume = 1f;
    [Tooltip("Bark the instant a block lands. Turn off to drive it from an " +
             "Animation Event on the bark animation instead (call PlayBark).")]
    public bool barkOnBlock = true;

    [Header("Eat (on steal)")]
    [Tooltip("Clip name in AudioManager's SFX list.")]
    public string eatSfx = "eating-treat";
    [Tooltip("Fallback clip, played directly if there's no AudioManager in the scene.")]
    public AudioClip eatClip;
    [Range(0f, 1f)] public float eatVolume = 1f;
    [Tooltip("Chomp the moment the steal resolves. Turn off to drive it from an " +
             "Animation Event on the eat animation instead (call PlayEat).")]
    public bool eatOnSteal = true;

    [Header("Juice")]
    [Tooltip("Defaults to the ScaleJuice on this GameObject.")]
    public ScaleJuice juice;
    // Lunge: a forward pop as the dog commits to the attack.
    public Vector3 lungeStrength = new Vector3(0.25f, 0.25f, 0f);
    public float lungeDuration = 0.25f;
    // Bark hop: the enraged little jump when the player swats the lunge away.
    // The view is top-down, so the jump is faked in scale — he swells toward
    // the camera and bounces on landing rather than sliding up the Y axis.
    [Tooltip("Peak size, as a multiple of the dog's resting scale.")]
    public Vector3 hopScale = new Vector3(1.22f, 1.22f, 1f);
    [Tooltip("Time to reach the peak — keep it snappy, this is the takeoff.")]
    public float hopRiseDuration = 0.09f;
    [Tooltip("Time to fall back and squash. Longer than the rise so it lands heavy.")]
    public float hopLandDuration = 0.24f;
    [Tooltip("Hop whenever the dog barks.")]
    public bool hopOnBark = true;

    // Raised when an attack resolves unblocked — the dog got the treat.
    public event System.Action OnTreatStolen;

    // Optional veto, supplied by whoever owns the treat (the hand). If it
    // returns true when the window closes, there was nothing on offer — the
    // treat was tucked inside a closed fist — so the lunge comes up empty
    // instead of counting as a steal.
    public System.Func<bool> IsTreatProtected;

    bool blockedThisAttack = false; // true if the player blocked the current lunge
    bool attackActive = false;      // an attack sequence is underway (lunge → resolve)
    bool windowActive = false;      // the block window is open (lunge frame → resolve)

    void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (juice == null) juice = GetComponent<ScaleJuice>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();
    }

    void Start()
    {
        StartCoroutine(AttackLoop());
    }

    // Main loop: wait a random beat, throw a lunge, wait for it to resolve, repeat.
    IEnumerator AttackLoop()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(minDelay, maxDelay));
            BeginAttack();
            // Don't schedule the next attack until this one fully resolves.
            yield return new WaitUntil(() => !attackActive);
        }
    }

    // Kick off the lunge animation. The reaction window does NOT start here —
    // it starts when the lunge frame calls StartAttackWindow (see below).
    void BeginAttack()
    {
        attackActive = true;
        windowActive = false;
        blockedThisAttack = false;

        animator.SetBool("isAttacking", true);
    }

    // === Call this from an Animation Event on the exact lunge frame. ===
    // It opens the block window and fires the lunge juice, so the moment the
    // dog visually commits is the moment the player can react to.
    public void StartAttackWindow()
    {
        if (!attackActive || windowActive) return; // ignore stray / double calls

        windowActive = true;

        // Juice: pop forward as the lunge commits, right on the lunge frame.
        if (juice != null) juice.Punch(lungeStrength, lungeDuration);

        StartCoroutine(WindowTimer());
    }

    // Counts the reaction window from the lunge frame, then resolves the attack.
    IEnumerator WindowTimer()
    {
        yield return new WaitForSeconds(attackWindow);
        Resolve();
    }

    // Close the window and report the outcome.
    void Resolve()
    {
        windowActive = false;

        // Nothing to steal if the treat is tucked away — a closed fist counts
        // as a save even though the player never blocked this particular lunge.
        bool guarded = IsTreatProtected != null && IsTreatProtected.Invoke();
        bool stolen = !blockedThisAttack && !guarded;

        animator.SetBool("isSuccessful", stolen);
        animator.SetBool("isAttacking", false);

        // Log the miss here, since it's only known once the window closes
        // without a block (SUCCESS is logged by the blocker in HandTap).
        if (stolen)
        {
            Debug.Log("MISS — dog got the treat!");
            if (eatOnSteal) PlayEat();
            OnTreatStolen?.Invoke();
        }
        else if (!blockedThisAttack)
        {
            Debug.Log("DENIED — the treat was hidden, so the lunge came up empty.");
        }

        attackActive = false;
    }

    // Call this from your block input (e.g. the player's tap/block script)
    // while the block window is open to defend against the current lunge.
    // Returns true if it actually blocked a live attack.
    public bool RegisterBlock()
    {
        if (windowActive && !blockedThisAttack)
        {
            blockedThisAttack = true;
            // The bark carries the reaction — sound and hop together.
            if (barkOnBlock) PlayBark();
            return true;
        }

        return false;
    }

    // The frustrated yelp when the player swats the lunge away, plus the
    // enraged little hop that sells it. Public so an Animation Event on the
    // bark animation can fire it on an exact frame — set barkOnBlock false if
    // you'd rather drive it that way. Sound and hop live together here so
    // either route gets both.
    public void PlayBark()
    {
        Play(barkSfx, barkClip, barkVolume);
        if (hopOnBark && juice != null)
            juice.Hop(hopScale, hopRiseDuration, hopLandDuration);
    }

    // The chomp when the dog actually makes off with the treat. Also public for
    // an Animation Event, paired with eatOnSteal.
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
