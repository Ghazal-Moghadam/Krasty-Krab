using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Persistent pantry stock for the restaurant. Survives Restaurant/Kitchen loads.
/// Owns the carry inventory component on the same DontDestroyOnLoad object.
/// </summary>
public class InventoryStock : MonoBehaviour
{
    public static InventoryStock Instance { get; private set; }

    [SerializeField] private InventoryCatalog catalog;
    [SerializeField] private PlayerCarryInventory carry;

    private readonly Dictionary<IngredientId, int> quantities = new Dictionary<IngredientId, int>();
    private bool seeded;

    public event Action Changed;

    public InventoryCatalog Catalog => catalog;
    public PlayerCarryInventory Carry => carry;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            // Never destroy GameSession (or other shared hosts) because of a duplicate component.
            if (GetComponent<GameSession>() != null)
                Destroy(this);
            else
                Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);

        if (carry == null)
            carry = GetComponent<PlayerCarryInventory>();
        if (carry == null)
            carry = gameObject.AddComponent<PlayerCarryInventory>();

        EnsureCatalog();
        SeedFromCatalogIfNeeded();
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public static InventoryStock EnsureExists()
    {
        if (Instance != null)
            return Instance;

        InventoryStock existing = FindFirstObjectByType<InventoryStock>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("InventoryStock");
        InventoryStock stock = go.AddComponent<InventoryStock>();
        go.AddComponent<PlayerCarryInventory>();
        return stock;
    }

    public IngredientData GetData(IngredientId id)
    {
        EnsureCatalog();
        return catalog != null ? catalog.Get(id) : null;
    }

    public IReadOnlyList<IngredientData> GetCatalogIngredients()
    {
        EnsureCatalog();
        if (catalog == null || catalog.Ingredients == null)
            return Array.Empty<IngredientData>();
        return catalog.Ingredients;
    }

    public int GetQuantity(IngredientId id)
    {
        return quantities.TryGetValue(id, out int value) ? value : 0;
    }

    public bool Has(IngredientId id, int amount = 1)
    {
        return GetQuantity(id) >= amount;
    }

    public void SetQuantity(IngredientId id, int quantity)
    {
        quantity = Mathf.Max(0, quantity);
        quantities[id] = quantity;
        Changed?.Invoke();
    }

    public void Add(IngredientId id, int amount)
    {
        if (amount == 0)
            return;
        SetQuantity(id, GetQuantity(id) + amount);
    }

    public bool TryConsume(IngredientId id, int amount)
    {
        if (amount <= 0)
            return true;
        if (!Has(id, amount))
            return false;
        SetQuantity(id, GetQuantity(id) - amount);
        return true;
    }

    public enum RestockResult
    {
        Restocked,
        AlreadyFull,
        CannotAfford,
        Invalid
    }

    /// <summary>
    /// Buys one restock batch using IngredientData.RestockCost / RestockQuantity.
    /// Stock is capped at StartingStock. Deducts money only on success.
    /// </summary>
    public RestockResult TryRestock(IngredientId id)
    {
        IngredientData data = GetData(id);
        if (data == null)
            return RestockResult.Invalid;

        int max = Mathf.Max(0, data.StartingStock);
        int current = GetQuantity(id);
        if (current >= max)
            return RestockResult.AlreadyFull;

        int amount = Mathf.Min(Mathf.Max(1, data.RestockQuantity), max - current);
        if (amount <= 0)
            return RestockResult.AlreadyFull;

        int cost = GetRestockCost(id);
        GameSession session = GameSession.EnsureExists();
        if (cost > 0 && !session.TrySpendMoney(cost))
            return RestockResult.CannotAfford;

        Add(id, amount);
        return RestockResult.Restocked;
    }

    /// <summary>
    /// Display and charge the same scaled restock price (quality-aware).
    /// </summary>
    public int GetRestockCost(IngredientId id)
    {
        IngredientData data = GetData(id);
        if (data == null)
            return 0;

        int baseCost = Mathf.Max(0, data.RestockCost);
        IngredientQualityService quality = IngredientQualityService.Instance;
        if (quality == null && Application.isPlaying)
            quality = IngredientQualityService.EnsureExists();
        if (quality != null)
            return quality.GetScaledRestockCost(id, baseCost);
        return baseCost;
    }

    public int GetMaxStock(IngredientId id)
    {
        IngredientData data = GetData(id);
        return data != null ? Mathf.Max(0, data.StartingStock) : 0;
    }

    public void ResetToStartingStock()
    {
        quantities.Clear();
        SeedFromCatalogIfNeeded(force: true);
        Changed?.Invoke();
    }

    private void EnsureCatalog()
    {
        if (catalog != null)
            return;

        catalog = Resources.Load<InventoryCatalog>("InventoryCatalog");
    }

    private void SeedFromCatalogIfNeeded(bool force = false)
    {
        if (seeded && !force)
            return;

        EnsureCatalog();
        if (catalog == null || catalog.Ingredients == null)
        {
            seeded = true;
            return;
        }

        for (int i = 0; i < catalog.Ingredients.Length; i++)
        {
            IngredientData data = catalog.Ingredients[i];
            if (data == null)
                continue;

            if (force || !quantities.ContainsKey(data.Id))
                quantities[data.Id] = data.StartingStock;
        }

        seeded = true;
    }
}
