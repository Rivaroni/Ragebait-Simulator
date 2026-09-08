using UnityEngine;
using PrimeTween;

// Reusable scale feel for any transform: squash into a shape, pop out and back,
// or spring home. Captures the resting scale on Awake so every tween is relative
// to whatever size the object was authored at.
//
// Usage:
//     juice.ScaleTo(new Vector3(1.15f, 0.8f, 1f), 0.08f);   // squash and hold
//     juice.PopAndReturn(new Vector3(1.25f, 1.25f, 1f), 0.12f); // out and back
//     juice.Hop(new Vector3(1.3f, 1.3f, 1f), 0.1f, 0.22f);   // fake a jump
//     juice.ReturnToRest();                                  // springy settle
//
// Only one animation runs at a time — a new call interrupts the old one, so
// rapid input can never stack tweens and drift the object's scale.
[DisallowMultipleComponent]
public class ScaleJuice : MonoBehaviour
{
    [Header("Target")]
    [Tooltip("Defaults to this GameObject's transform.")]
    public Transform target;

    [Header("Return To Rest")]
    public float returnDuration = 0.32f;
    public Ease returnEase = Ease.OutBack;

    [Header("Clock")]
    [Tooltip("Tick on real time instead of game time. Leave OFF for anything in " +
             "the world — gameplay juice should stop when the game stops, and a " +
             "hitstop or slow-mo is supposed to slow the squash with it.\n\n" +
             "Turn it ON for menu and HUD elements that animate while paused. " +
             "At Time.timeScale 0 a scaled tween doesn't run slowly, it doesn't " +
             "run at all — so a pause-menu pop would simply never happen.")]
    public bool useUnscaledTime = false;

    Vector3 baseScale;    // the authored resting scale
    Tween scaleTween;     // the single active scale tween
    Sequence scaleSeq;    // ...or the single active multi-step scale sequence

    // The resting scale everything is measured against.
    public Vector3 BaseScale => baseScale;

    void Awake()
    {
        if (target == null) target = transform;
        baseScale = target.localScale;
    }

    void OnDestroy()
    {
        StopCurrent();
    }

    // Overwrite the remembered resting scale (e.g. after a permanent size change).
    public void SetBaseScale(Vector3 scale) => baseScale = scale;

    // Scale to a multiple of the resting scale and stay there.
    public Tween ScaleTo(Vector3 multiplier, float duration, Ease ease = Ease.OutQuad)
    {
        return Play(Tween.Scale(target, Vector3.Scale(baseScale, multiplier), duration, ease,
                                useUnscaledTime: useUnscaledTime));
    }

    // Grow to a multiple of the resting scale then come straight back (yoyo).
    // Total time is duration * 2 — never shrinks below the resting scale.
    public Tween PopAndReturn(Vector3 multiplier, float duration, Ease ease = Ease.OutQuad)
    {
        return Play(Tween.Scale(target, Vector3.Scale(baseScale, multiplier), duration, ease, 2, CycleMode.Yoyo,
                                useUnscaledTime: useUnscaledTime));
    }

    // Additive punch that always resolves back to the resting scale.
    //
    // PunchScale captures the current scale when it's CREATED, so punching
    // while another tween is mid-flight would anchor to a half-finished scale
    // and leave the object permanently the wrong size. So we settle the scale
    // first — but by stopping and snapping, not by completing.
    //
    // The difference matters: Complete() fires the old tween's OnComplete, and
    // those callbacks do more than set a scale. PopVisibility hangs its
    // "deactivate the GameObject" on the end of a hide, so a punch landing
    // during a hide would have instantly switched the object off — the treat
    // vanishing the moment it got juiced.
    public Tween Punch(Vector3 strength, float duration)
    {
        SnapToRest();
        return Play(Tween.PunchScale(target, strength, duration, useUnscaledTime: useUnscaledTime));
    }

    // A hop faked entirely in scale — for top-down views, where lifting the
    // object up the Y axis would just slide it across the ground instead of
    // reading as a jump. Swelling means "closer to the camera", so a quick
    // scale up and a bouncy landing sells the hop from directly above.
    //
    // The landing uses OutBack, which undershoots past the resting scale before
    // settling — that dip is the squash of hitting the floor.
    public Sequence Hop(Vector3 peakMultiplier, float riseDuration, float landDuration,
                        Ease riseEase = Ease.OutQuad, Ease landEase = Ease.OutBack)
    {
        Vector3 peak = Vector3.Scale(baseScale, peakMultiplier);

        // The flag goes on the Sequence, not only on its children: a Sequence
        // owns the clock for everything inside it, and PrimeTween logs an error
        // and IGNORES a child that disagrees with its parent.
        return Play(Sequence.Create(useUnscaledTime: useUnscaledTime)
            .Group(Tween.Scale(target, peak, riseDuration, riseEase,
                               useUnscaledTime: useUnscaledTime))
            .Chain(Tween.Scale(target, baseScale, landDuration, landEase,
                               useUnscaledTime: useUnscaledTime)));
    }

    // Springy settle back to the resting scale.
    public Tween ReturnToRest()
    {
        return ReturnToRest(returnDuration, returnEase);
    }

    // Settle back to the resting scale with a one-off duration / ease.
    public Tween ReturnToRest(float duration, Ease ease)
    {
        return Play(Tween.Scale(target, baseScale, duration, ease,
                                useUnscaledTime: useUnscaledTime));
    }

    // Snap to rest with no tween.
    public void SnapToRest() => SnapTo(Vector3.one);

    // Snap instantly to a multiple of the resting scale (no tween).
    public void SnapTo(Vector3 multiplier)
    {
        StopCurrent();
        target.localScale = Vector3.Scale(baseScale, multiplier);
    }

    Tween Play(Tween next)
    {
        StopCurrent();
        scaleTween = next;
        return scaleTween;
    }

    Sequence Play(Sequence next)
    {
        StopCurrent();
        scaleSeq = next;
        return scaleSeq;
    }

    // Only one thing may drive the scale at a time, tween or sequence.
    void StopCurrent()
    {
        if (scaleTween.isAlive) scaleTween.Stop();
        if (scaleSeq.isAlive) scaleSeq.Stop();
    }
}
