using UnityEngine;
using UnityEngine.InputSystem;

// Attach this to your hand GameObject (the one with a SpriteRenderer).
public class HandTap : MonoBehaviour
{
    [Header("Hand Sprites")]
    public Sprite openHand;
    public Sprite closedHand;

    [Header("References")]
    public SpriteRenderer handRenderer; // the hand's SpriteRenderer
    public GameObject treat;            // the treat to hide

    [Header("Timing")]
    public float reopenDelay = 0.5f;    // seconds the palm stays closed

    bool isClosed = false;              // true while grabbing; blocks new taps

    void Start()
    {
        // Make sure we start in the open state.
        if (handRenderer != null && openHand != null)
            handRenderer.sprite = openHand;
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

        Invoke(nameof(Reopen), reopenDelay);
    }

    void Reopen()
    {
        if (handRenderer != null && openHand != null)
            handRenderer.sprite = openHand;

        if (treat != null)
            treat.SetActive(true);

        isClosed = false;
    }
}
