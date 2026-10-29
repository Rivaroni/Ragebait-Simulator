using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;
using PrimeTween;

// Main menu's treat-shaped Play button. Click it and it gets bitten: the
// sprite swaps to a bitten version and the button chomps in place before
// handing off to the next scene. One bite only — the button locks itself out
// after the first click so a second tap mid-animation can't restart the
// chomp or fire a second scene load.
public class TreatButton : MonoBehaviour
{
    [Header("Refs")]
    [Tooltip("Left empty, this uses the Button on this GameObject.")]
    public Button button;

    [Tooltip("Left empty, this uses the Image on this GameObject.")]
    public Image treatImage;

    [Tooltip("Swapped in the instant the button is clicked.")]
    public Sprite bittenSprite;

    [Header("Chomp")]
    public Vector3 punchStrength = new Vector3(0.3f, 0.3f, 0f);
    public float punchDuration = 0.25f;
    public float punchFrequency = 20f;

    public Vector3 shakeStrength = new Vector3(0.06f, 0.06f, 0f);
    public float shakeTilt = 8f;
    public float shakeDuration = 0.2f;

    [Header("Transition")]
    [Tooltip("Scene to load once the chomp finishes.")]
    public string sceneName;

    [Tooltip("Extra beat to sit on the bitten treat before the scene loads — " +
             "gives the player a moment to actually see it before it's gone.")]
    [Min(0f)] public float holdBeforeLoad = 0.25f;

    bool clicked;

    void Awake()
    {
        if (button == null) button = GetComponent<Button>();
        if (treatImage == null) treatImage = GetComponent<Image>();

        if (button != null) button.onClick.AddListener(HandleClick);
    }

    void HandleClick()
    {
        if (clicked) return;
        clicked = true;

        // Locked out immediately, not after the tween — the click itself is
        // the trigger, so the button has to stop accepting input before any
        // animation frame has even played.
        if (button != null) button.interactable = false;

        if (treatImage != null && bittenSprite != null)
            treatImage.sprite = bittenSprite;

        Sequence.Create()
            .Group(Tween.PunchScale(transform, punchStrength, punchDuration, punchFrequency))
            .Group(Tween.ShakeLocalPosition(transform, shakeStrength, shakeDuration, punchFrequency))
            .Group(Tween.ShakeLocalRotation(transform, new Vector3(0f, 0f, shakeTilt), shakeDuration, punchFrequency))
            .ChainDelay(holdBeforeLoad)
            .ChainCallback(this, self => self.LoadNextScene());
    }

    void LoadNextScene()
    {
        if (string.IsNullOrEmpty(sceneName)) return;

        // Routed through the circle wipe when one exists in the scene, so
        // the chomp above flows straight into it growing out of the button.
        // Falls back to a hard cut only if no SceneTransition was set up —
        // that's a missing-Inspector-wiring situation, not something worth
        // a warning every time.
        if (SceneTransition.Instance != null)
            SceneTransition.Instance.LoadScene(sceneName);
        else
            SceneManager.LoadScene(sceneName);
    }
}
