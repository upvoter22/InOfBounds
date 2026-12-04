namespace InOfBounds.Features;

/// <summary>
/// Swim mode: swim through the air like you're underwater. Turning it on starts
/// free movement (FreeMovement, with collision unless noclip is also on) and
/// switches the animations to the underwater set (MotionAnimator). Purely
/// client-side — it never forces the game's diving state, which crashed the client
/// on dry land in testing.
/// </summary>
internal sealed class SwimMode
{
    public bool Enabled { get; private set; }

    public void SetEnabled(bool on) => Enabled = on;
}
