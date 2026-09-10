using UnityEngine;
using UnityEngine.UI;
using PrimeTween;

// Heart readout for the lives mechanic. Subscribes to RunState.OnLivesChanged
// the same way ScoreHUD subscribes to score/combo — never polls.
public class LivesHUD : MonoBehaviour
{
    [Header("Refs")]
    [Tooltip("Left empty, this finds the scene's GameManager on Awake.")]
    public GameManager manager;

    [Tooltip("One Image per heart, in order — index 0 is the first one lost.")]
    public Image[] hearts;

    [Header("Sprites")]
    public Sprite fullHeart;
    public Sprite emptyHeart;

    [Header("Lost-heart Juice")]
    [Tooltip("Additive punch scale on the heart that just emptied — 0.4 means " +
             "it balloons to 1.4x before springing back to its authored size.")]
    public Vector3 punchStrength = new Vector3(0.4f, 0.4f, 0f);
    public float punchDuration = 0.28f;

    [Tooltip("Local-position shake on the same heart, in UI pixels.")]
    public Vector3 shakeStrength = new Vector3(8f, 4f, 0f);
    public float shakeDuration = 0.28f;
    public float shakeFrequency = 20f;

    // The run currently subscribed to — see ScoreHUD for why this is tracked
    // rather than just subscribing once in OnEnable.
    RunState subscribed;

    // Lives as of the last SetLives call. -1 means "no run bound yet", which
    // guards the very first SetLives (a fresh bind reporting starting lives)
    // from reading as a loss and punching a heart that was never lost.
    int lastLives = -1;

    void Awake()
    {
        if (manager == null) manager = FindFirstObjectByType<GameManager>();

        if (manager == null)
            Debug.LogWarning("[LivesHUD] No GameManager in the scene — the hearts " +
                             "will never update.", this);
    }

    void OnEnable()
    {
        if (manager == null) return;

        manager.OnStateChanged += HandleStateChanged;
        Bind(manager.Run);
    }

    void OnDisable()
    {
        if (manager != null) manager.OnStateChanged -= HandleStateChanged;
        Bind(null);
    }

    void HandleStateChanged(GameManager.State state)
    {
        if (manager != null) Bind(manager.Run);

        // A real steal ends the run outright regardless of hearts left, per
        // RunState.LoseLife's contract — but the hearts only track whiffs, so
        // whatever's still full never got told about the loss. Empty and
        // juice every one of them here so the panel doesn't come up over a
        // HUD that still claims lives are left.
        if (state == GameManager.State.GameOver) EmptyRemainingHearts();
    }

    void EmptyRemainingHearts()
    {
        if (hearts == null) return;

        for (int i = 0; i < hearts.Length; i++)
        {
            if (hearts[i] == null || hearts[i].sprite != fullHeart) continue;

            hearts[i].sprite = emptyHeart;
            Juice(hearts[i].rectTransform);
        }

        lastLives = 0;
    }

    void Bind(RunState run)
    {
        if (subscribed == run) return;

        if (subscribed != null) subscribed.OnLivesChanged -= SetLives;

        subscribed = run;
        lastLives = -1;

        if (subscribed != null)
        {
            subscribed.OnLivesChanged += SetLives;
            SetLives(subscribed.Lives);
        }
    }

    void SetLives(int lives)
    {
        if (hearts == null) return;

        // The heart that just went from full to empty is index `lives` — the
        // hearts below it are still full, the ones at/above it are empty, so
        // the new boundary is exactly the one that flipped this call.
        int lostIndex = (lastLives >= 0 && lives < lastLives) ? lives : -1;
        lastLives = lives;

        for (int i = 0; i < hearts.Length; i++)
        {
            if (hearts[i] == null) continue;
            hearts[i].sprite = i < lives ? fullHeart : emptyHeart;
        }

        if (lostIndex >= 0 && lostIndex < hearts.Length && hearts[lostIndex] != null)
            Juice(hearts[lostIndex].rectTransform);
    }

    // Punch and shake the heart that just emptied — the impact beat for
    // tapping too early. Both run at once on the same transform rather than
    // chained, so the heart balloons AND rattles in the same instant instead
    // of one effect waiting for the other to finish.
    void Juice(RectTransform rt)
    {
        Tween.PunchScale(rt, punchStrength, punchDuration);
        Tween.ShakeLocalPosition(rt, shakeStrength, shakeDuration, shakeFrequency);
    }
}
