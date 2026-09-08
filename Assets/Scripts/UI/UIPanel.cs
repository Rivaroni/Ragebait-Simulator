using PrimeTween;
using UnityEngine;

// A menu that pops in and out instead of blinking on with SetActive.
//
// Put this on the pause panel and the game-over panel; GameManager calls Show()
// and Hide() and never touches the GameObject directly. That indirection is the
// whole point — the manager stays a state machine and knows nothing about
// tweens, and restyling the transition never means editing game logic.
//
// Unscaled time throughout, for the same reason as ScreenDimmer: the pause menu
// animates while Time.timeScale is 0, where a scaled tween is frozen solid.
[RequireComponent(typeof(CanvasGroup))]
[DisallowMultipleComponent]
public class UIPanel : MonoBehaviour
{
    [Header("Show")]
    public float showDuration = 0.28f;

    [Tooltip("OutBack overshoots slightly past full size before settling — that " +
             "little bounce is what makes a menu feel like it landed rather " +
             "than appeared.")]
    public Ease showEase = Ease.OutBack;

    [Tooltip("Scale the panel starts at when opening. Below 1 it grows into " +
             "place; above 1 it drops in from too big.")]
    public float showFromScale = 0.85f;

    [Header("Hide")]
    public float hideDuration = 0.16f;

    [Tooltip("InBack undercuts below the resting size on the way out, which " +
             "reads as the panel being pulled away rather than shrinking.")]
    public Ease hideEase = Ease.InBack;

    public float hideToScale = 0.9f;

    CanvasGroup group;
    Vector3 baseScale;      // the authored size, so a tween never has to assume 1
    Sequence anim;

    public bool IsShown { get; private set; }

    bool initialised;
    bool opening;   // Show() is what woke us — see Awake

    void Awake()
    {
        Init();

        // Panels are authored VISIBLE so you can lay them out in the scene view;
        // this is what shuts them before the player ever sees one.
        //
        // The guard matters more than it looks. If someone authors the panel
        // DISABLED instead — the instinctive thing to do — then Awake hasn't run
        // by the time Show() calls SetActive(true), and Unity runs Awake
        // synchronously inside that call. Without the flag, this line would slam
        // the panel shut again from inside the very call trying to open it: the
        // menu silently fails to appear, then works on the second try, which is
        // a horrible bug to be handed with no clue attached.
        if (!opening) gameObject.SetActive(false);
    }

    // Everything Awake does except the deactivation, and safe to call twice.
    // Show() calls it too, because on the authored-disabled path the fields
    // below are still null at the moment Show() needs them.
    void Init()
    {
        if (initialised) return;
        initialised = true;

        group = GetComponent<CanvasGroup>();
        baseScale = transform.localScale;

        ApplyClosedVisuals();
    }

    void OnDestroy()
    {
        if (anim.isAlive) anim.Stop();
    }

    public void Show()
    {
        if (IsShown) return;

        if (anim.isAlive) anim.Stop();

        // May run Awake synchronously if the panel was authored disabled. The
        // flag tells Awake not to undo us.
        opening = true;
        gameObject.SetActive(true);
        opening = false;

        Init();   // no-op if Awake already ran

        IsShown = true;

        // Buttons stay dead until the panel has actually arrived. Without this,
        // the tap that OPENED the menu can land on a button that has slid under
        // the finger mid-tween — the player hits Retry without ever seeing it.
        group.interactable = false;
        group.blocksRaycasts = true;

        transform.localScale = baseScale * showFromScale;
        group.alpha = 0f;

        // useUnscaledTime goes on the SEQUENCE, not just the tweens. A Sequence
        // owns the clock for everything inside it, and adding an unscaled child
        // to a scaled sequence doesn't quietly do the right thing — PrimeTween
        // logs an error and ignores the child's setting, which would leave this
        // menu frozen solid at timeScale 0. The children are marked too so the
        // two agree and the intent survives a refactor.
        anim = Sequence.Create(useUnscaledTime: true)
               .Group(Tween.Scale(transform, baseScale, showDuration, showEase,
                                  useUnscaledTime: true))
               .Group(Tween.Alpha(group, 1f, showDuration * 0.6f, Ease.OutQuad,
                                  useUnscaledTime: true))
               .OnComplete(this, p => p.group.interactable = true);
    }

    public void Hide()
    {
        if (!IsShown) return;
        IsShown = false;

        if (!gameObject.activeSelf) return;

        if (anim.isAlive) anim.Stop();

        // Dead to input the instant it starts leaving — a second press on a
        // Retry button that's already on its way out would start two runs.
        group.interactable = false;
        group.blocksRaycasts = false;

        anim = Sequence.Create(useUnscaledTime: true)
               .Group(Tween.Scale(transform, baseScale * hideToScale, hideDuration,
                                  hideEase, useUnscaledTime: true))
               .Group(Tween.Alpha(group, 0f, hideDuration, Ease.InQuad,
                                  useUnscaledTime: true))
               .OnComplete(this, p => p.ApplyClosed());
    }

    // Shut with no animation — scene setup, and any path that must not wait.
    public void HideInstant()
    {
        Init();

        if (anim.isAlive) anim.Stop();

        ApplyClosed();
    }

    void ApplyClosed()
    {
        ApplyClosedVisuals();
        gameObject.SetActive(false);
    }

    // Split out from ApplyClosed so Awake can put the panel into its closed
    // LOOK without also switching the GameObject off — the deactivation is the
    // one part that has to be conditional. See the note in Awake.
    void ApplyClosedVisuals()
    {
        IsShown = false;

        if (group != null)
        {
            group.alpha = 0f;
            group.interactable = false;
            group.blocksRaycasts = false;
        }

        // Restore the authored scale on the way out. Leaving it at hideToScale
        // would mean the NEXT Show() starts from the wrong size, and the panel
        // would creep a little smaller every time it opened.
        transform.localScale = baseScale;
    }
}
