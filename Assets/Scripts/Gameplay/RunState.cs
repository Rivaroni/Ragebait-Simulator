using System;
using UnityEngine;

// The score and combo for ONE run. Deliberately a plain C# class — not a
// MonoBehaviour, not a ScriptableObject, not a singleton.
//
// That choice is the whole point. A ScoreManager component would live in the
// scene forever and would need a Reset() that remembers to clear every field it
// owns; the day someone adds a field and forgets to clear it, score leaks across
// a retry and it's a miserable bug to find. A run is a lifetime, so it gets an
// object: GameManager throws this one away and news up another, and "reset" is
// something the garbage collector does correctly for free.
//
// It also has no reference to the UI, the audio, or the juice. Everything that
// wants to react subscribes to the events below, which is what makes adding a
// fourth or fifth reaction later a one-line job instead of an edit in here.
public class RunState
{
    // ---- Rules -------------------------------------------------------------
    // Passed in rather than hardcoded, so these can be lifted into a
    // ScriptableObject (per the design doc's data layer) without touching a line
    // of the logic below.
    [Serializable]
    public class Config
    {
        [Tooltip("Base points for a Perfect Ragebait, BEFORE the multiplier.")]
        public int perfectPoints = 100;

        [Tooltip("Points for a Weak Tease. Flat — the multiplier does not apply, " +
                 "because the Weak is what resets it.")]
        public int weakPoints = 10;

        [Tooltip("Highest the combo multiplier can climb.")]
        public int maxCombo = 10;

        [Tooltip("How much a Perfect adds to the multiplier.")]
        public int comboPerPerfect = 1;
    }

    readonly Config config;

    // ---- State -------------------------------------------------------------

    public int Score { get; private set; }

    // Starts at 1, not 0 — it's a multiplier, and a run that opens at x0 would
    // score nothing for the first Perfect.
    public int Combo { get; private set; } = 1;

    // Perfects in a row, for a "best streak" stat later. Distinct from Combo,
    // which stops climbing at the cap while this keeps counting.
    public int PerfectStreak { get; private set; }
    public int BestStreak { get; private set; }

    // ---- Events ------------------------------------------------------------
    // Fired AFTER the state has settled, always, so a handler that reads Score
    // and Combo off this object sees the finished numbers rather than a half
    // applied update.

    public event Action<int> OnScoreChanged;   // new total
    public event Action<int> OnComboChanged;   // new multiplier
    public event Action OnComboReset;          // multiplier knocked back to 1

    // Points that were just awarded, and the multiplier they were awarded at —
    // this is what a floating "+400 x4" popup wants, and it can't be derived
    // from the total after the fact.
    public event Action<int, int> OnScored;    // (pointsAwarded, comboApplied)

    public RunState(Config config = null)
    {
        this.config = config ?? new Config();
    }

    // The single entry point for scoring. Takes the dog's verdict directly, so
    // the scoring rules live in exactly one place and nothing upstream has to
    // know what a Perfect is worth.
    //
    // Late is accepted and deliberately does nothing: the run is about to end on
    // the steal that follows it, and awarding or resetting anything here would
    // just be state churn nobody sees. It's handled explicitly rather than
    // falling through so the omission reads as a decision, not an oversight.
    public void Apply(BlockResult result)
    {
        switch (result)
        {
            case BlockResult.Perfect:
                AddPerfect();
                break;

            case BlockResult.Weak:
                AddWeak();
                break;

            case BlockResult.Late:
            case BlockResult.None:
            default:
                break;
        }
    }

    void AddPerfect()
    {
        // Score at the CURRENT multiplier, then raise it. The other order would
        // pay the bonus for a Perfect the player hasn't landed yet, and would
        // make the first Perfect of a run worth x2.
        int awarded = config.perfectPoints * Combo;
        Score += awarded;

        PerfectStreak++;
        if (PerfectStreak > BestStreak) BestStreak = PerfectStreak;

        OnScoreChanged?.Invoke(Score);
        OnScored?.Invoke(awarded, Combo);

        int next = Mathf.Min(Combo + config.comboPerPerfect, config.maxCombo);
        if (next != Combo)
        {
            Combo = next;
            OnComboChanged?.Invoke(Combo);
        }
        // At the cap: no event. Firing an "increased" event for a value that
        // didn't increase would make the UI flash a bump on every Perfect
        // forever, and the cap would stop reading as a cap.
    }

    void AddWeak()
    {
        // Flat, and pointedly not multiplied. This is the risk/reward hinge from
        // the design doc: banking a Weak is safe but cheap, and it costs you the
        // multiplier you'd built. Multiplying it would make playing safe the
        // dominant strategy and delete the choice.
        Score += config.weakPoints;

        PerfectStreak = 0;

        OnScoreChanged?.Invoke(Score);
        OnScored?.Invoke(config.weakPoints, 1);

        if (Combo != 1)
        {
            Combo = 1;
            OnComboChanged?.Invoke(Combo);
            OnComboReset?.Invoke();   // separate event: this is a "you lost something" beat
        }
    }
}
