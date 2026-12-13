using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// World markers above a customer using SpriteRenderers / TextMesh (not World-Space UI).
/// Previous UI Canvas + TMP/Image-without-sprite setup was invisible in Game View.
/// </summary>
public class CustomerOverheadDisplay : MonoBehaviour
{
    [SerializeField] private Vector3 overheadOffset = new Vector3(0f, 1.15f, 0f);
    [SerializeField] private float iconWorldSize = 0.55f;
    [SerializeField] private int sortingOrder = 80;

    private Transform root;
    private GameObject bangObject;
    private Transform bubbleRoot;
    private SpriteRenderer bubbleBg;
    private WorldProgressBar patienceBar;
    private WorldProgressBar registerBar;
    private WorldProgressBar registrationPatienceBar;
    private readonly List<GameObject> bubbleEntries = new List<GameObject>();
    private int lastBubbleOrderNumber = -1;
    private int lastBubbleLineHash;

    private void Awake()
    {
        Build();
    }

    private void LateUpdate()
    {
        if (root == null)
            return;
        root.position = transform.position + overheadOffset;
    }

    public void Refresh(CustomerController customer)
    {
        if (customer == null || root == null)
            return;

        // Keep bar above bang even if this display was built with older offsets.
        EnsureMarkerLayout();

        bool patienceDisabled = CustomerController.IsPatienceDisabledForLevel();
        bool showBang = customer.NeedsOrderRegistration && !customer.IsRegisteringOrder;
        bool showRegistrationPatience = customer.NeedsOrderRegistration && !patienceDisabled;
        bool showRegister = customer.IsRegisteringOrder;
        bool showBubble = customer.HasRegisteredOrder
            && customer.Order != null
            && customer.IsWaitingForFood
            && HasRenderableFoodIcons(customer.Order);
        bool showFoodPatience = !patienceDisabled
            && customer.HasRegisteredOrder
            && customer.Order != null
            && customer.IsWaitingForFood;

        if (bangObject != null)
            bangObject.SetActive(showBang);

        if (registrationPatienceBar != null)
        {
            registrationPatienceBar.SetVisible(showRegistrationPatience);
            if (showRegistrationPatience)
            {
                registrationPatienceBar.SetAmount(customer.RegistrationPatienceNormalized);
                registrationPatienceBar.SetUrgentBlink(customer.IsRegistrationLate);
            }
        }

        if (registerBar != null)
        {
            registerBar.SetVisible(showRegister);
            if (showRegister)
                registerBar.SetAmount(customer.RegistrationProgress);
        }

        if (bubbleRoot != null)
            bubbleRoot.gameObject.SetActive(showBubble);

        if (showBubble)
            RebuildBubbleIfNeeded(customer.Order);

        if (patienceBar != null)
        {
            patienceBar.SetVisible(showFoodPatience);
            if (showFoodPatience)
            {
                patienceBar.SetAmount(customer.PatienceNormalized);
                patienceBar.SetUrgentBlink(customer.IsOrderLate);
            }
        }
    }

    private static bool HasRenderableFoodIcons(CustomerOrder order)
    {
        if (order == null)
            return false;
        for (int i = 0; i < order.Lines.Count; i++)
        {
            OrderLine line = order.Lines[i];
            if (line != null && line.Item != null && line.Item.Icon != null)
                return true;
        }
        return false;
    }

    private void RebuildBubbleIfNeeded(CustomerOrder order)
    {
        if (order == null)
            return;

        int hash = 17;
        for (int i = 0; i < order.Lines.Count; i++)
        {
            OrderLine line = order.Lines[i];
            if (line == null || line.Item == null)
                continue;
            hash = hash * 31 + line.Item.ItemId.GetHashCode();
            hash = hash * 31 + line.Quantity;
            hash = hash * 31 + line.DeliveredQuantity;
        }

        if (order.OrderNumber == lastBubbleOrderNumber && hash == lastBubbleLineHash && bubbleEntries.Count > 0)
            return;

        lastBubbleOrderNumber = order.OrderNumber;
        lastBubbleLineHash = hash;
        RebuildBubble(order);
    }

    private void RebuildBubble(CustomerOrder order)
    {
        for (int i = 0; i < bubbleEntries.Count; i++)
        {
            if (bubbleEntries[i] != null)
                Destroy(bubbleEntries[i]);
        }
        bubbleEntries.Clear();

        if (bubbleRoot == null || order == null)
            return;

        int visible = 0;
        for (int i = 0; i < order.Lines.Count; i++)
        {
            OrderLine line = order.Lines[i];
            if (line == null || line.Item == null || line.Item.Icon == null)
                continue;
            if (line.RemainingQuantity <= 0)
                continue;
            visible++;
        }

        float spacing = iconWorldSize + 0.18f;
        float totalWidth = Mathf.Max(spacing * Mathf.Max(1, visible) + 0.3f, 1.0f);
        if (bubbleBg != null)
        {
            bubbleBg.drawMode = SpriteDrawMode.Sliced;
            bubbleBg.size = new Vector2(totalWidth, iconWorldSize + 0.5f);
        }

        int index = 0;
        for (int i = 0; i < order.Lines.Count; i++)
        {
            OrderLine line = order.Lines[i];
            if (line == null || line.Item == null || line.Item.Icon == null)
                continue;
            if (line.RemainingQuantity <= 0)
                continue;

            float x = -totalWidth * 0.5f + spacing * 0.5f + spacing * index + 0.1f;
            GameObject entry = new GameObject("Food_" + line.Item.ItemId);
            entry.transform.SetParent(bubbleRoot, false);
            entry.transform.localPosition = new Vector3(x, 0.08f, 0f);

            SpriteRenderer icon = entry.AddComponent<SpriteRenderer>();
            icon.sprite = line.Item.Icon;
            icon.sortingLayerName = "Characters";
            icon.sortingOrder = sortingOrder + 3;
            FitSprite(icon, iconWorldSize);

            GameObject qtyGo = new GameObject("Qty");
            qtyGo.transform.SetParent(entry.transform, false);
            qtyGo.transform.localPosition = new Vector3(0.28f, -0.34f, 0f);
            TextMesh qty = qtyGo.AddComponent<TextMesh>();
            qty.text = "x" + line.RemainingQuantity;
            qty.characterSize = 0.1f;
            qty.fontSize = 64;
            qty.anchor = TextAnchor.MiddleCenter;
            qty.alignment = TextAlignment.Center;
            qty.color = new Color(0.05f, 0.15f, 0.45f, 1f);
            qty.fontStyle = FontStyle.Bold;
            MeshRenderer qtyMr = qtyGo.GetComponent<MeshRenderer>();
            if (qtyMr != null)
            {
                qtyMr.sortingLayerName = "Characters";
                qtyMr.sortingOrder = sortingOrder + 4;
            }

            bubbleEntries.Add(entry);
            index++;
        }
    }

    private void EnsureMarkerLayout()
    {
        // Top → bottom: registration patience bar, then white "!".
        // Bang TextMesh glyph is tall; keep a large vertical gap so the bar stays clear above it.
        if (bangObject != null)
            bangObject.transform.localPosition = new Vector3(0f, 0.2f, 0f);
        if (registrationPatienceBar != null)
            registrationPatienceBar.transform.localPosition = new Vector3(0f, 1.02f, 0f);
    }

    private void Build()
    {
        GameObject rootGo = new GameObject("OverheadMarkers");
        rootGo.transform.SetParent(transform, false);
        root = rootGo.transform;
        root.localPosition = overheadOffset;

        bangObject = new GameObject("Bang");
        bangObject.transform.SetParent(root, false);
        bangObject.transform.localPosition = new Vector3(0f, 0.2f, 0f);
        TextMesh bangText = bangObject.AddComponent<TextMesh>();
        bangText.text = "!";
        bangText.fontSize = 80;
        bangText.characterSize = 0.1f;
        bangText.anchor = TextAnchor.MiddleCenter;
        bangText.alignment = TextAlignment.Center;
        bangText.color = Color.white;
        bangText.fontStyle = FontStyle.Bold;
        MeshRenderer bangMr = bangObject.GetComponent<MeshRenderer>();
        if (bangMr != null)
        {
            bangMr.sortingLayerName = "Characters";
            bangMr.sortingOrder = sortingOrder + 5;
        }
        bangObject.SetActive(false);

        // Registration-wait patience ABOVE the ! — separate from food-wait patience.
        GameObject regPatGo = new GameObject("RegistrationPatience");
        regPatGo.transform.SetParent(root, false);
        regPatGo.transform.localPosition = new Vector3(0f, 1.02f, 0f);
        registrationPatienceBar = regPatGo.AddComponent<WorldProgressBar>();
        registrationPatienceBar.Configure(new Vector2(0.9f, 0.12f), true, sortingOrder + 1);
        registrationPatienceBar.SetVisible(false);

        // Short fill bar while SpongeBob stands nearby registering the order.
        GameObject regGo = new GameObject("RegisterProgress");
        regGo.transform.SetParent(root, false);
        regGo.transform.localPosition = new Vector3(0f, -0.22f, 0f);
        registerBar = regGo.AddComponent<WorldProgressBar>();
        registerBar.Configure(new Vector2(1.25f, 0.16f), false, sortingOrder + 1);
        registerBar.SetVisible(false);

        GameObject bubbleGo = new GameObject("OrderBubble");
        bubbleGo.transform.SetParent(root, false);
        bubbleGo.transform.localPosition = new Vector3(0f, 0.25f, 0f);
        bubbleRoot = bubbleGo.transform;
        bubbleBg = bubbleGo.AddComponent<SpriteRenderer>();
        bubbleBg.sprite = ProgressBarSprites.WhiteSprite;
        bubbleBg.color = new Color(1f, 1f, 1f, 0.96f);
        bubbleBg.drawMode = SpriteDrawMode.Sliced;
        bubbleBg.size = new Vector2(1.5f, 1.0f);
        bubbleBg.sortingLayerName = "Characters";
        bubbleBg.sortingOrder = sortingOrder + 2;
        bubbleGo.SetActive(false);

        GameObject patGo = new GameObject("PatienceProgress");
        patGo.transform.SetParent(root, false);
        patGo.transform.localPosition = new Vector3(0f, -0.55f, 0f);
        patienceBar = patGo.AddComponent<WorldProgressBar>();
        patienceBar.Configure(new Vector2(1.2f, 0.15f), true, sortingOrder + 1);
        patienceBar.SetVisible(false);
    }

    private static void FitSprite(SpriteRenderer sr, float targetSize)
    {
        if (sr == null || sr.sprite == null)
            return;

        Bounds b = sr.sprite.bounds;
        float maxDim = Mathf.Max(b.size.x, b.size.y);
        if (maxDim < 0.0001f)
            return;
        float scale = targetSize / maxDim;
        sr.transform.localScale = new Vector3(scale, scale, 1f);
    }
}
