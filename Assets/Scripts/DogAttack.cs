using System.Collections;
using UnityEngine;
using PrimeTween;

// Attach this to your dog GameObject (the one with the Animator).
// Drives the "isAttacking" / "isSuccessful" parameters so the dog lunges
// at random intervals and the player has to block in time.
public class DogAttack : MonoBehaviour
{
    [Header("References")]
    public Animator animator; // the dog's Animator (isAttacking, isSuccessful)

    [Header("Attack Timing")]
    // Random delay between attacks. Tuned as a sweet spot for a hyper-casual
    // mobile game: fast enough to stay tense, slow enough to stay fair.
    public float minDelay = 1.2f;   // shortest gap before the next lunge
    public float maxDelay = 2.5f;   // longest gap before the next lunge

    [Header("Block Window")]
    // The player's reaction window, counted from the lunge frame (see
    // StartAttackWindow). Keep it short for a snappy, mobile-friendly feel.
    public float attackWindow = 0.6f;
    // Safety net: if the lunge Animation Event never fires (e.g. not wired up
    // yet), open the window anyway after this long so the loop never stalls.
    public float lungeSafetyTimeout = 1f;

    [Header("Juice (PrimeTween)")]
    // Lunge: a forward pop as the dog commits to the attack.
    public Vector3 lungeStrength = new Vector3(0.25f, 0.25f, 0f);
    public float lungeDuration = 0.25f;
    // Recoil: micro punch when the player blocks the lunge.
    public Vector3 blockPunchStrength = new Vector3(0.12f, 0.12f, 0f);
    public float blockPunchDuration = 0.2f;
    // Success wiggle: happy little rotation shake when the dog gets the treat.
    public float successWiggle = 18f;   // degrees
    public float successDuration = 0.4f;

    bool blockedThisAttack = false; // true if the player blocked the current lunge
    bool attackActive = false;      // an attack sequence is underway (lunge → resolve)
    bool windowActive = false;      // the block window is open (lunge frame → resolve)
    Tween juiceTween;               // active punch/shake (so we can interrupt cleanly)

    void Start()
    {
        if (animator == null)
            animator = GetComponent<Animator>();

        StartCoroutine(AttackLoop());
    }

    // Complete any in-flight juice (snaps transform back to rest) before the next,
    // so overlapping punches never drift the dog's scale/rotation.
    void PlayJuice(Tween next)
    {
        if (juiceTween.isAlive) juiceTween.Complete();
        juiceTween = next;
    }

    // Main loop: wait a random beat, throw a lunge, wait for it to resolve, repeat.
    IEnumerator AttackLoop()
    {
        while (true)
        {
            yield return new WaitForSeconds(Random.Range(minDelay, maxDelay));
            BeginAttack();
            // Don't schedule the next attack until this one fully resolves.
            yield return new WaitUntil(() => !attackActive);
        }
    }

    // Kick off the lunge animation. The reaction window does NOT start here —
    // it starts when the lunge frame calls StartAttackWindow (see below).
    void BeginAttack()
    {
        attackActive = true;
        windowActive = false;
        blockedThisAttack = false;

        animator.SetBool("isAttacking", true);

        // Safety net in case the lunge Animation Event isn't wired up.
        StartCoroutine(LungeSafety());
    }

    // === Call this from an Animation Event on the exact lunge frame. ===
    // It opens the block window and fires the lunge juice, so the moment the
    // dog visually commits is the moment the player can react to.
    public void StartAttackWindow()
    {
        if (!attackActive || windowActive) return; // ignore stray / double calls

        windowActive = true;

        // Juice: pop forward as the lunge commits, right on the lunge frame.
        PlayJuice(Tween.PunchScale(transform, lungeStrength, lungeDuration));

        StartCoroutine(WindowTimer());
    }

    // Counts the reaction window from the lunge frame, then resolves the attack.
    IEnumerator WindowTimer()
    {
        yield return new WaitForSeconds(attackWindow);
        Resolve();
    }

    // If the lunge frame event never fires, open the window anyway so the game
    // stays playable and the attack loop never stalls.
    IEnumerator LungeSafety()
    {
        yield return new WaitForSeconds(lungeSafetyTimeout);
        if (attackActive && !windowActive)
            StartAttackWindow();
    }

    // Close the window and report the outcome.
    void Resolve()
    {
        windowActive = false;

        animator.SetBool("isSuccessful", !blockedThisAttack);
        animator.SetBool("isAttacking", false);

        // Log the miss here, since it's only known once the window closes
        // without a block (SUCCESS is logged by the blocker in HandTap).
        if (!blockedThisAttack)
        {
            Debug.Log("MISS — dog got the treat!");
            // Juice: happy wiggle when the dog scores the treat.
            PlayJuice(Tween.ShakeLocalRotation(transform, new Vector3(0f, 0f, successWiggle), successDuration));
        }

        attackActive = false;
    }

    // Call this from your block input (e.g. the player's tap/block script)
    // while the block window is open to defend against the current lunge.
    // Returns true if it actually blocked a live attack.
    public bool RegisterBlock()
    {
        if (windowActive && !blockedThisAttack)
        {
            blockedThisAttack = true;
            // Juice: micro recoil punch on contact when the block lands.
            PlayJuice(Tween.PunchScale(transform, blockPunchStrength, blockPunchDuration));
            return true;
        }

        return false;
    }
}
