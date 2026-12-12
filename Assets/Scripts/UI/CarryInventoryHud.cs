using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// Bottom-right carry HUD. Shows only items currently carried by SpongeBob.
/// </summary>
public class CarryInventoryHud : MonoBehaviour
{
    [SerializeField] private Vector2 anchoredPosition = new Vector2(-16f, 16f);
    [SerializeField] private Vector2 panelSize = new Vector2(280f, 96f);
    [SerializeField] private float iconSize = 40f;

    [Header("Panel Visuals")]
    [Tooltip("Optional background sprite for CarryInventorySection. Leave empty until assigned.")]
    [SerializeField] private Sprite panelBackgroundSprite;

    private RectTransform section;
    private RectTransform listRoot;
    private TextMeshProUGUI capacityLabel;
    private readonly List<GameObject> spawned = new List<GameObject>();
    private bool built;
    private bool hooked;
    private bool sceneHooked;
    private int shownCapacity = -1;

    private void Awake()
    {
        EnsureHudPersistence();
        EnsureLayout();
    }

    private void Update()
    {
        // Capacity depends on the level, which changes without a carry event.
        PlayerCarryInventory carry = InventoryStock.Instance != null ? InventoryStock.Instance.Carry : null;
        if (carry != null && carry.MaxCapacity != shownCapacity)
            Refresh();
    }

    private void OnEnable()
    {
        Hook();
        HookScene();
        Refresh();
    }

    private void OnDisable()
    {
        Unhook();
    }

    private void OnDestroy()
    {
        UnhookScene();
        Unhook();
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
        built = false;
        section = null;
        listRoot = null;
        capacityLabel = null;
        spawned.Clear();
        EnsureLayout();
        Hook();
        Refresh();
    }

    private void Hook()
    {
        InventoryStock stock = InventoryStock.EnsureExists();
        if (hooked || stock == null || stock.Carry == null)
            return;
        stock.Carry.Changed += Refresh;
        hooked = true;
    }

    private void Unhook()
    {
        if (!hooked)
            return;
        if (InventoryStock.Instance != null && InventoryStock.Instance.Carry != null)
            InventoryStock.Instance.Carry.Changed -= Refresh;
        hooked = false;
    }

    private void EnsureHudPersistence()
    {
        Transform root = transform.root;
        if (root.GetComponent<HudPersistence>() == null)
            root.gameObject.AddComponent<HudPersistence>();
    }

    private void EnsureLayout()
    {
        if (built && section != null && listRoot != null)
            return;

        RectTransform safe = FindSafeParent();
        DestroyChildNamed(safe, "CarryInventorySection");

        section = CreatePanel(
            safe,
            "CarryInventorySection",
            new Vector2(1f, 0f),
            new Vector2(1f, 0f),
            new Vector2(1f, 0f),
            anchoredPosition,
            panelSize,
            new Color(0.12f, 0.08f, 0.04f, 0.9f));
        ApplyPanelBackground(section, panelBackgroundSprite);

        capacityLabel = CreateLabel(section, "Capacity", "Carry 0/10", 15f);
        RectTransform capRt = capacityLabel.rectTransform;
        capRt.anchorMin = new Vector2(0f, 1f);
        capRt.anchorMax = new Vector2(1f, 1f);
        capRt.pivot = new Vector2(0.5f, 1f);
        capRt.anchoredPosition = new Vector2(0f, -4f);
        capRt.sizeDelta = new Vector2(-12f, 18f);

        GameObject listGo = new GameObject("CarryList", typeof(RectTransform), typeof(HorizontalLayoutGroup));
        listGo.transform.SetParent(section, false);
        listRoot = listGo.GetComponent<RectTransform>();
        listRoot.anchorMin = new Vector2(0f, 0f);
        listRoot.anchorMax = new Vector2(1f, 1f);
        listRoot.offsetMin = new Vector2(8f, 6f);
        listRoot.offsetMax = new Vector2(-8f, -24f);

        HorizontalLayoutGroup layout = listGo.GetComponent<HorizontalLayoutGroup>();
        layout.spacing = 8f;
        layout.childAlignment = TextAnchor.MiddleRight;
        layout.childControlWidth = false;
        layout.childControlHeight = false;
        layout.childForceExpandWidth = false;
        layout.childForceExpandHeight = false;
        layout.reverseArrangement = true;

        built = true;
    }

    private void Refresh()
    {
        EnsureLayout();

        for (int i = 0; i < spawned.Count; i++)
        {
            if (spawned[i] != null)
                Destroy(spawned[i]);
        }
        spawned.Clear();

        InventoryStock stock = InventoryStock.EnsureExists();
        PlayerCarryInventory carry = stock.Carry;
        if (carry == null)
            return;

        shownCapacity = carry.MaxCapacity;
        if (capacityLabel != null)
            capacityLabel.text = "Carry " + carry.TotalUnits + "/" + shownCapacity;

        IReadOnlyList<PlayerCarryInventory.CarryStack> stacks = carry.Stacks;
        for (int i = 0; i < stacks.Count; i++)
        {
            PlayerCarryInventory.CarryStack stack = stacks[i];
            if (stack.Quantity <= 0)
                continue;

            IngredientData data = stock.GetData(stack.Id);
            spawned.Add(CreateCarrySlot(stack, data));
        }

        int slots = spawned.Count;
        float contentWidth = slots * (iconSize + 10f) + Mathf.Max(0, slots - 1) * 8f + 16f;
        section.sizeDelta = new Vector2(Mathf.Max(panelSize.x, contentWidth), panelSize.y);
        section.gameObject.SetActive(true);
    }

    private GameObject CreateCarrySlot(PlayerCarryInventory.CarryStack stack, IngredientData data)
    {
        GameObject slotGo = new GameObject(stack.Id + "Carry", typeof(RectTransform), typeof(LayoutElement));
        slotGo.transform.SetParent(listRoot, false);
        RectTransform slotRt = slotGo.GetComponent<RectTransform>();
        slotRt.sizeDelta = new Vector2(iconSize + 10f, iconSize + 16f);
        LayoutElement le = slotGo.GetComponent<LayoutElement>();
        le.preferredWidth = iconSize + 10f;
        le.preferredHeight = iconSize + 16f;

        GameObject iconGo = new GameObject("Icon", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        iconGo.transform.SetParent(slotGo.transform, false);
        RectTransform iconRt = iconGo.GetComponent<RectTransform>();
        iconRt.anchorMin = new Vector2(0.5f, 1f);
        iconRt.anchorMax = new Vector2(0.5f, 1f);
        iconRt.pivot = new Vector2(0.5f, 1f);
        iconRt.anchoredPosition = new Vector2(0f, -2f);
        iconRt.sizeDelta = new Vector2(iconSize, iconSize);
        Image icon = iconGo.GetComponent<Image>();
        icon.sprite = data != null ? data.GetIcon(stack.State) : null;
        icon.preserveAspect = true;
        icon.raycastTarget = false;
        icon.color = data != null ? data.GetIconTint(stack.State) : Color.white;

        GameObject qtyGo = new GameObject("Qty", typeof(RectTransform), typeof(CanvasRenderer), typeof(TextMeshProUGUI));
        qtyGo.transform.SetParent(slotGo.transform, false);
        RectTransform qtyRt = qtyGo.GetComponent<RectTransform>();
        qtyRt.anchorMin = new Vector2(0f, 0f);
        qtyRt.anchorMax = new Vector2(1f, 0f);
        qtyRt.pivot = new Vector2(0.5f, 0f);
        qtyRt.anchoredPosition = Vector2.zero;
        qtyRt.sizeDelta = new Vector2(0f, 16f);
        TextMeshProUGUI qty = qtyGo.GetComponent<TextMeshProUGUI>();
        qty.fontSize = 14f;
        qty.alignment = TextAlignmentOptions.Center;
        qty.color = Color.white;
        qty.raycastTarget = false;
        qty.text = "x" + stack.Quantity + StateSuffix(stack.State);

        return slotGo;
    }

    private static string StateSuffix(IngredientState state)
    {
        switch (state)
        {
            case IngredientState.Washed: return " W";
            case IngredientState.Chopped: return " C";
            case IngredientState.Cooked: return " ✓";
            case IngredientState.Burnt: return " B";
            case IngredientState.Dirty: return " U";
            default: return "";
        }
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

    private static void DestroyChildNamed(Transform parent, string childName)
    {
        if (parent == null)
            return;
        Transform existing = parent.Find(childName);
        if (existing != null)
            DestroyImmediate(existing.gameObject);
    }

    private static void ApplyPanelBackground(RectTransform panel, Sprite sprite)
    {
        if (panel == null || sprite == null)
            return;
        Image image = panel.GetComponent<Image>();
        if (image == null)
            return;
        image.sprite = sprite;
        image.color = Color.white;
        image.type = Image.Type.Sliced;
        image.preserveAspect = false;
    }

    private static RectTransform CreatePanel(
        RectTransform parent,
        string name,
        Vector2 anchorMin,
        Vector2 anchorMax,
        Vector2 pivot,
        Vector2 anchoredPos,
        Vector2 size,
        Color bg)
    {
        GameObject go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        RectTransform rt = go.GetComponent<RectTransform>();
        rt.anchorMin = anchorMin;
        rt.anchorMax = anchorMax;
        rt.pivot = pivot;
        rt.anchoredPosition = anchoredPos;
        rt.sizeDelta = size;
        Image image = go.GetComponent<Image>();
        image.color = bg;
        image.raycastTarget = false;
        return rt;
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
