using TMPro;
using UnityEngine;

// The one place that knows what state the game is in, and the only thing allowed
// to change it.
//
// Everything else in the project is deliberately ignorant of this class. The dog
// throws attacks, the hand blocks them, RunState counts points, UIPanel knows
// how to pop — none of them know a run can end. That knowledge lives here, which
// is what makes adding MainMenu, Shop and Settings later a matter of extending
// one enum instead of threading a flag through five components.
//
// On pause specifically: this sets Time.timeScale and nothing else. DogAttack
// and HandTap already detect a hard-zero timeScale and push their real-time
// deadlines forward — including skipping the first paused frame so pausing
// can't be farmed for free milliseconds. A second "isPaused" flag checked by
// those components would be a competing implementation of something that
// already works.
//
// Ahead of HandTap (-100), which is itself ahead of DogAttack (0). The order is
// load-bearing on the frame a run ends: this class must have set InputLocked and
// switched the dog off before either of them gets a turn, or the hand answers a
// tap in a run that's already over. A tie at -100 would leave that to whatever
// order Unity happens to pick.
[DefaultExecutionOrder(-200)]
public class GameManager : MonoBehaviour
{
    public enum State
    {
        Ready,      // scene loaded, run not started — hand is locked
        Playing,
        Paused,     // timeScale 0; menu is up
        Resuming,   // timeScale still 0, counting 3–2–1 back into the run
        GameOver
    }

    // A scene-local singleton, not DontDestroyOnLoad. This game is one scene and
    // this object's whole job is owning that scene's run — surviving a load
    // would mean a stale manager pointing at destroyed dogs and hands.
    public static GameManager Instance { get; private set; }

    [Header("Scene Refs")]
    public DogAttack dog;
    public HandTap hand;

    [Header("UI")]
    [Tooltip("The shared black overlay behind both menus.")]
    public ScreenDimmer dimmer;

    [Tooltip("Game-over menu. Needs a UIPanel component — it owns its own " +
             "pop in/out, so this class never touches the GameObject.")]
    public UIPanel gameOverPanel;

    [Tooltip("Pause menu. Also a UIPanel.")]
    public UIPanel pausePanel;

    [Tooltip("Optional. The big 3 / 2 / 1 shown while coming back from a pause.")]
    public TMP_Text countdownLabel;

    [Tooltip("Optional. Pops the countdown label on each tick.")]
    public ScaleJuice countdownJuice;

    [Header("Scoring")]
    public RunState.Config scoring = new RunState.Config();

    [Header("Game Over")]
    [Tooltip("Seconds between the dog taking the treat and the menu appearing. " +
             "This is NOT dead time — it's the steal animation, the yank and the " +
             "'You lost!' popup playing out. Slam the panel up on frame one and " +
             "the player never sees what killed them.")]
    public float gameOverDelay = 1.1f;

    [Tooltip("Start darkening the screen the instant the treat is lost, rather " +
             "than waiting for the menu. The dim becomes part of the loss beat " +
             "instead of set dressing that arrives after it.")]
    public bool dimOnLoss = true;

    [Header("Resume Countdown")]
    [Tooltip("Counts down from this before handing control back after a pause. " +
             "0 resumes immediately. Unpausing straight into a live dog is how " +
             "you lose a run to a menu.")]
    public int resumeCountFrom = 3;

    [Tooltip("Seconds per number. Real seconds — the countdown runs on unscaled " +
             "time, because the game is still frozen while it plays.")]
    public float resumeCountInterval = 0.7f;

    [Header("Difficulty")]
    [Tooltip("Drive the dog's window compression from score instead of from " +
             "attacks survived. Requires autoRamp OFF on the DogAttack — with " +
             "both on, the dog overwrites this value every attack and score has " +
             "no effect.")]
    public bool driveDifficultyFromScore = false;

    [Tooltip("Score at which windows have compressed as far as the dog's " +
             "minWindowScale allows. Past this the curve is flat — the fairness " +
             "floor in DogAttack still has the final say.")]
    public int scoreForMaxDifficulty = 5000;

    [Tooltip("Shape of the ramp between 0 score and scoreForMaxDifficulty. " +
             "Ease-in keeps the first thirty seconds gentle, which is where new " +
             "players decide whether the game is fair.")]
    public AnimationCurve difficultyRamp = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

    // The current run. Null outside Playing/Paused/Resuming/GameOver — a null
    // here is the honest answer to "what's the score" when no run is in
    // progress, and it surfaces a bug immediately instead of quietly reading a
    // stale 0.
    public RunState Run { get; private set; }

    public State Current { get; private set; } = State.Ready;

    public bool IsPlaying => Current == State.Playing;

    // Raised on every transition, so UI and audio can react without polling.
    public event System.Action<State> OnStateChanged;

    // Raised once when a run ends, carrying the final score — this is the hook
    // for the high-score save in Phase 6.
    public event System.Action<int> OnRunEnded;

    // Every deadline here is a real-time absolute on TapInput's clock, the same
    // one the dog and the hand use. That's not stylistic: the countdown has to
    // tick while Time.timeScale is 0, where Time.time is frozen and a coroutine
    // yielding on WaitForSeconds never wakes up.
    double panelAt = double.PositiveInfinity;
    double nextCountAt = double.PositiveInfinity;
    int countRemaining;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Debug.LogWarning("[GameManager] A second GameManager was found — destroying it. " +
                             "There should be exactly one in the scene.", this);
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // FindObjectsInactive.Include on all three. The default EXCLUDES inactive
        // GameObjects, and the dimmer spends most of its life switched off — with
        // the default it would quietly resolve to null and the screen would simply
        // never dim, with no error to go on.
        if (dog == null) dog = FindFirstObjectByType<DogAttack>(FindObjectsInactive.Include);
        if (hand == null) hand = FindFirstObjectByType<HandTap>(FindObjectsInactive.Include);
        if (dimmer == null) dimmer = FindFirstObjectByType<ScreenDimmer>(FindObjectsInactive.Include);
    }

    void OnDestroy()
    {
        if (Instance == this) Instance = null;

        // A manager that dies mid-pause would otherwise leave the whole game
        // frozen for whatever loads next.
        Time.timeScale = 1f;
    }

    void OnEnable()
    {
        if (dog != null)
        {
            dog.OnBlockResolved += HandleBlockResolved;
            dog.OnTreatStolen += HandleTreatStolen;
        }

        // The whiff comes from the hand, not the dog. A tap with no window open
        // isn't an exchange the dog can report on — but it still costs the
        // multiplier, so scoring has to hear about it from the only thing that
        // saw the tap.
        if (hand != null) hand.OnWhiffed += HandleWhiffed;
    }

    void OnDisable()
    {
        if (dog != null)
        {
            dog.OnBlockResolved -= HandleBlockResolved;
            dog.OnTreatStolen -= HandleTreatStolen;
        }

        if (hand != null) hand.OnWhiffed -= HandleWhiffed;
    }

    void Start()
    {
        if (countdownLabel != null) countdownLabel.enabled = false;

        // Forced on rather than left to the inspector. The countdown pop plays
        // while Time.timeScale is still 0, where a scaled tween doesn't run
        // slowly — it doesn't run at all. Left at its default the label would
        // snap to 1.3x on the first number and stay stuck there, and the only
        // clue would be a checkbox on a different component. This is the one
        // place that knows the countdown happens under a freeze, so this is
        // where the requirement belongs.
        if (countdownJuice != null) countdownJuice.useUnscaledTime = true;

        if (driveDifficultyFromScore && dog != null && dog.autoRamp)
        {
            Debug.LogWarning("[GameManager] driveDifficultyFromScore is on but the DogAttack " +
                             "still has autoRamp enabled — it recomputes WindowScale from " +
                             "AttacksThrown every attack, so score will have no effect. " +
                             "Turn autoRamp off on the dog.", this);
        }

        // Straight into a run for now. When there's a main menu, delete this and
        // let the menu's Play button call StartRun() instead — the Ready state
        // already exists for exactly that.
        StartRun();
    }

    void Update()
    {
        switch (Current)
        {
            case State.GameOver:
                if (TapInput.Now >= panelAt)
                {
                    panelAt = double.PositiveInfinity;
                    ShowGameOverMenu();
                }
                break;

            case State.Resuming:
                TickResumeCountdown();
                break;

            case State.Playing:
                if (driveDifficultyFromScore) ApplyScoreDifficulty();
                break;
        }
    }

    // ---- Run lifecycle ------------------------------------------------------

    // Begin a fresh run. Safe to call from a Retry button, a main menu, or Start.
    public void StartRun()
    {
        // Unfreeze first. Retrying straight from a pause menu is a real path
        // (pause → give up → retry), and every reset below assumes time is
        // moving.
        Time.timeScale = 1f;
        panelAt = double.PositiveInfinity;
        nextCountAt = double.PositiveInfinity;

        if (countdownLabel != null) countdownLabel.enabled = false;

        // Animated, not instant. The menu pops away and the screen brightens
        // while the run is already live underneath — which is safe because the
        // dog's shortest lead-in (minDelay, 1.2s) is far longer than the fade,
        // so the first lunge can't land behind a dark screen. Shorten minDelay
        // below ~0.4s and that stops being true.
        if (gameOverPanel != null) gameOverPanel.Hide();
        if (pausePanel != null) pausePanel.Hide();
        if (dimmer != null) dimmer.Hide();

        // A brand new object rather than a Reset() on the old one — see the note
        // at the top of RunState for why this is the point of the design.
        Run = new RunState(scoring);

        if (dog != null)
        {
            dog.enabled = true;         // GameOver switched it off
            dog.ResetForNewRun();
        }

        if (hand != null) hand.ResetForNewRun();   // this also swallows the Retry press

        SetState(State.Playing);
    }

    void HandleBlockResolved(BlockResult result)
    {
        // Guard rather than assume. The dog is disabled the moment a run ends,
        // but a verdict already dispatched this frame can still land here — and
        // scoring it would add points to a run the player has already lost.
        if (Current != State.Playing || Run == null) return;

        Run.Apply(result);
    }

    // Tapped at nothing. The multiplier wipes outright rather than halving like
    // a Weak — a Weak is at least a save, a whiff is a gift to the dog — and it
    // costs a heart. Out of hearts ends the run exactly like the dog getting the
    // treat for real: force the steal and let the usual OnTreatStolen pipeline
    // (yank, "You lost!", EndRun) take it from there.
    void HandleWhiffed()
    {
        if (Current != State.Playing || Run == null) return;

        Run.ClearCombo();

        if (Run.LoseLife())
        {
            if (hand != null)
            {
                // Locked now, not on EndRun: the forced attack plays out for
                // real (see DogAttack.ForceSteal), and a tap landing during it
                // must not look like it blocked a loss that was already
                // decided.
                hand.InputLocked = true;

                // Quicker reopen too — the dog is about to take the treat, and
                // it has to come back into view well before the usual
                // reopenDelay for that to read.
                hand.UseQuickReopen();
            }

            if (dog != null) dog.ForceSteal();
        }
    }

    void HandleTreatStolen()
    {
        if (Current != State.Playing) return;
        EndRun();
    }

    void EndRun()
    {
        // Note what is NOT happening here: Time.timeScale is untouched. The
        // steal animation, the treat yank and the "You lost!" popup are all
        // mid-flight, and freezing time would leave them stuck on screen exactly
        // as they were on the frame of the loss.
        //
        // Input is killed instead. The player can't act, but the game can still
        // finish showing them what happened.
        if (hand != null) hand.InputLocked = true;

        // The streak dies with the run. Done BEFORE the state flips so the HUD's
        // combo label clears under the loss beat rather than lingering at x7
        // over a game-over panel — the score is what the panel is for, and a
        // multiplier that can never be spent is just a number taunting you.
        //
        // The final score is untouched: everything the combo earned was banked
        // as it was earned, so this costs the player nothing but the readout.
        if (Run != null) Run.ClearCombo();

        // Stop the dog from lining up another attack behind the panel. Disabling
        // the component halts its Update; the Animator is untouched, so the
        // steal it's currently playing runs to the end.
        if (dog != null) dog.enabled = false;

        // The dim starts now, under the steal. The menu still waits out
        // gameOverDelay — the screen darkening IS the "you lost" beat, and the
        // menu arriving is the aftermath.
        if (dimOnLoss && dimmer != null) dimmer.Show();

        panelAt = TapInput.Now + gameOverDelay;

        SetState(State.GameOver);

        // Fired here, at the moment of the loss, rather than when the panel
        // appears — the score is final now, and a high-score save shouldn't be
        // hostage to how long an animation happens to be.
        if (Run != null) OnRunEnded?.Invoke(Run.Score);
    }

    void ShowGameOverMenu()
    {
        if (dimmer != null) dimmer.Show();   // no-ops if dimOnLoss already did it
        if (gameOverPanel != null) gameOverPanel.Show();
    }

    // ---- Pause --------------------------------------------------------------

    public void Pause()
    {
        // Only a live run can be paused. Pausing on the game-over screen would
        // freeze the panel's own animations and strand the player with a Retry
        // button that can't be pressed. Pausing mid-countdown is refused for the
        // same reason — the countdown is already a pause.
        if (Current != State.Playing) return;

        Time.timeScale = 0f;

        if (dimmer != null) dimmer.Show();
        if (pausePanel != null) pausePanel.Show();

        SetState(State.Paused);
    }

    // Start coming back. This does NOT hand control over — it kicks off the
    // 3–2–1, and FinishResume is what actually unfreezes the game.
    public void Resume()
    {
        if (Current != State.Paused) return;

        if (pausePanel != null) pausePanel.Hide();
        if (dimmer != null) dimmer.Hide();

        SetState(State.Resuming);

        // No countdown configured: straight back in, one frame later.
        if (resumeCountFrom <= 0)
        {
            FinishResume();
            return;
        }

        countRemaining = resumeCountFrom;
        ShowCount(countRemaining);
        nextCountAt = TapInput.Now + resumeCountInterval;
    }

    public void TogglePause()
    {
        if (Current == State.Paused) Resume();
        else Pause();
    }

    void TickResumeCountdown()
    {
        if (TapInput.Now < nextCountAt) return;

        countRemaining--;

        if (countRemaining > 0)
        {
            ShowCount(countRemaining);

            // Advance by a whole interval rather than restamping from now, so a
            // frame that overruns the deadline doesn't stretch the countdown —
            // 3-2-1 stays the same length however the frames fall.
            nextCountAt += resumeCountInterval;
            return;
        }

        FinishResume();
    }

    void ShowCount(int n)
    {
        if (countdownLabel != null)
        {
            countdownLabel.enabled = true;
            countdownLabel.text = n.ToString();
        }

        if (countdownJuice != null) countdownJuice.PopAndReturn(Vector3.one * 1.3f, 0.12f);
    }

    void FinishResume()
    {
        nextCountAt = double.PositiveInfinity;

        if (countdownLabel != null) countdownLabel.enabled = false;

        Time.timeScale = 1f;

        // The press that hit Resume is still in flight as far as TapInput is
        // concerned. Without this the player gets stunned for unpausing.
        if (hand != null) hand.SwallowTaps();

        SetState(State.Playing);
    }

    // ---- Difficulty ---------------------------------------------------------

    void ApplyScoreDifficulty()
    {
        if (dog == null || Run == null || scoreForMaxDifficulty <= 0) return;

        float t = difficultyRamp.Evaluate(
            Mathf.Clamp01((float)Run.Score / scoreForMaxDifficulty));

        // Lerp toward 0 and let DogAttack clamp to its own minWindowScale. The
        // floor is the dog's business, not this class's — duplicating it here
        // would mean two numbers to keep in sync and a silent balance bug the
        // day they drift.
        dog.WindowScale = Mathf.Lerp(1f, 0f, t);
    }

    // ---- Plumbing -----------------------------------------------------------

    void SetState(State next)
    {
        if (Current == next) return;

        Current = next;
        OnStateChanged?.Invoke(next);
    }

    // Backgrounding the app is a pause the player didn't ask for. Without this,
    // a phone call during a run is an unblockable loss.
    //
    // Coming back puts up the pause menu rather than resuming — the player has
    // been away and shouldn't be dropped straight into a live dog. The countdown
    // is then theirs to trigger.
    void OnApplicationPause(bool paused)
    {
        if (paused && Current == State.Playing) Pause();
    }
}
