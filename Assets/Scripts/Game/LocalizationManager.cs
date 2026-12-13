using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
#if UNITY_EDITOR
using UnityEditor;
#endif

/// <summary>
/// English-only UI font service. Applies Lalezar SDF to TMP labels.
/// No language switching, RTL, or localization tables.
/// </summary>
public class LocalizationManager : MonoBehaviour
{
    public static LocalizationManager Instance { get; private set; }

    private const string LalezarResourcesPath = "Fonts/Lalezar SDF";
    private const string LalezarAssetPath = "Assets/Fonts/Lalezar SDF.asset";

    [SerializeField] private TMP_FontAsset primaryFont;

    private bool sceneHooked;

    public TMP_FontAsset ActiveFont => primaryFont;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        ResolveFonts();
        HookScene();
    }

    private void OnDestroy()
    {
        UnhookScene();
        if (Instance == this)
            Instance = null;
    }

    public static LocalizationManager EnsureExists()
    {
        if (Instance != null)
            return Instance;

        LocalizationManager existing = FindFirstObjectByType<LocalizationManager>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("LocalizationManager");
        return go.AddComponent<LocalizationManager>();
    }

    /// <summary>Assign Lalezar and set English text (LTR).</summary>
    public void ApplyText(TextMeshProUGUI tmp, string text)
    {
        if (tmp == null)
            return;

        ApplyStyle(tmp);
        tmp.text = text ?? string.Empty;
    }

    /// <summary>Font + LTR only. Prefer ApplyText when setting copy.</summary>
    public void ApplyStyle(TextMeshProUGUI tmp)
    {
        if (tmp == null)
            return;

        ResolveFonts();
        if (primaryFont != null)
        {
            try
            {
                tmp.font = primaryFont;
            }
            catch (MissingReferenceException)
            {
            }
        }

        tmp.isRightToLeftText = false;
    }

    public void ApplyFontToAllOpenUi()
    {
        ResolveFonts();
        TextMeshProUGUI[] labels = FindObjectsByType<TextMeshProUGUI>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < labels.Length; i++)
        {
            TextMeshProUGUI tmp = labels[i];
            if (tmp == null)
                continue;

            if (primaryFont != null)
            {
                try { tmp.font = primaryFont; }
                catch (MissingReferenceException) { }
            }

            tmp.isRightToLeftText = false;
        }
    }

    private void HookScene()
    {
        if (sceneHooked)
            return;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        sceneHooked = true;
    }

    private void UnhookScene()
    {
        if (!sceneHooked)
            return;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        sceneHooked = false;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        ApplyFontToAllOpenUi();
    }

    private void ResolveFonts()
    {
        if (primaryFont != null)
            return;

        primaryFont = Resources.Load<TMP_FontAsset>(LalezarResourcesPath);
#if UNITY_EDITOR
        if (primaryFont == null)
            primaryFont = AssetDatabase.LoadAssetAtPath<TMP_FontAsset>(LalezarAssetPath);
#endif
        if (primaryFont == null)
            primaryFont = Resources.Load<TMP_FontAsset>("Fonts & Materials/LiberationSans SDF");
    }

    public void SetPrimaryFont(TMP_FontAsset font)
    {
        if (font != null)
            primaryFont = font;
    }
}
