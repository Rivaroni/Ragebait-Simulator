using UnityEngine;
using PrimeTween;

// The flame sitting behind the combo readout. Sized off Combo itself, not the
// Perfect streak — a Weak halves Combo without wiping it to x1, so this
// breathes down to the smaller size instead of snuffing out completely.
// Combo <= 1 is the one state that gets no flame at all, same as ScoreHUD
// hiding the combo label at x1: not a multiplier worth showing.
[RequireComponent(typeof(SpriteRenderer))]
public class ComboFlame : MonoBehaviour
{
    [Header("Refs")]
    [Tooltip("Left empty, this finds the scene's GameManager on Awake.")]
    public GameManager manager;

    [Tooltip("Left empty, this uses the SpriteRenderer on this GameObject.")]
    public SpriteRenderer spriteRenderer;

    [Header("Size — follows Combo")]
    [Tooltip("Combo value for the flame's biggest size. Match this to " +
             "RunState.Config.maxCombo.")]
    [Min(2)] public int comboForMaxSize = 10;

    [Tooltip("Biggest size as a multiple of the flame's authored (rest) scale.")]
    [Min(1f)] public float maxScaleMultiplier = 1.5f;

    [Tooltip("How long the flame takes to settle on its new size after Combo " +
             "changes.")]
    [Min(0f)] public float resizeDuration = 0.22f;

    [Tooltip("OutBack overshoots on the way up — a lurch rather than a slide.")]
    public Ease growEase = Ease.OutBack;

    [Tooltip("No overshoot on the way down — a shrink easing past its target " +
             "and back reads as a bounce, not a loss.")]
    public Ease shrinkEase = Ease.OutQuad;

    [Header("Shake (growing only)")]
    [Tooltip("Position jitter on the first Perfect of a fresh streak.")]
    public Vector3 shakeAtStart = new Vector3(0.03f, 0.03f, 0f);

    [Tooltip("Position jitter at a maxed Combo.")]
    public Vector3 shakeAtMax = new Vector3(0.18f, 0.14f, 0f);

    [Tooltip("Degrees of Z wobble at a maxed Combo.")]
    public float shakeTiltAtMax = 10f;

    [Min(0.01f)] public float shakeFrequency = 22f;

    [Header("Dissolve — Combo back to x1")]
    [Min(0f)] public float dissolveDuration = 0.3f;
    public Ease dissolveEase = Ease.InBack;

    [Header("Clock")]
    public bool useUnscaledTime = true;

    RunState subscribed;
    int lastCombo = 1;

    Vector3 restScale;
    Sequence flameSeq;

    void Awake()
    {
        if (manager == null) manager = FindFirstObjectByType<GameManager>();
        if (spriteRenderer == null) spriteRenderer = GetComponent<SpriteRenderer>();

        restScale = transform.localScale;
    }

    void OnEnable()
    {
        if (manager == null) return;

        manager.OnStateChanged += HandleStateChanged;
        Bind(manager.Run);
    }

    void OnDisable()
    {
        if (manager != null) manager.OnStateChanged -= HandleStateChanged;
        Bind(null);
    }

    void HandleStateChanged(GameManager.State state)
    {
        if (manager != null) Bind(manager.Run);
    }

    void Bind(RunState run)
    {
        if (subscribed == run) return;

        if (subscribed != null) subscribed.OnComboChanged -= HandleComboChanged;

        subscribed = run;
        lastCombo = 1;
        SnapHidden();

        if (subscribed != null) subscribed.OnComboChanged += HandleComboChanged;
    }

    void SnapHidden()
    {
        if (flameSeq.isAlive) flameSeq.Stop();

        transform.localScale = Vector3.zero;
        if (spriteRenderer != null)
        {
            Color c = spriteRenderer.color;
            c.a = 0f;
            spriteRenderer.color = c;
        }
    }

    void HandleComboChanged(int combo)
    {
        int previous = lastCombo;
        lastCombo = combo;

        if (combo <= 1)
        {
            Dissolve();
            return;
        }

        Resize(combo, growing: combo > previous);
    }

    // Plain clamped lerp, no curve — the previous version's AnimationCurve
    // could overshoot past 1 (or dip below its neighbour) depending on the
    // tangents, which is what made the flame occasionally balloon then snap
    // back down a step later. A straight 0-1 ramp can't do either.
    void Resize(int combo, bool growing)
    {
        if (flameSeq.isAlive) flameSeq.Stop();

        float t = Mathf.Clamp01((combo - 1) / (float)Mathf.Max(1, comboForMaxSize - 1));
        Vector3 target = Vector3.Lerp(restScale, restScale * maxScaleMultiplier, t);

        flameSeq = Sequence.Create(useUnscaledTime: useUnscaledTime)
            .Group(Tween.Scale(transform, target, resizeDuration, growing ? growEase : shrinkEase));

        if (spriteRenderer != null)
            flameSeq.Group(Tween.Alpha(spriteRenderer, 1f, resizeDuration, Ease.OutQuad));

        // Shake is reward juice for growing, not something a shrink earns.
        if (!growing) return;

        Vector3 shakeStrength = Vector3.Lerp(shakeAtStart, shakeAtMax, t);
        if (shakeStrength != Vector3.zero)
            flameSeq.Group(Tween.ShakeLocalPosition(transform, shakeStrength, resizeDuration, shakeFrequency));

        float tilt = shakeTiltAtMax * t;
        if (tilt > 0f)
            flameSeq.Group(Tween.ShakeLocalRotation(transform, new Vector3(0f, 0f, tilt), resizeDuration, shakeFrequency * 0.7f));
    }

    void Dissolve()
    {
        if (flameSeq.isAlive) flameSeq.Stop();

        flameSeq = Sequence.Create(useUnscaledTime: useUnscaledTime)
            .Group(Tween.Scale(transform, Vector3.zero, dissolveDuration, dissolveEase));

        if (spriteRenderer != null)
            flameSeq.Group(Tween.Alpha(spriteRenderer, 0f, dissolveDuration, Ease.InQuad));
    }
}
