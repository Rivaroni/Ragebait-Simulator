using TMPro;
using UnityEngine;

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
    [Tooltip("Optional pop on the score label each time it changes.")]
    public ScaleJuice scoreJuice;

    public Vector3 scorePop = new Vector3(1.15f, 1.15f, 1f);
    public float scorePopDuration = 0.12f;

    [Header("Format")]
    [Tooltip("Hide the combo label entirely while the multiplier is x1. One less " +
             "thing on screen during the part of the run where nothing is at stake.")]
    public bool hideComboAtOne = true;

    // The run currently subscribed to. Held so the handlers can be detached from
    // the OLD run when a new one starts — without this, every retry adds another
    // live subscription to an object that never goes away, and the labels start
    // getting written several times per event.
    RunState subscribed;

    void Awake()
    {
        if (manager == null) manager = FindFirstObjectByType<GameManager>();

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
        }

        subscribed = run;

        if (subscribed != null)
        {
            subscribed.OnScoreChanged += HandleScoreChanged;
            subscribed.OnComboChanged += HandleComboChanged;

            // Paint the opening values by hand. The events only fire on CHANGE,
            // so a fresh run at 0 / x1 would otherwise leave the labels showing
            // the last run's final numbers until the first block landed.
            Redraw(subscribed.Score, subscribed.Combo);
        }
    }

    void HandleScoreChanged(int score)
    {
        SetScore(score);

        if (scoreJuice != null) scoreJuice.PopAndReturn(scorePop, scorePopDuration);
    }

    void HandleComboChanged(int combo)
    {
        SetCombo(combo);
    }

    void HandleRunEnded(int finalScore)
    {
        if (finalScoreLabel != null) finalScoreLabel.text = finalScore.ToString("N0");
    }

    void Redraw(int score, int combo)
    {
        SetScore(score);
        SetCombo(combo);
    }

    void SetScore(int score)
    {
        if (scoreLabel != null) scoreLabel.text = score.ToString("N0");
    }

    void SetCombo(int combo)
    {
        if (comboLabel == null) return;

        bool show = !hideComboAtOne || combo > 1;
        comboLabel.enabled = show;

        // Only write the string when it's actually visible — a hidden label
        // still costs the allocation if you format into it anyway.
        if (show) comboLabel.text = $"x{combo}";
    }
}
