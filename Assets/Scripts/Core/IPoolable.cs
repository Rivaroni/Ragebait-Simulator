// Implement this on any component that lives in an object pool and needs to
// reset itself between lives — stop tweens, clear state, reset visuals.
//
// The pool calls OnSpawned() right after the object is activated and
// OnDespawned() right before it's deactivated, on the pooled object AND on any
// child that implements the interface.
public interface IPoolable
{
    void OnSpawned();
    void OnDespawned();
}
