using UnityEngine;

// The hand: reads a tap, closes the palm, asks DogAttack how well that blocked
// the lunge (Perfect / Weak / nothing at all), and fires the matching feedback.
//
// All the *feel* lives in reusable components on the same GameObject:
//   SpriteFlasher  - the white block flash
//   ScaleJuice     - the squash / pop / spring-back
//   PopupSpawner   - the floating text
//   TapInput       - mouse + touch detection (static)
//
// So adding a new reaction is: add an Outcome field, call React() with it.
//
// Runs BEFORE DogAttack. The dog closes its block window in its own Update; if
// it ran first, a tap made inside the window but read on the frame the deadline
// elapsed would be judged against an attack already resolved as a steal. Input
// is read first and judged second so ordering can never turn a block into a loss.
[DefaultExecutionOrder(-100)]
[RequireComponent(typeof(ScaleJuice))]
public class HandTap : MonoBehaviour
{
    // One reaction the hand can have: what it says, in what colour, and whether
    // the hand flashes. Add new ones without touching any feedback code.
    [System.Serializable]
    public class Outcome
    {
        public string text = "";
        public Color color = Color.white;
        [Tooltip("Flash the hand when this outcome fires.")]
        public bool flash = false;
    }

    [Header("Hand Sprites")]
    public Sprite openHand;
    public Sprite closedHand;

    [Header("References")]
    public SpriteRenderer handRenderer;  // the hand's SpriteRenderer
    public GameObject treat;             // the treat to hide while grabbing
    [Tooltip("Optional. Add PopVisibility to the treat for a juicy hide/show; " +
             "without it the treat just SetActive's like before.")]
    public PopVisibility treatPop;
    public DogAttack dog;                // the dog we're blocking

    [Header("Feedback Components")]
    [Tooltip("All of these default to components on this GameObject.")]
    public SpriteFlasher flasher;
    public ScaleJuice juice;
    public PopupSpawner popups;

    [Header("Timing")]
    public float reopenDelay = 0.45f;    // seconds the palm stays closed

    [Header("Whiff Punish (stun)")]
    // Tapping with no lunge to block doesn't just score nothing — it takes you
    // out of the fight for a moment. This is the anti-mash rule, and it's the
    // reason the game can't be beaten by tapping continuously.
    //
    // The important detail is that the hand snaps back OPEN almost immediately
    // and stays open. A closed fist hides the treat, so punishing a whiff by
    // keeping the fist shut would accidentally protect the player — the exact
    // opposite of a punish. Instead the hand flails open, the treat sits fully
    // exposed, and input is dead. If a lunge lands during that, it's a clean
    // loss and the player can see exactly why.
    [Tooltip("Seconds before the whiffed hand flails back open. Keep it tiny — " +
             "just long enough for the clench to read.")]
    public float whiffReopenDelay = 0.08f;

    // The stun grows with the dog's difficulty, which is what turns a single
    // mistake from survivable into fatal as the run goes on.
    //
    // Early, the gap between attacks is 1.2-2.5s, so a 0.9s stun usually wears
    // off before the next lunge — but only just. You flinch, you probably get
    // away with it, and you feel how close that was.
    // Late, the gaps compress toward minGapFloor while the stun stretches past
    // 1.4s, so it spans more than one attack and a whiff is effectively a loss.
    // Same mistake, different sentence, and the player feels the noose tighten
    // without any new rule to learn.
    [Tooltip("Stun length on the first attack of a run. Should be shorter than " +
             "the minimum gap between attacks so early mistakes are survivable.")]
    public float stunAtEasiest = 0.9f;

    [Tooltip("Stun length once difficulty is maxed. Should exceed the gap " +
             "between attacks so a late whiff usually costs the treat.")]
    public float stunAtHardest = 1.5f;

    [Tooltip("A frame longer than this means real time ran on without the game " +
             "— a backgrounded app, an alt-tab, a breakpoint. The hand resets " +
             "instead of resuming into a stun the player never served. Keep in " +
             "step with the same field on DogAttack.")]
    public float maxFrameGap = 0.5f;

    [Tooltip("Throw away taps that landed on a UI element, so pressing Pause " +
             "doesn't also close the hand.\n\n" +
             "This raycasts the Canvas, which means ANY graphic with Raycast " +
             "Target ticked eats the tap — including score text and decoration. " +
             "Turn Raycast Target off on everything that isn't a button, or " +
             "you'll get invisible dead zones over your HUD.")]
    public bool ignoreTapsOverUI = true;

    [Header("Debug (temporary)")]
    [Tooltip("TESTING ONLY: draws the remaining stun time under the hand so you " +
             "can feel out the numbers. Editor and development builds only.")]
    public bool showStunTimer = true;

    [Tooltip("Log every block, whiff and steal. Off by default — these lines " +
             "build a string per tap, which is waste on a shipping build.")]
    public bool verboseLogging = false;

    [Header("Treat Steal")]
    [Tooltip("What the treat gets yanked toward. Defaults to the dog.")]
    public Transform stealTarget;
    [Tooltip("Ignore taps from the moment the dog takes the treat until the retry.")]
    public bool lockInputWhileStolen = true;

    [Header("Outcomes")]
    // Blocked in the last moment of the window — the nerve-holding read.
    public Outcome perfectOutcome = new Outcome
    {
        text = "PERFECT!",
        color = new Color32(0xFF, 0xC3, 0x12, 0xFF),  // gold
        flash = true
    };
    // Blocked, but flinched early. Saves the treat, scores less.
    public Outcome weakOutcome = new Outcome
    {
        text = "Weak...",
        color = new Color32(0xB2, 0xBE, 0xC3, 0xFF),  // dull grey-blue
        flash = false
    };
    // Tapped with no lunge to block at all — the punished mistake.
    // PLACEHOLDER: standing in for a hand-shake animation we don't have yet.
    // Until then the word itself has to carry the feedback, so it's loud and red.
    public Outcome stunnedOutcome = new Outcome
    {
        text = "STUNNED!",
        color = new Color32(0xFF, 0x52, 0x52, 0xFF),
        flash = true
    };
    public Outcome lostOutcome = new Outcome
    {
        text = "You lost!",
        color = new Color32(0xFF, 0x52, 0x52, 0xFF),
        flash = false
    };

    [Header("Grab Juice")]
    // Squash on a whiffed grab (nothing to block): wider + shorter for a snappy clench.
    public Vector3 closeSquash = new Vector3(1.15f, 0.8f, 1f);
    public float closeDuration = 0.08f;
    // Confident pop on a Perfect block, then straight back.
    public Vector3 perfectScaleUp = new Vector3(1.4f, 0.75f, 1f);
    public float perfectScaleDuration = 0.15f;
    // Smaller, flatter pop on a Weak block — it landed, it just wasn't clean.
    public Vector3 weakScaleUp = new Vector3(1.18f, 0.88f, 1f);
    public float weakScaleDuration = 0.12f;

    [Header("Whiff Shake")]
    // Tapping at nothing. The dog's shakes are all impacts, and this one
    // deliberately isn't — it's a mostly-horizontal wobble at a low frequency,
    // which reads as the world lurching rather than as anything being hit. That
    // difference is the point: it's the one shake in the game that isn't a
    // reward, and it shouldn't share a vocabulary with the ones that are.
    //
    // The stun is long (0.9s and up) and completely silent otherwise — input
    // simply stops answering. This is what makes the punish land in the body at
    // the moment it starts, so the dead input that follows reads as a
    // consequence instead of as the game dropping taps.
    //
    // Kept modest on purpose. It fires on the player's mistake, and the next
    // second is one they have to spend watching helplessly; blurring the read
    // with a violent shake would turn a fair punish into an unfair one. Zero the
    // amplitude to switch it off.
    [Tooltip("Camera shake when a tap catches nothing at all. Wobbly and " +
             "horizontal rather than punchy, so it can't be confused with a block.")]
    public ShakeProfile whiffShake = new ShakeProfile(0.3f, 0.2f, 26f, new Vector3(1f, 0.25f, 0f));

    // Raised when a tap caught nothing at all — the whiff that earns a stun.
    //
    // It has to come from here rather than from DogAttack, which deliberately
    // stays quiet on BlockResult.None: from the dog's side no window was open, so
    // there was no exchange to report. The hand is the only thing that knows a
    // tap happened, and scoring wants to know, because the whiff costs a combo.
    public event System.Action OnWhiffed;

    bool isClosed = false;         // true while grabbing; blocks new taps
    bool treatStolen = false;      // true from the dog taking the treat until the retry
    bool whiffedThisGrab = false;  // this grab caught nothing, so it protects nothing

    // When the stun wears off, on the same real-time clock everything else here
    // is judged against — so a hitstop can't extend or cut short the punish.
    double stunUntil = 0d;

    // When the fist opens again, on that same clock.
    //
    // This replaces Invoke(nameof(...)). Invoke resolves the method by string
    // through reflection, silently does nothing if the name is ever mistyped or
    // refactored, and can't be inspected while it's pending. A double polled in
    // Update costs less and can be read in the debugger.
    //
    // Infinity means "nothing scheduled", which keeps the check a single
    // comparison with no companion bool to fall out of sync.
    double reopenAt = double.PositiveInfinity;

    // Last time Update ran, so a pause or a suspend can be measured.
    double lastTick = 0d;
    bool wasPaused;   // already spent a frame at timeScale 0

    // Input is dead and the treat is exposed. Public so UI/VFX can read it.
    public bool IsStunned => TapInput.Now < stunUntil;

    // Seconds left on the current stun, 0 when not stunned.
    public float StunRemaining => Mathf.Max(0f, (float)(stunUntil - TapInput.Now));

    // How long a whiff costs right now, scaled by how deep into the run we are.
    public float CurrentStunDuration =>
        Mathf.Lerp(stunAtEasiest, stunAtHardest, dog != null ? dog.DifficultyT : 0f);

    // Set by GameManager to kill input without freezing time — during the
    // game-over beat and while the game-over panel is up.
    //
    // This exists because a pause (timeScale 0) is the WRONG tool there: the
    // steal animation, the "You lost!" popup and the treat yank all still need
    // to play out, and freezing time would leave them stuck mid-flight. The
    // deliberate difference from a pause is that deadlines keep running here, so
    // the hand still reopens and the treat still respawns behind the panel —
    // which is exactly the tidy state a retry wants to start from.
    public bool InputLocked { get; set; }

    // Taps are ignored up to and including this frame. See SwallowTaps.
    int tapsDeadUntilFrame = -1;

    // Ignore taps for the next `frames` frames.
    //
    // This closes a specific and very annoying class of bug: the press that
    // dismisses a menu is ALSO a tap on the game. Hit Retry or Resume and, on
    // the frame the run comes back, HandTap sees a press with no lunge in
    // flight, calls it a whiff, and stuns the player for using the UI.
    //
    // Consuming the tap inline isn't enough. Unity's EventSystem dispatches
    // button clicks from its own Update, and there's no guaranteed ordering
    // between that and this component — so the click can land on the frame
    // AFTER the one where the press was raised. Covering a small span of frames
    // is immune to that ordering; at 60fps two frames is 33ms, far below the
    // point where a player could notice an input was dropped.
    public void SwallowTaps(int frames = 2)
    {
        tapsDeadUntilFrame = Time.frameCount + Mathf.Max(0, frames);
    }

    void Awake()
    {
        if (flasher == null) flasher = GetComponent<SpriteFlasher>();
        if (juice == null) juice = GetComponent<ScaleJuice>();
        if (popups == null) popups = GetComponent<PopupSpawner>();
        if (handRenderer == null) handRenderer = GetComponent<SpriteRenderer>();
        if (treatPop == null && treat != null) treatPop = treat.GetComponent<PopVisibility>();
    }

    void OnEnable()
    {
        // Deadlines are real-time absolutes, so a span where Update didn't run
        // would land as one enormous `sinceLast`. Re-stamp on the way in.
        lastTick = TapInput.Now;

        if (dog != null)
        {
            dog.OnTreatStolen += HandleTreatStolen;
            dog.IsTreatProtected = TreatIsProtected;
        }
    }


    void OnDisable()
    {
        if (dog != null)
        {
            dog.OnTreatStolen -= HandleTreatStolen;
            dog.IsTreatProtected = null;
        }
    }

    // The dog's veto: true whenever there's nothing on offer to steal. A shut
    // fist hides the treat, so a lunge resolving against one comes up empty
    // rather than declaring a loss the player never actually suffered.
    //
    // ...unless the fist shut on NOTHING. A tap with no lunge to block is a
    // whiff, and a whiff must not protect you — otherwise mashing is a winning
    // strategy: reopenDelay (0.45s) is as long as the shortest gap between
    // attacks, so a player tapping continuously would keep the treat hidden
    // permanently and never lose. The whiffed hand is treated as caught out of
    // position, exactly like the Late case below it.
    public bool TreatIsProtected()
    {
        if (treatStolen) return true;
        return isClosed && !whiffedThisGrab;
    }

    void Start()
    {
        SetOpenSprite(true);
    }

    void Update()
    {
        double now = TapInput.Now;
        double sinceLast = now - lastTick;
        lastTick = now;

        // Paused: push every deadline out so the pause is invisible to them.
        // Matches how Invoke used to behave (it counts scaled time) and stops a
        // pause menu from silently reopening the hand behind the overlay.
        //
        // The stun is shifted too, and it has to be: input is dead while paused,
        // so letting the stun tick down would make pausing a way to serve the
        // punish for free — the exact loophole the whiff punish exists to close.
        // The dog does the same with its window, so both clocks stop together.
        if (Time.timeScale <= 0f)
        {
            // Skip the first paused frame — its span is time the player actually
            // played, and crediting it would gift a slice of stun back per pause.
            //
            // ...unless it's enormous, in which case it's a suspend rather than a
            // frame: GameManager pauses on OnApplicationPause, and Unity may not
            // run Update again before the app backgrounds, so the whole away
            // span can land as the first paused frame. Skipped, the stun and both
            // deadlines would be long expired on resume. Matches the same guard
            // in DogAttack so the two clocks can't disagree about what a pause was.
            if (wasPaused || sinceLast > maxFrameGap)
            {
                if (!double.IsPositiveInfinity(reopenAt)) reopenAt += sinceLast;
                if (IsStunned) stunUntil += sinceLast;
            }

            wasPaused = true;
            return;
        }

        wasPaused = false;

        // Real time ran on without us — suspend, alt-tab, breakpoint. The stun
        // has "expired" and the timers are long overdue, none of which the player
        // lived through. Reset to a clean resting hand rather than resuming into
        // a punish they never served, and swallow this frame's input: a tap
        // queued before the gap would land with no lunge in flight and stun them
        // for a mistake they didn't make.
        if (sinceLast > maxFrameGap)
        {
            stunUntil = 0d;

            if (!double.IsPositiveInfinity(reopenAt))
            {
                reopenAt = double.PositiveInfinity;
                Reopen();
            }

            TapInput.WasTappedThisFrame();   // consume, don't judge
            return;
        }

        // Timer first, so a hand that reopens this frame can also answer a tap
        // this frame — same ordering Invoke gave us.
        if (now >= reopenAt)
        {
            reopenAt = double.PositiveInfinity;
            Reopen();
        }

        if (!CanTap()) return;

        // Take the tap's real timestamp, not this frame's — the dog judges
        // Perfect against a ~5 frame band, so a frame of slop is a whole grade.
        if (!TapInput.WasTappedThisFrame(out double tapTime, out Vector2 tapPos)) return;

        // A tap that landed on a button was aimed at the button. Without this,
        // pressing Pause also clenches the hand — the player gets a menu AND a
        // wasted grab, and if no lunge was in flight, a stun waiting for them
        // when they come back.
        //
        // Checked here rather than in CanTap() because it needs the position,
        // and because the tap must still be CONSUMED: WasTappedThisFrame has
        // already run, so returning now discards it, which is the intent.
        if (ignoreTapsOverUI && TapInput.IsOverUI(tapPos)) return;

        Grab(tapTime);
    }

    // The palm only answers taps when it's open AND there's a treat to defend.
    // Without the stolen check, a tap landing a frame or two after a loss would
    // clench on nothing and stack a "Too early!" on top of the "You lost!".
    bool CanTap()
    {
        if (InputLocked) return false;                       // run's over / not started
        if (Time.frameCount <= tapsDeadUntilFrame) return false; // just came back from a menu
        if (isClosed) return false;
        if (IsStunned) return false;   // whiff punish — see CurrentStunDuration
        if (treatStolen && lockInputWhileStolen) return false;
        return true;
    }

    void Grab(double tapTime)
    {
        isClosed = true;

        SetOpenSprite(false);
        SetTreatVisible(false);

        // Try to block the dog's current lunge and react to how well it landed.
        BlockResult result = dog != null ? dog.RegisterBlock(tapTime) : BlockResult.None;

        // A whiff leaves you exposed until the hand reopens — see TreatIsProtected.
        whiffedThisGrab = result == BlockResult.None;

        // How long the fist stays shut. A whiff snaps open almost at once so the
        // treat is exposed for the stun; everything else holds the normal beat.
        float reopenIn = whiffedThisGrab ? whiffReopenDelay : reopenDelay;

        switch (result)
        {
            case BlockResult.Perfect:
                if (verboseLogging)
                    Debug.Log($"PERFECT — blocked at {dog.LastBlockElapsed * 1000f:F0}ms into the window.", this);
                React(perfectOutcome);
                if (juice != null) juice.PopAndReturn(perfectScaleUp, perfectScaleDuration);
                break;

            case BlockResult.Weak:
                if (verboseLogging)
                    Debug.Log($"WEAK — blocked at {dog.LastBlockElapsed * 1000f:F0}ms, " +
                              $"Perfect starts at {dog.PerfectThreshold * 1000f:F0}ms.", this);
                React(weakOutcome);
                if (juice != null) juice.PopAndReturn(weakScaleUp, weakScaleDuration);
                break;

            case BlockResult.Late:
                // Deliberately no popup. The window has already shut, so the dog
                // resolves this very frame and fires "You lost!" — popping
                // "Too early!" alongside it would tell the player the exact
                // opposite of what they did wrong.
                if (verboseLogging)
                    Debug.Log($"LATE — window had already closed ({dog.LastBlockElapsed * 1000f:F0}ms in).", this);
                if (juice != null) juice.ScaleTo(closeSquash, closeDuration);
                break;

            default: // BlockResult.None
                float stun = CurrentStunDuration;
                stunUntil = TapInput.Now + stun;
                if (verboseLogging)
                    Debug.Log($"STUNNED — tapped with nothing to block. " +
                              $"Input dead for {stun * 1000f:F0}ms " +
                              $"(difficulty {(dog != null ? dog.DifficultyT : 0f):F2}), treat exposed.", this);
                React(stunnedOutcome);
                if (juice != null) juice.ScaleTo(closeSquash, closeDuration);
                ScreenShake.Play(whiffShake);

                // Last, once the punish is fully applied — a listener that reads
                // IsStunned or StunRemaining off this object has to see the
                // finished state, same rule the dog follows with its verdict.
                OnWhiffed?.Invoke();
                break;
        }

        reopenAt = TapInput.Now + reopenIn;
    }

    void Reopen()
    {
        SetOpenSprite(true);

        // If the dog took it, the palm opens EMPTY and stays that way until the
        // retry. There is exactly one treat per run, and conjuring a replacement
        // here would undo the loss the player just watched happen.
        if (!treatStolen) SetTreatVisible(true);

        if (juice != null) juice.ReturnToRest();
        isClosed = false;
        whiffedThisGrab = false;
    }

    // Fired by DogAttack when an attack resolves without a block.
    void HandleTreatStolen()
    {
        React(lostOutcome);
        StealTreat();
    }

    // The dog got it: yank the treat away, and that's that. It does NOT come
    // back — the treat is the run, so a replacement popping in behind the
    // game-over panel would be a second treat for a run that's already over, and
    // would leave a live-looking hand under the menu.
    //
    // ResetForNewRun is the only thing that hands the player a treat again.
    void StealTreat()
    {
        if (treat == null) return;

        treatStolen = true;   // locks out taps for the rest of the run

        if (treatPop != null)
        {
            Vector3 target = stealTarget != null ? stealTarget.position
                           : dog != null ? dog.transform.position
                           : treat.transform.position;
            treatPop.Yank(target);
        }
        else
        {
            treat.SetActive(false);
        }
    }

    // Put the hand back to a clean resting state: open palm, treat in it, no
    // stun, nothing scheduled. Called by GameManager on retry.
    //
    // The stun is the field that matters most here. Lose a run while stunned and
    // without this the new run opens with input already dead — the player taps,
    // nothing happens, and it reads as a dropped input rather than a punish they
    // earned in a run that's already over.
    public void ResetForNewRun()
    {
        stunUntil = 0d;

        reopenAt = double.PositiveInfinity;

        isClosed = false;
        treatStolen = false;
        whiffedThisGrab = false;

        // Snap, don't tween. A retry is a cut, not a transition — easing the
        // hand back over 0.3s would leave the first attack of the new run
        // resolving against a hand that hasn't finished arriving.
        SetOpenSprite(true);
        SetTreatVisible(true);
        if (juice != null) juice.SnapToRest();

        // The Retry press is itself a tap — see SwallowTaps for why this can't
        // just consume the current frame's input and be done.
        SwallowTaps();

        // Same re-stamp as DogAttack: the game-over screen may have been up for
        // a while, and that span would otherwise arrive as one huge `sinceLast`
        // and trip the maxFrameGap recovery on the first frame of the new run.
        lastTick = TapInput.Now;
        wasPaused = false;

        InputLocked = false;
    }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
    // TEMPORARY: a bare countdown under the hand showing how long input stays
    // dead, so the stun can be tuned by feel instead of by reading the console.
    //
    // Deliberately IMGUI — it needs no prefab, no canvas and no scene wiring, so
    // it can be deleted in one block once there's a real stun animation to read
    // the timing off. It's stripped from release builds by the #if.
    GUIStyle stunTimerStyle;

    void OnGUI()
    {
        if (!showStunTimer || !IsStunned) return;

        Camera cam = Camera.main;
        if (cam == null) return;

        if (stunTimerStyle == null)
        {
            stunTimerStyle = new GUIStyle(GUI.skin.label)
            {
                alignment = TextAnchor.MiddleCenter,
                fontSize = 28,
                fontStyle = FontStyle.Bold
            };
        }

        // The popup text arcs upward, so sit the countdown below the hand where
        // it won't collide with the "STUNNED!" it belongs to.
        Vector3 screenPos = cam.WorldToScreenPoint(transform.position);
        if (screenPos.z < 0f) return; // behind the camera

        var rect = new Rect(screenPos.x - 80f, Screen.height - screenPos.y + 30f, 160f, 40f);

        stunTimerStyle.normal.textColor = Color.black;
        GUI.Label(new Rect(rect.x + 2f, rect.y + 2f, rect.width, rect.height),
                  $"{StunRemaining:F2}s", stunTimerStyle);   // drop shadow, for readability

        stunTimerStyle.normal.textColor = stunnedOutcome != null ? stunnedOutcome.color : Color.red;
        GUI.Label(rect, $"{StunRemaining:F2}s", stunTimerStyle);
    }
#endif

    // The single place feedback is dispatched — text, colour, and flash.
    void React(Outcome outcome)
    {
        if (outcome == null) return;

        if (popups != null && !string.IsNullOrEmpty(outcome.text))
            popups.Pop(outcome.text, outcome.color);

        if (outcome.flash && flasher != null)
            flasher.Flash();
    }

    // Juicy pop out / pop in when the treat has a PopVisibility, plain
    // SetActive when it doesn't.
    void SetTreatVisible(bool visible)
    {
        if (treatPop != null) treatPop.SetShown(visible);
        else if (treat != null) treat.SetActive(visible);
    }

    void SetOpenSprite(bool open)
    {
        Sprite sprite = open ? openHand : closedHand;
        if (handRenderer != null && sprite != null)
            handRenderer.sprite = sprite;
    }
}
