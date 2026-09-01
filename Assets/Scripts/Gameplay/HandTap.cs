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
    [Tooltip("Optional. Add PopVisibility to the treat for a juicy hide/show; " +
             "without it the treat just SetActive's like before.")]
    public PopVisibility treatPop;
    public DogAttack dog;                // the dog we're blocking

    [Header("Feedback Components")]
    [Tooltip("All of these default to components on this GameObject.")]
    public SpriteFlasher flasher;
    public ScaleJuice juice;
    public PopupSpawner popups;

    [Header("Timing")]
    public float reopenDelay = 0.45f;    // seconds the palm stays closed

    [Header("Treat Steal")]
    [Tooltip("What the treat gets yanked toward. Defaults to the dog.")]
    public Transform stealTarget;
    [Tooltip("TESTING: seconds before a fresh treat pops back in after a loss.")]
    public float treatRespawnDelay = 0.8f;
    [Tooltip("Ignore taps from the moment the dog takes the treat until a new one lands.")]
    public bool lockInputWhileStolen = true;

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

    bool isClosed = false;     // true while grabbing; blocks new taps
    bool treatStolen = false;  // true from the dog taking the treat until it respawns

    void Awake()
    {
        if (flasher == null) flasher = GetComponent<SpriteFlasher>();
        if (juice == null) juice = GetComponent<ScaleJuice>();
        if (popups == null) popups = GetComponent<PopupSpawner>();
        if (handRenderer == null) handRenderer = GetComponent<SpriteRenderer>();
        if (treatPop == null && treat != null) treatPop = treat.GetComponent<PopVisibility>();
    }

    void OnEnable()
    {
        if (dog != null)
        {
            dog.OnTreatStolen += HandleTreatStolen;
            dog.IsTreatProtected = TreatIsProtected;
        }
    }

    void OnDisable()
    {
        if (dog != null)
        {
            dog.OnTreatStolen -= HandleTreatStolen;
            dog.IsTreatProtected = null;
        }
    }

    // The dog's veto: true whenever there's nothing on offer to steal. A shut
    // fist hides the treat, so a lunge resolving against one comes up empty
    // rather than declaring a loss the player never actually suffered.
    public bool TreatIsProtected()
    {
        return isClosed || treatStolen;
    }

    void Start()
    {
        SetOpenSprite(true);
    }

    void Update()
    {
        if (!CanTap()) return;

        if (TapInput.WasTappedThisFrame())
            Grab();
    }

    // The palm only answers taps when it's open AND there's a treat to defend.
    // Without the stolen check, a tap landing a frame or two after a loss would
    // clench on nothing and stack a "Too early!" on top of the "You lost!".
    bool CanTap()
    {
        if (isClosed) return false;
        if (treatStolen && lockInputWhileStolen) return false;
        return true;
    }

    void Grab()
    {
        isClosed = true;

        SetOpenSprite(false);
        SetTreatVisible(false);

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

        // If the dog took it while the fist was shut, the palm opens empty and
        // RespawnTreat brings the replacement in — don't conjure it back here.
        if (!treatStolen) SetTreatVisible(true);

        if (juice != null) juice.ReturnToRest();
        isClosed = false;
    }

    // Fired by DogAttack when an attack resolves without a block.
    void HandleTreatStolen()
    {
        React(lostOutcome);
        StealTreat();
    }

    // The dog got it: yank the treat away, then (for testing) pop a fresh one
    // back in after a beat.
    void StealTreat()
    {
        if (treat == null) return;

        treatStolen = true;   // locks out taps until the replacement lands

        if (treatPop != null)
        {
            Vector3 target = stealTarget != null ? stealTarget.position
                           : dog != null ? dog.transform.position
                           : treat.transform.position;
            treatPop.Yank(target);
        }
        else
        {
            treat.SetActive(false);
        }

        CancelInvoke(nameof(RespawnTreat));
        Invoke(nameof(RespawnTreat), treatRespawnDelay);
    }

    // TESTING ONLY: hands the player a new treat so the loop keeps going.
    void RespawnTreat()
    {
        treatStolen = false;

        // Palm still shut: Reopen() will bring the new treat in — popping one
        // into a closed fist would look wrong.
        if (isClosed) return;

        // Already back (e.g. Reopen beat us to it) — don't re-pop it.
        if (treatPop != null ? treatPop.IsShown : treat.activeSelf) return;

        SetTreatVisible(true);
    }

    // The single place feedback is dispatched — text, colour, and flash.
    void React(Outcome outcome)
    {
        if (outcome == null) return;

        if (popups != null && !string.IsNullOrEmpty(outcome.text))
            popups.Pop(outcome.text, outcome.color);

        if (outcome.flash && flasher != null)
            flasher.Flash();
    }

    // Juicy pop out / pop in when the treat has a PopVisibility, plain
    // SetActive when it doesn't.
    void SetTreatVisible(bool visible)
    {
        if (treatPop != null) treatPop.SetShown(visible);
        else if (treat != null) treat.SetActive(visible);
    }

    void SetOpenSprite(bool open)
    {
        Sprite sprite = open ? openHand : closedHand;
        if (handRenderer != null && sprite != null)
            handRenderer.sprite = sprite;
    }
}
