using System;
using UnityEngine;

// Drop this anywhere (a bootstrap object, a level root) to prewarm pools from
// the Inspector — no code needed. Useful for anything spawned mid-gameplay:
// popups, particles, coins, damage numbers.
//
// Prewarming matters most on mobile: the first Instantiate of a prefab also
// pays for shader/mesh/TMP setup, which is exactly the hitch we're avoiding.
public class PoolWarmer : MonoBehaviour
{
    [Serializable]
    public class Entry
    {
        public Component prefab;
        [Min(0)] public int count = 8;
    }

    [Tooltip("Prefabs to build up front, and how many of each.")]
    public Entry[] entries;

    [Tooltip("Warm on Start. Turn off to call Warm() yourself, e.g. from a loading screen.")]
    public bool warmOnStart = true;

    void Start()
    {
        if (warmOnStart) Warm();
    }

    public void Warm()
    {
        if (entries == null) return;

        for (int i = 0; i < entries.Length; i++)
        {
            Entry entry = entries[i];
            if (entry != null && entry.prefab != null)
                Pooling.Prewarm(entry.prefab, entry.count);
        }
    }
}
