using UnityEngine;

// One attack the dog knows how to throw.
//
// The number that matters most here is `attackWindow`, and it is MEASURED off
// the animation, not guessed:
//
//     attackWindow = (contact frame - lunge event frame) / clip frame rate
//
// i.e. how long it takes, in the clip, for the jaws to travel from the frame
// that fires StartAttackWindow to the frame they reach the treat. Get that
// right and the window closes at the exact moment the dog visually arrives,
// which is the only setting that doesn't feel like a lie to the player.
//
// Everything about PRECISION — how tight Perfect is, how the fairness floor
// works — stays global on DogAttack. The reaction budget varies per attack;
// the precision demanded never does. That split is what makes adding attack #7
// a measurement and a list entry rather than a tuning pass.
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

    // ---- Lead-in -----------------------------------------------------------
    //
    // The pause BEFORE this attack fires, not after it. Two reasons it's the
    // before-gap:
    //
    // 1. It gives each attack a rhythm signature the player can learn. A sneaky
    //    sniff can creep in after a long uneasy pause; a snap can arrive almost
    //    on top of the last one. That's character, and it feeds the memorisation
    //    loop instead of being noise.
    //
    // 2. The attack is chosen BEFORE the wait, which leaves a slot to play a
    //    tell during the lead-in later. Picking after the wait would close that
    //    door permanently.
    //
    // Leave both at 0 to inherit the dog's default gap — most attacks won't
    // need their own.
    [Header("Lead-in (0 = use the dog's default gap)")]
    [Tooltip("Shortest pause before this attack fires.")]
    [Min(0f)] public float minDelay = 0f;

    [Tooltip("Longest pause before this attack fires.")]
    [Min(0f)] public float maxDelay = 0f;

    // True when this attack wants its own pacing rather than the dog's default.
    public bool HasCustomDelay => maxDelay > 0f;
}
