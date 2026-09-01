using UnityEngine;

// The hand: reads a tap, closes the palm, asks DogAttack whether that blocked
// the lunge, and fires the matching feedback.
//
// All the *feel* lives in reusable components on the same GameObject:
//   SpriteFlasher  - the white block flash
//   ScaleJuice     - the squash / pop / spring-back
//   PopupSpawner   - the floating text
//   TapInput       - mouse + touch detection (static)
//
// So adding a new reaction is: add an Outcome field, call React() with it.
[RequireComponent(typeof(ScaleJuice))]
public class HandTap : MonoBehaviour
{
    // One reaction the hand can have: what it says, in what colour, and whether
    // the hand flashes. Add new ones without touching any feedback code.
    [System.Serializable]
    public class Outcome
    {
        public string text = "";
        public Color color = Color.white;
        [Tooltip("Flash the hand when this outcome fires.")]
        public bool flash = false;
    }

    [Header("Hand Sprites")]
    public Sprite openHand;
    public Sprite closedHand;

    [Header("References")]
    public SpriteRenderer handRenderer;  // the hand's SpriteRenderer
    public GameObject treat;             // the treat to hide while grabbing
    public DogAttack dog;                // the dog we're blocking

    [Header("Feedback Components")]
    [Tooltip("All of these default to components on this GameObject.")]
    public SpriteFlasher flasher;
    public ScaleJuice juice;
    public PopupSpawner popups;

    [Header("Timing")]
    public float reopenDelay = 0.45f;    // seconds the palm stays closed

    [Header("Outcomes")]
    public Outcome blockOutcome = new Outcome
    {
        text = "Nice!",
        color = new Color32(0xF7, 0xF1, 0xE3, 0xFF),
        flash = true
    };
    public Outcome missOutcome = new Outcome
    {
        text = "Too early!",
        color = new Color32(0xFF, 0xDA, 0x79, 0xFF),
        flash = false
    };
    public Outcome lostOutcome = new Outcome
    {
        text = "You lost!",
        color = new Color32(0xFF, 0x52, 0x52, 0xFF),
        flash = false
    };

    [Header("Grab Juice")]
    // Squash on a normal (whiffed) grab: wider + shorter for a snappy clench.
    public Vector3 closeSquash = new Vector3(1.15f, 0.8f, 1f);
    public float closeDuration = 0.08f;
    // Confident pop on a successful block, then straight back.
    public Vector3 blockScaleUp = new Vector3(1.4f, 0.75f, 1f);
    public float blockScaleDuration = 0.15f;

    bool isClosed = false;  // true while grabbing; blocks new taps

    void Awake()
    {
        if (flasher == null) flasher = GetComponent<SpriteFlasher>();
        if (juice == null) juice = GetComponent<ScaleJuice>();
        if (popups == null) popups = GetComponent<PopupSpawner>();
        if (handRenderer == null) handRenderer = GetComponent<SpriteRenderer>();
    }

    void OnEnable()
    {
        if (dog != null) dog.OnTreatStolen += HandleTreatStolen;
    }

    void OnDisable()
    {
        if (dog != null) dog.OnTreatStolen -= HandleTreatStolen;
    }

    void Start()
    {
        SetOpenSprite(true);
    }

    void Update()
    {
        // Only allow a tap once the palm is back open.
        if (!isClosed && TapInput.WasTappedThisFrame())
            Grab();
    }

    void Grab()
    {
        isClosed = true;

        SetOpenSprite(false);
        if (treat != null) treat.SetActive(false);

        // Try to block the dog's current lunge and react to the result.
        bool blocked = dog != null && dog.RegisterBlock();
        Debug.Log(blocked ? "SUCCESS — blocked the lunge!" : "Miss — nothing to block (tapped too early).");

        React(blocked ? blockOutcome : missOutcome);

        if (juice != null)
        {
            if (blocked) juice.PopAndReturn(blockScaleUp, blockScaleDuration);
            else juice.ScaleTo(closeSquash, closeDuration);
        }

        Invoke(nameof(Reopen), reopenDelay);
    }

    void Reopen()
    {
        SetOpenSprite(true);
        if (treat != null) treat.SetActive(true);

        if (juice != null) juice.ReturnToRest();
        isClosed = false;
    }

    // Fired by DogAttack when an attack resolves without a block.
    void HandleTreatStolen() => React(lostOutcome);

    // The single place feedback is dispatched — text, colour, and flash.
    void React(Outcome outcome)
    {
        if (outcome == null) return;

        if (popups != null && !string.IsNullOrEmpty(outcome.text))
            popups.Pop(outcome.text, outcome.color);

        if (outcome.flash && flasher != null)
            flasher.Flash();
    }

    void SetOpenSprite(bool open)
    {
        Sprite sprite = open ? openHand : closedHand;
        if (handRenderer != null && sprite != null)
            handRenderer.sprite = sprite;
    }
}
