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
                 "because the Weak is what cuts it.")]
        public int weakPoints = 10;

        [Tooltip("What a Weak Tease divides the multiplier by. 2 = halved. " +
                 "Rounds UP and never drops below 1, so a flinch costs you half " +
                 "the streak rather than all of it — only a whiff or a loss wipes " +
                 "it outright.")]
        public int weakComboDivisor = 2;

        [Tooltip("Highest the combo multiplier can climb.")]
        public int maxCombo = 10;

        [Tooltip("How much a Perfect adds to the multiplier.")]
        public int comboPerPerfect = 1;

        [Tooltip("Hearts the run starts with. A whiff costs one; hitting 0 ends " +
                 "the run exactly like the dog stealing the treat.")]
        public int startingLives = 3;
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

    // Hearts left. Only a whiff costs one — a real steal ends the run outright
    // regardless of how many are left, so this never gets read there.
    public int Lives { get; private set; }

    // ---- Events ------------------------------------------------------------
    // Fired AFTER the state has settled, always, so a handler that reads Score
    // and Combo off this object sees the finished numbers rather than a half
    // applied update.

    public event Action<int> OnScoreChanged;   // new total
    public event Action<int> OnComboChanged;   // new multiplier

    // Perfects in a row, every time the number moves — including the drop to 0.
    //
    // Deliberately NOT folded into OnComboChanged. Combo stops climbing at the
    // cap and stops firing with it, which is right for a multiplier readout and
    // useless for anything that wants to keep escalating past x10. This is the
    // number the score's heat is built on, so it has to keep counting to 20 and
    // beyond, and it has to announce the fall as loudly as the climb — the fall
    // is the beat the player is playing not to hear.
    public event Action<int> OnStreakChanged;  // perfects in a row, 0 when broken

    // The multiplier went DOWN. Fired alongside OnComboChanged rather than
    // instead of it, so a listener that just paints the number can ignore this
    // one while the sting (sound, shake, red flash) subscribes here and doesn't
    // have to compare against a value it cached itself.
    //
    // Covers a Weak's halving as well as an outright wipe — losing half a
    // streak is the same beat as losing all of it, only smaller.
    public event Action OnComboReset;

    // Lives left, every time a whiff spends one.
    public event Action<int> OnLivesChanged;

    // Points that were just awarded, and the multiplier they were awarded at —
    // this is what a floating "+400 x4" popup wants, and it can't be derived
    // from the total after the fact.
    public event Action<int, int> OnScored;    // (pointsAwarded, comboApplied)

    public RunState(Config config = null)
    {
        this.config = config ?? new Config();
        Lives = this.config.startingLives;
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

        // Streak first, score second. Not cosmetic ordering: the score's pop is
        // fired off OnScoreChanged and its size is read off the current heat, so
        // announcing the score first would make every pop one Perfect behind —
        // the twentieth Perfect would pop at nineteen's size, and the ceiling the
        // player just reached would never actually be seen.
        OnStreakChanged?.Invoke(PerfectStreak);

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
        // the design doc: banking a Weak is safe but cheap, and it costs you half
        // the multiplier you'd built. Multiplying it would make playing safe the
        // dominant strategy and delete the choice.
        Score += config.weakPoints;

        // Same order as AddPerfect, for the same reason and the opposite effect:
        // the heat has to be gone BEFORE the score pops, so a flinch's ten points
        // arrive on a cold label. A Weak that popped hot would look like a reward.
        //
        // Guarded so a Weak from a standing start doesn't announce a fall from 0
        // to 0 — the deflate is a real beat with a sound and a squash on it, and
        // playing it when nothing was lost would teach the player to ignore it.
        if (PerfectStreak != 0)
        {
            PerfectStreak = 0;
            OnStreakChanged?.Invoke(0);
        }

        OnScoreChanged?.Invoke(Score);
        OnScored?.Invoke(config.weakPoints, 1);

        // Halved, not wiped. A flinch is a mistake, not a catastrophe — and the
        // difference is what gives the three outcomes distinct weights: a Perfect
        // builds, a Weak sets you back, a whiff or a loss takes it all. Wiping
        // here would make a flinch and a whiff cost the same, and the player
        // would have no reason to reach for the save once they'd panicked.
        //
        // Rounds UP: x3 lands on x2 rather than x1, so a long streak survives a
        // couple of scares. Integer division alone would round DOWN and quietly
        // make the punishment harsher than the number in the inspector says.
        int divisor = Mathf.Max(1, config.weakComboDivisor);
        int next = Mathf.Max(1, Mathf.CeilToInt(Combo / (float)divisor));

        if (next != Combo)
        {
            Combo = next;
            OnComboChanged?.Invoke(Combo);
            OnComboReset?.Invoke();   // separate event: this is a "you lost something" beat
        }
    }

    // Wipe the multiplier outright, with no points either way.
    //
    // This is the whiff and the loss — mistakes that aren't an exchange with the
    // dog at all, so they can't go through Apply(), which only speaks in block
    // verdicts. Kept as one method rather than two because "you have nothing
    // left" should look identical however you got there.
    //
    // PerfectStreak goes with it. It's the same streak by another name, and a
    // BestStreak that survived a whiff would be measuring something the player
    // didn't do.
    public void ClearCombo()
    {
        // Announced before the early-out below, and on its own terms. The streak
        // and the multiplier are not the same number — with a low maxCombo the
        // combo can already be sitting at the cap while the streak is still
        // climbing, and letting the "nothing to lose" test speak for both would
        // silently swallow the loss of a twenty-Perfect run.
        if (PerfectStreak != 0)
        {
            PerfectStreak = 0;
            OnStreakChanged?.Invoke(0);
        }

        if (Combo == 1) return;   // nothing to lose — don't fire a sting for it

        Combo = 1;
        OnComboChanged?.Invoke(Combo);
        OnComboReset?.Invoke();
    }

    // Spend one heart on a whiff. Returns true once that was the last one — the
    // caller's cue to end the run exactly like a stolen treat.
    public bool LoseLife()
    {
        if (Lives <= 0) return true;

        Lives--;
        OnLivesChanged?.Invoke(Lives);
        return Lives <= 0;
    }
}
