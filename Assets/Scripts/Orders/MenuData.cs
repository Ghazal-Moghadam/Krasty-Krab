using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// The list of dishes customers can order. Add more FoodItemData assets here to grow the menu.
/// </summary>
[CreateAssetMenu(fileName = "Menu", menuName = "Krusty Krab/Menu")]
public class MenuData : ScriptableObject
{
    [SerializeField] private List<FoodItemData> items = new List<FoodItemData>();

    public IReadOnlyList<FoodItemData> Items => items;

    public void GetUnlockedItems(int level, List<FoodItemData> results)
    {
        results.Clear();
        for (int i = 0; i < items.Count; i++)
        {
            FoodItemData item = items[i];
            if (item != null && item.IsUnlocked(level))
                results.Add(item);
        }
    }

    public FoodItemData GetRandomUnlockedItem(int level)
    {
        List<FoodItemData> unlocked = new List<FoodItemData>();
        GetUnlockedItems(level, unlocked);
        if (unlocked.Count == 0)
            return null;

        return unlocked[Random.Range(0, unlocked.Count)];
    }

    public FoodItemData GetItemById(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
            return null;

        for (int i = 0; i < items.Count; i++)
        {
            if (items[i] != null && items[i].ItemId == itemId)
                return items[i];
        }

        return null;
    }
}
