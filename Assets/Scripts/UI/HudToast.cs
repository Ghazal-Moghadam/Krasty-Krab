using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Short centered HUD message for plate/disposal feedback without touching OrderUI layout.
/// </summary>
public class HudToast : MonoBehaviour
{
    public static HudToast Instance { get; private set; }

    [SerializeField, Min(0.2f)] private float duration = 1.8f;
    [SerializeField] private Vector2 anchoredPosition = new Vector2(0f, 120f);

    private TextMeshProUGUI label;
    private float hideAt;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureLayout();
        Hide();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (label != null && label.gameObject.activeSelf && Time.unscaledTime >= hideAt)
            Hide();
    }

    public static void Show(string message)
    {
        Show(message, -1f);
    }

    /// <param name="durationSeconds">
    /// Visible duration. Pass &lt;= 0 to use the component default.
    /// </param>
    public static void Show(string message, float durationSeconds)
    {
        HudToast toast = EnsureExists();
        if (toast == null)
            return;
        toast.ShowInternal(message, durationSeconds);
    }

    public static HudToast EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameObject canvas = GameObject.Find("OrderUICanvas");
        if (canvas == null)
            return null;

        HudToast existing = canvas.GetComponent<HudToast>();
        if (existing != null)
            return existing;

        return canvas.AddComponent<HudToast>();
    }

    private void ShowInternal(string message, float durationSeconds = -1f)
    {
        EnsureLayout();
        LocalizationManager fonts = LocalizationManager.EnsureExists();
        if (fonts != null)
            fonts.ApplyText(label, message ?? string.Empty);
        else
            label.text = message ?? string.Empty;
        label.gameObject.SetActive(true);
        float seconds = durationSeconds > 0f ? durationSeconds : duration;
        hideAt = Time.unscaledTime + seconds;
    }

    private void Hide()
    {
        if (label != null)
            label.gameObject.SetActive(false);
    }

    private void EnsureLayout()
    {
        if (label != null)
            return;

        RectTransform parent = transform as RectTransform;
        Transform safe = transform.Find("SafeArea");
        if (safe != null)
            parent = safe as RectTransform;
        else
        {
            SafeAreaFitter fitter = GetComponentInChildren<SafeAreaFitter>(true);
            if (fitter != null)
                parent = fitter.transform as RectTransform;
        }

        GameObject go = new GameObject("HudToast", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0f);
        rt.pivot = new Vector2(0.5f, 0f);
        rt.anchoredPosition = anchoredPosition;
        rt.sizeDelta = new Vector2(420f, 40f);
        Image bg = go.GetComponent<Image>();
        bg.color = new Color(0.08f, 0.1f, 0.06f, 0.88f);
        bg.raycastTarget = false;

        GameObject textGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        textGo.transform.SetParent(go.transform, false);
        RectTransform textRt = textGo.GetComponent<RectTransform>();
        textRt.anchorMin = Vector2.zero;
        textRt.anchorMax = Vector2.one;
        textRt.offsetMin = new Vector2(8f, 2f);
        textRt.offsetMax = new Vector2(-8f, -2f);
        label = textGo.GetComponent<TextMeshProUGUI>();
        label.fontSize = 20f;
        label.color = new Color(1f, 0.85f, 0.3f, 1f);
        label.alignment = TextAlignmentOptions.Center;
        label.fontStyle = FontStyles.Bold;
        label.raycastTarget = false;
    }
}
