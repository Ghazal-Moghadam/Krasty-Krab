using UnityEngine;

/// <summary>
/// One line of an order, e.g. "2 x Krabby Patty".
/// Tracks how many of this item have already been delivered.
/// </summary>
public class OrderLine
{
    public FoodItemData Item { get; }
    public int Quantity { get; private set; }
    public int DeliveredQuantity { get; private set; }

    public OrderLine(FoodItemData item, int quantity)
    {
        Item = item;
        Quantity = quantity;
        DeliveredQuantity = 0;
    }

    public int RemainingQuantity
    {
        get
        {
            int remaining = Quantity - DeliveredQuantity;
            return remaining > 0 ? remaining : 0;
        }
    }

    public float TotalPrice => Item != null ? Item.Price * Quantity : 0f;

    /// <summary>Base (pre-upgrade) line total for UI comparisons.</summary>
    public float BaseTotalPrice => Item != null ? Item.BasePrice * Quantity : 0f;

    public void AddOne()
    {
        Quantity++;
    }

    public void SetQuantity(int quantity)
    {
        Quantity = Mathf.Max(0, quantity);
        if (DeliveredQuantity > Quantity)
            DeliveredQuantity = Quantity;
    }

    public bool RemoveOne()
    {
        if (Quantity <= 0)
            return false;

        Quantity--;
        if (DeliveredQuantity > Quantity)
            DeliveredQuantity = Quantity;
        return Quantity > 0;
    }

    public bool TryMarkDelivered(int amount = 1)
    {
        if (amount <= 0 || RemainingQuantity < amount)
            return false;

        DeliveredQuantity += amount;
        return true;
    }

    public void SetDeliveredQuantity(int delivered)
    {
        if (delivered < 0)
            delivered = 0;
        if (delivered > Quantity)
            delivered = Quantity;
        DeliveredQuantity = delivered;
    }

    public override string ToString()
    {
        string itemName = Item != null ? Item.DisplayName : "Unknown item";
        return Quantity + " x " + itemName;
    }
}
