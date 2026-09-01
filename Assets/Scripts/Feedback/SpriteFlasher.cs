using UnityEngine;
using PrimeTween;

// Drop this on ANY GameObject with a SpriteRenderer to give it a hit flash.
// It swaps the renderer onto an instance of the Custom/SpriteFlash shader and
// drives _FlashAmount from 1 -> 0 with PrimeTween.
//
// Usage from another script:
//     flasher.Flash();                       // uses the inspector defaults
//     flasher.Flash(Color.red);              // one-off colour
//     flasher.Flash(Color.red, 0.15f);       // one-off colour + duration
//
// Nothing here knows about the hand, the dog, or the game — reuse it freely.
[DisallowMultipleComponent]
public class SpriteFlasher : MonoBehaviour
{
    public const string DefaultShaderName = "Custom/SpriteFlash";

    [Header("References")]
    [Tooltip("Defaults to the SpriteRenderer on this GameObject.")]
    public SpriteRenderer targetRenderer;
    [Tooltip("Leave empty to auto-find Custom/SpriteFlash at runtime.")]
    public Shader flashShader;

    [Header("Defaults")]
    public Color flashColor = Color.white;
    public float flashDuration = 0.2f;
    public Ease ease = Ease.OutQuad;

    static readonly int FlashAmountId = Shader.PropertyToID("_FlashAmount");
    static readonly int FlashColorId = Shader.PropertyToID("_FlashColor");

    Material flashMat;   // instanced material owned by this component
    Tween flashTween;    // active flash (so repeat hits restart cleanly)

    // True once we have a working material to drive.
    public bool IsReady => flashMat != null;

    void Awake()
    {
        if (targetRenderer == null) targetRenderer = GetComponent<SpriteRenderer>();
        if (flashShader == null) flashShader = Shader.Find(DefaultShaderName);

        if (targetRenderer == null || flashShader == null)
        {
            Debug.LogWarning($"{name}: SpriteFlasher needs a SpriteRenderer and the {DefaultShaderName} shader.", this);
            return;
        }

        flashMat = new Material(flashShader);
        flashMat.SetColor(FlashColorId, flashColor);
        flashMat.SetFloat(FlashAmountId, 0f);
        targetRenderer.material = flashMat;
    }

    void OnDestroy()
    {
        if (flashTween.isAlive) flashTween.Stop();
        if (flashMat != null) Destroy(flashMat);
    }

    // Flash with the inspector defaults.
    public void Flash() => Flash(flashColor, flashDuration);

    // Flash a specific colour, default duration.
    public void Flash(Color color) => Flash(color, flashDuration);

    // Flash a specific colour for a specific duration.
    public void Flash(Color color, float duration)
    {
        if (flashMat == null) return;

        flashMat.SetColor(FlashColorId, color);
        if (flashTween.isAlive) flashTween.Stop();
        flashTween = Tween.MaterialProperty(flashMat, FlashAmountId, 1f, 0f, duration, ease);
    }

    // Hold the flash at a fixed amount (0-1) — useful for charge-ups, stuns,
    // or anything that wants to drive the flash itself.
    public void SetAmount(float amount)
    {
        if (flashMat == null) return;
        if (flashTween.isAlive) flashTween.Stop();
        flashMat.SetFloat(FlashAmountId, Mathf.Clamp01(amount));
    }

    // Cancel any flash in progress and return to normal colours.
    public void StopFlash() => SetAmount(0f);
}
