using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;
using TMPro;

/// <summary>
/// Screen-space patience strip shown only in the Kitchen scene.
/// Mirrors restaurant customer patience from CustomerManager without changing
/// world-space Restaurant overhead bars.
/// </summary>
public class KitchenCustomerPatienceHud : MonoBehaviour
{
    public static KitchenCustomerPatienceHud Instance { get; private set; }

    private const float BarWidth = 160f;
    private const float EntrySpacing = 12f;
    private const float BottomMargin = 28f;

    private RectTransform root;
    private RectTransform strip;
    private readonly Dictionary<int, Entry> entries = new Dictionary<int, Entry>();
    private readonly List<int> removeBuffer = new List<int>();
    private bool subscribed;
    private bool built;

    private class Entry
    {
        public int CustomerId;
        public GameObject Root;
        public Image Fill;
        public TextMeshProUGUI Label;
        public float BlinkPhase;
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureBuilt();
        Hook();
        RefreshVisibility();
    }

    private void OnDestroy()
    {
        Unhook();
        if (Instance == this)
            Instance = null;
    }

    public static KitchenCustomerPatienceHud EnsureExists()
    {
        if (Instance != null)
            return Instance;

        KitchenCustomerPatienceHud existing = FindFirstObjectByType<KitchenCustomerPatienceHud>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("KitchenCustomerPatienceHud");
        return go.AddComponent<KitchenCustomerPatienceHud>();
    }

    private void Hook()
    {
        if (subscribed)
            return;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        CustomerManager manager = CustomerManager.EnsureExists();
        manager.RecordsChanged -= HandleRecordsChanged;
        manager.RecordsChanged += HandleRecordsChanged;
        subscribed = true;
    }

    private void Unhook()
    {
        if (!subscribed)
            return;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (CustomerManager.Instance != null)
            CustomerManager.Instance.RecordsChanged -= HandleRecordsChanged;
        subscribed = false;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        RefreshVisibility();
        SyncFromManager();
    }

    private void HandleRecordsChanged()
    {
        SyncFromManager();
    }

    private void Update()
    {
        SyncFromManager();
    }

    private void RefreshVisibility()
    {
        EnsureBuilt();
        bool inKitchen = SceneManager.GetActiveScene().name == "Kitchen";
        if (root != null)
            root.gameObject.SetActive(inKitchen);

        if (!inKitchen)
            ClearEntries();
    }

    private void SyncFromManager()
    {
        if (root == null || !root.gameObject.activeSelf)
            return;

        CustomerManager manager = CustomerManager.EnsureExists();
        if (manager == null)
        {
            ClearEntries();
            return;
        }

        IReadOnlyList<CustomerRuntimeRecord> records = manager.Records;
        HashSet<int> liveIds = new HashSet<int>();

        for (int i = 0; i < records.Count; i++)
        {
            CustomerRuntimeRecord record = records[i];
            if (!ShouldShow(record))
                continue;

            liveIds.Add(record.CustomerId);
            if (!entries.TryGetValue(record.CustomerId, out Entry entry) || entry == null || entry.Root == null)
            {
                if (entry != null && entry.Root != null)
                    Destroy(entry.Root);
                entry = CreateEntry(record);
                entries[record.CustomerId] = entry;
            }

            UpdateEntry(entry, record, manager);
        }

        removeBuffer.Clear();
        foreach (KeyValuePair<int, Entry> pair in entries)
        {
            if (!liveIds.Contains(pair.Key))
                removeBuffer.Add(pair.Key);
        }

        for (int i = 0; i < removeBuffer.Count; i++)
        {
            int id = removeBuffer[i];
            if (entries.TryGetValue(id, out Entry dead) && dead != null && dead.Root != null)
            {
                dead.Root.transform.SetParent(null, false);
                Object.Destroy(dead.Root);
            }
            entries.Remove(id);
        }

        SweepOrphanStripChildren();
        LayoutEntries();
    }

    private void SweepOrphanStripChildren()
    {
        if (strip == null)
            return;

        for (int c = strip.childCount - 1; c >= 0; c--)
        {
            Transform child = strip.GetChild(c);
            if (child == null)
                continue;

            bool tracked = false;
            foreach (KeyValuePair<int, Entry> pair in entries)
            {
                if (pair.Value != null && pair.Value.Root == child.gameObject)
                {
                    tracked = true;
                    break;
                }
            }

            if (!tracked)
            {
                child.SetParent(null, false);
                if (Application.isPlaying)
                    Object.Destroy(child.gameObject);
                else
                    Object.DestroyImmediate(child.gameObject);
            }
        }
    }

    private static bool ShouldShow(CustomerRuntimeRecord record)
    {
        if (record == null)
            return false;
        if (record.State == CustomerState.Leaving
            || record.State == CustomerState.Dissatisfied
            || record.State == CustomerState.Paying)
            return false;

        bool waitingRegistration = record.State == CustomerState.WaitingForOrderRegistration && !record.HasRegisteredOrder;
        bool waitingFood = record.HasRegisteredOrder
            && (record.State == CustomerState.WaitingForFood
                || record.State == CustomerState.PlacingOrder
                || record.OrderStatus == OrderStatus.Placed
                || record.OrderStatus == OrderStatus.Preparing
                || record.OrderStatus == OrderStatus.ReadyToServe)
            && record.State != CustomerState.ReceivingFood
            && record.State != CustomerState.Eating
            && record.State != CustomerState.WalkingToCashier
            && record.State != CustomerState.WaitingAtCashier;

        return waitingRegistration || waitingFood;
    }

    private void EnsureBuilt()
    {
        if (built && root != null)
            return;

        Canvas canvas = null;
        GameplayHud hud = FindFirstObjectByType<GameplayHud>();
        if (hud != null)
            canvas = hud.GetComponentInParent<Canvas>();

        if (canvas == null)
        {
            GameObject canvasGo = new GameObject(
                "KitchenPatienceCanvas",
                typeof(Canvas),
                typeof(CanvasScaler),
                typeof(GraphicRaycaster));
            canvas = canvasGo.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = 80;
            CanvasScaler scaler = canvasGo.GetComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            DontDestroyOnLoad(canvasGo);
        }

        GameObject rootGo = new GameObject("KitchenPatienceRoot", typeof(RectTransform), typeof(CanvasGroup));
        rootGo.transform.SetParent(canvas.transform, false);
        root = rootGo.GetComponent<RectTransform>();
        root.anchorMin = Vector2.zero;
        root.anchorMax = Vector2.one;
        root.offsetMin = Vector2.zero;
        root.offsetMax = Vector2.zero;
        CanvasGroup group = rootGo.GetComponent<CanvasGroup>();
        group.blocksRaycasts = false;
        group.interactable = false;

        GameObject stripGo = new GameObject("PatienceStrip", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        stripGo.transform.SetParent(root, false);
        strip = stripGo.GetComponent<RectTransform>();
        strip.anchorMin = new Vector2(0.5f, 0f);
        strip.anchorMax = new Vector2(0.5f, 0f);
        strip.pivot = new Vector2(0.5f, 0f);
        strip.anchoredPosition = new Vector2(0f, BottomMargin);
        strip.sizeDelta = new Vector2(200f, 56f);

        HorizontalLayoutGroup layout = stripGo.GetComponent<HorizontalLayoutGroup>();
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.spacing = EntrySpacing;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        layout.padding = new RectOffset(8, 8, 4, 4);

        built = true;
    }

    private Entry CreateEntry(CustomerRuntimeRecord record)
    {
        // Prefer UI white sprite so Filled images render in Screen Space Overlay.
        Sprite white = UiWhiteSprite.Sprite;
        if (white == null)
            white = ProgressBarSprites.WhiteSprite;

        GameObject go = new GameObject("Patience_" + record.CustomerId, typeof(RectTransform));
        go.transform.SetParent(strip, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.sizeDelta = new Vector2(BarWidth, 48f);

        GameObject labelGo = new GameObject("Label", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        labelGo.transform.SetParent(go.transform, false);
        RectTransform labelRt = labelGo.GetComponent<RectTransform>();
        labelRt.anchorMin = new Vector2(0f, 0.55f);
        labelRt.anchorMax = new Vector2(1f, 1f);
        labelRt.offsetMin = Vector2.zero;
        labelRt.offsetMax = Vector2.zero;
        TextMeshProUGUI label = labelGo.GetComponent<TextMeshProUGUI>();
        label.fontSize = 14f;
        label.alignment = TextAlignmentOptions.Center;
        label.color = new Color(0.95f, 0.92f, 0.85f, 1f);
        label.raycastTarget = false;
        label.text = string.IsNullOrEmpty(record.DisplayName) ? ("#" + record.CustomerId) : record.DisplayName;
        LocalizationManager.EnsureExists().ApplyText(label, label.text);

        GameObject bgGo = new GameObject("Bg", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        bgGo.transform.SetParent(go.transform, false);
        RectTransform bgRt = bgGo.GetComponent<RectTransform>();
        bgRt.anchorMin = new Vector2(0f, 0.08f);
        bgRt.anchorMax = new Vector2(1f, 0.52f);
        bgRt.offsetMin = Vector2.zero;
        bgRt.offsetMax = Vector2.zero;
        Image bg = bgGo.GetComponent<Image>();
        bg.sprite = white;
        bg.type = Image.Type.Simple;
        bg.color = new Color(0.08f, 0.08f, 0.08f, 0.92f);
        bg.raycastTarget = false;

        GameObject fillGo = new GameObject("Fill", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        fillGo.transform.SetParent(bgGo.transform, false);
        RectTransform fillRt = fillGo.GetComponent<RectTransform>();
        fillRt.anchorMin = Vector2.zero;
        fillRt.anchorMax = Vector2.one;
        fillRt.offsetMin = Vector2.zero;
        fillRt.offsetMax = Vector2.zero;
        Image fill = fillGo.GetComponent<Image>();
        fill.sprite = white;
        fill.color = new Color(0.25f, 0.85f, 0.3f, 1f);
        fill.raycastTarget = false;
        fill.type = Image.Type.Filled;
        fill.fillMethod = Image.FillMethod.Horizontal;
        fill.fillOrigin = (int)Image.OriginHorizontal.Left;
        fill.fillAmount = 1f;

        return new Entry
        {
            CustomerId = record.CustomerId,
            Root = go,
            Fill = fill,
            Label = label
        };
    }

    private void UpdateEntry(Entry entry, CustomerRuntimeRecord record, CustomerManager manager)
    {
        if (entry == null || entry.Fill == null)
            return;

        bool registration = record.State == CustomerState.WaitingForOrderRegistration && !record.HasRegisteredOrder;
        float amount = registration
            ? manager.GetRegistrationPatienceNormalized(record)
            : manager.GetPatienceNormalized(record);

        if (!registration && record.PatienceDeadlineGameplay < 0f && record.RegistrationPatienceDeadlineGameplay >= 0f)
            amount = manager.GetRegistrationPatienceNormalized(record);

        entry.Fill.fillAmount = Mathf.Clamp01(amount);
        Color full = new Color(0.25f, 0.85f, 0.3f, 1f);
        Color empty = new Color(0.9f, 0.15f, 0.12f, 1f);
        entry.Fill.color = Color.Lerp(empty, full, amount);

        bool late = amount <= 0.25f;
        if (late)
        {
            entry.BlinkPhase += Time.unscaledDeltaTime;
            float blink = 0.55f + 0.45f * Mathf.Abs(Mathf.Sin(entry.BlinkPhase * 8f));
            Color c = empty;
            c.a = blink;
            entry.Fill.color = c;
        }
        else
        {
            entry.BlinkPhase = 0f;
        }

        if (entry.Label != null)
        {
            string name = string.IsNullOrEmpty(record.DisplayName) ? ("#" + record.CustomerId) : record.DisplayName;
            if (entry.Label.text != name)
                LocalizationManager.EnsureExists().ApplyText(entry.Label, name);
        }
    }

    private void LayoutEntries()
    {
        if (strip == null)
            return;
        float width = Mathf.Max(8f, entries.Count * (BarWidth + EntrySpacing));
        strip.sizeDelta = new Vector2(width, 56f);
    }

    private void ClearEntries()
    {
        entries.Clear();
        if (strip == null)
            return;

        // Detach then destroy — DestroyImmediate on live UI under DontDestroyOnLoad
        // can leave stale childCount; detaching guarantees the strip is empty now.
        while (strip.childCount > 0)
        {
            Transform child = strip.GetChild(0);
            child.SetParent(null, false);
            if (Application.isPlaying)
                Object.Destroy(child.gameObject);
            else
                Object.DestroyImmediate(child.gameObject);
        }

        strip.sizeDelta = new Vector2(8f, 56f);
    }
}
