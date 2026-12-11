using System;
using UnityEngine;

/// <summary>
/// Kitchen trash bin. Disposes accepted carried items for a $1 fee each.
/// Phase 3 only accepts burnt food; other states are refused so good ingredients are not discarded.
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

    [SerializeField] private AcceptedItem[] acceptedItems =
    {
        new AcceptedItem { Id = IngredientId.BurgerPatty, State = IngredientState.Burnt },
        new AcceptedItem { Id = IngredientId.FrenchFries, State = IngredientState.Burnt }
    };

    [SerializeField, Min(0.1f)] private float interactRadius = 1.4f;
    [SerializeField, Min(0f)] private float disposeCost = 1f;

    public float InteractRadius => interactRadius;
    public float DisposeCost => disposeCost;

    public bool CanAccept(IngredientId id, IngredientState state)
    {
        if (acceptedItems == null)
            return false;

        for (int i = 0; i < acceptedItems.Length; i++)
        {
            if (acceptedItems[i].Id == id && acceptedItems[i].State == state)
                return true;
        }

        return false;
    }

    public DisposeResult TryDisposeOne(IngredientId id, IngredientState state, float costOverride = -1f)
    {
        if (!CanAccept(id, state))
            return DisposeResult.NotAccepted;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        if (carry == null || !carry.Has(id, state))
            return DisposeResult.NothingToDispose;

        float cost = costOverride >= 0f ? costOverride : disposeCost;
        GameSession session = GameSession.EnsureExists();
        if (cost > 0f && !session.TrySpendMoney(cost))
            return DisposeResult.CannotAfford;

        if (!carry.TryRemove(id, 1, state))
        {
            // Refund if the remove somehow failed after payment.
            if (cost > 0f)
                session.AddMoney(cost);
            return DisposeResult.NothingToDispose;
        }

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
