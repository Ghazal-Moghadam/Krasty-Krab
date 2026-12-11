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

    public string ItemId => itemId;
    public string DisplayName => displayName;
    public Sprite Icon => icon;
    public float Price => price;
    public int UnlockLevel => unlockLevel;

    public bool IsUnlocked(int currentLevel)
    {
        return currentLevel >= unlockLevel;
    }
}
