using System;
using UnityEngine;

/// <summary>
/// Marks an existing kitchen storage object and shows world-space ingredient icons above it.
/// Icons darken independently when that ingredient's pantry stock is zero.
/// </summary>
public class StorageStation : MonoBehaviour
{
    public enum CollectResult
    {
        Collected,
        NotCollectable,
        NotStored,
        OutOfStock,
        CarryFull
    }

    [Serializable]
    public struct IconTransformOverride
    {
        public IngredientId Id;
        public bool OverridePosition;
        [Tooltip("Local position under the StorageIcons root.")]
        public Vector3 LocalPosition;
        public bool OverrideScale;
        public Vector3 LocalScale;
        public bool FlipY;
    }

    [SerializeField] private IngredientId[] ingredients;
    [Tooltip("False for storages that are not picked up by hand yet (e.g. plates until assembly exists).")]
    [SerializeField] private bool collectable = true;
    [SerializeField, Min(1)] private int collectAmount = 1;
    [SerializeField] private Vector3 iconOffset = new Vector3(0f, 1.15f, 0f);
    [SerializeField] private float iconSpacing = 0.55f;
    [SerializeField] private float iconWorldScale = 0.35f;
    [Tooltip("Keep icons upright and unscaled even when the storage sprite is rotated or scaled. iconOffset is then in world units.")]
    [SerializeField] private bool keepIconsUpright;
    [SerializeField] private IconTransformOverride[] iconOverrides;
    [SerializeField] private int sortingOrder = 40;
    [SerializeField] private Color availableColor = Color.white;
    [SerializeField] private Color emptyColor = new Color(0.25f, 0.25f, 0.25f, 0.85f);

    private Transform iconRoot;
    private SpriteRenderer[] iconRenderers;
    private IngredientId[] boundIds;
    private bool hooked;

    public IngredientId[] Ingredients => ingredients;
    public bool Collectable => collectable;
    public int CollectAmount => collectAmount;

    /// <summary>Distinct ingredient ids in inspector order (a station may list one id several times for visuals).</summary>
    public IngredientId[] GetDistinctIngredients()
    {
        if (ingredients == null)
            return Array.Empty<IngredientId>();

        var result = new System.Collections.Generic.List<IngredientId>(ingredients.Length);
        for (int i = 0; i < ingredients.Length; i++)
        {
            if (!result.Contains(ingredients[i]))
                result.Add(ingredients[i]);
        }
        return result.ToArray();
    }

    /// <summary>
    /// Moves units from pantry stock into the player's carry inventory.
    /// Checks stock and shared carry capacity before changing anything.
    /// </summary>
    public CollectResult TryCollect(IngredientId id, out int collected)
    {
        return TryCollect(id, InventoryStock.EnsureExists().Carry, out collected);
    }

    public CollectResult TryCollect(IngredientId id, PlayerCarryInventory carry, out int collected)
    {
        collected = 0;
        if (!collectable)
            return CollectResult.NotCollectable;
        if (!Stores(id))
            return CollectResult.NotStored;

        InventoryStock stock = InventoryStock.EnsureExists();

        int available = stock.GetQuantity(id);
        if (available <= 0)
            return CollectResult.OutOfStock;

        int amount = Mathf.Min(collectAmount, available);
        if (carry == null || !carry.CanAdd(amount))
            return CollectResult.CarryFull;

        if (!stock.TryConsume(id, amount))
            return CollectResult.OutOfStock;

        if (!carry.TryAdd(id, amount, IngredientState.Raw))
        {
            stock.Add(id, amount);
            return CollectResult.CarryFull;
        }

        collected = amount;
        return CollectResult.Collected;
    }

    private void OnEnable()
    {
        EnsureIcons();
        Hook();
        Refresh();
    }

    private void OnDisable()
    {
        Unhook();
    }

    private void Start()
    {
        EnsureIcons();
        Hook();
        Refresh();
    }

    public void Configure(IngredientId[] ids)
    {
        ingredients = ids;
        RebuildIcons();
        Refresh();
    }

    public bool Stores(IngredientId id)
    {
        return ingredients != null && Array.IndexOf(ingredients, id) >= 0;
    }

    private void Hook()
    {
        if (hooked)
            return;

        InventoryStock stock = InventoryStock.EnsureExists();
        if (stock != null)
        {
            stock.Changed += Refresh;
            hooked = true;
        }
    }

    private void Unhook()
    {
        if (!hooked)
            return;
        if (InventoryStock.Instance != null)
            InventoryStock.Instance.Changed -= Refresh;
        hooked = false;
    }

    private void EnsureIcons()
    {
        if (iconRoot != null && iconRenderers != null && boundIds != null
            && boundIds.Length == (ingredients != null ? ingredients.Length : 0))
            return;

        RebuildIcons();
    }

    private void RebuildIcons()
    {
        if (iconRoot != null)
            Destroy(iconRoot.gameObject);

        iconRoot = new GameObject("StorageIcons").transform;
        iconRoot.SetParent(transform, false);
        PlaceIconRoot();

        if (ingredients == null || ingredients.Length == 0)
        {
            iconRenderers = Array.Empty<SpriteRenderer>();
            boundIds = Array.Empty<IngredientId>();
            return;
        }

        iconRenderers = new SpriteRenderer[ingredients.Length];
        boundIds = (IngredientId[])ingredients.Clone();

        float startX = -0.5f * (ingredients.Length - 1) * iconSpacing;
        InventoryStock stock = InventoryStock.EnsureExists();

        for (int i = 0; i < ingredients.Length; i++)
        {
            IngredientId id = ingredients[i];
            GameObject iconGo = new GameObject(id.ToString() + "Icon");
            iconGo.transform.SetParent(iconRoot, false);
            iconGo.transform.localPosition = new Vector3(startX + i * iconSpacing, 0f, 0f);
            iconGo.transform.localScale = Vector3.one * iconWorldScale;
            ApplyOverride(id, iconGo.transform);

            SpriteRenderer sr = iconGo.AddComponent<SpriteRenderer>();
            sr.sortingLayerName = "Characters";
            sr.sortingOrder = sortingOrder;

            sr.flipY = GetOverrideFlipY(id);

            IngredientData data = stock != null ? stock.GetData(id) : null;
            sr.sprite = data != null ? data.Icon : null;
            iconRenderers[i] = sr;
        }
    }

    private void PlaceIconRoot()
    {
        if (!keepIconsUpright)
        {
            iconRoot.localPosition = iconOffset;
            return;
        }

        iconRoot.SetPositionAndRotation(transform.position + iconOffset, Quaternion.identity);
        Vector3 parentScale = transform.lossyScale;
        iconRoot.localScale = new Vector3(
            parentScale.x != 0f ? 1f / Mathf.Abs(parentScale.x) : 1f,
            parentScale.y != 0f ? 1f / Mathf.Abs(parentScale.y) : 1f,
            parentScale.z != 0f ? 1f / Mathf.Abs(parentScale.z) : 1f);
    }

    private void ApplyOverride(IngredientId id, Transform icon)
    {
        if (iconOverrides == null)
            return;

        for (int i = 0; i < iconOverrides.Length; i++)
        {
            IconTransformOverride entry = iconOverrides[i];
            if (entry.Id != id)
                continue;

            if (entry.OverridePosition)
                icon.localPosition = entry.LocalPosition;
            if (entry.OverrideScale)
                icon.localScale = entry.LocalScale;
            return;
        }
    }

    private bool GetOverrideFlipY(IngredientId id)
    {
        if (iconOverrides == null)
            return false;

        for (int i = 0; i < iconOverrides.Length; i++)
        {
            if (iconOverrides[i].Id == id)
                return iconOverrides[i].FlipY;
        }

        return false;
    }

    private void Refresh()
    {
        EnsureIcons();
        InventoryStock stock = InventoryStock.Instance != null
            ? InventoryStock.Instance
            : InventoryStock.EnsureExists();

        if (iconRenderers == null || boundIds == null)
            return;

        for (int i = 0; i < iconRenderers.Length; i++)
        {
            SpriteRenderer sr = iconRenderers[i];
            if (sr == null)
                continue;

            IngredientData data = stock != null ? stock.GetData(boundIds[i]) : null;
            if (sr.sprite == null && data != null)
                sr.sprite = data.Icon;

            int qty = stock != null ? stock.GetQuantity(boundIds[i]) : 0;
            sr.color = qty > 0 ? availableColor : emptyColor;
        }
    }
}
