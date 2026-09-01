using UnityEngine;

// Bookkeeping tag the pool attaches to every instance it creates. It's what
// lets Pooling.Despawn(obj) find the right pool without the caller knowing
// anything, and what stops an object being released twice.
//
// You never add this by hand.
[DisallowMultipleComponent]
public class PooledInstance : MonoBehaviour
{
    // The pool that owns this instance.
    public ObjectPool Pool { get; set; }

    // True while sitting idle in the pool (guards against double-release).
    public bool IsIdle { get; set; }

    IPoolable[] hooks;   // cached once at creation — never per spawn

    // Called by the pool the first time this instance is built.
    public void CacheHooks()
    {
        hooks = GetComponentsInChildren<IPoolable>(true);
    }

    public void NotifySpawned()
    {
        if (hooks == null) return;
        for (int i = 0; i < hooks.Length; i++) hooks[i].OnSpawned();
    }

    public void NotifyDespawned()
    {
        if (hooks == null) return;
        for (int i = 0; i < hooks.Length; i++) hooks[i].OnDespawned();
    }
}
