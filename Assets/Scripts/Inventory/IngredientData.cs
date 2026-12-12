using System;
using UnityEngine;

/// <summary>
/// Data-driven definition for one inventory ingredient.
/// Create via Assets &gt; Create &gt; Krusty Krab &gt; Ingredient.
/// </summary>
[CreateAssetMenu(fileName = "Ingredient", menuName = "Krusty Krab/Ingredient")]
public class IngredientData : ScriptableObject
{
    [Serializable]
    public struct StateVisual
    {
        public IngredientState State;
        public Sprite Icon;
        [Tooltip("Optional tint applied on top of the icon for this state.")]
        public Color Tint;
    }

    [SerializeField] private IngredientId id = IngredientId.Tomato;
    [SerializeField] private string displayName = "Tomato";
    [SerializeField] private Sprite icon;
    [Tooltip("Per-state icons. When missing, falls back to the default icon with an optional tint.")]
    [SerializeField] private StateVisual[] stateVisuals;
    [Tooltip("Starting pantry stock when a new session begins. Configurable per asset.")]
    [SerializeField, Min(0)] private int startingStock = 10;
    [Tooltip("Tomato, lettuce, and potato require washing before chopping.")]
    [SerializeField] private bool requiresWashing;
    [Tooltip("Restock batch size used by later economy phase.")]
    [SerializeField, Min(1)] private int restockQuantity = 5;
    [Tooltip("Restock cost used by later economy phase.")]
    [SerializeField, Min(0)] private int restockCost = 5;

    public IngredientId Id => id;
    public string DisplayName => string.IsNullOrWhiteSpace(displayName) ? id.ToString() : displayName;
    public Sprite Icon => icon;
    public int StartingStock => startingStock;
    public bool RequiresWashing => requiresWashing;
    public int RestockQuantity => restockQuantity;
    public int RestockCost => restockCost;

    public Sprite GetIcon(IngredientState state)
    {
        StateVisual visual;
        if (TryGetStateVisual(state, out visual) && visual.Icon != null)
            return visual.Icon;
        return icon;
    }

    public Color GetIconTint(IngredientState state)
    {
        StateVisual visual;
        if (TryGetStateVisual(state, out visual))
        {
            if (visual.Tint.a > 0.01f)
                return visual.Tint;
            return Color.white;
        }

        // Temporary distinct tints when a dedicated sprite is not configured.
        switch (state)
        {
            case IngredientState.Raw:
                return id == IngredientId.Tomato || id == IngredientId.Lettuce || id == IngredientId.Potato
                    ? new Color(0.72f, 0.62f, 0.45f, 1f)
                    : Color.white;
            case IngredientState.Washed:
                return Color.white;
            case IngredientState.Chopped:
                return new Color(1f, 0.92f, 0.75f, 1f);
            case IngredientState.Cooked:
                return Color.white;
            case IngredientState.Burnt:
                return new Color(0.35f, 0.25f, 0.2f, 1f);
            case IngredientState.Dirty:
                return new Color(0.55f, 0.45f, 0.35f, 1f);
            default:
                return Color.white;
        }
    }

    private bool TryGetStateVisual(IngredientState state, out StateVisual visual)
    {
        visual = default;
        if (stateVisuals == null)
            return false;

        for (int i = 0; i < stateVisuals.Length; i++)
        {
            if (stateVisuals[i].State != state)
                continue;
            visual = stateVisuals[i];
            return true;
        }

        return false;
    }
}
