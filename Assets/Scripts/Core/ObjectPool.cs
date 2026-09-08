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

        WarnIfSceneObject(prefab);
    }

    // Catches the easy Inspector mistake of dragging a prefab's SCENE INSTANCE
    // into a prefab field instead of the asset from the Project window. Both
    // look identical in the Inspector, and pooling from an instance mostly
    // works — which is what makes it hard to spot. The tells are subtle: the
    // "prefab" is a real object sitting in the scene, so it renders as a stray
    // duplicate the whole run; Create() switches it off and on again for every
    // instantiate, so it flickers; and anything that edits an instance at
    // runtime silently changes what later copies are stamped from.
    //
    // A prefab asset lives in no scene, so scene.IsValid() separates them.
    [System.Diagnostics.Conditional("UNITY_EDITOR")]
    [System.Diagnostics.Conditional("DEVELOPMENT_BUILD")]
    static void WarnIfSceneObject(Component prefab)
    {
        if (prefab == null || !prefab.gameObject.scene.IsValid()) return;

        Debug.LogWarning($"[ObjectPool] '{prefab.name}' is a scene object, not a prefab asset. " +
                         "Pooling will copy it and toggle it off/on for every instantiate, and " +
                         "it'll sit visible in the scene. Assign the prefab from the Project " +
                         "window instead.", prefab);
    }

    // Build instances up front — do this on a loading screen or in Start, not
    // mid-gameplay, so the Instantiate cost never lands on a gameplay frame.
    //
    // Tops the pool UP to `count` rather than adding `count` more. The
    // difference matters because prewarming is called from Start: with the old
    // add-behaviour, every scene reload grew the idle set by another full batch
    // until it hit maxIdle, so a player retrying a few times paid for objects
    // nothing would ever spawn.
    public void Prewarm(int count)
    {
        int target = Mathf.Min(count, maxIdle);

        while (idle.Count < target)
        {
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
