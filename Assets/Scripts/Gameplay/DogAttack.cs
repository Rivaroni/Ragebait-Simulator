using System.Collections.Generic;
using UnityEngine;

// The dog's brain: WHEN he attacks, WHICH attack, and HOW WELL you blocked it.
//
// Timing and judgment only. What the dog sounds and looks like belongs to
// DogFeedback; what an individual attack is worth belongs to AttackDef; the
// verdict type itself belongs to BlockResult. This script reports events and
// keeps the clock honest, and that's all.
//
// Runs as a plain Update state machine rather than coroutines. Not a
// micro-optimisation: every `new WaitForSeconds` is a heap allocation, and in a
// game judged in milliseconds a GC spike at the wrong moment eats a tap. The
// loop below allocates nothing after Awake.
//
// Runs AFTER HandTap (see the execution order attribute there). The window is
// closed by this script's Update; if that ran first, a tap whose OS timestamp
// landed inside the window would arrive one frame after the window had already
// been resolved as a steal — a perfect block turning into a loss because of
// script ordering. Reading input first and judging second is the only order
// that can't do that.
[DefaultExecutionOrder(0)]
[RequireComponent(typeof(DogFeedback))]
public class DogAttack : MonoBehaviour
{
    // Where the dog is in the attack cycle. One field replaces the coroutine
    // chain, so the whole loop is inspectable in the debugger at any instant.
    enum Phase
    {
        Idle,       // nothing throwable right now — retrying on a slow timer
        Waiting,    // attack is chosen, counting down the lead-in
        WindingUp,  // clip is playing, waiting for the lunge Animation Event
        Windowing   // block window is open
    }

    // How often Idle retries. Idle only happens when the attack list is empty or
    // entirely null, which is a setup mistake — but it must not be a one-way
    // door, or fixing the list at runtime wouldn't wake the dog back up.
    const float IdleRetryInterval = 1f;

    // How far before the lunge frame a tap may be stamped and still count. One
    // frame at 60fps — enough to absorb a tap and the Animation Event landing in
    // the same frame, far too small to be worth aiming for.
    const float PreLungeTolerance = 0.0167f;

    [Header("References")]
    public Animator animator; // the dog's Animator (isAttacking, isSuccessful)
    [Tooltip("Defaults to the DogFeedback on this GameObject.")]
    public DogFeedback feedback;

    [Header("Attack Timing (default gap)")]
    // The fallback pause between attacks, used by any attack that doesn't
    // specify its own lead-in. Tuned as a sweet spot for a hyper-casual mobile
    // game: fast enough to stay tense, slow enough to stay fair.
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

    [Tooltip("A frame longer than this means real time ran on without the game " +
             "— a backgrounded app, an alt-tab, a breakpoint. The attack in " +
             "flight is thrown away rather than resolved against a window the " +
             "player never saw. Comfortably longer than the worst legitimate " +
             "frame hitch.")]
    public float maxFrameGap = 0.5f;

    [Header("Debug")]
    [Tooltip("Log every lunge, block and steal. Off by default — these lines " +
             "build a string per attack, which is waste on a shipping build.")]
    public bool verboseLogging = false;

    // Raised when an attack resolves unblocked — the dog got the treat.
    public event System.Action OnTreatStolen;

    // Raised the instant a tap is JUDGED against an open window: Perfect, Weak,
    // or Late. This is the authoritative outcome feed — scoring and combo
    // subscribe here rather than to HandTap, which is presentation and reacts to
    // the same verdict for its own reasons.
    //
    // Deliberately NOT raised for BlockResult.None. A whiff means no window was
    // open, so there's no exchange to score; HandTap already punishes it with a
    // stun. Firing here would make "tapped at nothing" indistinguishable from
    // "tapped at something" to every listener.
    //
    // Late fires here AND is followed by OnTreatStolen from Resolve() a moment
    // later — the tap was judged, then the unblocked attack landed. Listeners
    // that end the run should do it on OnTreatStolen, not on Late, so a loss has
    // exactly one source whether the player tapped late or never tapped at all.
    public event System.Action<BlockResult> OnBlockResolved;

    // Raised when an attack resolves BLOCKED — the dog didn't get the treat,
    // isAttacking/isSuccessful both went back to false, and the Animator is on
    // its way to the idle state. This is the "stop howling" cue for anything
    // that started a reaction on OnBlockResolved and needs to know when the
    // dog is done being mid-attack, not just what the verdict was.
    //
    // Not raised on a steal — the dog plays the eat pose there, never idle, so
    // a listener still waiting on this would hold its reaction well past the
    // moment the run actually ended.
    public event System.Action OnAttackSettled;

    // Optional veto, supplied by whoever owns the treat (the hand). If it
    // returns true when the window closes, there was nothing on offer — the
    // treat was tucked inside a closed fist — so the lunge comes up empty
    // instead of counting as a steal.
    public System.Func<bool> IsTreatProtected;

    Phase phase = Phase.Idle;

    // One deadline field serves every phase, because only one phase runs at a
    // time. On TapInput's real-time clock throughout — see windowOpenTime.
    double deadline = 0d;

    // Last time Update ran, so a pause can be measured and forgiven.
    double lastTick = 0d;

    bool blockedThisAttack = false; // true if the player blocked the current lunge
    bool lateThisAttack = false;    // the player did tap, but after the window shut

    // The lunge frame, on TapInput's real-time clock. Real time rather than
    // Time.time so a hitstop or slow-mo effect can't quietly stretch the window,
    // and the same clock taps are stamped with so the subtraction is meaningful.
    double windowOpenTime = 0d;

    int lastAttackIndex = -1;   // for avoidImmediateRepeat
    bool hasAttackIdParam;      // does the Animator actually declare attackId?
    bool warnedNoAttacks;       // so the Idle retry doesn't spam the console
    bool wasPaused;             // already spent a frame at timeScale 0

    // How the current (or most recent) lunge was blocked. Handy for scoring and
    // combo systems that run after Resolve().
    public BlockResult LastBlockResult { get; private set; } = BlockResult.None;

    // How long after the lunge frame the last block landed, in seconds. Log this
    // on a real handset to see where players actually tap before retuning the
    // windows — editor numbers are not representative.
    public float LastBlockElapsed { get; private set; } = 0f;

    // Which attack is in flight (or was, most recently).
    public AttackDef CurrentAttack { get; private set; }

    // The attack that's been CHOSEN but hasn't fired yet, during the lead-in.
    // This is the hook for tells: the dog knows what he's about to do for the
    // whole gap before he does it, so a growl or an ear-twitch during Waiting
    // has something truthful to telegraph.
    public AttackDef PendingAttack { get; private set; }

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
        if (feedback == null) feedback = GetComponent<DogFeedback>();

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
        ScheduleNext();
    }

    // Every deadline here is a real-time absolute, so any span where Update
    // doesn't run — a disabled object, a scene load hitch — would otherwise show
    // up as one enormous `sinceLast` on the frame we come back. Re-stamping on
    // enable keeps that number honest.
    void OnEnable()
    {
        lastTick = TapInput.Now;
    }

    // Wind an in-flight attack down without a verdict: no steal, no block, no
    // event. Used when the attack became unfair through no fault of the player.
    //
    // AttacksThrown is deliberately left alone. It's a difficulty counter, not a
    // score — an attack that got thrown away still happened as far as pacing is
    // concerned, and rolling it back would let a player who backgrounds the app
    // repeatedly hold the ramp down.
    void AbortAttack()
    {
        if (animator != null)
        {
            animator.speed = 1f;
            animator.SetBool("isSuccessful", false);
            animator.SetBool("isAttacking", false);
        }

        blockedThisAttack = false;
        lateThisAttack = false;
        LastBlockElapsed = 0f;
        LastBlockResult = BlockResult.None;

        // A forced loss thrown away here didn't happen as far as the run is
        // concerned — no OnTreatStolen fired, so the game is still Playing.
        // Clear the flag rather than leave it stuck true, or the next whiff's
        // ForceSteal would see one "already in flight" and no-op forever.
        forcedLoss = false;

        ScheduleNext();
    }

#if UNITY_EDITOR
    // Catches the ways a measured window can be quietly wrong, at edit time,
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

            if (a.maxDelay > 0f && a.minDelay > a.maxDelay)
            {
                Debug.LogWarning(
                    $"[DogAttack] '{a.name}' has minDelay {a.minDelay}s above maxDelay " +
                    $"{a.maxDelay}s — the lead-in will always be maxDelay.", this);
            }
        }
    }
#endif

    // ---- The loop -----------------------------------------------------------

    void Update()
    {
        double now = TapInput.Now;
        double sinceLast = now - lastTick;
        lastTick = now;

        // Paused: push the deadline out by however long this frame took, so the
        // pause is invisible to the schedule.
        //
        // Note this tests for a HARD zero, not a slow clock. A hitstop or
        // slow-mo effect runs at a small non-zero timeScale and gets no
        // forgiveness at all — the window keeps closing in real time, which is
        // exactly the property that stops juice from buying the player extra
        // milliseconds. A true 0 is a pause menu, and pausing mid-window would
        // otherwise be an unblockable loss: the player's input is frozen while
        // their window runs out.
        if (Time.timeScale <= 0f)
        {
            // Skip the FIRST paused frame. Its `sinceLast` spans the last frame
            // the player actually played, so crediting it would hand back ~16ms
            // of window per pause — enough to matter against an 83ms Perfect
            // band, and enough to farm by tapping pause repeatedly.
            //
            // ...unless that first frame is enormous, which means it isn't a
            // played frame at all. GameManager pauses on OnApplicationPause, and
            // Unity gives no guarantee that Update runs again before the app
            // actually suspends — so the entire background span can arrive as
            // the first paused frame we ever see. Skipping it there would leave
            // every deadline minutes in the past, and unpausing would instantly
            // resolve a window the player never got to see. A gap this long
            // can't be manufactured on demand, so crediting it opens no exploit.
            if (wasPaused || sinceLast > maxFrameGap)
            {
                deadline += sinceLast;
                windowOpenTime += sinceLast;
            }

            wasPaused = true;
            return;
        }

        wasPaused = false;

        // Real time ran on without us: an OS suspend, an alt-tab, a breakpoint,
        // a long scene load. Every deadline is now far in the past, so carrying
        // on would resolve an attack the player never saw — they'd come back to
        // a treat already gone. Throw it away instead.
        //
        // This lives in Update rather than OnApplicationPause on purpose. Unity
        // gives no ordering guarantee between that callback and Update, so a
        // resume handled there could still lose the race and fire a steal first.
        // Checked here, the guard runs before anything reads a deadline, whatever
        // caused the gap.
        if (sinceLast > maxFrameGap)
        {
            if (phase != Phase.Idle) AbortAttack();
            return;
        }

        if (now < deadline) return;

        switch (phase)
        {
            case Phase.Idle:
                ScheduleNext();
                break;

            case Phase.Waiting:
                BeginAttack();
                break;

            case Phase.WindingUp:
                // The clip never called StartAttackWindow. A missing or misnamed
                // Animation Event on ONE clip would otherwise hang the loop
                // forever and the dog would simply stop attacking for the rest
                // of the run, silently. That's the kind of bug you ship.
                Debug.LogError(
                    $"[DogAttack] '{AttackLabel()}' never fired StartAttackWindow within " +
                    $"{attackTimeout}s. Its clip is missing the lunge Animation Event " +
                    "(or the event's function name is wrong). Forcing a resolve.", this);
                Resolve();
                break;

            case Phase.Windowing:
                Resolve();
                break;
        }
    }

    // Choose the next attack, then wait ITS lead-in.
    //
    // The order matters and is the whole reason lead-ins live on the AttackDef:
    // picking before the wait means the dog knows what's coming for the entire
    // gap, which is where a tell would go. Picking after would close that door
    // permanently.
    void ScheduleNext()
    {
        PendingAttack = PickAttack();
        if (PendingAttack == null)
        {
            // Once, not every retry — this is a setup mistake, and a console
            // filling up a line a second helps nobody find it.
            if (!warnedNoAttacks)
            {
                warnedNoAttacks = true;
                Debug.LogWarning("[DogAttack] No usable attacks — the list is empty, or every " +
                                 "entry is null or weighted 0. Retrying once a second.", this);
            }

            deadline = TapInput.Now + IdleRetryInterval;
            phase = Phase.Idle;
            return;
        }

        warnedNoAttacks = false;

        // Per-attack pacing when it's authored, the dog's default otherwise.
        float lo = PendingAttack.HasCustomDelay ? PendingAttack.minDelay : minDelay;
        float hi = PendingAttack.HasCustomDelay ? PendingAttack.maxDelay : maxDelay;

        // The gap tightens with difficulty on the same scale the windows do, so
        // a harder run is genuinely relentless and not just twitchier.
        float gap = Mathf.Max(Random.Range(lo, hi) * CurrentScale(), minGapFloor);

        deadline = TapInput.Now + gap;
        phase = Phase.Waiting;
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
        if (attacks.Count == 1) return FirstUsableFrom(0);

        float total = 0f;
        for (int i = 0; i < attacks.Count; i++)
        {
            if (avoidImmediateRepeat && i == lastAttackIndex) continue;
            if (attacks[i] == null) continue;
            total += Mathf.Max(0f, attacks[i].weight);
        }

        // Everything else is weightless (or the only other option was the repeat)
        // — fall back to allowing the repeat rather than throwing nothing.
        if (total <= 0f) return FirstUsableFrom(Mathf.Clamp(lastAttackIndex, 0, attacks.Count - 1));

        float roll = Random.value * total;
        for (int i = 0; i < attacks.Count; i++)
        {
            if (avoidImmediateRepeat && i == lastAttackIndex) continue;
            if (attacks[i] == null) continue;

            // Random.value can return exactly 0, which would otherwise select a
            // weight-0 attack you'd deliberately disabled.
            if (attacks[i].weight <= 0f) continue;

            roll -= attacks[i].weight;
            if (roll > 0f) continue;

            lastAttackIndex = i;
            return attacks[i];
        }

        return FirstUsableFrom(attacks.Count - 1);
    }

    // The fallbacks above hand back a list slot without having weighed it, so
    // they're the one place a null entry could slip through. Preferring the
    // asked-for index and only then scanning keeps their intent while making a
    // hole in the list a non-event instead of a dog that stops attacking.
    AttackDef FirstUsableFrom(int preferred)
    {
        if (attacks == null) return null;

        if (preferred >= 0 && preferred < attacks.Count &&
            attacks[preferred] != null && attacks[preferred].weight > 0f)
        {
            lastAttackIndex = preferred;
            return attacks[preferred];
        }

        // Weight 0 means "disabled without deleting it", and that has to hold
        // even down here — otherwise the one attack you switched off is the one
        // the fallback throws.
        for (int i = 0; i < attacks.Count; i++)
        {
            if (attacks[i] == null || attacks[i].weight <= 0f) continue;
            lastAttackIndex = i;
            return attacks[i];
        }

        return null;
    }

    // Kick off the lunge animation. The reaction window does NOT start here —
    // it starts when the lunge frame calls StartAttackWindow (see below).
    void BeginAttack()
    {
        CurrentAttack = PendingAttack;
        if (CurrentAttack == null)
        {
            // ScheduleNext already refuses to leave a null pending, so this is
            // unreachable — but going back through it rather than parking in
            // Idle means even an unreachable path recovers on its own.
            ScheduleNext();
            return;
        }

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

        deadline = TapInput.Now + attackTimeout;
        phase = Phase.WindingUp;
    }

    // === Call this from an Animation Event on the exact lunge frame. ===
    // It opens the block window and fires the lunge juice, so the moment the
    // dog visually commits is the moment the player can react to.
    public void StartAttackWindow()
    {
        if (phase != Phase.WindingUp) return; // ignore stray / double calls

        windowOpenTime = TapInput.Now; // start the clock Perfect/Weak is measured against
        deadline = windowOpenTime + CurrentWindow;
        phase = Phase.Windowing;

        if (feedback != null) feedback.OnLunge();

        if (verboseLogging)
            Debug.Log($"LUNGE — {AttackLabel()}: window {CurrentWindow * 1000f:F0}ms, " +
                      $"Perfect from {PerfectThreshold * 1000f:F0}ms " +
                      $"(scale {WindowScale:F2}, attack #{AttacksThrown})", this);
    }

    // Name of the attack in flight, for logs.
    string AttackLabel()
    {
        return CurrentAttack != null ? CurrentAttack.name : "?";
    }

    // Close the window, report the outcome, and line up the next attack.
    void Resolve()
    {
        // Hand the Animator back to normal speed — the compression was for the
        // lunge only. Idle, bark and eat should play at their authored pace.
        if (animator != null) animator.speed = 1f;

        // Nothing to steal if the treat is tucked away — a closed fist counts
        // as a save even though the player never blocked this particular lunge.
        //
        // ...unless the fist only shut because of a tap that missed the window.
        // That fist closed too late to have protected anything, so it doesn't
        // get to claim the save.
        //
        // forcedLoss overrides both: out of hearts already decided the run is
        // over, and it can't be un-decided by a lucky block on the attack this
        // happens to land during.
        bool guarded = !forcedLoss && !lateThisAttack && IsTreatProtected != null && IsTreatProtected.Invoke();
        bool stolen = forcedLoss || (!blockedThisAttack && !guarded);

        if (animator != null)
        {
            animator.SetBool("isSuccessful", stolen);
            animator.SetBool("isAttacking", false);
        }

        // The miss is only knowable once the window closes without a block —
        // the block itself is reported by HandTap.
        if (stolen)
        {
            if (verboseLogging) Debug.Log("MISS — dog got the treat!", this);
            if (feedback != null) feedback.OnStolen();
            OnTreatStolen?.Invoke();
        }
        else
        {
            if (!blockedThisAttack && verboseLogging)
                Debug.Log("DENIED — the treat was hidden, so the lunge came up empty.", this);

            OnAttackSettled?.Invoke();
        }

        ScheduleNext();
    }

    // True while a forced loss is in flight. Set by ForceSteal, read by
    // Resolve() — the attack has to actually play out (lunge, window, the
    // works) so the player sees a real bite, but whatever happens during it,
    // Resolve() steals the treat regardless. Out of hearts already decided
    // this; a lucky block on the lunge it happens to land during doesn't get
    // to undecide it.
    bool forcedLoss;

    // Used when lives run out from whiffing rather than from a lunge landing.
    // Doesn't snap straight to the eat pose — it plays a full attack (or lets
    // the one already in flight finish) so the kill reads the same as a real
    // steal, and OnTreatStolen (and the game-over beat behind it) only fires
    // once that animation resolves.
    public void ForceSteal()
    {
        if (forcedLoss) return; // one forced loss at a time

        forcedLoss = true;

        switch (phase)
        {
            case Phase.Idle:
            case Phase.Waiting:
                // Nothing lunging yet — start one now instead of waiting out
                // whatever's left of the lead-in.
                if (PendingAttack == null) PendingAttack = PickAttack();
                if (PendingAttack != null) BeginAttack();
                else Resolve(); // no attacks configured at all — bare steal
                break;

            case Phase.WindingUp:
            case Phase.Windowing:
                // Already mid-attack — let it play out; Resolve() steals it.
                break;
        }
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
        if (phase != Phase.Windowing || blockedThisAttack) return BlockResult.None;

        // A tap can't block a lunge that hadn't happened yet.
        //
        // The tolerance is for the honest case: a tap and the lunge frame
        // landing in the same frame, where the OS timestamp can sit a hair
        // before the event fired. Anything earlier than that genuinely predates
        // the attack and is a whiff — REJECTED, not clamped. Clamping it to
        // elapsed 0 would hand out a free Weak, which is exactly the exploit a
        // paused game creates: unpause, and a tap stamped during the pause would
        // otherwise save the treat for nothing.
        if (tapTime < windowOpenTime - PreLungeTolerance) return BlockResult.None;

        double stamped = tapTime > windowOpenTime ? tapTime : windowOpenTime;
        float elapsed = (float)(stamped - windowOpenTime);

        // The window is closed by TIME, not by whichever frame happens to notice
        // the deadline. Without this, a hitched frame that overruns the deadline
        // would still accept a block — so a player on a stuttering phone gets a
        // longer window than one on a smooth phone.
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

            if (verboseLogging)
                Debug.Log($"TOO LATE — tap landed {elapsed * 1000f:F0}ms in, " +
                          $"{AttackLabel()} window was {CurrentWindow * 1000f:F0}ms.", this);

            OnBlockResolved?.Invoke(BlockResult.Late);
            return BlockResult.Late;
        }

        blockedThisAttack = true;
        LastBlockElapsed = elapsed;
        LastBlockResult = elapsed >= PerfectThreshold ? BlockResult.Perfect : BlockResult.Weak;

        // The bark carries the reaction — sound, hop and camera shake together.
        // The grade goes with it: a Perfect and a Weak are the same event to
        // this script and very different events to the player, and the feedback
        // is the only thing that can express the difference.
        //
        // Fired AFTER LastBlockResult is assigned above, and passed by value
        // rather than read back, so a shake can never be graded against a
        // verdict that has already moved on.
        if (feedback != null) feedback.OnBlocked(LastBlockResult);

        // Last, after the verdict is fully recorded. Subscribers read
        // LastBlockElapsed and CurrentWindow off this object, so every field
        // they can reach has to be settled before they run.
        OnBlockResolved?.Invoke(LastBlockResult);

        return LastBlockResult;
    }

    // Wipe every trace of the previous run and stand the dog back up at attack
    // one. Called by GameManager on retry.
    //
    // The list is long on purpose: the fields below are the entire memory of
    // this component, and any one left behind leaks across the retry. The two
    // that actually bite are AttacksThrown (the auto-ramp counter — miss it and
    // run two opens at run one's difficulty compressed) and phase/deadline
    // (miss those and the new run inherits a half-resolved lunge).
    public void ResetForNewRun()
    {
        // An attack in flight has to be torn down, not just forgotten — the
        // Animator is mid-lunge with a compressed speed, and leaving it there
        // means the first attack of the new run plays at the old ramp's rate.
        if (animator != null)
        {
            animator.speed = 1f;
            animator.SetBool("isSuccessful", false);
            animator.SetBool("isAttacking", false);
        }

        blockedThisAttack = false;
        lateThisAttack = false;
        forcedLoss = false;
        LastBlockElapsed = 0f;
        LastBlockResult = BlockResult.None;

        CurrentAttack = null;
        PendingAttack = null;

        // Difficulty back to zero. WindowScale is reset too even though autoRamp
        // recomputes it every attack — with autoRamp OFF, GameManager owns this
        // value and nothing else would ever put it back.
        AttacksThrown = 0;
        WindowScale = 1f;

        // Let the first attack of the new run pick freely. Carrying this over
        // would silently ban one attack from opening the run.
        lastAttackIndex = -1;

        windowOpenTime = 0d;

        // Re-stamp before scheduling: the game-over screen may have sat there
        // for a minute, and that whole span would otherwise arrive as one huge
        // `sinceLast` on the next Update and trip the maxFrameGap abort.
        lastTick = TapInput.Now;
        wasPaused = false;

        // Sets phase and deadline together — the only correct way to leave this
        // method, since a phase without a matching deadline is the hang the
        // WindingUp timeout exists to catch.
        ScheduleNext();
    }
}
