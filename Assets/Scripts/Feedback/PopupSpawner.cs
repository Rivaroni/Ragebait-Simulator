using UnityEngine;

// Spawns floating PopupText from a prefab. Put one on anything that wants to
// throw text into the world — the hand, the dog, a score counter, a shop button.
//
// Usage:
//     spawner.Pop("Nice!", Color.green);                    // spawn point + default offset
//     spawner.PopAt(transform.position, "+5", Color.white); // arbitrary world position
//
// Knows nothing about the game's outcomes — the caller supplies the words and
// the colour, so new feedback never requires editing this script.
public class PopupSpawner : MonoBehaviour
{
    [Header("Prefab")]
    public PopupText popupPrefab;

    [Header("Placement")]
    [Tooltip("Where popups spawn from. Defaults to this transform.")]
    public Transform spawnPoint;
    [Tooltip("Parent for spawned popups. Defaults to this transform's parent.")]
    public Transform popupParent;
    [Tooltip("Where the text arcs to from the spawn point.")]
    public Vector3 popupOffset = new Vector3(0f, 0.5f, 0f);

    [Header("Pooling")]
    [Tooltip("Recycle popups instead of Instantiate/Destroy — avoids GC hitches on mobile.")]
    public bool usePooling = true;
    [Tooltip("Instances built during Start so the first popups don't cost a frame. " +
             "Set it a little above the most popups you expect on screen at once.")]
    public int prewarmCount = 8;

    void Awake()
    {
        if (spawnPoint == null) spawnPoint = transform;
    }

    void Start()
    {
        // Pay the Instantiate cost now, while nothing is happening on screen.
        if (usePooling && popupPrefab != null)
            Pooling.Prewarm(popupPrefab, prewarmCount);
    }

    // Spawn at the configured spawn point using the configured offset.
    public PopupText Pop(string message, Color color)
    {
        return PopAt(spawnPoint != null ? spawnPoint.position : transform.position, message, color, popupOffset);
    }

    // Spawn at the configured spawn point with a one-off offset.
    public PopupText Pop(string message, Color color, Vector3 offset)
    {
        return PopAt(spawnPoint != null ? spawnPoint.position : transform.position, message, color, offset);
    }

    // Spawn anywhere in the world, using the configured offset.
    public PopupText PopAt(Vector3 worldPosition, string message, Color color)
    {
        return PopAt(worldPosition, message, color, popupOffset);
    }

    // Spawn anywhere in the world with a one-off offset.
    public PopupText PopAt(Vector3 worldPosition, string message, Color color, Vector3 offset)
    {
        if (popupPrefab == null) return null;

        Transform parent = popupParent != null ? popupParent : transform.parent;

        PopupText popup;
        if (usePooling)
        {
            popup = Pooling.Spawn(popupPrefab, worldPosition, parent);
        }
        else
        {
            popup = Instantiate(popupPrefab, parent);
            popup.transform.position = worldPosition;
        }

        if (popup != null) popup.Show(message, offset, color);
        return popup;
    }
}
