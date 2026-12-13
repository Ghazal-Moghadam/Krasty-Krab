using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Ingredients currently carried by SpongeBob. Separate from pantry stock.
/// Capacity defaults to 10 + (level - 1) * 3 unless a level override is set.
/// </summary>
public class PlayerCarryInventory : MonoBehaviour
{
    [Serializable]
    public struct CarryStack
    {
        public IngredientId Id;
        public IngredientState State;
        public int Quantity;

        public CarryStack(IngredientId id, IngredientState state, int quantity)
        {
            Id = id;
            State = state;
            Quantity = quantity;
        }
    }

    [SerializeField, Min(1)] private int baseCapacity = 10;
    [SerializeField, Min(0)] private int capacityPerLevel = 3;
    [Tooltip("When > 0, overrides level-based capacity (used by Squidward assistant).")]
    [SerializeField, Min(0)] private int fixedCapacityOverride;

    private readonly List<CarryStack> stacks = new List<CarryStack>(8);

    public event Action Changed;

    public IReadOnlyList<CarryStack> Stacks => stacks;
    public int TotalUnits
    {
        get
        {
            int total = 0;
            for (int i = 0; i < stacks.Count; i++)
                total += stacks[i].Quantity;
            return total;
        }
    }

    public int MaxCapacity => ResolveMaxCapacity();
    public int RemainingCapacity => Mathf.Max(0, MaxCapacity - TotalUnits);

    public int ResolveMaxCapacity()
    {
        if (fixedCapacityOverride > 0)
            return fixedCapacityOverride;

        int level = 1;
        if (GameSession.Instance != null)
            level = Mathf.Max(1, GameSession.Instance.CurrentLevel);

        LevelSpawnSettings settings = GameSession.EnsureExists().GetSpawnSettings();
        // Only an exact level entry overrides; levels past the table keep growing by the formula.
        int levelCapacity;
        if (settings != null && settings.level == level && settings.carryCapacity > 0)
            levelCapacity = settings.carryCapacity;
        else
            levelCapacity = baseCapacity + (level - 1) * capacityPerLevel;

        int upgradeBonus = 0;
        PlayerUpgradeService upgrades = PlayerUpgradeService.Instance;
        if (upgrades == null && Application.isPlaying)
            upgrades = PlayerUpgradeService.EnsureExists();
        if (upgrades != null)
            upgradeBonus = upgrades.CarryCapacityBonus;

        return Mathf.Max(1, levelCapacity + upgradeBonus);
    }

    public void SetFixedCapacityOverride(int capacity)
    {
        fixedCapacityOverride = Mathf.Max(0, capacity);
    }

    public int GetQuantity(IngredientId id, IngredientState state = IngredientState.Raw)
    {
        for (int i = 0; i < stacks.Count; i++)
        {
            if (stacks[i].Id == id && stacks[i].State == state)
                return stacks[i].Quantity;
        }

        return 0;
    }

    public int GetQuantityAnyState(IngredientId id)
    {
        int total = 0;
        for (int i = 0; i < stacks.Count; i++)
        {
            if (stacks[i].Id == id)
                total += stacks[i].Quantity;
        }

        return total;
    }

    public bool CanAdd(int amount)
    {
        if (amount <= 0)
            return true;
        return RemainingCapacity >= amount;
    }

    public bool TryAdd(IngredientId id, int amount, IngredientState state = IngredientState.Raw)
    {
        if (amount <= 0)
            return true;
        if (!CanAdd(amount))
            return false;

        for (int i = 0; i < stacks.Count; i++)
        {
            if (stacks[i].Id == id && stacks[i].State == state)
            {
                CarryStack stack = stacks[i];
                stack.Quantity += amount;
                stacks[i] = stack;
                Changed?.Invoke();
                return true;
            }
        }

        stacks.Add(new CarryStack(id, state, amount));
        Changed?.Invoke();
        return true;
    }

    public bool TryRemove(IngredientId id, int amount, IngredientState state = IngredientState.Raw)
    {
        if (amount <= 0)
            return true;

        for (int i = 0; i < stacks.Count; i++)
        {
            if (stacks[i].Id != id || stacks[i].State != state)
                continue;

            if (stacks[i].Quantity < amount)
                return false;

            CarryStack stack = stacks[i];
            stack.Quantity -= amount;
            if (stack.Quantity <= 0)
                stacks.RemoveAt(i);
            else
                stacks[i] = stack;

            Changed?.Invoke();
            return true;
        }

        return false;
    }

    /// <summary>
    /// Removes an input stack and adds the output stack. Net capacity stays the same when amounts match.
    /// Rolls back if the output cannot be added.
    /// </summary>
    public bool TryConvert(
        IngredientId fromId,
        IngredientState fromState,
        IngredientId toId,
        IngredientState toState,
        int amount = 1)
    {
        if (amount <= 0)
            return true;
        if (!TryRemove(fromId, amount, fromState))
            return false;
        if (TryAdd(toId, amount, toState))
            return true;

        TryAdd(fromId, amount, fromState);
        return false;
    }

    public bool Has(IngredientId id, IngredientState state, int amount = 1)
    {
        return GetQuantity(id, state) >= amount;
    }

    public void Clear()
    {
        if (stacks.Count == 0)
            return;
        stacks.Clear();
        Changed?.Invoke();
    }

    /// <summary>Debug/test helper for Phase 1 HUD verification without storage interact.</summary>
    public void DebugSetStack(IngredientId id, int quantity, IngredientState state = IngredientState.Raw)
    {
        for (int i = stacks.Count - 1; i >= 0; i--)
        {
            if (stacks[i].Id == id && stacks[i].State == state)
                stacks.RemoveAt(i);
        }

        if (quantity > 0)
            stacks.Add(new CarryStack(id, state, quantity));

        Changed?.Invoke();
    }
}
