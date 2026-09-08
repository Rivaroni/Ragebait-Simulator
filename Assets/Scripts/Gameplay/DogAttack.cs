using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// How well a block landed. Ordered worst → best, so "did it actually block?"
// is just `result > BlockResult.None`.
public enum BlockResult
{
    Late = -1,    // the window had already closed — the dog gets the treat
    None = 0,     // nothing to block; the window was never open (tapped too early)
    Weak = 1,     // blocked, but flinched early in the window
    Perfect = 2   // blocked at the last moment, right as the dog committed
}

// One attack the dog knows how to throw.
//
// The only number that matters here is `attackWindow`, and it is MEASURED off
// the animation, not guessed:
//
//     attackWindow = (contact frame - lunge event frame) / clip frame rate
//
// i.e. how long it takes, in the clip, for the jaws to travel from the frame
// that fires StartAttackWindow to the frame they reach the treat. Get that
// right and the window closes at the exact moment the dog visually arrives,
// which is the only setting that doesn't feel like a lie to the player.
//
// Everything else about difficulty — how precise you must be, how the window
// shrinks over a run — is global and lives on DogAttack. This is deliberately
// the ONLY per-attack timing value, so adding attack #7 is a measurement and
// a list entry, never a tuning pass.
[System.Serializable]
public class AttackDef
{
    [Tooltip("Label only — shows up in the console log so you can tell which " +
             "attack you just ate.")]
    public string name = "Direct Lunge";

    [Tooltip("Written to the Animator's attackId int so the state machine can " +
             "branch to this attack's clip. Leave every attack at 0 until you " +
             "actually have more than one animation.")]
    public int attackId = 0;

    [Tooltip("Seconds from the lunge Animation Event to the frame the jaws " +
             "reach the treat. MEASURE this off the clip — don't guess it. " +
             "Short = a snap attack you must react to instantly. Long = a slow " +
             "bait that punishes impatience, because Perfect still sits at the " +
             "very end.")]
    public float attackWindow = 0.22f;

    [Tooltip("Relative odds of this attack being picked. 0 disables it without " +
             "deleting the entry — handy for testing one attack in isolation.")]
    [Min(0f)] public float weight = 1f;
}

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
    [Tooltip("The gap shrinks with difficulty too, but never below this.")]
    public float minGapFloor = 0.45f;

    [Tooltip("Safety net: if a clip's lunge Animation Event never fires, give up " +
             "after this long and resolve anyway, so one bad clip can't freeze " +
             "the attack loop for the whole run. Should comfortably exceed the " +
             "longest wind-up you author.")]
    public float attackTimeout = 3f;

    [Header("Attacks")]
    [Tooltip("Every attack the dog can throw. One measured window each — see " +
             "AttackDef. Adding an attack is a new entry plus an Animator " +
             "transition on attackId; no code changes.")]
    public List<AttackDef> attacks = new List<AttackDef>
    {
        new AttackDef { name = "Direct Lunge", attackId = 0, attackWindow = 0.22f, weight = 1f }
    };

    [Tooltip("Never throw the same attack twice in a row (when more than one " +
             "is available). Keeps the player reading instead of coasting.")]
    public bool avoidImmediateRepeat = true;

    [Header("Block Window")]
    // Perfect lives at the TAIL of the window — the tense last moment before the
    // dog's jaws close. Holding your nerve is what's rewarded; a panicked early
    // swat still saves the treat, but only scores Weak.
    //
    //   lunge frame                                        window closes
    //        |--------------- Weak ---------------|- Perfect -|
    //        0                        CurrentWindow - perfectWindow
    //
    // This is GLOBAL on purpose. The reaction budget varies per attack; the
    // precision demanded never does. One band everywhere means the player
    // learns a single feel for "the moment", and the fairness floor below only
    // has to be defended in one place instead of on every new attack.
    //
    // Sizing rule: keep Perfect at least ~5 frames wide on the slowest hardware
    // you support. At the 60fps AppBootstrap locks us to, a frame is 16.7ms, so
    // 5 frames is 0.083s. Any narrower and the band stops being a skill test —
    // touch latency alone varies 40-120ms between handsets, and a band thinner
    // than that variance is decided by the player's phone, not their timing.
    [Tooltip("Seconds at the END of the block window that count as a Perfect block. " +
             "The rest of the window is a Weak block. Global — same for every " +
             "attack, at every difficulty. 0.0833 = 5 frames at 60fps.")]
    public float perfectWindow = 0.0833f;

    [Header("Difficulty")]
    [Tooltip("Shrink windows automatically as the player survives attacks. " +
             "Turn off to drive WindowScale yourself from a score system.")]
    public bool autoRamp = true;

    [Tooltip("How much of the window is shaved per attack survived. " +
             "0.01 = 1% per attack, so ~55 attacks to reach a 0.45 floor.")]
    public float rampPerAttack = 0.01f;

    [Tooltip("Windows never shrink past this fraction of their measured length, " +
             "no matter how long the run goes.")]
    [Range(0.1f, 1f)] public float minWindowScale = 0.45f;

    // The hard fairness floor, and the reason difficulty can't run away.
    //
    // A window is Perfect at the tail plus whatever's left over for reacting. If
    // scaling ever pushed the total below perfectWindow + this, the player would
    // have less time to SEE the attack than to time it, and the grade would stop
    // being about skill. Windows clamp here and stop.
    //
    // Past this point, difficulty has to come from somewhere else — shorter gaps
    // between attacks, and a wider pool of attacks to recognise. Which is the
    // design doc's rule anyway: compress time, never shrink the read.
    [Tooltip("Minimum reaction time left over after the Perfect band. The window " +
             "can never clamp below perfectWindow + this value.")]
    public float reactionFloor = 0.10f;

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
    bool lateThisAttack = false;    // the player did tap, but after the window shut
    bool attackActive = false;      // an attack sequence is underway (lunge → resolve)
    bool windowActive = false;      // the block window is open (lunge frame → resolve)

    // The lunge frame, on TapInput's real-time clock. Real time rather than
    // Time.time so a hitstop or slow-mo effect can't quietly stretch the window,
    // and the same clock taps are stamped with so the subtraction is meaningful.
    double windowOpenTime = 0d;

    int lastAttackIndex = -1;   // for avoidImmediateRepeat
    bool hasAttackIdParam;      // does the Animator actually declare attackId?

    // How the current (or most recent) lunge was blocked. Handy for scoring and
    // combo systems that run after Resolve().
    public BlockResult LastBlockResult { get; private set; } = BlockResult.None;

    // How long after the lunge frame the last block landed, in seconds. Log this
    // on a real handset to see where players actually tap before retuning the
    // windows — editor numbers are not representative.
    public float LastBlockElapsed { get; private set; } = 0f;

    // Which attack is in flight (or was, most recently).
    public AttackDef CurrentAttack { get; private set; }

    // The window actually in force for the current attack, after difficulty
    // scaling and the fairness clamp. THIS is what timing is judged against —
    // never the raw measured value on the AttackDef.
    public float CurrentWindow { get; private set; } = 0.22f;

    // How many attacks the player has faced this run. Drives the auto ramp.
    public int AttacksThrown { get; private set; } = 0;

    // Difficulty, as a single number: 1 = windows at their measured length,
    // 0.5 = half as long. Set this from a score system with autoRamp off.
    public float WindowScale { get; set; } = 1f;

    // The shortest a window is ever allowed to get. See reactionFloor.
    public float MinWindow => perfectWindow + Mathf.Max(0f, reactionFloor);

    // How far into the difficulty curve this run is: 0 on the first attack,
    // 1 once windows have compressed as far as minWindowScale allows.
    //
    // Exposed so other systems can get harsher in step with the dog without
    // each of them inventing its own idea of "how far in are we". The stun
    // punish in HandTap rides on this.
    public float DifficultyT
    {
        get
        {
            float span = 1f - minWindowScale;
            if (span <= 0.0001f) return 0f;
            return Mathf.Clamp01((1f - Mathf.Clamp(WindowScale, minWindowScale, 1f)) / span);
        }
    }

    // Where Perfect starts, in seconds after the lunge frame. Clamped so a
    // perfectWindow larger than the window makes the whole window Perfect
    // rather than going negative and breaking the comparison.
    public float PerfectThreshold => CurrentWindow - Mathf.Clamp(perfectWindow, 0f, CurrentWindow);

    void Awake()
    {
        if (animator == null) animator = GetComponent<Animator>();
        if (juice == null) juice = GetComponent<ScaleJuice>();
        if (audioSource == null) audioSource = GetComponent<AudioSource>();

        // Only touch attackId if the Animator declares it — setting a parameter
        // that doesn't exist logs a warning every single attack.
        if (animator != null)
        {
            foreach (var p in animator.parameters)
            {
                if (p.type == AnimatorControllerParameterType.Int && p.name == "attackId")
                {
                    hasAttackIdParam = true;
                    break;
                }
            }
        }
    }

    void Start()
    {
        StartCoroutine(AttackLoop());
    }

#if UNITY_EDITOR
    // Catches the two ways a measured window can be quietly wrong, at edit time,
    // instead of as a "this attack feels cheap and I don't know why" playtest note.
    void OnValidate()
    {
        if (attacks == null) return;

        foreach (var a in attacks)
        {
            if (a == null) continue;

            if (a.attackWindow <= perfectWindow)
            {
                Debug.LogWarning(
                    $"[DogAttack] '{a.name}' has a {a.attackWindow * 1000f:F0}ms window but " +
                    $"Perfect is {perfectWindow * 1000f:F0}ms — the whole window is Perfect, " +
                    "so this attack can never score Weak.", this);
            }
            else if (a.attackWindow < MinWindow)
            {
                Debug.LogWarning(
                    $"[DogAttack] '{a.name}' is {a.attackWindow * 1000f:F0}ms, already under the " +
                    $"{MinWindow * 1000f:F0}ms fairness floor — it will never get harder as " +
                    "difficulty ramps. Either that's intentional (your fastest attack) or the " +
                    "measurement is off.", this);
            }
        }
    }
#endif

    // Main loop: wait a random beat, throw a lunge, wait for it to resolve, repeat.
    IEnumerator AttackLoop()
    {
        while (true)
        {
            // The gap tightens with difficulty on the same scale the windows do,
            // so a harder run is genuinely relentless and not just twitchier.
            float gap = Random.Range(minDelay, maxDelay) * CurrentScale();
            yield return new WaitForSeconds(Mathf.Max(gap, minGapFloor));

            BeginAttack();

            // Don't schedule the next attack until this one fully resolves —
            // but don't trust it to, either. attackActive is only cleared by
            // Resolve(), and Resolve() only runs if the clip's Animation Event
            // fires StartAttackWindow. A missing or misnamed event on ONE clip
            // would otherwise hang this loop forever and the dog would simply
            // stop attacking for the rest of the run, silently. That's the kind
            // of bug you ship. Bail out loudly instead.
            double bail = TapInput.Now + attackTimeout;
            while (attackActive && TapInput.Now < bail) yield return null;

            if (attackActive)
            {
                Debug.LogError(
                    $"[DogAttack] '{AttackLabel()}' never fired StartAttackWindow within " +
                    $"{attackTimeout}s. Its clip is missing the lunge Animation Event " +
                    "(or the event's function name is wrong). Forcing a resolve.", this);
                Resolve();
            }
        }
    }

    // Difficulty as one number. Auto-ramps off attacks survived unless you've
    // taken the wheel by turning autoRamp off and driving WindowScale yourself.
    float CurrentScale()
    {
        if (autoRamp)
            WindowScale = Mathf.Max(1f - AttacksThrown * rampPerAttack, minWindowScale);

        return Mathf.Clamp(WindowScale, minWindowScale, 1f);
    }

    // Weighted pick from the attack list, optionally refusing to repeat itself.
    AttackDef PickAttack()
    {
        if (attacks == null || attacks.Count == 0) return null;
        if (attacks.Count == 1) return attacks[0];

        float total = 0f;
        for (int i = 0; i < attacks.Count; i++)
        {
            if (avoidImmediateRepeat && i == lastAttackIndex) continue;
            total += Mathf.Max(0f, attacks[i].weight);
        }

        // Everything else is weightless (or the only other option was the repeat)
        // — fall back to allowing the repeat rather than throwing nothing.
        if (total <= 0f) return attacks[Mathf.Clamp(lastAttackIndex, 0, attacks.Count - 1)];

        float roll = Random.value * total;
        for (int i = 0; i < attacks.Count; i++)
        {
            if (avoidImmediateRepeat && i == lastAttackIndex) continue;

            // Random.value can return exactly 0, which would otherwise select a
            // weight-0 attack you'd deliberately disabled.
            if (attacks[i].weight <= 0f) continue;

            roll -= attacks[i].weight;
            if (roll > 0f) continue;

            lastAttackIndex = i;
            return attacks[i];
        }

        return attacks[attacks.Count - 1];
    }

    // Kick off the lunge animation. The reaction window does NOT start here —
    // it starts when the lunge frame calls StartAttackWindow (see below).
    void BeginAttack()
    {
        CurrentAttack = PickAttack();
        if (CurrentAttack == null)
        {
            Debug.LogWarning("DogAttack has no attacks configured — nothing to throw.");
            return;
        }

        attackActive = true;
        windowActive = false;
        blockedThisAttack = false;
        lateThisAttack = false;
        LastBlockResult = BlockResult.None;

        // Difficulty, applied. The window shrinks but clamps at the fairness
        // floor, so past a certain point it simply stops getting tighter.
        // Scale is read BEFORE the counter ticks, so the very first attack of a
        // run lands at a clean 1.0 rather than already slightly compressed.
        float raw = Mathf.Max(0.01f, CurrentAttack.attackWindow);
        CurrentWindow = Mathf.Max(raw * CurrentScale(), MinWindow);
        AttacksThrown++;

        // ...and the animation is sped up by exactly the ratio the window was
        // compressed by. This is the whole trick: derive playback speed from the
        // window rather than scaling both independently, and the jaws are
        // guaranteed to arrive on the frame the window shuts, at every
        // difficulty, forever. Scale them separately and they drift apart —
        // the window closes with the dog still visibly mid-air, which reads as
        // the game cheating.
        if (animator != null)
        {
            // Deliberately NOT clamped to a minimum of 1. If an attack's measured
            // window is already under the fairness floor, CurrentWindow gets
            // clamped UP — and the animation has to slow down to match, or the
            // dog would arrive before the window shut. The invariant holds in
            // both directions or it isn't an invariant.
            animator.speed = raw / CurrentWindow;
            if (hasAttackIdParam) animator.SetInteger("attackId", CurrentAttack.attackId);
            animator.SetBool("isAttacking", true);
        }
    }

    // === Call this from an Animation Event on the exact lunge frame. ===
    // It opens the block window and fires the lunge juice, so the moment the
    // dog visually commits is the moment the player can react to.
    public void StartAttackWindow()
    {
        if (!attackActive || windowActive) return; // ignore stray / double calls

        windowActive = true;
        windowOpenTime = TapInput.Now; // start the clock Perfect/Weak is measured against

        // Juice: pop forward as the lunge commits, right on the lunge frame.
        if (juice != null) juice.Punch(lungeStrength, lungeDuration);

        Debug.Log($"LUNGE — {AttackLabel()}: window {CurrentWindow * 1000f:F0}ms, " +
                  $"Perfect from {PerfectThreshold * 1000f:F0}ms " +
                  $"(scale {CurrentScale():F2}, attack #{AttacksThrown})");

        StartCoroutine(WindowTimer());
    }

    // Name of the attack in flight, for logs.
    string AttackLabel()
    {
        return CurrentAttack != null ? CurrentAttack.name : "?";
    }

    // Counts the reaction window from the lunge frame, then resolves the attack.
    //
    // Deliberately not WaitForSeconds: that accumulates scaled deltaTime, so a
    // hitstop would pause the window mid-lunge, and it measures on a different
    // clock than the one taps are stamped with. Polling an absolute real-time
    // deadline keeps both ends of the subtraction honest.
    IEnumerator WindowTimer()
    {
        double deadline = windowOpenTime + CurrentWindow;
        while (TapInput.Now < deadline) yield return null;
        Resolve();
    }

    // Close the window and report the outcome.
    //
    // Idempotent: the watchdog in AttackLoop and the WindowTimer can both reach
    // for this, and resolving an attack twice would double-fire OnTreatStolen.
    void Resolve()
    {
        if (!attackActive) return;

        windowActive = false;

        // Hand the Animator back to normal speed — the compression was for the
        // lunge only. Idle, bark and eat should play at their authored pace.
        if (animator != null) animator.speed = 1f;

        // Nothing to steal if the treat is tucked away — a closed fist counts
        // as a save even though the player never blocked this particular lunge.
        //
        // ...unless the fist only shut because of a tap that missed the window.
        // That fist closed too late to have protected anything, so it doesn't
        // get to claim the save.
        bool guarded = !lateThisAttack && IsTreatProtected != null && IsTreatProtected.Invoke();
        bool stolen = !blockedThisAttack && !guarded;

        if (animator != null)
        {
            animator.SetBool("isSuccessful", stolen);
            animator.SetBool("isAttacking", false);
        }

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
    //
    // Returns how good the block was:
    //   Late    - the window had already shut; the dog takes the treat
    //   None    - the window was never open, so nothing was blocked (too early)
    //   Weak    - blocked, but early in the window
    //   Perfect - blocked inside the last perfectWindow seconds
    //
    // Both Weak and Perfect save the treat; only the feedback differs. Callers
    // that just want "did it block?" must test `result > BlockResult.None` —
    // NOT `!= None`, which would count Late as a save.
    public BlockResult RegisterBlock()
    {
        return RegisterBlock(TapInput.Now);
    }

    // Same, but judged against when the tap ACTUALLY happened rather than when
    // the frame noticed it. Pass the timestamp from
    // TapInput.WasTappedThisFrame(out double) — on touch that's the OS event
    // time, which removes up to a frame of jitter from the verdict and stops
    // the same tap scoring differently on a 60Hz and a 120Hz handset.
    public BlockResult RegisterBlock(double tapTime)
    {
        if (!windowActive || blockedThisAttack) return BlockResult.None;

        // A tap can't predate the lunge it's blocking. Clamping guards against a
        // stale or bogus driver timestamp handing out a free Weak at elapsed 0.
        double stamped = tapTime > windowOpenTime ? tapTime : windowOpenTime;
        float elapsed = (float)(stamped - windowOpenTime);

        // The window is closed by TIME, not by whichever frame happens to run
        // the resolve coroutine. Without this, a hitched frame that overruns the
        // deadline would still accept a block — so a player on a stuttering
        // phone gets a longer window than one on a smooth phone.
        if (elapsed > CurrentWindow)
        {
            // Mark it, don't just reject it. The hand shuts its fist the instant
            // it taps, and a shut fist normally vetoes the steal (there's nothing
            // on offer to grab) — so silently returning None here would let a
            // late tap rescue the treat anyway, handing back exactly the
            // frame-rate advantage this bound exists to take away. Resolve()
            // reads this flag and ignores the veto.
            lateThisAttack = true;
            LastBlockElapsed = elapsed;
            LastBlockResult = BlockResult.Late;
            Debug.Log($"TOO LATE — tap landed {elapsed * 1000f:F0}ms in, " +
                      $"{AttackLabel()} window was {CurrentWindow * 1000f:F0}ms.");
            return BlockResult.Late;
        }

        blockedThisAttack = true;
        LastBlockElapsed = elapsed;
        LastBlockResult = elapsed >= PerfectThreshold ? BlockResult.Perfect : BlockResult.Weak;

        // The bark carries the reaction — sound and hop together.
        if (barkOnBlock) PlayBark();

        return LastBlockResult;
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
