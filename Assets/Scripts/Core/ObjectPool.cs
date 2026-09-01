using System.Collections.Generic;
using UnityEngine;

// A pool for ONE prefab. You normally don't touch this directly — use the
// Pooling facade, which keeps a pool per prefab for you. Reach for this class
// directly only when you want to own a pool's lifetime yourself.
//
// Idle instances are deactivated and parked under a container object, so the
// hierarchy stays readable and nothing renders or updates while pooled.
public class ObjectPool
{
    readonly Component prefab;
    readonly Stack<Component> idle;
    readonly Transform container;

    // Prefab transform values, reapplied on every spawn so a recycled object
    // never inherits the scale/rotation its previous life left behind.
    readonly Vector3 prefabScale;
    readonly Quaternion prefabRotation;

    // Idle instances kept in memory. Extra releases beyond this are destroyed,
    // so a burst can't permanently balloon memory on a phone.
    public int maxIdle = 64;

    public int CountIdle => idle.Count;
    public int CountLive { get; private set; }
    public Component Prefab => prefab;

    public ObjectPool(Component prefab, Transform container, int prewarm = 0, int maxIdle = 64)
    {
        this.prefab = prefab;
        this.container = container;
        this.maxIdle = maxIdle;

        prefabScale = prefab.transform.localScale;
        prefabRotation = prefab.transform.localRotation;

        idle = new Stack<Component>(Mathf.Max(4, prewarm));
        Prewarm(prewarm);
    }

    // Build instances up front — do this on a loading screen or in Start, not
    // mid-gameplay, so the Instantiate cost never lands on a gameplay frame.
    public void Prewarm(int count)
    {
        for (int i = 0; i < count; i++)
        {
            if (idle.Count >= maxIdle) return;

            Component instance = Create();   // created inactive, parked in the container
            MarkIdle(instance, true);
            idle.Push(instance);
        }
    }

    // Take an instance out of the pool, creating one only if the pool is dry.
    // `localRotation` is applied under the parent, matching what
    // Instantiate(prefab, parent) would do — which keeps UI/RectTransform
    // objects behaving the same as before they were pooled.
    public Component Get(Vector3 position, Quaternion localRotation, Transform parent)
    {
        Component instance = null;

        // Skip anything destroyed out from under us (scene unload, etc).
        while (idle.Count > 0 && instance == null)
            instance = idle.Pop();

        if (instance == null) instance = Create();

        Transform t = instance.transform;
        t.SetParent(parent, false);
        t.localRotation = localRotation;
        t.localScale = prefabScale;
        t.position = position;

        MarkIdle(instance, false);
        instance.gameObject.SetActive(true);

        PooledInstance tag = instance.GetComponent<PooledInstance>();
        if (tag != null) tag.NotifySpawned();

        CountLive++;
        return instance;
    }

    // Spawn keeping the prefab's own rotation.
    public Component Get(Vector3 position, Transform parent)
    {
        return Get(position, prefabRotation, parent);
    }

    // Hand an instance back. Safe to call twice — the second call is ignored.
    public void Release(Component instance)
    {
        if (instance == null) return;

        PooledInstance tag = instance.GetComponent<PooledInstance>();
        if (tag != null)
        {
            if (tag.IsIdle) return;   // already parked; don't double-push
            tag.NotifyDespawned();
        }

        CountLive--;

        if (idle.Count >= maxIdle)
        {
            Object.Destroy(instance.gameObject);
            return;
        }

        instance.gameObject.SetActive(false);
        instance.transform.SetParent(container, false);
        MarkIdle(instance, true);
        idle.Push(instance);
    }

    // Destroy every idle instance (live ones are left alone).
    public void Clear()
    {
        while (idle.Count > 0)
        {
            Component instance = idle.Pop();
            if (instance != null) Object.Destroy(instance.gameObject);
        }
    }

    // Always returns a DEACTIVATED instance parked in the container. We switch
    // the source off for the duration of the copy so the new object's
    // Awake/OnEnable don't run until it's actually spawned into the game —
    // prewarmed objects shouldn't be doing anything while they wait.
    Component Create()
    {
        GameObject source = prefab.gameObject;
        bool sourceWasActive = source.activeSelf;
        if (sourceWasActive) source.SetActive(false);

        Component instance = Object.Instantiate(prefab, container);

        if (sourceWasActive) source.SetActive(true);

        PooledInstance tag = instance.gameObject.GetComponent<PooledInstance>();
        if (tag == null) tag = instance.gameObject.AddComponent<PooledInstance>();
        tag.Pool = this;
        tag.CacheHooks();

        return instance;
    }

    static void MarkIdle(Component instance, bool idleState)
    {
        PooledInstance tag = instance.GetComponent<PooledInstance>();
        if (tag != null) tag.IsIdle = idleState;
    }
}
