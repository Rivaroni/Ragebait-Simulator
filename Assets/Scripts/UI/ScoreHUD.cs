using TMPro;
using UnityEngine;
using PrimeTween;

// Score and combo readout. Subscribes; never polls.
//
// The temptation is to write `scoreLabel.text = manager.Run.Score.ToString()` in
// Update and be done in one line. That runs 60 times a second to rewrite a
// string that changes maybe twice, and every write allocates — which on a phone
// is a GC spike arriving at an unpredictable moment in a game judged in tens of
// milliseconds. Reacting to the event costs nothing on the frames where nothing
// happened, which is nearly all of them.
public class ScoreHUD : MonoBehaviour
{
    [Header("Refs")]
    [Tooltip("Left empty, this finds the scene's GameManager on Awake.")]
    public GameManager manager;

    public TMP_Text scoreLabel;

    [Tooltip("Optional. Hidden at x1 so the HUD is quiet until the player has " +
             "actually built something worth showing.")]
    public TMP_Text comboLabel;

    [Tooltip("Optional. The score shown on the game-over panel.")]
    public TMP_Text finalScoreLabel;

    [Header("Juice")]
    [Tooltip("Optional. The streak ramp — size, colour and shake climbing with " +
             "Perfects in a row. Left empty, this looks for one on the score " +
             "label and then on the combo label.\n\n" +
             "The combo label is the better home: it's the number the player can " +
             "lose, so it's the one worth watching build.\n\n" +
             "Whichever object it's on, it owns that object's pop — the pop has " +
             "to grow with the streak and only the heat knows how hot things are.")]
    public ScoreHeat scoreHeat;

    [Tooltip("Optional pop on the score label each time it changes. Ignored if " +
             "Score Heat is on this same object, since the heat pops it better.")]
    public ScaleJuice scoreJuice;

    public Vector3 scorePop = new Vector3(1.15f, 1.15f, 1f);
    public float scorePopDuration = 0.12f;

    [Tooltip("How long the score label takes to COUNT UP to a new total instead " +
             "of snapping straight there. This is most of the 'watch the number " +
             "climb' feel a casual high-score game runs on — the pop above is the " +
             "hit, this is the payoff ticking in right after it.")]
    public float countUpDuration = 0.35f;
    public Ease countUpEase = Ease.OutQuad;

    [Header("Format")]
    [Tooltip("Hide the combo label entirely while the multiplier is x1. One less " +
             "thing on screen during the part of the run where nothing is at stake.")]
    public bool hideComboAtOne = true;

    // The run currently subscribed to. Held so the handlers can be detached from
    // the OLD run when a new one starts — without this, every retry adds another
    // live subscription to an object that never goes away, and the labels start
    // getting written several times per event.
    RunState subscribed;

    // The value currently painted on the label — NOT necessarily the run's real
    // Score, while a count-up is mid-flight. The next count-up starts from here,
    // so a Perfect landing while the last one is still ticking up continues the
    // climb from wherever it visually is rather than snapping ahead first.
    int displayedScore;

    // The single active count-up. Targets `this`, so PrimeTween kills it on its
    // own if this HUD is ever destroyed mid-tween — no OnDisable teardown needed.
    Tween countUpTween;

    void Awake()
    {
        if (manager == null) manager = FindFirstObjectByType<GameManager>();

        // Found off either label rather than requiring a drag, because there are
        // two sensible places for the heat to live and picking between them is a
        // design decision, not a wiring one: the score is the bigger number, the
        // combo is the one with something to lose.
        //
        // Both are checked because checking only one is a trap with no error
        // message. Drop ScoreHeat on the label this didn't look at and everything
        // still compiles, still runs, and simply never does anything — the label
        // updates normally and the streak ramp is silently absent, which reads as
        // a broken feature rather than an unset reference.
        if (scoreHeat == null && scoreLabel != null)
            scoreHeat = scoreLabel.GetComponent<ScoreHeat>();

        if (scoreHeat == null && comboLabel != null)
            scoreHeat = comboLabel.GetComponent<ScoreHeat>();

        if (scoreJuice == null && scoreLabel != null)
            scoreJuice = scoreLabel.GetComponent<ScaleJuice>();

        // Complain loudly. Every method below null-guards on `manager`, which
        // means a missing one isn't an exception — it's a HUD that silently
        // never updates, and you'd go looking at the scoring code first.
        if (manager == null)
            Debug.LogWarning("[ScoreHUD] No GameManager in the scene — the score " +
                             "labels will never update.", this);
    }

    void OnEnable()
    {
        if (manager == null) return;

        manager.OnStateChanged += HandleStateChanged;
        manager.OnRunEnded += HandleRunEnded;

        if (scoreHeat != null) scoreHeat.OnCooled += HandleHeatCooled;

        // The manager starts its run in Start(), which may already have happened
        // by the time this enables — depending on script execution order, the
        // OnStateChanged that announced it is already gone. Bind to whatever run
        // exists right now rather than waiting for an event that isn't coming.
        Bind(manager.Run);
    }

    void OnDisable()
    {
        if (manager != null)
        {
            manager.OnStateChanged -= HandleStateChanged;
            manager.OnRunEnded -= HandleRunEnded;
        }

        // Outside the guard above on purpose. Detaching a handler that was never
        // attached is a no-op, whereas failing to detach one that was is a HUD
        // that keeps being told about a heat it no longer draws.
        if (scoreHeat != null) scoreHeat.OnCooled -= HandleHeatCooled;

        Bind(null);   // drop the run subscription too, or it outlives this object
    }

    void HandleStateChanged(GameManager.State state)
    {
        // Every state change re-binds. Only StartRun actually swaps the RunState
        // object, and Bind() no-ops when the run hasn't changed, so this costs a
        // reference comparison on a pause — cheaper than tracking which specific
        // transitions are allowed to introduce a new run.
        if (manager != null) Bind(manager.Run);
    }

    void Bind(RunState run)
    {
        if (subscribed == run) return;

        if (subscribed != null)
        {
            subscribed.OnScoreChanged -= HandleScoreChanged;
            subscribed.OnComboChanged -= HandleComboChanged;
            subscribed.OnStreakChanged -= HandleStreakChanged;
        }

        subscribed = run;

        if (subscribed != null)
        {
            subscribed.OnScoreChanged += HandleScoreChanged;
            subscribed.OnComboChanged += HandleComboChanged;
            subscribed.OnStreakChanged += HandleStreakChanged;

            // Heat first, numbers second. The combo's visibility now depends on
            // whether the heat has anything left to show, so settling the heat
            // afterwards would have Redraw decide with the OLD run's answer —
            // and a retry started while the last death was still cooling would
            // open with the combo label pinned visible at x1.
            //
            // Snapped, not tweened, and pointedly not the same call the break
            // uses. A retry is a new run, not a lost streak — cooling down from
            // the last run's heat over half a second would open every retry by
            // replaying the death the player just had.
            if (scoreHeat != null) scoreHeat.SnapToStreak(subscribed.PerfectStreak);

            // Paint the opening values by hand. The events only fire on CHANGE,
            // so a fresh run at 0 / x1 would otherwise leave the labels showing
            // the last run's final numbers until the first block landed.
            Redraw(subscribed.Score, subscribed.Combo);
        }
    }

    void HandleScoreChanged(int score)
    {
        SetScore(score);

        // The heat pops at a size that grows with the streak — and it's told here
        // rather than off the streak event because the two don't always come as a
        // pair. A Weak pays out while breaking the streak, and a Weak from cold
        // moves the score without touching the streak at all; both would go
        // unpopped if this lived on the other event.
        if (scoreHeat != null) scoreHeat.Pop();

        if (scoreJuice == null) return;

        // Both can run, as long as they aren't fighting over one transform. With
        // the heat on the combo label and a plain pop on the score, these are two
        // different objects and there's no reason the score shouldn't still have
        // its own small kick.
        //
        // On the SAME object they'd be a real conflict: ScaleJuice allows one
        // animation at a time, so whichever was called second would cancel the
        // first — and the loser would be the heat's pop, the one that actually
        // knows how hot the run is. So the heat wins there, silently.
        if (scoreHeat != null && scoreHeat.gameObject == scoreJuice.gameObject) return;

        scoreJuice.PopAndReturn(scorePop, scorePopDuration);
    }

    void HandleComboChanged(int combo)
    {
        SetCombo(combo);
    }

    // Perfects in a row moved. Everything about how that looks belongs to
    // ScoreHeat — this only passes the number along, the same way DogAttack
    // hands a verdict to DogFeedback and stops caring.
    void HandleStreakChanged(int streak)
    {
        if (scoreHeat != null) scoreHeat.SetStreak(streak);
    }

    void HandleRunEnded(int finalScore)
    {
        if (finalScoreLabel != null) finalScoreLabel.text = finalScore.ToString("N0");
    }

    void Redraw(int score, int combo)
    {
        // Snapped, not counted up — same reasoning as ScoreHeat.SnapToStreak
        // above: a fresh run opening at 0 is not a loss of whatever the last
        // run ended on, so it shouldn't visually count DOWN to get there.
        SnapScore(score);
        SetCombo(combo);
    }

    // Count the label up (or down) from whatever it's currently showing to the
    // new total, instead of snapping. Restarting mid-flight continues from the
    // painted value (see displayedScore), so a fast run of Perfects reads as one
    // climb, not a stutter of little jumps.
    void SetScore(int score)
    {
        if (scoreLabel == null) return;

        if (countUpTween.isAlive) countUpTween.Stop();

        countUpTween = Tween.Custom(this, displayedScore, score, countUpDuration,
            (hud, v) =>
            {
                hud.displayedScore = Mathf.RoundToInt((float)v);
                hud.scoreLabel.text = hud.displayedScore.ToString("N0");
            }, countUpEase);
    }

    // Paint the label immediately with no tween — for a fresh run's opening
    // value, where there's nothing to animate FROM yet.
    void SnapScore(int score)
    {
        if (countUpTween.isAlive) countUpTween.Stop();

        displayedScore = score;
        if (scoreLabel != null) scoreLabel.text = score.ToString("N0");
    }

    // The heat finished cooling, so whatever it was keeping on screen can go.
    // Re-runs the visibility decision with the same number it already has —
    // SetCombo is idempotent and the only input that changed is the heat.
    void HandleHeatCooled()
    {
        if (subscribed != null) SetCombo(subscribed.Combo);
    }

    void SetCombo(int combo)
    {
        if (comboLabel == null) return;

        // Hidden at x1, no exceptions — x1 isn't a multiplier worth reading,
        // it's the absence of one, break animation or not.
        bool show = !hideComboAtOne || combo > 1;
        comboLabel.enabled = show;

        // Only write the string when it's actually visible — a hidden label
        // still costs the allocation if you format into it anyway.
        if (show) comboLabel.text = $"x{combo}";
    }
}
