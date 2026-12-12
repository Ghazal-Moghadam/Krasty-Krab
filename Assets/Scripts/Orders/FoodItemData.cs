using UnityEngine;

/// <summary>
/// One dish on the Krusty Krab menu. Create new items via
/// Assets > Create > Krusty Krab > Food Item.
/// </summary>
[CreateAssetMenu(fileName = "FoodItem", menuName = "Krusty Krab/Food Item")]
public class FoodItemData : ScriptableObject
{
    [SerializeField] private string itemId = "krabby_patty";
    [SerializeField] private string displayName = "Krabby Patty";
    [SerializeField] private Sprite icon;
    [SerializeField, Min(0f)] private float price = 1f;
    [Tooltip("Lowest level where customers can order this item. 1 = available from the start.")]
    [SerializeField, Min(1)] private int unlockLevel = 1;
    [Header("Quality Pricing")]
    [Tooltip("Ingredients whose quality upgrades raise this item's sell price (each applied once).")]
    [SerializeField] private IngredientId[] qualityLinkedIngredients;

    public string ItemId => itemId;
    public string DisplayName => displayName;
    public Sprite Icon => icon;
    /// <summary>Base sell price before ingredient quality bonuses.</summary>
    public float BasePrice => price;
    /// <summary>Effective sell price including unique quality bonuses.</summary>
    public float Price
    {
        get
        {
            if (!Application.isPlaying)
                return BasePrice;

            return IngredientQualityService.EnsureExists().GetAdjustedPrice(this);
        }
    }
    public int UnlockLevel => unlockLevel;
    public IngredientId[] QualityLinkedIngredients => qualityLinkedIngredients;

    public bool IsUnlocked(int currentLevel)
    {
        return currentLevel >= unlockLevel;
    }
}
