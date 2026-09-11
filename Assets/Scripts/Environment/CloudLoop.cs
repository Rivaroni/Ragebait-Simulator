using UnityEngine;
using PrimeTween;

// Endless scrolling cloud background. Every cloud under this GameObject
// drifts from Start toward End at the same speed, and the instant one
// crosses End it's shifted back by the exact Start-to-End distance — not
// snapped to Start itself. That distinction is what keeps it looping: the
// clouds are spaced out along the path already, and popping straight to
// Start would bunch every cloud into the same spot the moment it wrapped.
// Shifting by the full distance preserves whatever gap it had.
//
// Also freezes briefly on a Perfect — the same beat DogAttack hands to
// FlowerHowl, read here the same way: find the dog, listen for Perfect,
// react. A held frame on the background reads as the world catching its
// breath on the hit, not as clouds that broke.
public class CloudLoop : MonoBehaviour
{
    [Header("Path")]
    public Transform start;
    public Transform end;

    [Header("Motion")]
    [Tooltip("Units per second, same for every cloud.")]
    public float speed = 0.5f;

    [Tooltip("Left empty, this uses every direct child of this GameObject.")]
    public Transform[] clouds;

    [Header("Perfect Pause")]
    [Tooltip("Left empty, this finds the scene's DogAttack on Awake.")]
    public DogAttack dog;

    [Tooltip("How long the clouds hold still after a Perfect block.")]
    [Min(0f)] public float perfectPauseDuration = 0.6f;

    [Tooltip("Jolt on each cloud when the howl lands. Kept SHORTER than the " +
             "pause above so it settles back before the clouds start drifting " +
             "again — a bounce that's still resolving when movement resumes " +
             "would read as a stutter, not a startle.")]
    public Vector3 bounceStrength = new Vector3(0f, 0.15f, 0f);

    [Min(0.01f)] public float bounceDuration = 0.35f;
    [Min(0.01f)] public float bounceFrequency = 18f;

    Vector3 direction;
    float pathLength;
    float pauseTimer;

    void Awake()
    {
        if (clouds == null || clouds.Length == 0)
        {
            clouds = new Transform[transform.childCount];
            for (int i = 0; i < transform.childCount; i++)
                clouds[i] = transform.GetChild(i);
        }

        if (dog == null) dog = FindFirstObjectByType<DogAttack>();

        if (start == null || end == null)
        {
            Debug.LogWarning("[CloudLoop] Start or End not assigned — clouds will not move.", this);
            enabled = false;
            return;
        }

        Vector3 delta = end.position - start.position;
        pathLength = delta.magnitude;

        if (pathLength <= 0.0001f)
        {
            Debug.LogWarning("[CloudLoop] Start and End are at the same position.", this);
            enabled = false;
            return;
        }

        direction = delta / pathLength;
    }

    void OnEnable()
    {
        if (dog != null) dog.OnBlockResolved += HandleBlockResolved;
    }

    void OnDisable()
    {
        if (dog != null) dog.OnBlockResolved -= HandleBlockResolved;
    }

    void HandleBlockResolved(BlockResult result)
    {
        if (result != BlockResult.Perfect) return;

        pauseTimer = perfectPauseDuration;

        // One-shot punch per cloud — PrimeTween's default enableFalloff/cycles
        // returns each cloud to exactly the local position it started this
        // punch from, so there's nothing to restore by hand.
        if (bounceStrength == Vector3.zero) return;

        for (int i = 0; i < clouds.Length; i++)
        {
            if (clouds[i] != null)
                Tween.PunchLocalPosition(clouds[i], bounceStrength, bounceDuration, bounceFrequency);
        }
    }

    void Update()
    {
        if (pauseTimer > 0f)
        {
            pauseTimer -= Time.deltaTime;
            return;
        }

        Vector3 step = direction * (speed * Time.deltaTime);

        for (int i = 0; i < clouds.Length; i++)
        {
            Transform cloud = clouds[i];
            if (cloud == null) continue;

            cloud.position += step;

            // How far past Start this cloud has travelled, along the path
            // direction — not just distance, so a cloud can't wrap early
            // for sitting off to one side of the line.
            float travelled = Vector3.Dot(cloud.position - start.position, direction);
            if (travelled >= pathLength)
                cloud.position -= direction * pathLength;
        }
    }
}
