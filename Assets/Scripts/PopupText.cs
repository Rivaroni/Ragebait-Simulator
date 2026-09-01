using UnityEngine;
using TMPro;
using PrimeTween;

// A one-shot floating text that pops in with PrimeTween, drifts up, fades,
// and destroys itself. Spawn one from a prefab and call Show("...").
[RequireComponent(typeof(TMP_Text))]
public class PopupText : MonoBehaviour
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

    void Awake()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        baseScale = transform.localScale; // remember the authored size
    }

    // Kick off the whole pop-in → arc jump → float up → fade → destroy lifecycle.
    // Spawn the popup ON the hand's pivot; jumpOffset is where it arcs to.
    public void Show(string message, Vector3 jumpOffset, Color color)
    {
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

        Tween.Scale(transform, baseScale, popDuration, Ease.OutBack);

        Sequence.Create()
            // Arc jump: spring from the pivot up to the offset (OutBack overshoot).
            .Chain(Tween.LocalPosition(transform, landPos, jumpDuration, Ease.OutBack))
            // Then keep floating gently upward...
            .Chain(Tween.LocalPosition(transform, driftPos, lifetime + fadeDuration, Ease.OutCubic))
            // ...fading out over the tail of that float.
            .Group(Tween.Custom(1f, 0f, fadeDuration, SetAlpha, Ease.InQuad, startDelay: lifetime))
            .OnComplete(() => Destroy(gameObject));
    }

    void SetAlpha(float a)
    {
        if (label == null) return;
        label.alpha = a;
    }
}
