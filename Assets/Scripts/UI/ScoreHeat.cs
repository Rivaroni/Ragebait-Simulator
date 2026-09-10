using System;
using TMPro;
using UnityEngine;
using PrimeTween;

// The score label getting hotter the longer you go without missing.
//
// The score number itself is a poor reward. It goes up whatever you do, and by
// the time a player has seen it go up thirty times they've stopped reading it —
// which is a problem, because the score is the only thing on screen that knows
// how well the run is going. So the NUMBER reports, and this reports how the run
// FEELS: a streak of Perfects makes the label grow, shift up a colour ramp, and
// eventually start breathing, and one mistake takes all of it away at once.
//
// The point of the ramp isn't the reward at the top. It's that a player at
// nineteen can see exactly how much they have to lose, and that seeing it is
// what makes the twentieth tap terrifying. A reward you can only lose all of is
// worth more than the same reward handed over in pieces, which is why the break
// is a single hard drop rather than a graceful decay back down the ramp.
//
// Deliberately dumb. It has no idea what a Perfect is, what the score is, or
// that a run exists — it's told a streak number and it decides how big and how
// hot to be, exactly like ScaleJuice is told a multiplier and decides nothing
// else. ScoreHUD owns the subscription and does the telling.
//
// Put this on the GameObject holding the TMP_Text you want to heat up — either
// the score or the combo multiplier. ScoreHUD looks on both and finds it.
//
// The combo label is the better home of the two, and it's worth saying why: the
// score is a number that only ever goes up, so a player glancing at it learns
// nothing about whether they're doing well RIGHT NOW. The multiplier is the
// thing they can lose. Heat belongs on the number with something at stake.
[DisallowMultipleComponent]
[RequireComponent(typeof(ScaleJuice))]
public class ScoreHeat : MonoBehaviour
{
    [Header("References")]
    [Tooltip("The label that heats up. Defaults to the TMP_Text on this GameObject.")]
    public TMP_Text label;

    [Tooltip("Used for the per-Perfect pop. Defaults to the ScaleJuice on this " +
             "GameObject — RequireComponent puts one there when you add this.\n\n" +
             "Note this pops the TRANSFORM while the heat drives the FONT SIZE. " +
             "They're kept separate on purpose: the pop has to be able to return " +
             "to rest without undoing the size the streak earned.")]
    public ScaleJuice juice;

    [Header("The Ceiling")]
    [Tooltip("Perfects in a row for maximum size and colour. Everything past this " +
             "looks identical, which is the point — the cap has to be reachable " +
             "and visibly final, or the ramp reads as a bar that never fills.")]
    [Min(1)] public int streakForMaxHeat = 20;

    [Tooltip("How the streak maps onto heat, from 0 (cold) to 1 (maxed).\n\n" +
             "The default rises fast then flattens, so the first two or three " +
             "Perfects give a change you can actually see. A straight line would " +
             "make each early Perfect worth 5% of the ramp — invisible — and the " +
             "player would never learn that the label responds to them at all.")]
    public AnimationCurve heatCurve = new AnimationCurve(
        new Keyframe(0f, 0f, 0f, 1.9f),
        new Keyframe(1f, 1f, 0.35f, 0.35f));

    [Header("Size")]
    [Tooltip("Font size at zero heat. Left at 0 this captures whatever the label " +
             "is authored at, which is what you want — set it only if the label's " +
             "inspector size is not the size you want a cold run to start at.")]
    [Min(0f)] public float baseFontSize = 0f;

    [Tooltip("Font size at full heat, as a multiple of the base. 1.5 means a " +
             "maxed streak is half again as big.\n\n" +
             "Watch the label's rect: TMP grows from its alignment corner, so a " +
             "top-left score grows right and down. Anything it can grow into is " +
             "something it will eventually overlap.")]
    [Min(1f)] public float maxSizeMultiplier = 1.5f;

    [Header("Colour")]
    [Tooltip("Cold to maxed. Built for you the first time it's empty.\n\n" +
             "Keep the steps far apart in HUE, not just in brightness — the " +
             "player is reading this out of the corner of their eye while " +
             "watching the dog, and peripheral vision is far better at colour " +
             "than at size. The colour is doing most of the work here.")]
    public Gradient heatGradient = new Gradient();

    [Header("Response")]
    [Tooltip("How long the label takes to reach its new size and colour after a " +
             "Perfect. Short — this is a reaction to a tap, and past about a " +
             "quarter second it stops feeling caused by the player.")]
    [Min(0f)] public float riseDuration = 0.16f;

    [Tooltip("OutBack overshoots the new size before settling, which is what makes " +
             "the growth read as a lurch rather than a slider moving.")]
    public Ease riseEase = Ease.OutBack;

    [Header("Per-Perfect Pop")]
    [Tooltip("Transform pop when the streak advances, at zero heat.")]
    public Vector3 popCold = new Vector3(1.12f, 1.12f, 1f);

    [Tooltip("Transform pop at full heat. Bigger than the cold pop so that the " +
             "discrete kick of each Perfect escalates alongside the steady ramp — " +
             "the ramp is the state, this is the event, and both have to grow or " +
             "the twentieth Perfect feels flatter than the first.")]
    public Vector3 popHot = new Vector3(1.3f, 1.3f, 1f);

    [Min(0f)] public float popDuration = 0.1f;

    [Header("Heartbeat")]
    [Tooltip("Heat at which the label starts breathing, 0-1. Below this it sits " +
             "still.\n\n" +
             "The pulse is the loss-aversion device. A number that is merely big " +
             "and orange is a trophy; a number that is visibly straining is " +
             "something you're about to drop. It should not start early — if the " +
             "label breathes for the whole run it's wallpaper by Perfect five.")]
    [Range(0f, 1f)] public float pulseFromHeat = 0.45f;

    [Tooltip("How far the breath swells the label, as a fraction of its current " +
             "size. Small. This is a heartbeat, not a second animation.")]
    [Range(0f, 0.5f)] public float pulseAmount = 0.05f;

    [Tooltip("Beats per second at the moment the pulse starts.")]
    [Min(0.01f)] public float pulseRateAtStart = 1.3f;

    [Tooltip("Beats per second at full heat. Faster at the top is the whole " +
             "trick — a rising pulse rate is read as rising tension by people who " +
             "have never thought about it once.")]
    [Min(0.01f)] public float pulseRateAtMax = 3.4f;

    [Tooltip("How far each beat brightens the label toward white, 0-1. A little " +
             "goes a long way; the colour is already near the top of the ramp by " +
             "the time the pulse is running.")]
    [Range(0f, 1f)] public float pulseBrighten = 0.35f;

    [Header("Fire Shake")]
    // The label physically vibrating, harder the hotter it gets.
    //
    // This is the piece that turns "big and orange" into "about to go off". Size
    // and colour are both things the label IS; a shake is something happening to
    // it, and the eye reads ongoing motion as instability rather than as status.
    // A number that won't hold still is a number that looks like it's costing
    // something to hold on to.
    //
    // It shakes the LABEL, not the camera, and that's the whole reason it exists
    // in this form. The dog's blocks already own screen shake — that's the game
    // reacting to the tap you just made — and a second source firing on a streak
    // milestone would land on the same frames and blur the two into one mushy
    // rumble. Neither would read. Shaking only the thing that's hot keeps the
    // channels separate: the screen means "that tap", the label means "this run".
    [Tooltip("Heat at which the label starts shaking, 0-1.\n\n" +
             "Lower than the heartbeat threshold on purpose. The shake is the " +
             "earlier, coarser signal — it wants to be there while the player is " +
             "still deciding whether this run is going anywhere — and the pulse " +
             "arrives later as the fine one, once there's real weight to lose.")]
    [Range(0f, 1f)] public float shakeFromHeat = 0.2f;

    [Tooltip("Jitter the moment the shake starts, as a fraction of the label's " +
             "own rendered height.\n\n" +
             "A fraction rather than a distance because this component can sit on " +
             "a screen-space label at scale 1 or a world-space one at scale 0.009, " +
             "and shake strength is in the PARENT's units — a raw number correct " +
             "on one would be off by a hundredfold on the other, i.e. either " +
             "invisible or launched off screen.")]
    [Min(0f)] public float shakeAtStart = 0.012f;

    [Tooltip("Jitter at full heat, same units. Big enough to be unmistakable and " +
             "small enough to still read the digits — past roughly a tenth of the " +
             "label's height the number stops being legible, and an unreadable " +
             "multiplier can't be something the player is protecting.")]
    [Min(0f)] public float shakeAtMax = 0.07f;

    [Tooltip("Degrees of Z wobble at full heat. Rotation is what stops the shake " +
             "looking like a rendering fault — pure position jitter reads as a " +
             "loose sprite, whereas a little tilt with it reads as an object " +
             "being rattled by something.")]
    [Min(0f)] public float shakeTiltAtMax = 2.5f;

    [Tooltip("Shakes per second at the moment the shake starts. Slow enough to " +
             "see individual movements — this is a tremble, not yet a buzz.")]
    [Min(0.01f)] public float shakeHzAtStart = 11f;

    [Tooltip("Shakes per second at full heat. The rate climbing matters more than " +
             "the amplitude does: amplitude has a hard ceiling before the text is " +
             "unreadable, but frequency can keep rising, and a faster rattle at " +
             "the same size still reads as more energy.\n\n" +
             "Keep it under about 30. Past that consecutive frames land on " +
             "unrelated offsets and the motion stops resolving as a shake at all " +
             "— it just looks like the glyphs are fizzing.")]
    [Min(0.01f)] public float shakeHzAtMax = 26f;

    [Tooltip("Which axes the jitter uses, multiplied into the strength. Y is " +
             "damped by default: a label bouncing vertically fights the pop, which " +
             "is already a vertical-feeling motion, while side-to-side movement " +
             "stays legible and reads as strain.")]
    public Vector3 shakeAxisBias = new Vector3(1f, 0.7f, 0f);

    [Header("Milestones")]
    [Tooltip("Streak counts that get a bigger reaction than the ones around them.\n\n" +
             "These exist because a smooth ramp has no landmarks, and a player " +
             "can't aim at a slope. A punch at 5, 10, 15 and the cap turns the " +
             "ramp into a set of things to reach — and gives them somewhere to " +
             "get to on the run after the one they just lost.")]
    public int[] milestones = { 5, 10, 15, 20 };

    [Tooltip("What a milestone multiplies that Perfect's pop by. Applied on top " +
             "of the normal heat-scaled pop rather than played as a second " +
             "animation — one bigger kick reads as a bigger moment, whereas two " +
             "kicks on the same frame read as a glitch.")]
    public Vector3 milestoneBonus = new Vector3(1.25f, 1.25f, 1f);

    // A milestone used to fire a camera shake here as well. It was removed: the
    // dog's block reactions already shake the screen on every single exchange,
    // so a milestone shake lands on a frame that is virtually always already
    // shaking. The two didn't add up, they averaged out — the block's shake got
    // muddier and the milestone got nothing of its own. The milestone now speaks
    // entirely through the label: a bigger pop, and a rattle that just got
    // faster. See the Fire Shake block above.

    [Header("Audio")]
    [Tooltip("Clip name in AudioManager's SFX list, played once per Perfect with " +
             "its pitch climbing as the streak does. Leave empty for silence.\n\n" +
             "This is the single cheapest dopamine device available and it is " +
             "worth wiring: a pitch that keeps rising is heard as a question that " +
             "hasn't been answered yet, and the player keeps going to hear the " +
             "next one. Any short, dry tick will do.")]
    public string streakSfx = "";
    [Range(0f, 1f)] public float streakVolume = 0.45f;

    [Tooltip("Pitch at zero heat.")]
    public float streakMinPitch = 1f;
    [Tooltip("Pitch at full heat. Above about 2 it stops reading as the same " +
             "sound climbing and starts reading as a different, thinner sound.")]
    public float streakMaxPitch = 1.9f;

    [Tooltip("Clip name for the moment the streak breaks. Leave empty for silence.")]
    public string breakSfx = "";
    [Range(0f, 1f)] public float breakVolume = 0.5f;

    [Header("Streak Break")]
    [Tooltip("Heat the streak must have reached for the break to get its own " +
             "beat. Losing a streak of two is not a tragedy and should not be " +
             "staged as one — a funeral for nothing teaches the player to ignore " +
             "the funeral that matters.")]
    [Range(0f, 1f)] public float breakBeatFromHeat = 0.3f;

    [Tooltip("The colour the label snaps to the instant a hot streak dies, before " +
             "it cools. Snapped to, not faded to: the loss was instantaneous and " +
             "an easing curve would soften the one moment that shouldn't be soft.")]
    public Color breakFlash = new Color(0.62f, 0.66f, 0.72f, 1f);

    [Tooltip("How long the label takes to fall back to cold.")]
    [Min(0f)] public float breakDuration = 0.4f;

    [Tooltip("InQuad starts slow and accelerates, so the size drops out from " +
             "under the label rather than gliding down. It should look like " +
             "something gave way.")]
    public Ease breakEase = Ease.InQuad;

    [Tooltip("Squash the label flat at the moment of the break, as a multiple of " +
             "its resting transform scale.")]
    public Vector3 breakSquash = new Vector3(0.86f, 0.66f, 1f);
    [Min(0f)] public float breakSquashDuration = 0.09f;

    [Header("Clock")]
    [Tooltip("Tick on real time. ON by default, and it should stay on — this is " +
             "a HUD element, and the same rule applies here as on the pause menu " +
             "and the dimmer.\n\n" +
             "A pause sets Time.timeScale to 0, and at zero timescale a scaled " +
             "tween does not run slowly, it does not run at all. Anything alive " +
             "at that moment — a swell halfway up, a colour halfway between two " +
             "steps, the heartbeat itself — freezes there and is still frozen " +
             "there on the pause screen the player is now looking at.\n\n" +
             "Whatever this is set to is pushed onto the ScaleJuice as well, so " +
             "the pops can't end up on a different clock from the ramp.")]
    public bool useUnscaledTime = true;

    // ---- State ---------------------------------------------------------------

    // The two things that are composed into what you actually see. Kept as
    // fields rather than read back off the label because they're driven by
    // separate tweens that overlap — a size tween and a heartbeat can both be
    // alive at once, and if each wrote fontSize directly the last one to run
    // that frame would win, which is an ordering nobody controls.
    float heatSize;    // font size the streak has earned, before the breath
    float pulse01;     // where in the breath we are, 0 to 1
    Color heatColor;   // colour the streak has earned, before the brightening

    float heat;        // 0-1, the current heat itself
    int streak;        // last streak reported to us

    // Notes the streak event leaves for the score event, stamped with the frame
    // they were written on.
    //
    // They exist because a Perfect arrives as TWO events one after the other —
    // the streak moved, then the score moved — and both want to do something to
    // the same transform. ScaleJuice runs one animation at a time by design, so
    // whichever fired second would silently cancel the first. Rather than fight
    // that, the streak event leaves a note and the score event, which lands in
    // the same frame, is the only thing that actually plays.
    //
    // The frame stamp is what makes that safe. A plain bool would survive until
    // something happened to clear it, and the paths where the second event never
    // comes are ordinary, not exotic: a whiff clears the streak without moving
    // the score at all. The note would sit there for as long as the player kept
    // playing and then eat the pop off some unrelated Weak Tease a minute later,
    // or fire a milestone shake for a milestone nobody reached.
    int milestoneFrame = -1;
    int swallowPopFrame = -1;

    Tween sizeTween;
    Tween colorTween;
    Tween pulseTween;
    Tween shakeTween;
    Tween tiltTween;

    // Where the label sits when nothing is shaking it, captured once at startup.
    //
    // Held because a shake tween samples its start value when it is CREATED, not
    // from some remembered origin — so restarting the shake on a Perfect that
    // lands while the label happens to be at the far side of a jitter would
    // re-centre the whole shake on that offset. Do that twenty times in a row and
    // the multiplier has walked off its anchor and stays there, because nothing
    // else in here writes position. This is the same hazard PlayPop guards
    // against on the scale, one property over.
    Vector3 restingLocalPosition;
    Vector3 restingLocalEuler;

    // The label's own rendered height in the units its POSITION is measured in,
    // so shake amplitudes can be authored as a fraction of "how big the text
    // looks" and stay correct wherever this component is used.
    //
    // The two are not the same units by default. Font size is in the label's
    // local space; localPosition is in the parent's. On a screen-space HUD at
    // scale 1 that distinction is invisible, which is exactly why it bites — the
    // combo label on the world-space canvas sits at scale ~0.0087, so a strength
    // tuned there and reused here would move the label about a hundred times too
    // far. Multiplying through by the scale reconciles them.
    float shakeUnits;

    // The authored font size, read off the label once at startup. Everything is
    // a multiple of this, so resizing the label in the inspector re-tunes the
    // whole ramp and none of the numbers above have to change — but it is read
    // ONCE, so that means resizing it and pressing play, not dragging it while
    // the game is running. Set Base Font Size if you want to pin it explicitly.
    float restingFontSize;

    // What was last actually written to the label, so Apply() can skip writes
    // that wouldn't change anything. Seeded to values nothing can produce, so
    // the very first Apply always goes through.
    float lastSize = -1f;
    Color lastTint = new Color(-1f, -1f, -1f, -1f);

    bool warnedNoLabel;
    bool initialised;

    void Awake() => EnsureInit();

    // Setup, called from Awake and again from the front of every public entry
    // point.
    //
    // The second half of that is not paranoia. Unity does not run every Awake in
    // the scene before it runs the first OnEnable — it initialises objects one
    // at a time — so ScoreHUD's OnEnable can, depending on nothing more than
    // scene order, bind and call in here before this component's own Awake has
    // happened. The resting font size would still be 0 at that point, and the
    // score label would spend the run rendering at zero point.
    void EnsureInit()
    {
        if (initialised) return;
        initialised = true;

        // Captured first, ahead of every early-out below. The bail-out path sets
        // enabled = false, which fires OnDisable, which restores the transform to
        // these — so if they were still zero at that point a missing label would
        // teleport the object to its parent's origin, and the visible symptom
        // would be a label in the wrong place rather than the warning that
        // actually explains it.
        restingLocalPosition = transform.localPosition;
        restingLocalEuler = transform.localEulerAngles;

        if (label == null) label = GetComponent<TMP_Text>();
        if (juice == null) juice = GetComponent<ScaleJuice>();

        if (label == null)
        {
            Debug.LogWarning("[ScoreHeat] No TMP_Text found — this component will do " +
                             "nothing. Put it on the score label, or assign Label.", this);
            enabled = false;
            return;
        }

        // Auto-sizing and a driven font size are mutually exclusive: TMP
        // recalculates fontSize every time it lays the text out, so every write
        // this component makes would be overwritten before it reached a pixel.
        // The symptom is a component that appears to do nothing at all, so it
        // says so rather than leaving you to find it.
        if (label.enableAutoSizing)
        {
            Debug.LogWarning("[ScoreHeat] The score label has Auto Size ticked, which " +
                             "overwrites the font size every layout — the streak ramp " +
                             "will have no visible effect. Turn Auto Size off on the " +
                             "label.", this);
        }

        restingFontSize = baseFontSize > 0f ? baseFontSize : label.fontSize;

        // Scale taken from the transform rather than from lossyScale on purpose:
        // localPosition is in the PARENT's space, so the only scale that belongs
        // in this conversion is the label's own. Everything above it in the
        // hierarchy scales the offset and the label together and cancels out.
        float scale = Mathf.Abs(transform.localScale.x);
        shakeUnits = restingFontSize * (scale > 0.0001f ? scale : 1f);

        // Force the juice onto the same clock. ScaleJuice defaults to game time,
        // which is right for the dog and wrong for anything on the HUD — left
        // alone, every pop and squash here would stop dead the moment the player
        // paused, mid-animation, at whatever size it had got to.
        if (juice != null) juice.useUnscaledTime = useUnscaledTime;

        if (NeedsDefaultGradient(heatGradient)) heatGradient = DefaultGradient();

        SnapToStreak(0);
    }

    void OnDestroy() => StopAll();

    // Tweens don't belong to the GameObject and don't stop when it does. An
    // infinite heartbeat left running on a switched-off label keeps calling
    // Apply() forever — on a component that is no longer supposed to be doing
    // anything, which is the sort of thing that shows up much later as a HUD
    // that flickers on a screen it isn't even on.
    void OnDisable() => StopAll();

    // The other half of that. OnDisable stops the tweens where they stand, so a
    // label switched off mid-break comes back orange and half-collapsed — and
    // the dirty-check in Apply() would then defend that state, since as far as
    // it knows the label already shows what it last wrote. Re-stating the streak
    // is the cheapest correct answer: it rebuilds size and colour from the
    // number rather than from whatever the interrupted tween had reached.
    //
    // Guarded on `initialised` because OnEnable can run before Awake, and there
    // is nothing to restate before the resting font size has been captured.
    void OnEnable()
    {
        if (initialised) SnapToStreak(streak);
    }

    // Called when the component is added, and on Reset in the inspector. Gives
    // you a usable ramp on the first frame instead of a black-to-black gradient
    // that looks broken until you go and author one.
    void Reset()
    {
        label = GetComponent<TMP_Text>();
        juice = GetComponent<ScaleJuice>();
        heatGradient = DefaultGradient();
    }

    // White → gold → orange → red → white-hot.
    //
    // The last step goes lighter rather than darker, which is backwards for a
    // "danger" ramp and right for a heat one: real things stop getting redder
    // past a point and start getting brighter, and the eye knows it. It also
    // solves a practical problem — a maxed streak needs to look different from
    // a very good one, and there is nowhere left to go after red except out.
    // Whether what we've been handed is a real ramp or just Unity's placeholder.
    //
    // A serialized Gradient is never null and never empty: Unity deserializes an
    // unauthored one into two opaque white keys at 0 and 1. So the obvious
    // "is it empty?" test can't fire, and a component added at runtime, or added
    // in the editor before this script existed, would silently run a white-to-
    // white ramp — the size would climb and the colour never would, which reads
    // as half the feature being broken rather than as a gradient nobody set.
    // Recognising the placeholder by shape is the only way to tell.
    static bool NeedsDefaultGradient(Gradient g)
    {
        if (g == null) return true;

        var keys = g.colorKeys;
        if (keys == null || keys.Length < 2) return true;

        for (int i = 0; i < keys.Length; i++)
            if (keys[i].color != Color.white) return false;   // somebody authored this

        // White all the way, but the alpha may still be doing something — a
        // ramp that fades the label in or out is authored work, and replacing it
        // with a colour ramp would throw it away without saying so.
        var alphas = g.alphaKeys;
        if (alphas != null)
            for (int i = 0; i < alphas.Length; i++)
                if (!Mathf.Approximately(alphas[i].alpha, 1f)) return false;

        return true;   // opaque white throughout: nothing to see, so give it a ramp
    }

    static Gradient DefaultGradient()
    {
        var g = new Gradient();
        g.SetKeys(
            new[]
            {
                new GradientColorKey(new Color(1f, 1f, 1f), 0f),
                new GradientColorKey(new Color(1f, 0.86f, 0.32f), 0.25f),
                new GradientColorKey(new Color(1f, 0.55f, 0.14f), 0.5f),
                new GradientColorKey(new Color(1f, 0.26f, 0.2f), 0.78f),
                new GradientColorKey(new Color(1f, 0.6f, 0.86f), 1f),
            },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(1f, 1f) });
        return g;
    }

    // ---- Telling the outside world ------------------------------------------

    // Whether there is anything left to look at.
    //
    // Exists for one specific caller: ScoreHUD hides the combo label at x1, and
    // if the heat lives on that label then "x1" and "the streak just died" are
    // the same moment — so the hide would switch off the mourning beat on the
    // frame it started. The HUD asks this instead of assuming.
    public bool IsCold => streak <= 0 && !sizeTween.isAlive;

    // The label has finished falling back to cold and can safely be hidden.
    //
    // Needed because IsCold goes true on its own schedule, halfway through a
    // tween nobody outside is watching. Without a nudge the HUD would only
    // re-check on the next combo change, and a label kept visible for the break
    // would stay visible until the player's next Perfect — which on the run they
    // just lost may be never.
    public event Action OnCooled;

    // ---- The way in ----------------------------------------------------------

    // The streak moved. This is the only thing ScoreHUD calls in normal play.
    public void SetStreak(int newStreak)
    {
        EnsureInit();
        if (label == null) return;

        int previous = streak;
        float previousHeat = heat;

        streak = Mathf.Max(0, newStreak);
        heat = HeatFor(streak);

        if (streak == 0)
        {
            // Only a fall gets the break beat. Arriving at 0 from 0 happens
            // whenever a run starts or a second mistake lands, and staging it
            // would mean the deflate plays more often than the thing it's
            // supposed to be mourning.
            if (previous > 0) Break(previousHeat);
            else Cool(instant: false);
            return;
        }

        RetargetSize(riseDuration, riseEase);
        RetargetColor(riseDuration);
        RestartPulse();
        RestartShake();

        PlayTick();

        // Noted, not played. Pop() lands later this same frame and owns the
        // transform.
        milestoneFrame = IsMilestone(streak) ? Time.frameCount : -1;
        swallowPopFrame = -1;
    }

    // The score itself moved. Separate from SetStreak because the two don't
    // always arrive together: a Weak Tease adds points while breaking the
    // streak, and a Weak from a standing start moves the score with no streak
    // event at all — so hanging the pop off the streak would leave those
    // changes silent.
    public void Pop()
    {
        EnsureInit();
        if (label == null || juice == null) return;

        // The break already had its say this frame. A reward pop landing on top
        // of the squash would read as the game congratulating you for the
        // mistake, and it would cut the squash off halfway through besides.
        if (swallowPopFrame == Time.frameCount) { swallowPopFrame = -1; return; }

        Vector3 multiplier = Vector3.Lerp(popCold, popHot, heat);

        if (milestoneFrame == Time.frameCount)
        {
            milestoneFrame = -1;
            multiplier = Vector3.Scale(multiplier, milestoneBonus);
        }

        PlayPop(multiplier, popDuration);
    }

    // Back to cold with no drama — for the start of a run, where there was
    // nothing to lose and a deflate would be reporting a loss that didn't happen.
    public void Cool(bool instant)
    {
        EnsureInit();
        if (label == null) return;

        streak = 0;
        heat = 0f;
        milestoneFrame = -1;
        swallowPopFrame = -1;

        if (instant) { SnapToStreak(0); return; }

        RetargetSize(breakDuration, Ease.OutQuad, announceCold: true);
        RetargetColor(breakDuration);
        StopPulse();
        StopShake();
    }

    // Everything, immediately, no tweens. Used on Awake and on a fresh bind, so
    // the label can't open a run wearing the last one's heat for a fifth of a
    // second before the tween catches up.
    public void SnapToStreak(int newStreak)
    {
        EnsureInit();
        if (label == null) return;

        StopAll();

        streak = Mathf.Max(0, newStreak);
        heat = HeatFor(streak);
        pulse01 = 0f;
        milestoneFrame = -1;
        swallowPopFrame = -1;
        heatSize = TargetSize;
        heatColor = TargetColor;

        Apply();

        if (streak > 0)
        {
            RestartPulse();
            RestartShake();
            return;
        }

        // Snapping to cold kills the break's size tween outright, so its
        // completion callback never runs and the announcement it owed would
        // simply be lost. Anything holding the label visible on the heat's
        // behalf — a combo label that would otherwise be hidden — would stay
        // pinned open for the rest of the run. Said here instead.
        OnCooled?.Invoke();
    }

    // ---- Internals -----------------------------------------------------------

    float HeatFor(int s)
    {
        if (s <= 0) return 0f;
        float t = Mathf.Clamp01(s / (float)Mathf.Max(1, streakForMaxHeat));
        return Mathf.Clamp01(heatCurve != null ? heatCurve.Evaluate(t) : t);
    }

    float TargetSize => restingFontSize * Mathf.LerpUnclamped(1f, maxSizeMultiplier, heat);
    Color TargetColor => heatGradient != null ? heatGradient.Evaluate(heat) : Color.white;

    // Tween the earned size, not the label. Everything funnels through Apply()
    // so the heartbeat can ride on top of a size that's still moving.
    void RetargetSize(float duration, Ease ease, bool announceCold = false)
    {
        if (sizeTween.isAlive) sizeTween.Stop();

        float to = TargetSize;
        if (duration <= 0f)
        {
            heatSize = to;
            Apply();
            if (announceCold) OnCooled?.Invoke();
            return;
        }

        // The lambda is `static` and its parameters are spelled out on purpose.
        // Static means it captures nothing, so it's allocated once for the whole
        // program rather than once per Perfect — and a Perfect is exactly the
        // frame you can least afford a collection on. The explicit types pin the
        // overload to the float one; PrimeTween also ships a double version, and
        // an untyped lambda gives the compiler nothing to choose with.
        sizeTween = Tween.Custom(this, heatSize, to, duration,
                                 static (ScoreHeat h, float v) => { h.heatSize = v; h.Apply(); },
                                 ease, useUnscaledTime: useUnscaledTime);

        // Hung on completion rather than announced up front, and PrimeTween only
        // runs OnComplete when the tween actually reaches the end — a Perfect
        // landing mid-cool stops this tween and the announcement correctly never
        // happens, because the label isn't cold any more, it's climbing again.
        if (announceCold)
            sizeTween.OnComplete(this, static h => h.OnCooled?.Invoke());
    }

    void RetargetColor(float duration)
    {
        if (colorTween.isAlive) colorTween.Stop();

        Color to = TargetColor;
        if (duration <= 0f) { heatColor = to; Apply(); return; }

        colorTween = Tween.Custom(this, heatColor, to, duration,
                                  static (ScoreHeat h, Color c) => { h.heatColor = c; h.Apply(); },
                                  Ease.OutQuad, useUnscaledTime: useUnscaledTime);
    }

    // How hard the breath is showing right now: nothing below the threshold,
    // full strength at max heat. Ramped rather than switched on, or the label
    // would visibly start twitching the instant a streak crossed a number.
    float PulseStrength =>
        pulseFromHeat >= 1f ? 0f : Mathf.Clamp01(Mathf.InverseLerp(pulseFromHeat, 1f, heat));

    void RestartPulse()
    {
        StopPulse();

        if (PulseStrength <= 0f || pulseAmount <= 0f) { Apply(); return; }

        // Restarted from phase 0 on every Perfect rather than left running, so
        // the heartbeat re-syncs to the player's input. A free-running pulse
        // drifts out of phase with the taps within a few seconds and stops
        // feeling like the label reacting to anything.
        float rate = Mathf.Max(0.01f, Mathf.Lerp(pulseRateAtStart, pulseRateAtMax, heat));
        float halfBeat = 0.5f / rate;

        pulse01 = 0f;
        pulseTween = Tween.Custom(this, 0f, 1f, halfBeat,
                                  static (ScoreHeat h, float v) => { h.pulse01 = v; h.Apply(); },
                                  Ease.InOutSine, cycles: -1, cycleMode: CycleMode.Yoyo,
                                  useUnscaledTime: useUnscaledTime);
    }

    // The length of one shake cycle, and it has to be far longer than any streak
    // could possibly last.
    //
    // Not a tuning value — a workaround, and worth writing down because the
    // obvious number here is wrong in a way you'd never guess from the symptom.
    // `enableFalloff: false` turns off the shake's strength-over-time curve, and
    // that is ALL it turns off. PrimeTween separately applies a fade in and out
    // at the ends of every CYCLE, unconditionally, so a shake looped on
    // one-second cycles ramps up from nothing and back down to nothing once a
    // second — a dead beat where the label is perfectly still, on a metronome,
    // in the middle of what is supposed to be a continuous rattle. Both tweens
    // would hit it together and it reads as a stutter.
    //
    // Ten minutes of cycle means the fade-in happens once, at the moment the
    // shake starts, which is exactly where you want it, and the fade-out is
    // never reached in a session — the tween is torn down and rebuilt on every
    // Perfect long before then. Float precision at this length is not a concern:
    // a frame moves the interpolation factor by ~3e-5, hundreds of ulps.
    const float ShakeCycle = 600f;

    // How hard the rattle is showing right now. Same shape as PulseStrength and
    // for the same reason — a shake that switched on at a threshold would make
    // one particular Perfect look like it broke something.
    float ShakeStrength =>
        shakeFromHeat >= 1f ? 0f : Mathf.Clamp01(Mathf.InverseLerp(shakeFromHeat, 1f, heat));

    // Rebuild the rattle for the current heat.
    //
    // Rebuilt rather than retuned because PrimeTween's shakes are fixed in
    // amplitude and frequency once created — there is no "make this one angrier"
    // — so escalating means throwing the old one away on every Perfect and
    // starting a hotter one. That's cheap, and it has a side benefit: each
    // Perfect re-seeds the jitter, so the label visibly flinches on the beat
    // rather than droning through it.
    void RestartShake()
    {
        StopShake();

        float s = ShakeStrength;
        if (s <= 0f || shakeUnits <= 0f) return;

        float amp = Mathf.Lerp(shakeAtStart, shakeAtMax, s) * shakeUnits;
        float hz = Mathf.Max(0.01f, Mathf.Lerp(shakeHzAtStart, shakeHzAtMax, s));

        if (amp > 0f)
        {
            Vector3 strength = shakeAxisBias * amp;
            if (strength != Vector3.zero)
            {
                shakeTween = Tween.ShakeLocalPosition(
                    transform, strength, ShakeCycle, frequency: hz,
                    enableFalloff: false, cycles: -1,
                    useUnscaledTime: useUnscaledTime);
            }
        }

        // Rotation runs slightly slower than position — a tilt on exactly the
        // same clock as the jitter fuses into one rigid motion, whereas a small
        // offset between them keeps the label looking like it's being buffeted
        // from several directions at once.
        float tilt = shakeTiltAtMax * s;
        if (tilt > 0f)
        {
            tiltTween = Tween.ShakeLocalRotation(
                transform, new Vector3(0f, 0f, tilt), ShakeCycle, frequency: hz * 0.7f,
                enableFalloff: false, cycles: -1,
                useUnscaledTime: useUnscaledTime);
        }
    }

    // Stop the rattle and put the label back where it belongs.
    //
    // The restore is the important half. A shake stopped mid-swing leaves the
    // transform at whatever offset it had reached, and nothing else in this
    // component ever writes position or rotation — so a streak that died on an
    // unlucky frame would leave the multiplier permanently sitting a few pixels
    // off and very slightly crooked, for the rest of the session.
    //
    // Writing the transform is safe from OnDisable and OnDestroy; it is the
    // GameObject's own transform, and it outlives its components.
    void StopShake()
    {
        if (shakeTween.isAlive) shakeTween.Stop();
        if (tiltTween.isAlive) tiltTween.Stop();

        transform.localPosition = restingLocalPosition;
        transform.localEulerAngles = restingLocalEuler;
    }

    void StopPulse()
    {
        if (pulseTween.isAlive) pulseTween.Stop();

        // Applied, not just zeroed. Stopping mid-breath leaves the label sitting
        // at whatever the swell had reached, and the callers that follow this
        // don't all write the label again — a zero-duration retarget takes the
        // early path and never calls Apply.
        if (pulse01 != 0f)
        {
            pulse01 = 0f;
            Apply();
        }
    }

    // The single place anything is written to the label. Both live values are
    // composed here rather than each tween touching TMP directly — with two or
    // three tweens alive at once, per-tween writes would fight for the last word
    // each frame and the label would judder.
    void Apply()
    {
        if (label == null)
        {
            if (!warnedNoLabel)
            {
                warnedNoLabel = true;
                Debug.LogWarning("[ScoreHeat] Lost the label mid-run.", this);
            }
            return;
        }

        float breath = PulseStrength * pulse01;

        float size = heatSize * (1f + pulseAmount * breath);
        Color tint = pulseBrighten > 0f
            ? Color.Lerp(heatColor, Color.white, pulseBrighten * breath)
            : heatColor;

        // Written only when the value actually moved. Both of these are TMP
        // properties that flag the text for a full layout and mesh rebuild on
        // assignment, whether or not anything changed — and up to three tweens
        // call in here on the same frame, each having moved only one of the two.
        // Without the guard, a colour tween would pay for a size rebuild and
        // vice versa, all run, on a phone.
        if (!Mathf.Approximately(size, lastSize))
        {
            lastSize = size;
            label.fontSize = size;
        }

        if (tint != lastTint)
        {
            lastTint = tint;
            label.color = tint;
        }
    }

    // Every transform animation this component plays goes through here, and the
    // snap in front of it is not optional.
    //
    // ScaleJuice's PopAndReturn is a yoyo, and a yoyo returns to wherever the
    // scale was when the tween was CREATED — not to the resting scale. Perfects
    // can land closer together than a pop lasts, and the death squash is 0.66 on
    // Y, so interrupting one mid-flight would leave the label yoyoing home to
    // three-quarter height and staying there. Nothing later puts it back: the
    // heat drives font size, not transform scale, so a retry inherits a squashed
    // score label and there is no obvious culprit. ScaleJuice.Punch guards
    // itself the same way, for the same reason.
    void PlayPop(Vector3 multiplier, float duration)
    {
        juice.SnapToRest();
        juice.PopAndReturn(multiplier, duration);
    }

    bool IsMilestone(int s)
    {
        if (milestones == null) return false;
        for (int i = 0; i < milestones.Length; i++)
            if (milestones[i] == s) return true;
        return false;
    }

    void Break(float lostHeat)
    {
        StopPulse();

        // Cut dead, not faded out. A rattle that eased away would be the kindest
        // reading of what just happened, and kindness is not what this moment is
        // for — the silence of the label going perfectly still is the loudest
        // thing available here, and it costs nothing. The size and colour still
        // take breakDuration to fall, so the label sits there frozen and orange
        // for a beat before it cools, which is precisely the pause the player
        // needs to register what they threw away.
        StopShake();

        milestoneFrame = -1;

        bool worthMourning = lostHeat >= breakBeatFromHeat;

        if (worthMourning)
        {
            // Snap, don't fade. The instant of the loss is the only frame the
            // player will remember and it has to be a hard cut — a tweened
            // colour would make the mistake feel gradual, which is a lie about
            // what just happened.
            if (colorTween.isAlive) colorTween.Stop();
            heatColor = breakFlash;
            Apply();

            RetargetColor(breakDuration);

            if (juice != null) PlayPop(breakSquash, breakSquashDuration);

            PlayClip(breakSfx, breakVolume, 1f);

            // A Weak Tease breaks the streak AND pays out, so the score event is
            // right behind this one, in this same frame. The squash has to
            // survive it — see the note on the stamp itself.
            swallowPopFrame = Time.frameCount;
        }
        else
        {
            RetargetColor(breakDuration);
            swallowPopFrame = -1;
        }

        RetargetSize(breakDuration, breakEase, announceCold: true);
    }

    // The rising tick. Pitched off heat rather than off the raw streak so it
    // climbs on the same curve everything else does — the sound and the size
    // reaching the top together is what makes the ceiling read as a ceiling.
    void PlayTick()
    {
        PlayClip(streakSfx, streakVolume, Mathf.Lerp(streakMinPitch, streakMaxPitch, heat));
    }

    void PlayClip(string sfxName, float volume, float pitch)
    {
        if (string.IsNullOrEmpty(sfxName)) return;
        if (AudioManager.Instance == null) return;

        AudioManager.Instance.PlaySFX(sfxName, volume, pitch);
    }

    // Kills everything in flight. Deliberately does NOT write the label — it
    // runs during teardown, where touching a component that may already be gone
    // is how you get an exception in the last frame of the scene.
    //
    // The breath is zeroed anyway. Leaving it wherever the pulse happened to be
    // would bake that swell into every future Apply(): the label would come back
    // permanently a few percent too big and a few percent too white, and the
    // dirty-check in Apply() would agree that nothing was wrong.
    void StopAll()
    {
        if (sizeTween.isAlive) sizeTween.Stop();
        if (colorTween.isAlive) colorTween.Stop();
        if (pulseTween.isAlive) pulseTween.Stop();

        pulse01 = 0f;

        // The one exception to "don't write anything" above, and it has to be:
        // an offset left in the transform is not a value that gets recomputed
        // next time like size and colour are, it's a permanent displacement that
        // nothing in here would ever notice or correct.
        StopShake();
    }

    // ---- Inspector test hooks ------------------------------------------------
    // Enter play mode, then run these off the component's context menu to see
    // each state without having to land the streak by hand.

    [ContextMenu("Preview: Cold")]      void PreviewCold() => SnapToStreak(0);
    [ContextMenu("Preview: Warm")]      void PreviewWarm() => SetStreak(Mathf.Max(1, streakForMaxHeat / 4));
    [ContextMenu("Preview: Hot")]       void PreviewHot() => SetStreak(Mathf.Max(1, streakForMaxHeat / 2));
    [ContextMenu("Preview: Maxed")]     void PreviewMax() => SetStreak(streakForMaxHeat);
    [ContextMenu("Preview: The Break")] void PreviewBreak() => SetStreak(0);
}
