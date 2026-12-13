using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tracks per-ingredient quality levels (Level 2+) and adjusts menu sell prices.
/// One quality bonus is applied at most once per linked ingredient on a product.
/// </summary>
public class IngredientQualityService : MonoBehaviour
{
    public static IngredientQualityService Instance { get; private set; }

    [System.Serializable]
    public class UpgradeSettings
    {
        public IngredientId Id;
        [Min(0)] public int MaxQuality = 3;
        [Min(0)] public int BaseUpgradeCost = 10;
        [Min(0)] public int CostPerLevel = 5;
        [Min(0f)] public float SellBonusPerLevel = 1f;
    }

    public enum UpgradeResult
    {
        Upgraded,
        CannotAfford,
        MaxLevel,
        LockedUntilLevel2,
        Invalid
    }

    [Header("Availability")]
    [SerializeField, Min(1)] private int unlockLevel = 2;

    [Header("Per-Ingredient Upgrade Config")]
    [SerializeField] private UpgradeSettings[] upgrades =
    {
        new UpgradeSettings { Id = IngredientId.Tomato, BaseUpgradeCost = 8, CostPerLevel = 4, SellBonusPerLevel = 0.5f },
        new UpgradeSettings { Id = IngredientId.Cheese, BaseUpgradeCost = 8, CostPerLevel = 4, SellBonusPerLevel = 0.5f },
        new UpgradeSettings { Id = IngredientId.Lettuce, BaseUpgradeCost = 8, CostPerLevel = 4, SellBonusPerLevel = 0.5f },
        new UpgradeSettings { Id = IngredientId.BurgerBun, BaseUpgradeCost = 6, CostPerLevel = 3, SellBonusPerLevel = 0.5f },
        new UpgradeSettings { Id = IngredientId.BurgerPatty, BaseUpgradeCost = 12, CostPerLevel = 6, SellBonusPerLevel = 1.5f },
        new UpgradeSettings { Id = IngredientId.Potato, BaseUpgradeCost = 10, CostPerLevel = 5, SellBonusPerLevel = 1f },
        new UpgradeSettings { Id = IngredientId.Soda, BaseUpgradeCost = 6, CostPerLevel = 3, SellBonusPerLevel = 0.5f }
    };

    private readonly Dictionary<IngredientId, int> qualityLevels = new Dictionary<IngredientId, int>();
    private float nextUpgradeUnscaled = -999f;
    private int lastUpgradeFrame = -1;

    public event System.Action Changed;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public static IngredientQualityService EnsureExists()
    {
        if (Instance != null)
            return Instance;

        IngredientQualityService existing = FindFirstObjectByType<IngredientQualityService>();
        if (existing != null)
            return existing;

        // Edit Mode must not create GameSession/IQS just to read prices or probe quality.
        if (!Application.isPlaying)
            return null;

        GameSession session = GameSession.EnsureExists();
        IngredientQualityService onSession = session.GetComponent<IngredientQualityService>();
        if (onSession != null)
            return onSession;

        return session.gameObject.AddComponent<IngredientQualityService>();
    }

    public bool IsUnlocked
    {
        get
        {
            int level = GameSession.EnsureExists().CurrentLevel;
            return level >= unlockLevel;
        }
    }

    public int GetQuality(IngredientId id)
    {
        int level;
        if (qualityLevels.TryGetValue(id, out level))
            return level;
        return 0;
    }

    public int GetMaxQuality(IngredientId id)
    {
        UpgradeSettings settings = FindSettings(id);
        return settings != null ? Mathf.Max(0, settings.MaxQuality) : 0;
    }

    public int GetUpgradeCost(IngredientId id)
    {
        UpgradeSettings settings = FindSettings(id);
        if (settings == null)
            return 0;

        int level = GetQuality(id);
        return Mathf.Max(0, settings.BaseUpgradeCost + settings.CostPerLevel * level);
    }

    public float GetSellBonus(IngredientId id)
    {
        UpgradeSettings settings = FindSettings(id);
        if (settings == null)
            return 0f;
        return settings.SellBonusPerLevel * GetQuality(id);
    }

    public float GetAdjustedPrice(FoodItemData item)
    {
        if (item == null)
            return 0f;

        float price = item.BasePrice;
        IngredientId[] linked = item.QualityLinkedIngredients;
        if (linked == null || linked.Length == 0)
            return price;

        HashSet<IngredientId> applied = new HashSet<IngredientId>();
        for (int i = 0; i < linked.Length; i++)
        {
            IngredientId id = linked[i];
            if (!applied.Add(id))
                continue;
            price += GetSellBonus(id);
        }

        return price;
    }

    public float PreviewPriceAfterUpgrade(FoodItemData item, IngredientId upgrading)
    {
        if (item == null)
            return 0f;

        float price = item.BasePrice;
        IngredientId[] linked = item.QualityLinkedIngredients;
        if (linked == null)
            return price;

        HashSet<IngredientId> applied = new HashSet<IngredientId>();
        for (int i = 0; i < linked.Length; i++)
        {
            IngredientId id = linked[i];
            if (!applied.Add(id))
                continue;

            UpgradeSettings settings = FindSettings(id);
            int level = GetQuality(id);
            if (id == upgrading)
                level++;
            float bonus = settings != null ? settings.SellBonusPerLevel * level : 0f;
            price += bonus;
        }

        return price;
    }

    public UpgradeResult TryUpgrade(IngredientId id)
    {
        if (Time.frameCount == lastUpgradeFrame || Time.unscaledTime < nextUpgradeUnscaled)
            return UpgradeResult.Invalid;
        lastUpgradeFrame = Time.frameCount;
        nextUpgradeUnscaled = Time.unscaledTime + 0.2f;

        if (!IsUnlocked)
            return UpgradeResult.LockedUntilLevel2;

        UpgradeSettings settings = FindSettings(id);
        if (settings == null)
            return UpgradeResult.Invalid;

        int level = GetQuality(id);
        if (level >= settings.MaxQuality)
            return UpgradeResult.MaxLevel;

        int cost = GetUpgradeCost(id);
        GameSession session = GameSession.EnsureExists();
        if (cost > 0 && !session.TrySpendMoney(cost))
            return UpgradeResult.CannotAfford;

        qualityLevels[id] = level + 1;
        // Stock quantities are intentionally untouched.
        Changed?.Invoke();
        GameSaveSystem.SaveNow();
        return UpgradeResult.Upgraded;
    }

    public void ResetAll()
    {
        qualityLevels.Clear();
        Changed?.Invoke();
    }

    /// <summary>
    /// Restock cost scaled moderately by quality tier. Base price unchanged at quality 0.
    /// Formula: base * (1 + 0.12 * quality). Not stacked on repeated restocks.
    /// </summary>
    public int GetScaledRestockCost(IngredientId id, int baseCost)
    {
        int quality = GetQuality(id);
        if (quality <= 0 || baseCost <= 0)
            return Mathf.Max(0, baseCost);

        float scaled = baseCost * (1f + 0.12f * quality);
        return Mathf.Max(baseCost, Mathf.RoundToInt(scaled));
    }

    public void ExportQualities(System.Collections.Generic.List<string> ids, System.Collections.Generic.List<int> levels)
    {
        if (ids == null || levels == null)
            return;
        ids.Clear();
        levels.Clear();
        foreach (KeyValuePair<IngredientId, int> kv in qualityLevels)
        {
            if (kv.Value <= 0)
                continue;
            ids.Add(kv.Key.ToString());
            levels.Add(kv.Value);
        }
    }

    public void ApplyLoadedQualities(System.Collections.Generic.List<string> ids, System.Collections.Generic.List<int> levels)
    {
        qualityLevels.Clear();
        if (ids == null || levels == null)
        {
            Changed?.Invoke();
            return;
        }

        int count = Mathf.Min(ids.Count, levels.Count);
        for (int i = 0; i < count; i++)
        {
            if (string.IsNullOrEmpty(ids[i]))
                continue;
            IngredientId id;
            if (!System.Enum.TryParse(ids[i], true, out id))
                continue;
            int max = GetMaxQuality(id);
            qualityLevels[id] = Mathf.Clamp(levels[i], 0, Mathf.Max(0, max));
        }

        Changed?.Invoke();
    }

    private UpgradeSettings FindSettings(IngredientId id)
    {
        if (upgrades == null)
            return null;
        for (int i = 0; i < upgrades.Length; i++)
        {
            if (upgrades[i] != null && upgrades[i].Id == id)
                return upgrades[i];
        }

        return null;
    }
}
