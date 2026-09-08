using UnityEngine;
using TMPro;
using PrimeTween;

// A one-shot floating text that pops in with PrimeTween, drifts up, fades, and
// returns itself to the pool. Spawn one with Pooling.Spawn() and call Show().
//
// Pooled objects get reused, so this recycles cleanly: every animation it owns
// is tracked and killed on despawn, otherwise a leftover tween from a previous
// life would fade or despawn the text mid-flight on its next one.
[RequireComponent(typeof(TMP_Text))]
public class PopupText : MonoBehaviour, IPoolable
{
    [Header("References")]
    public TMP_Text label; // auto-filled from this GameObject if left empty

    [Header("Pop In (PrimeTween)")]
    // We pop up to the prefab's own resting scale (captured in Awake), so
    // whatever size you author the prefab at is what it pops to.
    public float popDuration = 0.25f;

    Vector3 baseScale; // the prefab's authored localScale

    [Header("Jump (arc to the offset)")]
    public float jumpDuration = 0.28f;  // time to arc from the pivot up to the offset

    [Header("Float + Fade (after the jump)")]
    public float riseDistance = 0.5f;   // how far it keeps drifting up after landing
    public float lifetime = 0.6f;       // seconds of drift before it starts fading
    public float fadeDuration = 0.25f;  // fade-out time at the end

    Tween popTween;    // the scale pop-in
    Sequence anim;     // jump → drift → fade → despawn

    void Awake()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        baseScale = transform.localScale; // remember the authored size
    }

    // Kick off the whole pop-in → arc jump → float up → fade → despawn lifecycle.
    // Spawn the popup ON the hand's pivot; jumpOffset is where it arcs to.
    public void Show(string message, Vector3 jumpOffset, Color color)
    {
        StopAnimations();   // safe if this object was just recycled

        if (label != null)
        {
            label.text = message;
            label.color = color; // tint before we drive alpha for the fade
        }

        // Start right on the hand pivot (wherever we were placed).
        Vector3 startPos = transform.localPosition;
        Vector3 landPos = startPos + jumpOffset;                 // top of the arc
        Vector3 driftPos = landPos + Vector3.up * riseDistance;  // where it floats to

        // Start invisible + collapsed, then punch in.
        transform.localScale = Vector3.zero;
        SetAlpha(1f);

        popTween = Tween.Scale(transform, baseScale, popDuration, Ease.OutBack);

        anim = Sequence.Create()
            // Arc jump: spring from the pivot up to the offset (OutBack overshoot).
            .Chain(Tween.LocalPosition(transform, landPos, jumpDuration, Ease.OutBack))
            // Then keep floating gently upward...
            .Chain(Tween.LocalPosition(transform, driftPos, lifetime + fadeDuration, Ease.OutCubic))
            // ...fading out over the tail of that float.
            // Passing `this` as the target and a static lambda keeps this
            // allocation-free. The method-group form (`SetAlpha`) allocates a
            // fresh delegate per popup, and popups spawn on exactly the frames
            // the game is grading taps to the millisecond.
            .Group(Tween.Custom(this, 1f, 0f, fadeDuration, (p, a) => p.SetAlpha(a), Ease.InQuad, startDelay: lifetime))
            // Back to the pool instead of Destroy — no GC, no hitch. Clear the
            // handles first so the despawn doesn't try to Stop() the very
            // sequence that's currently completing.
            .OnComplete(this, p =>
            {
                p.anim = default;
                p.popTween = default;
                Pooling.Despawn(p);
            });
    }

    // IPoolable — called by the pool just before this object is parked.
    public void OnDespawned()
    {
        StopAnimations();
        SetAlpha(0f);
    }

    // IPoolable — Show() does the real setup, so there's nothing to do here.
    public void OnSpawned() { }

    void StopAnimations()
    {
        if (popTween.isAlive) popTween.Stop();
        if (anim.isAlive) anim.Stop();
    }

    void SetAlpha(float a)
    {
        if (label == null) return;
        label.alpha = a;
    }
}
