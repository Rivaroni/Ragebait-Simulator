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
        [Tooltip("Colour of the flash itself — separate from the popup text " +
                 "colour above, so a red 'TOO EARLY!' can still flash white if " +
                 "that reads better. White is reserved for Perfect; everything " +
                 "else that punishes rather than rewards flashes red.")]
        public Color flashColor = Color.white;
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

    [Tooltip("Optional. A fixed-position popup (e.g. on a world-space Canvas) " +
             "that pops the same text in place, alongside the hand's floating " +
             "popup — a second style to test against the first. Leave empty to " +
             "only use the hand popup.")]
    public AnchoredPopupText worldPopup;

    [Header("Timing")]
    public float reopenDelay = 0.45f;    // seconds the palm stays closed

    [Tooltip("Seconds the palm stays closed on the whiff that costs the last " +
             "heart, before snapping back open so the dog has a treat to " +
             "actually take. Short — just long enough for the clench to read.")]
    public float quickReopenDelay = 0.12f;

    [Header("Whiff Punish (lives)")]
    // Tapping with no lunge to block doesn't just score nothing — it costs a
    // heart. This is the anti-mash rule, and it's the reason the game can't be
    // beaten by tapping continuously: three whiffs and the dog gets the treat
    // exactly as if a real lunge had landed.
    //
    // The hand still reopens on the normal beat (reopenDelay) rather than
    // staying shut, same as every other outcome — there's no dead-input window
    // to protect the treat through, so there's nothing special to give it here.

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

    [Header("Debug")]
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
        flash = true,
        flashColor = Color.white   // the one flash that's a reward, not a warning
    };
    // Blocked, but flinched early. Saves the treat, scores less.
    public Outcome weakOutcome = new Outcome
    {
        text = "Weak...",
        color = new Color32(0xB2, 0xBE, 0xC3, 0xFF),  // dull grey-blue
        flash = false
    };
    // Tapped with no lunge to block at all — the punished mistake, one heart.
    // PLACEHOLDER: standing in for a hand-shake animation we don't have yet.
    // Until then the word itself has to carry the feedback, so it's loud and red.
    public Outcome whiffOutcome = new Outcome
    {
        text = "TOO EARLY!",
        color = new Color32(0xFF, 0x52, 0x52, 0xFF),
        flash = true,
        flashColor = new Color32(0xFF, 0x52, 0x52, 0xFF)  // red, not the reward white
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
    public Vector3 perfectScaleUp = new Vector3(1.55f, 0.68f, 1f);
    public float perfectScaleDuration = 0.14f;
    // Smaller, flatter pop on a Weak block — it landed, it just wasn't clean.
    public Vector3 weakScaleUp = new Vector3(1.18f, 0.88f, 1f);
    public float weakScaleDuration = 0.12f;

    [Header("Perfect Shake")]
    [Tooltip("Camera shake on a Perfect block — a hard, fast snap, the opposite " +
             "shape of the whiff's slow wobble below. Reads as an impact you " +
             "landed rather than one you took.")]
    public ShakeProfile perfectShake = new ShakeProfile(0.12f, 0.18f, 55f, new Vector3(0.3f, 1f, 0f));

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

    // Raised when a tap caught nothing at all — the whiff that costs a heart.
    //
    // It has to come from here rather than from DogAttack, which deliberately
    // stays quiet on BlockResult.None: from the dog's side no window was open, so
    // there was no exchange to report. The hand is the only thing that knows a
    // tap happened, and scoring wants to know, because the whiff costs a combo.
    public event System.Action OnWhiffed;

    bool isClosed = false;         // true while grabbing; blocks new taps
    bool treatStolen = false;      // true from the dog taking the treat until the retry
    bool whiffedThisGrab = false;  // this grab caught nothing, so it protects nothing
    bool skipNextReopenDelay = false; // set by SkipReopenDelay; consumed at the end of Grab()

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
    // flight, calls it a whiff, and costs the player a heart for using the UI.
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
        if (Time.timeScale <= 0f)
        {
            // Skip the first paused frame — its span is time the player actually
            // played.
            //
            // ...unless it's enormous, in which case it's a suspend rather than a
            // frame: GameManager pauses on OnApplicationPause, and Unity may not
            // run Update again before the app backgrounds, so the whole away
            // span can land as the first paused frame. Matches the same guard
            // in DogAttack so the two clocks can't disagree about what a pause was.
            if (wasPaused || sinceLast > maxFrameGap)
            {
                if (!double.IsPositiveInfinity(reopenAt)) reopenAt += sinceLast;
            }

            wasPaused = true;
            return;
        }

        wasPaused = false;

        // Real time ran on without us — suspend, alt-tab, breakpoint. The
        // deadlines are long overdue, none of which the player lived through.
        // Reset to a clean resting hand and swallow this frame's input: a tap
        // queued before the gap would land with no lunge in flight and cost a
        // heart for a mistake the player didn't make.
        if (sinceLast > maxFrameGap)
        {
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
        // wasted grab, and if no lunge was in flight, a heart lost for it.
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

        switch (result)
        {
            case BlockResult.Perfect:
                if (verboseLogging)
                    Debug.Log($"PERFECT — blocked at {dog.LastBlockElapsed * 1000f:F0}ms into the window.", this);
                React(perfectOutcome);
                if (juice != null) juice.PopAndReturn(perfectScaleUp, perfectScaleDuration);
                ScreenShake.Play(perfectShake);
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
                if (verboseLogging)
                    Debug.Log("WHIFF — tapped with nothing to block. Costs a heart.", this);
                React(whiffOutcome);
                if (juice != null) juice.ScaleTo(closeSquash, closeDuration);
                ScreenShake.Play(whiffShake);

                // Last, once the reaction is fully applied — a listener that
                // spends a heart off this should see the finished state, same
                // rule the dog follows with its verdict.
                OnWhiffed?.Invoke();
                break;
        }

        // OnWhiffed's handler (GameManager) calls SkipReopenDelay() from inside
        // that Invoke() above when this whiff was the last heart — so the flag
        // is already set by the time execution gets back here.
        //
        // Still closes for a beat — quickReopenDelay, not zero. Reopening on
        // the same frame it closed never renders a closed frame at all, so the
        // grab reads as nothing happening. This lets it read, then hands the
        // treat back fast.
        reopenAt = TapInput.Now + (skipNextReopenDelay ? quickReopenDelay : reopenDelay);
        skipNextReopenDelay = false;
    }

    // Called by GameManager when a whiff was the last heart: the dog's forced
    // steal needs the treat back soon, not after the normal reopen beat, or it
    // reads as biting an empty fist.
    public void UseQuickReopen()
    {
        skipNextReopenDelay = true;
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

    // Put the hand back to a clean resting state: open palm, treat in it,
    // nothing scheduled. Called by GameManager on retry.
    public void ResetForNewRun()
    {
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

    // The single place feedback is dispatched — text, colour, and flash.
    void React(Outcome outcome)
    {
        if (outcome == null) return;

        if (popups != null && !string.IsNullOrEmpty(outcome.text))
            popups.Pop(outcome.text, outcome.color);

        if (worldPopup != null && !string.IsNullOrEmpty(outcome.text))
            worldPopup.Show(outcome.text, outcome.color);

        if (outcome.flash && flasher != null)
            flasher.Flash(outcome.flashColor);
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
