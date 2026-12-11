/// <summary>
/// One line of an order, e.g. "2 x Krabby Patty".
/// </summary>
public class OrderLine
{
    public FoodItemData Item { get; }
    public int Quantity { get; private set; }

    public OrderLine(FoodItemData item, int quantity)
    {
        Item = item;
        Quantity = quantity;
    }

    public float TotalPrice => Item != null ? Item.Price * Quantity : 0f;

    public void AddOne()
    {
        Quantity++;
    }

    public bool RemoveOne()
    {
        if (Quantity <= 0)
            return false;

        Quantity--;
        return Quantity > 0;
    }

    public override string ToString()
    {
        string itemName = Item != null ? Item.DisplayName : "Unknown item";
        return Quantity + " x " + itemName;
    }
}
