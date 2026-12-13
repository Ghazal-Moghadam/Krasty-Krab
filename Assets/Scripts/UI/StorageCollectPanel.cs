using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Bottom-center touch panel listing the ingredients of the storage SpongeBob is standing at.
/// Tapping an ingredient collects one unit (StorageStation.CollectAmount).
/// Lives on the persistent HUD canvas; PlayerStorageInteractor opens and closes it.
/// </summary>
public class StorageCollectPanel : MonoBehaviour
{
    public static StorageCollectPanel Instance { get; private set; }

    [SerializeField] private Vector2 anchoredPosition = new Vector2(0f, 16f);
    [SerializeField] private Vector2 panelSize = new Vector2(348f, 144f);
    [SerializeField] private float buttonSize = 88f;
    [SerializeField] private float iconSize = 56f;
    [SerializeField] private float buttonSpacing = 10f;
    [SerializeField, Min(0f)] private float collectCooldown = 0.15f;
    [SerializeField, Min(0.2f)] private float messageDuration = 1.6f;
    [SerializeField] private Color emptyTint = new Color(0.28f, 0.28f, 0.28f, 0.9f);

    private struct Entry
    {
        public IngredientId Id;
        public Image Icon;
        public TextMeshProUGUI Qty;
    }

    private RectTransform section;
    private RectTransform row;
    private TextMeshProUGUI hintLabel;
    private TextMeshProUGUI messageLabel;
    private readonly List<Entry> entries = new List<Entry>();
    private StorageStation station;
    private float nextCollectTime;
    private int lastCollectFrame = -1;
    private float messageHideTime;
    private int shownCapacity = -1;
    private bool hooked;

    public StorageStation Station => station;
    public bool IsOpen => section != null && section.gameObject.activeSelf && station != null;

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

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
        Hook();
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        Unhook();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    private void Update()
    {
        if (messageLabel != null && messageLabel.gameObject.activeSelf && Time.unscaledTime >= messageHideTime)
            messageLabel.gameObject.SetActive(false);

        // The storage object belongs to the scene; close if it was unloaded.
        if (station == null && section != null && section.gameObject.activeSelf)
            Hide();

        // Capacity follows the level, which changes without a carry event.
        if (IsOpen && InventoryStock.Instance != null && InventoryStock.Instance.Carry != null
            && InventoryStock.Instance.Carry.MaxCapacity != shownCapacity)
            Refresh();
    }

    public void Show(StorageStation target)
    {
        EnsureLayout();
        EnsureEventSystem();
        station = target;
        if (station == null)
        {
            Hide();
            return;
        }

        if (StationActionPanel.Instance != null)
            StationActionPanel.Instance.Hide();

        RebuildEntries();
        section.gameObject.SetActive(true);
        Refresh();
    }

    public void Hide()
    {
        station = null;
        if (section != null)
            section.gameObject.SetActive(false);
    }

    public void RequestCollectAt(int index)
    {
        if (station == null || index < 0 || index >= entries.Count)
            return;
        RequestCollect(entries[index].Id);
    }

    public void RequestCollect(IngredientId id)
    {
        if (station == null)
            return;

        // One collection per tap: ignore repeated events in the same frame or within the cooldown.
        if (Time.frameCount == lastCollectFrame || Time.unscaledTime < nextCollectTime)
            return;
        lastCollectFrame = Time.frameCount;
        nextCollectTime = Time.unscaledTime + collectCooldown;

        InventoryStock stock = InventoryStock.EnsureExists();
        if (stock.GetQuantity(id) <= 0)
        {
            TryRestock(id);
            return;
        }

        int collected;
        StorageStation.CollectResult result = station.TryCollect(id, out collected);
        switch (result)
        {
            case StorageStation.CollectResult.Collected:
                ShowMessage("Collected " + GetName(id));
                break;
            case StorageStation.CollectResult.CarryFull:
                PlayerCarryInventory carry = stock.Carry;
                ShowMessage("Hands full! (" + carry.TotalUnits + "/" + carry.MaxCapacity + ")");
                break;
            case StorageStation.CollectResult.OutOfStock:
                TryRestock(id);
                break;
        }
    }

    private void TryRestock(IngredientId id)
    {
        IngredientData data = InventoryStock.EnsureExists().GetData(id);
        int cost = InventoryStock.EnsureExists().GetRestockCost(id);
        InventoryStock.RestockResult result = InventoryStock.EnsureExists().TryRestock(id);
        switch (result)
        {
            case InventoryStock.RestockResult.Restocked:
                ShowMessage("Restocked " + GetName(id) + " (-$" + cost + ")");
                Refresh();
                break;
            case InventoryStock.RestockResult.CannotAfford:
                ShowMessage("Need $" + cost + " to restock " + GetName(id));
                break;
            case InventoryStock.RestockResult.AlreadyFull:
                ShowMessage(GetName(id) + " is already full");
                break;
            default:
                ShowMessage("Cannot restock " + GetName(id));
                break;
        }
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Hide();
    }

    private void Hook()
    {
        if (hooked)
            return;
        InventoryStock stock = InventoryStock.EnsureExists();
        stock.Changed += Refresh;
        if (stock.Carry != null)
            stock.Carry.Changed += Refresh;
        hooked = true;
    }

    private void Unhook()
    {
        if (!hooked)
            return;
        InventoryStock stock = InventoryStock.Instance;
        if (stock != null)
        {
            stock.Changed -= Refresh;
            if (stock.Carry != null)
                stock.Carry.Changed -= Refresh;
        }
        hooked = false;
    }

    private void Refresh()
    {
        if (station == null || entries.Count == 0)
            return;

        InventoryStock stock = InventoryStock.EnsureExists();
        for (int i = 0; i < entries.Count; i++)
        {
            int qty = stock.GetQuantity(entries[i].Id);
            entries[i].Qty.text = qty.ToString();
            entries[i].Icon.color = qty > 0 ? Color.white : emptyTint;
        }

        PlayerCarryInventory carry = stock.Carry;
        if (hintLabel != null && carry != null)
        {
            shownCapacity = carry.MaxCapacity;
            bool anyEmpty = false;
            for (int i = 0; i < entries.Count; i++)
            {
                if (stock.GetQuantity(entries[i].Id) <= 0)
                {
                    anyEmpty = true;
                    break;
                }
            }

            if (anyEmpty)
            {
                IngredientData emptyData = null;
                for (int i = 0; i < entries.Count; i++)
                {
                    if (stock.GetQuantity(entries[i].Id) <= 0)
                    {
                        emptyData = stock.GetData(entries[i].Id);
                        break;
                    }
                }

                string emptyName = emptyData != null ? emptyData.DisplayName : "ingredient";
                IngredientId emptyId = emptyData != null ? emptyData.Id : IngredientId.Tomato;
                int emptyCost = stock.GetRestockCost(emptyId);
                hintLabel.text = "Restock " + emptyName + " $" + emptyCost
                    + "  -  Carry " + carry.TotalUnits + "/" + shownCapacity;
            }
            else
            {
                hintLabel.text = "Tap to collect  -  Carry " + carry.TotalUnits + "/" + shownCapacity;
            }
        }
    }

    private void ShowMessage(string text)
    {
        if (messageLabel == null)
            return;
        messageLabel.text = text;
        messageLabel.gameObject.SetActive(true);
        messageHideTime = Time.unscaledTime + messageDuration;
    }

    private static string GetName(IngredientId id)
    {
        IngredientData data = InventoryStock.EnsureExists().GetData(id);
        return data != null ? data.DisplayName : id.ToString();
    }

    private void RebuildEntries()
    {
        for (int i = row.childCount - 1; i >= 0; i--)
            Destroy(row.GetChild(i).gameObject);
        entries.Clear();

        IngredientId[] ids = station.GetDistinctIngredients();
        InventoryStock stock = InventoryStock.EnsureExists();
        for (int i = 0; i < ids.Length; i++)
            entries.Add(CreateButton(ids[i], stock.GetData(ids[i])));

        section.sizeDelta = panelSize;
    }

    private Entry CreateButton(IngredientId id, IngredientData data)
    {
        GameObject go = new GameObject(id + "Button", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button), typeof(LayoutElement));
        go.transform.SetParent(row, false);
        LayoutElement le = go.GetComponent<LayoutElement>();
        le.preferredWidth = buttonSize;
        le.preferredHeight = buttonSize;

        Image bg = go.GetComponent<Image>();
        bg.color = new Color(1f, 1f, 1f, 0.16f);
        Button button = go.GetComponent<Button>();
        button.targetGraphic = bg;
        IngredientId captured = id;
        button.onClick.AddListener(() => RequestCollect(captured));

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(go.transform, false);
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = iconRt.anchorMax = new Vector2(0.5f, 1f);
        iconRt.pivot = new Vector2(0.5f, 1f);
        iconRt.anchoredPosition = new Vector2(0f, -6f);
        iconRt.sizeDelta = new Vector2(iconSize, iconSize);
        Image icon = iconGo.GetComponent<Image>();
        icon.sprite = data != null ? data.Icon : null;
        icon.preserveAspect = true;
        icon.raycastTarget = false;

        TextMeshProUGUI qty = CreateLabel(go.transform, "Qty", "0", 18f);
        RectTransform qtyRt = qty.rectTransform;
        qtyRt.anchorMin = new Vector2(0f, 0f);
        qtyRt.anchorMax = new Vector2(1f, 0f);
        qtyRt.pivot = new Vector2(0.5f, 0f);
        qtyRt.anchoredPosition = new Vector2(0f, 2f);
        qtyRt.sizeDelta = new Vector2(0f, 22f);

        return new Entry { Id = id, Icon = icon, Qty = qty };
    }

    private void EnsureLayout()
    {
        if (section != null)
            return;

        RectTransform safe = FindSafeParent();
        Transform stale = safe.Find("StorageCollectSection");
        if (stale != null)
            DestroyImmediate(stale.gameObject);

        GameObject sectionGo = new GameObject("StorageCollectSection", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        sectionGo.transform.SetParent(safe, false);
        section = sectionGo.GetComponent<RectTransform>();
        section.anchorMin = section.anchorMax = new Vector2(0.5f, 0f);
        section.pivot = new Vector2(0.5f, 0f);
        section.anchoredPosition = anchoredPosition;
        section.sizeDelta = panelSize;
        Image bg = sectionGo.GetComponent<Image>();
        bg.color = new Color(0.1f, 0.12f, 0.08f, 0.9f);
        bg.raycastTarget = false;

        hintLabel = CreateLabel(section, "Hint", "Tap to collect", 15f);
        RectTransform hintRt = hintLabel.rectTransform;
        hintRt.anchorMin = new Vector2(0f, 1f);
        hintRt.anchorMax = new Vector2(1f, 1f);
        hintRt.pivot = new Vector2(0.5f, 1f);
        hintRt.anchoredPosition = new Vector2(0f, -4f);
        hintRt.sizeDelta = new Vector2(-12f, 22f);

        GameObject rowGo = new GameObject("Buttons", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        rowGo.transform.SetParent(section, false);
        row = rowGo.GetComponent<RectTransform>();
        row.anchorMin = Vector2.zero;
        row.anchorMax = Vector2.one;
        row.offsetMin = new Vector2(12f, 8f);
        row.offsetMax = new Vector2(-12f, -30f);
        HorizontalLayoutGroup layout = rowGo.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = buttonSpacing;
        layout.childAlignment = TextAnchor.MiddleCenter;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;

        messageLabel = CreateLabel(section, "Message", "", 20f);
        messageLabel.color = new Color(1f, 0.85f, 0.3f, 1f);
        messageLabel.fontStyle = FontStyles.Bold;
        RectTransform msgRt = messageLabel.rectTransform;
        msgRt.anchorMin = new Vector2(0f, 1f);
        msgRt.anchorMax = new Vector2(1f, 1f);
        msgRt.pivot = new Vector2(0.5f, 0f);
        msgRt.anchoredPosition = new Vector2(0f, 6f);
        msgRt.sizeDelta = new Vector2(200f, 28f);
        messageLabel.gameObject.SetActive(false);
    }

    private RectTransform FindSafeParent()
    {
        Transform safe = transform.Find("SafeArea");
        if (safe != null)
            return safe as RectTransform;

        SafeAreaFitter fitter = GetComponentInChildren<SafeAreaFitter>(true);
        if (fitter != null)
            return fitter.transform as RectTransform;

        return transform as RectTransform;
    }

    private static void EnsureEventSystem()
    {
        if (UnityEngine.EventSystems.EventSystem.current != null)
            return;
        if (FindFirstObjectByType<UnityEngine.EventSystems.EventSystem>() != null)
            return;

        new GameObject("EventSystem",
            typeof(UnityEngine.EventSystems.EventSystem),
            typeof(UnityEngine.InputSystem.UI.InputSystemUIInputModule));
    }

    private static TextMeshProUGUI CreateLabel(Transform parent, string name, string text, float size)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        go.transform.SetParent(parent, false);
        TextMeshProUGUI tmp = go.GetComponent<TextMeshProUGUI>();
        tmp.text = text;
        tmp.fontSize = size;
        tmp.color = Color.white;
        tmp.alignment = TextAlignmentOptions.Center;
        tmp.raycastTarget = false;
        return tmp;
    }
}
