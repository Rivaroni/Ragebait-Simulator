using UnityEngine;
using UnityEngine.InputSystem;
using PrimeTween;

// Attach this to your hand GameObject (the one with a SpriteRenderer).
public class HandTap : MonoBehaviour
{
    [Header("Hand Sprites")]
    public Sprite openHand;
    public Sprite closedHand;

    [Header("References")]
    public SpriteRenderer handRenderer; // the hand's SpriteRenderer
    public GameObject treat;            // the treat to hide
    public DogAttack dog;               // the dog we're blocking

    [Header("Timing")]
    public float reopenDelay = 0.5f;    // seconds the palm stays closed

    [Header("Grab Juice (PrimeTween)")]
    // Squash on close: wider + shorter for a snappy "clench" impact.
    public Vector3 closeSquash = new Vector3(1.15f, 0.8f, 1f);
    public float closeDuration = 0.08f;   // fast punch in
    public float openDuration = 0.32f;    // springy pop back out
    public float flashDuration = 0.5f;    // white flash fade-out on a successful block

    bool isClosed = false;              // true while grabbing; blocks new taps
    Vector3 baseScale;                 // resting scale we squash from / pop back to
    Color baseColor = Color.white;     // resting tint we flash back to
    Tween scaleTween;                  // active scale tween (so we can interrupt it)
    Tween flashTween;                  // active color flash (so we can interrupt it)

    void Start()
    {
        baseScale = transform.localScale;
        if (handRenderer != null)
            baseColor = handRenderer.color;

        // Make sure we start in the open state.
        if (handRenderer != null && openHand != null)
            handRenderer.sprite = openHand;
    }

    // Punchy white flash on a successful block, then fade back to rest.
    void FlashWhite()
    {
        if (handRenderer == null) return;

        handRenderer.color = Color.white;
        if (flashTween.isAlive) flashTween.Stop();
        flashTween = Tween.Color(handRenderer, baseColor, flashDuration, Ease.OutQuad);
    }

    void Update()
    {
        // Only allow a tap once the palm is back open.
        if (!isClosed && WasTapped())
            Grab();
    }

    // Returns true on a mouse click (editor/PC) or a screen touch (phone).
    bool WasTapped()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            return true;

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            return true;

        return false;
    }

    void Grab()
    {
        isClosed = true;

        if (handRenderer != null && closedHand != null)
            handRenderer.sprite = closedHand;

        if (treat != null)
            treat.SetActive(false);

        // Snappy squash-in on the grab.
        if (scaleTween.isAlive) scaleTween.Stop();
        scaleTween = Tween.Scale(transform, Vector3.Scale(baseScale, closeSquash), closeDuration, Ease.OutQuad);

        // Try to block the dog's current lunge and report the result.
        if (dog != null)
        {
            if (dog.RegisterBlock())
            {
                Debug.Log("SUCCESS — blocked the lunge!");
                FlashWhite();
            }
            else
                Debug.Log("Miss — nothing to block (tapped too early).");
        }

        Invoke(nameof(Reopen), reopenDelay);
    }

    void Reopen()
    {
        if (handRenderer != null && openHand != null)
            handRenderer.sprite = openHand;

        if (treat != null)
            treat.SetActive(true);

        // Springy pop back to resting scale — OutBack overshoots for that satisfying bounce.
        if (scaleTween.isAlive) scaleTween.Stop();
        scaleTween = Tween.Scale(transform, baseScale, openDuration, Ease.OutBack);

        isClosed = false;
    }
}
