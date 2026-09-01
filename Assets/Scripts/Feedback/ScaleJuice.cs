using UnityEngine;
using PrimeTween;

// Reusable scale feel for any transform: squash into a shape, pop out and back,
// or spring home. Captures the resting scale on Awake so every tween is relative
// to whatever size the object was authored at.
//
// Usage:
//     juice.ScaleTo(new Vector3(1.15f, 0.8f, 1f), 0.08f);   // squash and hold
//     juice.PopAndReturn(new Vector3(1.25f, 1.25f, 1f), 0.12f); // out and back
//     juice.ReturnToRest();                                  // springy settle
//
// Only one tween runs at a time — a new call interrupts the old one, so rapid
// input can never stack tweens and drift the object's scale.
[DisallowMultipleComponent]
public class ScaleJuice : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Defaults to this GameObject's transform.")]
    public Transform target;

    [Header("Return To Rest")]
    public float returnDuration = 0.32f;
    public Ease returnEase = Ease.OutBack;

    Vector3 baseScale;  // the authored resting scale
    Tween scaleTween;   // the single active scale tween

    // The resting scale everything is measured against.
    public Vector3 BaseScale => baseScale;

    void Awake()
    {
        if (target == null) target = transform;
        baseScale = target.localScale;
    }

    void OnDestroy()
    {
        if (scaleTween.isAlive) scaleTween.Stop();
    }

    // Overwrite the remembered resting scale (e.g. after a permanent size change).
    public void SetBaseScale(Vector3 scale) => baseScale = scale;

    // Scale to a multiple of the resting scale and stay there.
    public Tween ScaleTo(Vector3 multiplier, float duration, Ease ease = Ease.OutQuad)
    {
        return Play(Tween.Scale(target, Vector3.Scale(baseScale, multiplier), duration, ease));
    }

    // Grow to a multiple of the resting scale then come straight back (yoyo).
    // Total time is duration * 2 — never shrinks below the resting scale.
    public Tween PopAndReturn(Vector3 multiplier, float duration, Ease ease = Ease.OutQuad)
    {
        return Play(Tween.Scale(target, Vector3.Scale(baseScale, multiplier), duration, ease, 2, CycleMode.Yoyo));
    }

    // Additive punch that always resolves back to the current scale. Completes
    // any in-flight tween first (snaps to its end) so overlapping punches can
    // never drift the object's scale.
    public Tween Punch(Vector3 strength, float duration)
    {
        // Finish the previous tween BEFORE creating the punch — PunchScale
        // captures the current scale on creation, so punching mid-tween would
        // otherwise anchor to a half-finished scale and drift.
        if (scaleTween.isAlive) scaleTween.Complete();
        return Play(Tween.PunchScale(target, strength, duration));
    }

    // Springy settle back to the resting scale.
    public Tween ReturnToRest()
    {
        return Play(Tween.Scale(target, baseScale, returnDuration, returnEase));
    }

    // Snap to rest with no tween.
    public void SnapToRest()
    {
        if (scaleTween.isAlive) scaleTween.Stop();
        target.localScale = baseScale;
    }

    Tween Play(Tween next)
    {
        if (scaleTween.isAlive) scaleTween.Stop();
        scaleTween = next;
        return scaleTween;
    }
}
