using UnityEngine;

/// <summary>
/// Shared touch-control state consumed by gameplay input scripts.
/// Keyboard/desktop input remains authoritative alongside these values.
/// </summary>
public static class MobileTouchInput
{
    private static Vector2 moveAxis;
    private static int interactFrame = -1;
    private static bool controlsActive;

    /// <summary>True while the on-screen gameplay controls are visible/usable.</summary>
    public static bool ControlsActive => controlsActive;

    /// <summary>Virtual stick axis in range [-1, 1]. Zero when untouched.</summary>
    public static Vector2 MoveAxis => moveAxis;

    public static void SetControlsActive(bool active)
    {
        controlsActive = active;
        if (!active)
        {
            moveAxis = Vector2.zero;
            interactFrame = -1;
        }
    }

    public static void SetMoveAxis(Vector2 axis)
    {
        if (axis.sqrMagnitude > 1f)
            axis.Normalize();
        moveAxis = axis;
    }

    public static void ClearMoveAxis()
    {
        moveAxis = Vector2.zero;
    }

    /// <summary>Marks interact as pressed for the current frame (GetKeyDown-style).</summary>
    public static void NotifyInteractPressed()
    {
        interactFrame = Time.frameCount;
    }

    /// <summary>True once on the frame interact was pressed.</summary>
    public static bool GetInteractDown()
    {
        return interactFrame == Time.frameCount;
    }
}
