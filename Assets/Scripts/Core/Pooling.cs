using System.Collections.Generic;
using UnityEngine;

// The one-liner front door to object pooling. Anything can use it, nothing has
// to be wired up: pools are created per prefab on first use.
//
//     Pooling.Prewarm(popupPrefab, 8);                 // build them up front
//     PopupText p = Pooling.Spawn(popupPrefab, pos);   // instead of Instantiate
//     Pooling.Despawn(p);                              // instead of Destroy
//
// Despawn() falls back to Destroy() for anything that wasn't pooled, so it's
// always safe to call. Spawn() falls back to Instantiate() the same way.
//
// Why bother: Instantiate/Destroy allocate and trigger GC, and on mobile that
// shows up as a dropped frame exactly when something exciting happens — which
// is precisely when we spawn popups.
public static class Pooling
{
    const string RootName = "[Pooling]";

    static readonly Dictionary<int, ObjectPool> pools = new Dictionary<int, ObjectPool>();
    static Transform root;

    // Statics survive "Enter Play Mode without Domain Reload", so wipe them
    // before each play session or we'd hold references to dead objects.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        pools.Clear();
        root = null;
    }

    // Build instances ahead of time so the first spawn doesn't cost a frame.
    public static void Prewarm<T>(T prefab, int count) where T : Component
    {
        if (prefab == null || count <= 0) return;
        GetPool(prefab).Prewarm(count);
    }

    public static T Spawn<T>(T prefab) where T : Component
    {
        return Spawn(prefab, prefab != null ? prefab.transform.position : Vector3.zero, null);
    }

    public static T Spawn<T>(T prefab, Transform parent) where T : Component
    {
        return Spawn(prefab, prefab != null ? prefab.transform.position : Vector3.zero, parent);
    }

    // Spawn at a world position, keeping the prefab's own rotation.
    public static T Spawn<T>(T prefab, Vector3 position, Transform parent) where T : Component
    {
        if (prefab == null) return null;
        return GetPool(prefab).Get(position, parent) as T;
    }

    public static T Spawn<T>(T prefab, Vector3 position, Quaternion rotation, Transform parent) where T : Component
    {
        if (prefab == null) return null;
        return GetPool(prefab).Get(position, rotation, parent) as T;
    }

    // Return an instance to its pool, or destroy it if it never came from one.
    public static void Despawn(Component instance)
    {
        if (instance == null) return;

        PooledInstance tag = instance.GetComponent<PooledInstance>();
        if (tag != null && tag.Pool != null) tag.Pool.Release(instance);
        else Object.Destroy(instance.gameObject);
    }

    // Destroy the idle instances of one prefab (live ones keep working).
    public static void Clear<T>(T prefab) where T : Component
    {
        if (prefab == null) return;

        int key = prefab.GetInstanceID();
        if (pools.TryGetValue(key, out ObjectPool pool))
        {
            pool.Clear();
            pools.Remove(key);
        }
    }

    public static void ClearAll()
    {
        foreach (ObjectPool pool in pools.Values) pool.Clear();
        pools.Clear();
    }

    static ObjectPool GetPool<T>(T prefab) where T : Component
    {
        int key = prefab.GetInstanceID();
        if (!pools.TryGetValue(key, out ObjectPool pool))
        {
            pool = new ObjectPool(prefab, GetContainer(prefab.name));
            pools.Add(key, pool);
        }

        return pool;
    }

    // A tidy "[Pooling] / Pool: Foo" corner of the hierarchy for idle objects.
    static Transform GetContainer(string prefabName)
    {
        if (root == null)
        {
            GameObject rootGo = new GameObject(RootName);
            Object.DontDestroyOnLoad(rootGo);
            root = rootGo.transform;
        }

        GameObject container = new GameObject($"Pool: {prefabName}");
        container.transform.SetParent(root, false);
        return container.transform;
    }
}
