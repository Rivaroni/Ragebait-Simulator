// How well a block landed. Ordered worst → best, so "did it actually block?"
// is just `result > BlockResult.None`.
//
// Lives in its own file because both sides of the exchange speak it — DogAttack
// produces it, HandTap consumes it — so it belongs to neither.
public enum BlockResult
{
    Late = -1,    // the window had already closed — the dog gets the treat
    None = 0,     // nothing to block; the window was never open (tapped too early)
    Weak = 1,     // blocked, but flinched early in the window
    Perfect = 2   // blocked at the last moment, right as the dog committed
}
