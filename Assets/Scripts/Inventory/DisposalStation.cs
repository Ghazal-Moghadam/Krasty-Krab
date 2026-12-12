using System;
using UnityEngine;

/// <summary>
/// Kitchen trash bin. Disposes one carried ingredient/food item for exactly $1.
/// </summary>
public class DisposalStation : MonoBehaviour
{
    public enum DisposeResult
    {
        Disposed,
        NotAccepted,
        NothingToDispose,
        CannotAfford
    }

    [Serializable]
    public struct AcceptedItem
    {
        public IngredientId Id;
        public IngredientState State;
    }

    [Tooltip("When true, any carried ingredient/food can be disposed for disposeCost.")]
    [SerializeField] private bool acceptAnyCarriedItem = true;

    [SerializeField] private AcceptedItem[] acceptedItems =
    {
        new AcceptedItem { Id = IngredientId.BurgerPatty, State = IngredientState.Burnt },
        new AcceptedItem { Id = IngredientId.FrenchFries, State = IngredientState.Burnt }
    };

    [SerializeField, Min(0.1f)] private float interactRadius = 1.4f;
    [SerializeField, Min(0f)] private float disposeCost = 1f;

    private float lastDisposeUnscaled = -999f;

    public float InteractRadius => interactRadius;
    public float DisposeCost => disposeCost;

    public bool CanAccept(IngredientId id, IngredientState state)
    {
        if (id == IngredientId.Ketchup || id == IngredientId.Mustard)
            return false;

        if (acceptAnyCarriedItem)
            return true;

        if (acceptedItems == null)
            return false;

        for (int i = 0; i < acceptedItems.Length; i++)
        {
            if (acceptedItems[i].Id == id && acceptedItems[i].State == state)
                return true;
        }

        return false;
    }

    /// <summary>
    /// Player-facing dispose: removes one unit from the player carry.
    /// Behavior preserved — does not require Burnt-only.
    /// </summary>
    public DisposeResult TryDisposeOne(IngredientId id, IngredientState state, float costOverride = -1f)
    {
        return TryDisposeOne(InventoryStock.EnsureExists().Carry, id, state, costOverride, requireBurnt: false);
    }

    /// <summary>
    /// Carry-aware dispose for assistant recovery. Accepts only Burnt items.
    /// Never implicitly uses the player carry.
    /// </summary>
    public DisposeResult TryDisposeOne(
        PlayerCarryInventory carry,
        IngredientId id,
        IngredientState state,
        float costOverride = -1f)
    {
        return TryDisposeOne(carry, id, state, costOverride, requireBurnt: true);
    }

    private DisposeResult TryDisposeOne(
        PlayerCarryInventory carry,
        IngredientId id,
        IngredientState state,
        float costOverride,
        bool requireBurnt)
    {
        // Debounce repeated taps / multi-listeners in the same interaction.
        if (Time.unscaledTime - lastDisposeUnscaled < 0.2f)
            return DisposeResult.NothingToDispose;

        if (carry == null)
            return DisposeResult.NothingToDispose;

        if (requireBurnt && state != IngredientState.Burnt)
            return DisposeResult.NotAccepted;

        if (!CanAccept(id, state))
            return DisposeResult.NotAccepted;

        if (!carry.Has(id, state))
            return DisposeResult.NothingToDispose;

        float cost = costOverride >= 0f ? costOverride : disposeCost;
        GameSession session = GameSession.EnsureExists();
        if (cost > 0f && !session.TrySpendMoney(cost))
            return DisposeResult.CannotAfford;

        if (!carry.TryRemove(id, 1, state))
        {
            if (cost > 0f)
                session.AddMoney(cost);
            return DisposeResult.NothingToDispose;
        }

        lastDisposeUnscaled = Time.unscaledTime;
        return DisposeResult.Disposed;
    }

    /// <summary>Legacy helper: removes every accepted carried stack without charging. Prefer TryDisposeOne.</summary>
    public int TryDisposeFrom(PlayerCarryInventory carry)
    {
        if (carry == null)
            return 0;

        int disposed = 0;
        for (int i = carry.Stacks.Count - 1; i >= 0; i--)
        {
            PlayerCarryInventory.CarryStack stack = carry.Stacks[i];
            if (!CanAccept(stack.Id, stack.State))
                continue;

            if (carry.TryRemove(stack.Id, stack.Quantity, stack.State))
                disposed += stack.Quantity;
        }

        return disposed;
    }
}
