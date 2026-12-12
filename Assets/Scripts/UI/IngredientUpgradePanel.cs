using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Level 2+ panel for spending money on ingredient quality upgrades.
/// Lives on the gameplay HUD; hidden on Level 1.
/// </summary>
public class IngredientUpgradePanel : MonoBehaviour
{
    public static IngredientUpgradePanel Instance { get; private set; }

    [SerializeField] private Vector2 anchoredPosition = new Vector2(-16f, 180f);
    [SerializeField] private Vector2 panelSize = new Vector2(280f, 320f);
    [SerializeField] private IngredientId[] upgradableIds =
    {
        IngredientId.BurgerPatty,
        IngredientId.BurgerBun,
        IngredientId.Cheese,
        IngredientId.Tomato,
        IngredientId.Lettuce,
        IngredientId.Potato,
        IngredientId.Soda
    };

    private RectTransform root;
    private TextMeshProUGUI titleLabel;
    private TextMeshProUGUI messageLabel;
    private readonly List<Button> buttons = new List<Button>();
    private readonly List<TextMeshProUGUI> buttonLabels = new List<TextMeshProUGUI>();
    private float messageHideTime;
    private bool built;
    private IngredientId pendingConfirmId;
    private bool hasPendingConfirm;
    private float pendingConfirmExpire;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        EnsureBuilt();
        RefreshVisibility();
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

        if (Time.frameCount % 30 == 0)
        {
            RefreshVisibility();
            RefreshLabels();
        }
    }

    public static IngredientUpgradePanel EnsureExists(Transform hudParent)
    {
        if (Instance != null)
            return Instance;

        IngredientUpgradePanel existing = FindFirstObjectByType<IngredientUpgradePanel>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("IngredientUpgradePanel");
        if (hudParent != null)
            go.transform.SetParent(hudParent, false);
        return go.AddComponent<IngredientUpgradePanel>();
    }

    private void RefreshVisibility()
    {
        EnsureBuilt();
        IngredientQualityService service = IngredientQualityService.EnsureExists();
        bool show = service.IsUnlocked;
        if (root != null && root.gameObject.activeSelf != show)
            root.gameObject.SetActive(show);
        if (show)
            RefreshLabels();
    }

    private void RefreshLabels()
    {
        IngredientQualityService service = IngredientQualityService.EnsureExists();
        InventoryStock stock = InventoryStock.EnsureExists();
        for (int i = 0; i < upgradableIds.Length && i < buttonLabels.Count; i++)
        {
            IngredientId id = upgradableIds[i];
            IngredientData data = stock.GetData(id);
            string name = data != null ? data.DisplayName : id.ToString();
            int level = service.GetQuality(id);
            int max = service.GetMaxQuality(id);
            int cost = service.GetUpgradeCost(id);
            FoodItemData previewItem = FindPreviewFood(id);
            float previewPrice = previewItem != null
                ? service.PreviewPriceAfterUpgrade(previewItem, id)
                : 0f;
            string text;
            if (level >= max)
            {
                text = name + "  Q" + level + "  MAX";
            }
            else if (previewItem != null)
            {
                text = name + "  Q" + level + "  $" + cost
                    + "  → " + previewItem.DisplayName + " $" + previewPrice.ToString("0.##");
            }
            else
            {
                text = name + "  Q" + level + "  $" + cost;
            }

            buttonLabels[i].text = text;
        }
    }

    private void RequestUpgrade(IngredientId id)
    {
        IngredientQualityService service = IngredientQualityService.EnsureExists();
        int cost = service.GetUpgradeCost(id);
        FoodItemData previewItem = FindPreviewFood(id);
        float newPrice = previewItem != null
            ? service.PreviewPriceAfterUpgrade(previewItem, id)
            : 0f;

        // First tap: show sell-price preview and wait for confirm. Second tap: charge.
        if (!hasPendingConfirm || pendingConfirmId != id || Time.unscaledTime > pendingConfirmExpire)
        {
            hasPendingConfirm = true;
            pendingConfirmId = id;
            pendingConfirmExpire = Time.unscaledTime + 3f;
            string preview = "Tap again to upgrade (-$" + cost + ")";
            if (previewItem != null)
                preview += "  " + previewItem.DisplayName + " → $" + newPrice.ToString("0.##");
            ShowMessage(preview);
            return;
        }

        hasPendingConfirm = false;
        IngredientQualityService.UpgradeResult result = service.TryUpgrade(id);
        switch (result)
        {
            case IngredientQualityService.UpgradeResult.Upgraded:
                string msg = "Upgraded " + id + " (-$" + cost + ")";
                if (previewItem != null)
                    msg += "  " + previewItem.DisplayName + " now $" + newPrice.ToString("0.##");
                ShowMessage(msg);
                RefreshLabels();
                break;
            case IngredientQualityService.UpgradeResult.CannotAfford:
                ShowMessage("Need $" + cost);
                break;
            case IngredientQualityService.UpgradeResult.MaxLevel:
                ShowMessage("Already max quality");
                break;
            case IngredientQualityService.UpgradeResult.LockedUntilLevel2:
                ShowMessage("Upgrades unlock at Level 2");
                break;
        }
    }

    private static FoodItemData FindPreviewFood(IngredientId id)
    {
        OrderManager orders = OrderManager.Instance;
        if (orders == null || orders.Menu == null)
            return null;

        switch (id)
        {
            case IngredientId.Soda:
                return orders.Menu.GetItemById("seafoam_soda");
            case IngredientId.Potato:
                return orders.Menu.GetItemById("coral_fries");
            default:
                return orders.Menu.GetItemById("krabby_patty");
        }
    }

    private void ShowMessage(string text)
    {
        if (messageLabel == null)
            return;
        messageLabel.text = text;
        messageLabel.gameObject.SetActive(true);
        messageHideTime = Time.unscaledTime + 2f;
    }

    private void EnsureBuilt()
    {
        if (built && root != null)
            return;

        Transform parent = transform;
        GameplayHud hud = FindFirstObjectByType<GameplayHud>();
        if (hud != null)
            parent = hud.transform;

        GameObject go = new GameObject("UpgradePanel", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
        go.transform.SetParent(parent, false);
        root = go.GetComponent<RectTransform>();
        root.anchorMin = new Vector2(1f, 0.5f);
        root.anchorMax = new Vector2(1f, 0.5f);
        root.pivot = new Vector2(1f, 0.5f);
        root.anchoredPosition = anchoredPosition;
        root.sizeDelta = panelSize;
        Image bg = go.GetComponent<Image>();
        bg.color = new Color(0.08f, 0.1f, 0.12f, 0.92f);
        bg.raycastTarget = true;

        titleLabel = CreateLabel(root, "Title", "Ingredient Upgrades", 16f);
        RectTransform titleRt = titleLabel.rectTransform;
        titleRt.anchorMin = new Vector2(0f, 1f);
        titleRt.anchorMax = new Vector2(1f, 1f);
        titleRt.pivot = new Vector2(0.5f, 1f);
        titleRt.anchoredPosition = new Vector2(0f, -6f);
        titleRt.sizeDelta = new Vector2(-12f, 24f);

        messageLabel = CreateLabel(root, "Message", "", 13f);
        messageLabel.color = new Color(1f, 0.9f, 0.4f, 1f);
        RectTransform msgRt = messageLabel.rectTransform;
        msgRt.anchorMin = new Vector2(0f, 0f);
        msgRt.anchorMax = new Vector2(1f, 0f);
        msgRt.pivot = new Vector2(0.5f, 0f);
        msgRt.anchoredPosition = new Vector2(0f, 4f);
        msgRt.sizeDelta = new Vector2(-8f, 22f);
        messageLabel.gameObject.SetActive(false);

        float y = -34f;
        for (int i = 0; i < upgradableIds.Length; i++)
        {
            IngredientId id = upgradableIds[i];
            GameObject btnGo = new GameObject(id + "Upgrade", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image), typeof(Button));
            btnGo.transform.SetParent(root, false);
            RectTransform btnRt = btnGo.GetComponent<RectTransform>();
            btnRt.anchorMin = new Vector2(0f, 1f);
            btnRt.anchorMax = new Vector2(1f, 1f);
            btnRt.pivot = new Vector2(0.5f, 1f);
            btnRt.anchoredPosition = new Vector2(0f, y);
            btnRt.sizeDelta = new Vector2(-16f, 32f);
            Image img = btnGo.GetComponent<Image>();
            img.color = new Color(1f, 1f, 1f, 0.14f);
            Button button = btnGo.GetComponent<Button>();
            button.targetGraphic = img;
            IngredientId captured = id;
            button.onClick.AddListener(() => RequestUpgrade(captured));
            buttons.Add(button);

            TextMeshProUGUI label = CreateLabel(btnGo.transform, "Label", id.ToString(), 13f);
            RectTransform labelRt = label.rectTransform;
            labelRt.anchorMin = Vector2.zero;
            labelRt.anchorMax = Vector2.one;
            labelRt.offsetMin = new Vector2(6f, 0f);
            labelRt.offsetMax = new Vector2(-6f, 0f);
            label.alignment = TextAlignmentOptions.MidlineLeft;
            buttonLabels.Add(label);
            y -= 36f;
        }

        built = true;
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
