/// <summary>
/// Preparation / cooking state for an ingredient unit.
/// Phase 1 tracks stock by id; later phases use these states in carry/prep stacks.
/// </summary>
public enum IngredientState
{
    Raw = 0,
    Washed = 1,
    Chopped = 2,
    Cooked = 3,
    Burnt = 4,
    /// <summary>Used plates waiting to be washed at the sink.</summary>
    Dirty = 5
}
