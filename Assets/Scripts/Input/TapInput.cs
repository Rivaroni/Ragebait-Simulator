using UnityEngine;
using UnityEngine.InputSystem;

// One place that answers "did the player tap this frame?" across mouse (editor
// and PC) and touch (phone). Static, so anything can ask without a reference:
//
//     if (TapInput.WasTappedThisFrame()) { ... }
//
// Add new input sources (gamepad, keyboard, on-screen button) here once and
// every caller in the game picks them up for free.
public static class TapInput
{
    // A press started this frame.
    public static bool WasTappedThisFrame()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            return true;

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            return true;

        return false;
    }

    // A press ended this frame — for hold-and-release mechanics.
    public static bool WasReleasedThisFrame()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasReleasedThisFrame)
            return true;

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasReleasedThisFrame)
            return true;

        return false;
    }

    // A press is currently being held.
    public static bool IsHeld()
    {
        if (Mouse.current != null && Mouse.current.leftButton.isPressed)
            return true;

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            return true;

        return false;
    }

    // Screen-space position of the current pointer (touch wins if both exist).
    public static Vector2 PointerPosition()
    {
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.isPressed)
            return Touchscreen.current.primaryTouch.position.ReadValue();

        if (Mouse.current != null)
            return Mouse.current.position.ReadValue();

        return Vector2.zero;
    }
}
