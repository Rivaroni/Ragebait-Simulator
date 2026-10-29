using UnityEngine;
using TMPro;
using PrimeTween;

// A test alternative to PopupText's fly-off-the-hand style: this one lives
// permanently at a fixed spot (e.g. an object placed on a world-space Canvas)
// and juices up IN PLACE every time it's shown — no arc, no drift, no pool.
//
// Point HandTap.worldPopup at one of these to fire it alongside the existing
// hand popup so both styles can be compared side by side.
[RequireComponent(typeof(TMP_Text))]
public class AnchoredPopupText : MonoBehaviour
{
    [Header("References")]
    public TMP_Text label; // auto-filled from this GameObject if left empty

    [Header("Anticipation (quick squash before the pop, sells the impact)")]
    public Vector3 anticipationScale = new Vector3(1.15f, 0.75f, 1f);
    public float anticipationDuration = 0.05f;

    [Header("Pop (rise past the resting size, then bounce back to it)")]
    public Vector3 peakScale = new Vector3(1.35f, 1.35f, 1f);
    public float riseDuration = 0.1f;
    public float landDuration = 0.22f;

    [Header("Wobble (rotation shake on landing)")]
    public float wobbleAngle = 12f;
    public float wobbleDuration = 0.32f;

    [Header("Hop (tiny lift on landing so it doesn't feel static)")]
    [Tooltip("Local-position units — the same tiny space as this object's own " +
             "anchoredPosition. Keep it small; a world-space Canvas is often " +
             "scaled so that even modest-looking numbers here read as huge.")]
    public float hopHeight = 0.08f;
    public float hopDuration = 0.32f;

    [Header("Hold + Fade")]
    public float holdDuration = 0.4f;
    public float fadeDuration = 0.25f;

    Vector3 baseScale; // the authored resting scale
    Vector3 pivotPos;  // the authored resting local position
    Sequence anim;     // squash -> rise -> land (+ wobble + hop) -> hold -> fade

    void Awake()
    {
        if (label == null) label = GetComponent<TMP_Text>();
        baseScale = transform.localScale;
        pivotPos = transform.localPosition;
        SetAlpha(0f); // hidden until the first Show()
    }

    void OnDestroy()
    {
        if (anim.isAlive) anim.Stop();
    }

    // Fire the popup right where it sits — no offset, no travel.
    public void Show(string message, Color color)
    {
        if (anim.isAlive) anim.Stop();

        if (label != null)
        {
            label.text = message;
            label.color = color;
        }

        // Reset in case a previous play was interrupted mid-wobble/mid-hop.
        transform.localScale = Vector3.zero;
        transform.localRotation = Quaternion.identity;
        transform.localPosition = pivotPos;
        SetAlpha(1f);

        Vector3 anticipation = Vector3.Scale(baseScale, anticipationScale);
        Vector3 peak = Vector3.Scale(baseScale, peakScale);

        anim = Sequence.Create()
            // Wind up with a quick counter-squash before committing to the pop.
            .Chain(Tween.Scale(transform, anticipation, anticipationDuration, Ease.OutQuad))
            // Overshoot past the resting size...
            .Chain(Tween.Scale(transform, peak, riseDuration, Ease.OutQuad))
            // ...then spring down to rest. OutBack dips slightly past baseScale
            // before settling, which reads as the landing squash.
            .Chain(Tween.Scale(transform, baseScale, landDuration, Ease.OutBack))
            // Rotation wobble and a tiny hop, both riding on top of the landing.
            .Group(Tween.PunchLocalRotation(transform, new Vector3(0f, 0f, wobbleAngle), wobbleDuration))
            .Group(Tween.PunchLocalPosition(transform, new Vector3(0f, hopHeight, 0f), hopDuration))
            .ChainDelay(holdDuration)
            .Chain(Tween.Custom(this, 1f, 0f, fadeDuration, (p, a) => p.SetAlpha(a), Ease.InQuad))
            .OnComplete(this, p => p.anim = default);
    }

    void SetAlpha(float a)
    {
        if (label != null) label.alpha = a;
    }
}
