using UnityEngine;
using PrimeTween;

// Juicy show/hide for any object: scales away with an anticipation dip on hide,
// then springs back with an overshoot on show. Deactivates the GameObject only
// AFTER the hide finishes, so the disappearance is actually visible.
//
// Usage — replaces SetActive(true/false):
//     pop.Hide();
//     pop.Show();
//     pop.SetShown(visible);
//     pop.Yank(thief.position);   // snatched away toward something, then hidden
//
// Show() always restores the object's home position and rotation, so a Yank
// that flings it across the screen still respawns it exactly where it started.
//
// Rides on ScaleJuice, so it always animates relative to the authored scale
// and never fights another scale tween on the same object.
[RequireComponent(typeof(ScaleJuice))]
public class PopVisibility : MonoBehaviour
{
    [Header("References")]
    [Tooltip("Defaults to the ScaleJuice on this GameObject.")]
    public ScaleJuice juice;

    [Header("Hide")]
    public float hideDuration = 0.14f;
    [Tooltip("InBack swells slightly before shrinking — reads as the object being snatched away.")]
    public Ease hideEase = Ease.InBack;
    [Tooltip("Deactivate the GameObject once the hide finishes.")]
    public bool deactivateWhenHidden = true;

    [Header("Show")]
    public float showDuration = 0.3f;
    [Tooltip("OutBack overshoots past full size — reads as the object popping back.")]
    public Ease showEase = Ease.OutBack;
    public float showDelay = 0f;

    [Header("Yank (snatched away)")]
    public float yankDuration = 0.3f;
    [Tooltip("How far along the way to the thief the object actually travels (0-1).")]
    [Range(0f, 1f)] public float yankTravel = 0.7f;
    [Tooltip("Degrees of Z spin while being yanked. 0 for no spin.")]
    public float yankSpin = 200f;
    public Ease yankMoveEase = Ease.InQuad;

    bool isShown = true;

    // Home is stored in LOCAL space, not world. The treat is parented to the
    // hand, and the hand moves — recoiling on a block, drifting with the layout
    // on another aspect ratio. A world-space home would respawn the treat at
    // whatever screen point the hand happened to occupy when this object first
    // woke up, so after one recoil the treat would come back detached from the
    // fingers holding it.
    Vector3 homeLocalPosition;
    Quaternion homeLocalRotation;
    Sequence yankSeq;          // active yank motion (position + spin)

    public bool IsShown => isShown;

    void Awake()
    {
        if (juice == null) juice = GetComponent<ScaleJuice>();
        isShown = gameObject.activeSelf;
        homeLocalPosition = transform.localPosition;
        homeLocalRotation = transform.localRotation;
    }

    void OnDestroy()
    {
        if (yankSeq.isAlive) yankSeq.Stop();
    }

    // Re-record where Show() should put the object back, in LOCAL space
    // (relative to the parent), matching what Awake captures.
    public void SetHome(Vector3 localPosition, Quaternion localRotation)
    {
        homeLocalPosition = localPosition;
        homeLocalRotation = localRotation;
    }

    public void SetShown(bool shown)
    {
        if (shown) Show();
        else Hide();
    }

    // Spring back into view from nothing.
    public void Show()
    {
        isShown = true;

        if (yankSeq.isAlive) yankSeq.Stop();

        gameObject.SetActive(true);
        transform.localPosition = homeLocalPosition;   // undo any yank travel/spin
        transform.localRotation = homeLocalRotation;
        juice.SnapTo(Vector3.zero);          // start collapsed...

        if (showDelay > 0f)
        {
            // Sit at zero for the delay, then pop (skipped if we get hidden again).
            Tween.Delay(this, showDelay, p =>
            {
                if (p.isShown) p.juice.ReturnToRest(p.showDuration, p.showEase);
            });
        }
        else
        {
            juice.ReturnToRest(showDuration, showEase);   // ...and pop back out
        }
    }

    // Shrink away, then (optionally) deactivate.
    public void Hide()
    {
        if (!gameObject.activeSelf)
        {
            isShown = false;
            return;
        }

        isShown = false;

        Tween hide = juice.ScaleTo(Vector3.zero, hideDuration, hideEase);
        if (deactivateWhenHidden)
        {
            // Only fires on natural completion — a Show() that interrupts the
            // hide stops the tween, so this can never deactivate mid-pop.
            hide.OnComplete(this, p =>
            {
                if (!p.isShown) p.gameObject.SetActive(false);
            });
        }
    }

    // Snatched away: shrinks while flying toward the thief with a spin, then
    // hides like a normal Hide(). Show() puts it back home afterwards.
    public void Yank(Vector3 thiefPosition)
    {
        if (!gameObject.activeSelf)
        {
            isShown = false;
            return;
        }

        isShown = false;

        Vector3 from = transform.position;
        Vector3 to = Vector3.Lerp(from, thiefPosition, yankTravel);
        Vector3 spinTo = transform.localEulerAngles + new Vector3(0f, 0f, yankSpin);

        // Scale is owned by ScaleJuice; position/rotation run alongside it.
        juice.ScaleTo(Vector3.zero, yankDuration, hideEase);

        if (yankSeq.isAlive) yankSeq.Stop();
        yankSeq = Sequence.Create(Tween.Position(transform, to, yankDuration, yankMoveEase))
            .Group(Tween.LocalEulerAngles(transform, transform.localEulerAngles, spinTo, yankDuration, Ease.InOutQuad))
            .OnComplete(this, p =>
            {
                if (!p.isShown && p.deactivateWhenHidden) p.gameObject.SetActive(false);
            });
    }
}
