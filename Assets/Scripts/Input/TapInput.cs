using UnityEngine;
using UnityEngine.InputSystem;

// One place that answers "did the player tap this frame?" across mouse (editor
// and PC) and touch (phone). Static, so anything can ask without a reference:
//
//     if (TapInput.WasTappedThisFrame()) { ... }
//     if (TapInput.WasTappedThisFrame(out double when)) { ... }   // for timing
//
// Add new input sources (gamepad, keyboard, on-screen button) here once and
// every caller in the game picks them up for free.
public static class TapInput
{
    // The clock every tap is stamped against, and the one anything timing a
    // window should measure with. Two properties matter here:
    //
    //   * It's the Input System's own time base, so a touch's startTime can be
    //     compared against it directly.
    //   * It's REAL time, so slow-motion and hitstop (which this project is set
    //     up for — Feel is installed) can't stretch a reaction window out from
    //     under the player.
    public static double Now => Time.realtimeSinceStartupAsDouble;

    // A press started this frame.
    public static bool WasTappedThisFrame()
    {
        return WasTappedThisFrame(out _);
    }

    // A press started this frame, plus WHEN it actually happened.
    //
    // The distinction matters more than it looks. A plain per-frame check tells
    // you the tap was seen *this frame*, which can be most of a frame after the
    // finger landed — at 60fps that's up to 16ms of slop, and the Perfect band
    // is only ~83ms wide. Worse, the size of that error changes with frame
    // rate, so the same tap scores differently on different phones.
    //
    // The Input System stamps every touch with the time the OS reported it, so
    // on the platform that actually ships we can judge against the real moment
    // instead of the frame boundary that noticed it.
    public static bool WasTappedThisFrame(out double tapTime)
    {
        // Touch first: it's the shipping platform and the only source with a
        // per-event timestamp worth having.
        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
        {
            double stamp = Touchscreen.current.primaryTouch.startTime.ReadValue();

            // Guard against a driver that doesn't fill startTime in (it reads
            // 0) or reports one in the future — fall back to frame time, which
            // is no worse than what we had before.
            tapTime = (stamp > 0d && stamp <= Now) ? stamp : Now;
            return true;
        }

        // Mouse is editor/PC convenience. A button control carries no per-event
        // stamp, so frame time is genuinely all there is — fine, since nothing
        // is judged for score on a desktop build.
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
        {
            tapTime = Now;
            return true;
        }

        tapTime = 0d;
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
