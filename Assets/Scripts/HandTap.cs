using UnityEngine;
using UnityEngine.InputSystem;
using PrimeTween;

// Attach this to your hand GameObject (the one with a SpriteRenderer).
public class HandTap : MonoBehaviour
{
    [Header("Hand Sprites")]
    public Sprite openHand;
    public Sprite closedHand;

    [Header("References")]
    public SpriteRenderer handRenderer; // the hand's SpriteRenderer
    public GameObject treat;            // the treat to hide
    public DogAttack dog;               // the dog we're blocking

    [Header("Timing")]
    public float reopenDelay = 0.5f;    // seconds the palm stays closed

    [Header("Grab Juice (PrimeTween)")]
    // Squash on close: wider + shorter for a snappy "clench" impact.
    public Vector3 closeSquash = new Vector3(1.15f, 0.8f, 1f);
    public float closeDuration = 0.08f;   // fast punch in
    public float openDuration = 0.32f;    // springy pop back out

    [Header("Palm-Close Popup")]
    // Spawned and popped in every time the palm closes. Assign a prefab with a
    // PopupText component (world-space TMP text works well for a sprite hand).
    public PopupText popupPrefab;
    public Transform popupParent;        // optional parent; defaults to this transform's parent
    public Vector3 popupOffset = new Vector3(0f, 0.5f, 0f); // where the text jumps to from the hand pivot
    public string blockText = "Nice!";   // shown on a successful block
    public string missText = "Too early!"; // shown on a whiffed grab
    public Color blockColor = new Color32(0x33, 0xd9, 0xb2, 0xff); // #33d9b2
    public Color missColor = new Color32(0xff, 0xda, 0x79, 0xff);  // #ffda79
    public string lostText = "You lost!"; // shown when the dog actually gets the treat
    public Color lostColor = new Color32(0xff, 0x52, 0x52, 0xff);  // #ff5252

    [Header("Block Flash (PrimeTween)")]
    // White flash on a successful block, driven by the Custom/SpriteFlash shader.
    // Assign the SpriteFlash shader here; the script instances a material from it.
    public Shader flashShader;
    public Color flashColor = Color.white;
    public float flashDuration = 0.4f;
    // A confident x/y pop on a block: grow to this multiple of the resting
    // scale, then ease back — never shrinking below original.
    public Vector3 blockScaleUp = new Vector3(1.25f, 1.25f, 1f);
    public float blockScaleDuration = 0.12f;   // time to grow (and the same to return)

    static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
    static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");

    bool isClosed = false;              // true while grabbing; blocks new taps
    Vector3 baseScale;                 // resting scale we squash from / pop back to
    Tween scaleTween;                  // active scale tween (so we can interrupt it)
    Tween flashTween;                  // active flash tween (so we can interrupt it)
    Material flashMat;                 // instanced flash material on the hand

    void Start()
    {
        baseScale = transform.localScale;

        // Make sure we start in the open state.
        if (handRenderer != null && openHand != null)
            handRenderer.sprite = openHand;

        // Swap the hand onto an instance of the flash shader so we can drive
        // _FlashAmount. The SpriteRenderer still feeds it the sprite texture.
        if (handRenderer != null && flashShader != null)
        {
            flashMat = new Material(flashShader);
            flashMat.SetColor(FlashColorId, flashColor);
            flashMat.SetFloat(FlashAmountId, 0f);
            handRenderer.material = flashMat;
        }

        // Listen for the dog stealing the treat so we can pop the "lost" text.
        if (dog != null)
            dog.OnTreatStolen += ShowLost;
    }

    void OnDestroy()
    {
        if (dog != null)
            dog.OnTreatStolen -= ShowLost;
    }

    // Fired by DogAttack when an attack resolves without a block.
    void ShowLost()
    {
        SpawnPopup(lostText, lostColor);
    }

    // Punch _FlashAmount to full then fade it back to 0 — a real white flash
    // even on an already-white sprite.
    void FlashWhite()
    {
        if (flashMat == null) return;

        flashMat.SetColor(FlashColorId, flashColor);
        if (flashTween.isAlive) flashTween.Stop();
        flashTween = Tween.MaterialProperty(flashMat, FlashAmountId, 1f, 0f, flashDuration, Ease.OutQuad);
    }

    void Update()
    {
        // Only allow a tap once the palm is back open.
        if (!isClosed && WasTapped())
            Grab();
    }

    // Returns true on a mouse click (editor/PC) or a screen touch (phone).
    bool WasTapped()
    {
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame)
            return true;

        if (Touchscreen.current != null && Touchscreen.current.primaryTouch.press.wasPressedThisFrame)
            return true;

        return false;
    }

    void Grab()
    {
        isClosed = true;

        if (handRenderer != null && closedHand != null)
            handRenderer.sprite = closedHand;

        if (treat != null)
            treat.SetActive(false);

        // Try to block the dog's current lunge and report the result.
        bool blocked = dog != null && dog.RegisterBlock();
        if (blocked)
        {
            Debug.Log("SUCCESS — blocked the lunge!");
            FlashWhite();
        }
        else if (dog != null)
            Debug.Log("Miss — nothing to block (tapped too early).");

        // Pop a floating text every palm close, worded and tinted by the outcome.
        SpawnPopup(blocked ? blockText : missText, blocked ? blockColor : missColor);

        // Scale reaction: on a block, pop up and settle back (feels like a firm
        // deflection); otherwise the normal snappy squash-in on the grab.
        if (scaleTween.isAlive) scaleTween.Stop();
        if (blocked)
            scaleTween = Tween.Scale(transform, Vector3.Scale(baseScale, blockScaleUp),
                blockScaleDuration, Ease.OutQuad, 2, CycleMode.Yoyo);
        else
            scaleTween = Tween.Scale(transform, Vector3.Scale(baseScale, closeSquash), closeDuration, Ease.OutQuad);

        Invoke(nameof(Reopen), reopenDelay);
    }

    // Instantiate a PopupText at the hand and let it pop itself in.
    void SpawnPopup(string message, Color color)
    {
        if (popupPrefab == null) return;

        Transform parent = popupParent != null ? popupParent : transform.parent;
        PopupText popup = Instantiate(popupPrefab, parent);
        // Spawn ON the hand's middle pivot, then let it jump to the offset.
        popup.transform.position = transform.position;
        popup.Show(message, popupOffset, color);
    }

    void Reopen()
    {
        if (handRenderer != null && openHand != null)
            handRenderer.sprite = openHand;

        if (treat != null)
            treat.SetActive(true);

        // Springy pop back to resting scale — OutBack overshoots for that satisfying bounce.
        if (scaleTween.isAlive) scaleTween.Stop();
        scaleTween = Tween.Scale(transform, baseScale, openDuration, Ease.OutBack);

        isClosed = false;
    }
}
