using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using PrimeTween;

// Classic screen wipe between scenes — a full-screen panel slides in from
// off the left edge, covers the screen, swaps the scene underneath, then
// keeps travelling and slides out the right edge to reveal it. One
// continuous direction rather than sliding back the way it came, which is
// what makes it read as a wipe through instead of a curtain opening and
// closing.
//
// Lives on its own persistent Canvas. Put this in the FIRST scene the game
// loads (the main menu) — DontDestroyOnLoad carries the whole Canvas into
// every scene after, so ANY button in ANY scene can call
// SceneTransition.Instance.LoadScene(...) and get the same wipe.
public class SceneTransition : MonoBehaviour
{
    // One instance for the whole game.
    public static SceneTransition Instance { get; private set; }

    [Header("Refs")]
    [Tooltip("Full-screen panel that wipes across. Its RectTransform should " +
             "be anchor-stretched to fill the whole Canvas (anchors 0,0 to " +
             "1,1, offsets 0) so its width always matches the screen. Left " +
             "empty, this uses the Image on this GameObject.")]
    public Image wipePanel;

    [Header("Timing")]
    [Min(0.01f)] public float coverDuration = 0.3f;
    [Min(0.01f)] public float revealDuration = 0.3f;
    public Ease coverEase = Ease.InOutQuad;
    public Ease revealEase = Ease.InOutQuad;

    [Tooltip("Beat to sit fully covered on before the wipe continues off " +
             "the other side — gives the new scene a frame to finish " +
             "waking up underneath before it's revealed.")]
    [Min(0f)] public float holdWhileCovered = 0.05f;

    RectTransform panelRect;

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        // Persist the WHOLE hierarchy this sits under, not just this
        // GameObject — DontDestroyOnLoad(gameObject) would only save this
        // object if it happens to be the root. Nested under a Canvas (the
        // usual setup), the Canvas and the panel inside it need to survive
        // the scene load together, mid-sequence, or the tween's target gets
        // destroyed out from under it.
        DontDestroyOnLoad(transform.root.gameObject);

        if (wipePanel == null) wipePanel = GetComponentInChildren<Image>();
        panelRect = wipePanel.rectTransform;

        // Parked just off the left edge — invisible, and a fully off-panel
        // doesn't cover any of the screen, so the menu underneath is
        // clickable until a transition actually starts.
        panelRect.anchoredPosition = new Vector2(-panelRect.rect.width, 0f);
    }

    public void LoadScene(string sceneName)
    {
        float width = panelRect.rect.width;

        Sequence.Create()
            .Chain(Tween.UIAnchoredPositionX(panelRect, 0f, coverDuration, coverEase))
            .ChainDelay(holdWhileCovered)
            .ChainCallback(this, self => SceneManager.LoadScene(sceneName))
            .Chain(Tween.UIAnchoredPositionX(panelRect, width, revealDuration, revealEase))
            .ChainCallback(this, self => self.panelRect.anchoredPosition = new Vector2(-width, 0f));
    }
}
