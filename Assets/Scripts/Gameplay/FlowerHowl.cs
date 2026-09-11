using UnityEngine;
using PrimeTween;

// Drives one flower's "isHowling" bool off the dog's Perfect blocks. Fully
// self-contained: drop this on any flower with an Animator that declares
// isHowling and it finds the dog and wires itself up on Awake. Ten flowers
// means ten of these components and nothing else — no shared array to keep in
// sync, no central controller that has to learn about a flower when it's
// added to the scene.
[RequireComponent(typeof(Animator))]
public class FlowerHowl : MonoBehaviour
{
    [Tooltip("Left empty, this finds the scene's DogAttack on Awake.")]
    public DogAttack dog;

    [Header("Bounce")]
    [Tooltip("Jolt on the flower itself the instant the howl lands — the " +
             "sound is loud enough to startle the thing standing next to it.")]
    public Vector3 bounceStrength = new Vector3(0f, 0.12f, 0f);

    [Min(0.01f)] public float bounceDuration = 0.35f;
    [Min(0.01f)] public float bounceFrequency = 18f;

    // Cached hash — SetBool with a string re-hashes the name every call.
    static readonly int IsHowlingHash = Animator.StringToHash("isHowling");

    Animator animator;

    void Awake()
    {
        animator = GetComponent<Animator>();

        if (dog == null) dog = FindFirstObjectByType<DogAttack>();

        if (dog == null)
            Debug.LogWarning("[FlowerHowl] No DogAttack in the scene — this flower will " +
                             "never howl.", this);
    }

    void OnEnable()
    {
        if (dog == null) return;

        dog.OnBlockResolved += HandleBlockResolved;
        dog.OnAttackSettled += HandleAttackSettled;
    }

    void OnDisable()
    {
        if (dog == null) return;

        dog.OnBlockResolved -= HandleBlockResolved;
        dog.OnAttackSettled -= HandleAttackSettled;
    }

    // Perfect only — a Weak still saved the treat but isn't the beat this is
    // for. Late and None never reach here as Perfect, so no extra filtering.
    void HandleBlockResolved(BlockResult result)
    {
        if (result != BlockResult.Perfect) return;

        animator.SetBool(IsHowlingHash, true);

        if (bounceStrength != Vector3.zero)
            Tween.PunchLocalPosition(transform, bounceStrength, bounceDuration, bounceFrequency);
    }

    // Fired once the dog is blocked and back on its way to idle — see
    // DogAttack.OnAttackSettled for why a steal never reaches this.
    void HandleAttackSettled()
    {
        animator.SetBool(IsHowlingHash, false);
    }
}
