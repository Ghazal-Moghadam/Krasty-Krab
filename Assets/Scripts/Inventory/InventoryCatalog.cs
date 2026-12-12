using UnityEngine;

/// <summary>
/// Ordered list of ingredients shown in the stock HUD and used to seed InventoryStock.
/// </summary>
[CreateAssetMenu(fileName = "InventoryCatalog", menuName = "Krusty Krab/Inventory Catalog")]
public class InventoryCatalog : ScriptableObject
{
    [SerializeField] private IngredientData[] ingredients;

    public IngredientData[] Ingredients => ingredients;

    public IngredientData Get(IngredientId id)
    {
        if (ingredients == null)
            return null;

        for (int i = 0; i < ingredients.Length; i++)
        {
            IngredientData data = ingredients[i];
            if (data != null && data.Id == id)
                return data;
        }

        return null;
    }
}
