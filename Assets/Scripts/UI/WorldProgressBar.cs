using UnityEngine;

/// <summary>
/// World-space progress bar using SpriteRenderers. Fill amount is 0..1 via fill pivot scale.x.
/// </summary>
public class WorldProgressBar : MonoBehaviour
{
    [SerializeField] private SpriteRenderer background;
    [SerializeField] private SpriteRenderer fill;
    [SerializeField] private Vector2 size = new Vector2(1.1f, 0.14f);
    [SerializeField] private Color backgroundColor = new Color(0.08f, 0.08f, 0.08f, 0.92f);
    [SerializeField] private Color fullColor = new Color(0.25f, 0.85f, 0.3f, 1f);
    [SerializeField] private Color emptyColor = new Color(0.9f, 0.15f, 0.12f, 1f);
    [SerializeField] private bool depleting = true;

    private float amount = 1f;
    private Transform fillPivot;
    private bool urgentBlink;
    private float blinkPhase;

    public float Amount => amount;
    public bool UrgentBlink => urgentBlink;

    public void Configure(Vector2 barSize, bool isDepleting, int sortingOrder)
    {
        size = barSize;
        depleting = isDepleting;
        EnsureBuilt(sortingOrder);
        ApplyVisual();
    }

    public void SetDepleting(bool isDepleting)
    {
        depleting = isDepleting;
        ApplyVisual();
    }

    public void SetAmount(float value)
    {
        amount = Mathf.Clamp01(value);
        ApplyVisual();
    }

    /// <summary>
    /// Late-order warning: solid red fill that blinks until cleared.
    /// </summary>
    public void SetUrgentBlink(bool enabled)
    {
        if (urgentBlink == enabled)
            return;
        urgentBlink = enabled;
        if (!urgentBlink)
            blinkPhase = 0f;
        ApplyVisual();
    }

    public void SetVisible(bool visible)
    {
        if (gameObject.activeSelf != visible)
            gameObject.SetActive(visible);
        if (!visible)
            SetUrgentBlink(false);
        if (visible)
            ApplyVisual();
    }

    private void Update()
    {
        if (!urgentBlink || !gameObject.activeInHierarchy)
            return;
        blinkPhase += Time.unscaledDeltaTime;
        ApplyVisual();
    }

    private void EnsureBuilt(int sortingOrder)
    {
        Sprite white = ProgressBarSprites.WhiteSprite;

        if (background == null)
        {
            GameObject bgGo = new GameObject("Background");
            bgGo.transform.SetParent(transform, false);
            background = bgGo.AddComponent<SpriteRenderer>();
            background.sprite = white;
            background.color = backgroundColor;
            background.sortingLayerName = "Characters";
            background.sortingOrder = sortingOrder;
            bgGo.transform.localScale = new Vector3(size.x, size.y, 1f);
        }

        if (fillPivot == null)
        {
            GameObject pivotGo = new GameObject("FillPivot");
            pivotGo.transform.SetParent(transform, false);
            fillPivot = pivotGo.transform;
            fillPivot.localPosition = new Vector3(-size.x * 0.5f, 0f, 0f);
        }

        if (fill == null)
        {
            GameObject fillGo = new GameObject("Fill");
            fillGo.transform.SetParent(fillPivot, false);
            fill = fillGo.AddComponent<SpriteRenderer>();
            fill.sprite = white;
            fill.color = fullColor;
            fill.sortingLayerName = "Characters";
            fill.sortingOrder = sortingOrder + 1;
            // Anchor fill's left edge at the pivot; scale pivot.x for amount.
            fillGo.transform.localPosition = new Vector3(0.5f, 0f, 0f);
            fillGo.transform.localScale = new Vector3(size.x, size.y * 0.65f, 1f);
        }

        background.sortingOrder = sortingOrder;
        fill.sortingOrder = sortingOrder + 1;
    }

    private void ApplyVisual()
    {
        if (background != null)
        {
            background.transform.localScale = new Vector3(size.x, size.y, 1f);
            background.color = backgroundColor;
        }

        if (fillPivot != null)
        {
            fillPivot.localPosition = new Vector3(-size.x * 0.5f, 0f, 0f);
            fillPivot.localScale = new Vector3(Mathf.Max(0.001f, amount), 1f, 1f);
        }

        if (fill != null)
        {
            fill.transform.localPosition = new Vector3(0.5f, 0f, 0f);
            fill.transform.localScale = new Vector3(size.x, size.y * 0.65f, 1f);
            if (urgentBlink)
            {
                // Blink between bright red and dim red (~2 Hz).
                float pulse = (Mathf.Sin(blinkPhase * Mathf.PI * 4f) + 1f) * 0.5f;
                Color bright = new Color(1f, 0.12f, 0.08f, 1f);
                Color dim = new Color(0.55f, 0.05f, 0.05f, 0.85f);
                fill.color = Color.Lerp(dim, bright, pulse);
            }
            else
            {
                fill.color = depleting
                    ? Color.Lerp(emptyColor, fullColor, amount)
                    : Color.Lerp(new Color(0.3f, 0.6f, 1f, 1f), fullColor, amount);
            }
        }
    }
}

public static class ProgressBarSprites
{
    private static Sprite whiteSprite;

    public static Sprite WhiteSprite
    {
        get
        {
            if (whiteSprite != null)
                return whiteSprite;

            Texture2D tex = new Texture2D(4, 4, TextureFormat.RGBA32, false);
            Color[] pixels = new Color[16];
            for (int i = 0; i < pixels.Length; i++)
                pixels[i] = Color.white;
            tex.SetPixels(pixels);
            tex.Apply(false, true);
            tex.filterMode = FilterMode.Bilinear;
            whiteSprite = Sprite.Create(tex, new Rect(0f, 0f, 4f, 4f), new Vector2(0.5f, 0.5f), 4f);
            whiteSprite.name = "ProgressBarWhite";
            return whiteSprite;
        }
    }
}
