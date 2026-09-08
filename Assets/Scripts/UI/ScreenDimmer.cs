using PrimeTween;
using UnityEngine;
using UnityEngine.UI;

// The shared black overlay behind the pause and game-over menus. Fades from
// nothing up to whatever alpha the Image was authored at, and back.
//
// The authored alpha is CAPTURED on Awake rather than typed in here — same
// trick ScaleJuice uses with its resting scale. You tune the darkness by
// dragging the Image's alpha in the inspector and pressing play; there's no
// second number in a script to remember to keep in sync.
//
// Everything here runs on unscaled time, without exception. A pause sets
// Time.timeScale to 0, and a scaled tween under a zero timescale doesn't run
// slowly — it doesn't run at all. The dimmer would snap to full black with no
// fade, which is precisely the case it exists for.
[RequireComponent(typeof(Image))]
[DisallowMultipleComponent]
public class ScreenDimmer : MonoBehaviour
{
    [Header("Timing")]
    public float fadeInDuration = 0.25f;
    public float fadeOutDuration = 0.2f;

    [Tooltip("Linear is usually right for a dimmer — an eased fade on a flat " +
             "colour reads as a hitch rather than as easing.")]
    public Ease fadeEase = Ease.Linear;

    Image image;
    float authoredAlpha = 0.6f;   // the darkness you set in the inspector
    Tween fade;

    // True while the overlay is up or on its way up. Lets callers avoid
    // restarting a fade that's already heading where they want it.
    public bool IsShown { get; private set; }

    bool initialised;
    bool opening;   // Show() is what woke us — see Awake

    void Awake()
    {
        Init();

        // Start out of the way. The GameObject is switched off rather than just
        // made transparent because an alpha-0 Image with raycastTarget on still
        // swallows every UI click underneath it — an invisible pane of glass
        // over the game, and a genuinely baffling bug to chase later.
        //
        // Guarded for the same reason as UIPanel: if this object is authored
        // DISABLED, Awake doesn't run until Show() calls SetActive(true), and
        // Unity runs it synchronously inside that call — so unguarded, this line
        // would switch the dimmer back off from inside the call turning it on.
        if (!opening) gameObject.SetActive(false);
    }

    // Capture the authored alpha and go clear. Safe to call twice; Show() calls
    // it too, because on the authored-disabled path `image` is still null at the
    // moment Show() needs it.
    void Init()
    {
        if (initialised) return;
        initialised = true;

        image = GetComponent<Image>();
        authoredAlpha = image.color.a;

        SetAlpha(0f);
        IsShown = false;
    }

    void OnDestroy()
    {
        if (fade.isAlive) fade.Stop();
    }

    public void Show()
    {
        if (IsShown) return;

        if (fade.isAlive) fade.Stop();

        // Activate BEFORE tweening: a tween on an inactive GameObject has
        // nothing to drive. May run Awake synchronously if the dimmer was
        // authored disabled; the flag tells Awake not to undo us.
        opening = true;
        gameObject.SetActive(true);
        opening = false;

        Init();   // no-op if Awake already ran

        IsShown = true;

        fade = Tween.Alpha(image, image.color.a, authoredAlpha, fadeInDuration,
                           fadeEase, useUnscaledTime: true);
    }

    public void Hide()
    {
        if (!IsShown) return;
        IsShown = false;

        if (!gameObject.activeSelf) return;

        if (fade.isAlive) fade.Stop();

        // From the CURRENT alpha, not from the authored one. Hiding a dimmer
        // that was still fading in would otherwise jump to full black first and
        // flash.
        fade = Tween.Alpha(image, image.color.a, 0f, fadeOutDuration,
                           fadeEase, useUnscaledTime: true)
                    .OnComplete(this, d => d.gameObject.SetActive(false));
    }

    // No tween — for scene setup and for a retry that shouldn't wait.
    public void HideInstant()
    {
        Init();

        IsShown = false;

        if (fade.isAlive) fade.Stop();

        SetAlpha(0f);
        gameObject.SetActive(false);
    }

    void SetAlpha(float a)
    {
        if (image == null) return;

        Color c = image.color;
        c.a = a;
        image.color = c;
    }
}
