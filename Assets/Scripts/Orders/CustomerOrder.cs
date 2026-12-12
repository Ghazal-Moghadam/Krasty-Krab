using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Everything the restaurant needs to know about one customer's order.
/// Bound by stable CustomerId so it survives scene reloads.
/// </summary>
public class CustomerOrder
{
    private readonly List<OrderLine> lines;

    public int OrderNumber { get; }
    public int CustomerId { get; }
    public CustomerController Customer { get; private set; }
    public IReadOnlyList<OrderLine> Lines => lines;
    public OrderStatus Status { get; private set; }

    public Transform TableSeat { get; private set; }
    public int SeatIndex { get; private set; } = -1;
    public string TableLabel { get; private set; } = "";

    public CustomerOrder(int orderNumber, int customerId, CustomerController customer, List<OrderLine> orderLines)
    {
        OrderNumber = orderNumber;
        CustomerId = customerId;
        Customer = customer;
        lines = orderLines ?? new List<OrderLine>();
        Status = OrderStatus.TakingOrder;
    }

    public string TableName
    {
        get
        {
            if (!string.IsNullOrEmpty(TableLabel))
                return TableLabel;
            if (TableSeat != null && TableSeat.parent != null)
                return TableSeat.parent.name;
            return "";
        }
    }

    public int TotalItemCount
    {
        get
        {
            int count = 0;
            for (int i = 0; i < lines.Count; i++)
                count += lines[i].Quantity;
            return count;
        }
    }

    public float TotalPrice
    {
        get
        {
            float total = 0f;
            for (int i = 0; i < lines.Count; i++)
                total += lines[i].TotalPrice;
            return total;
        }
    }

    public void BindCustomer(CustomerController customer)
    {
        Customer = customer;
    }

    public void AssignSeat(Transform seat, int seatIndex, string tableLabel)
    {
        TableSeat = seat;
        SeatIndex = seatIndex;
        if (!string.IsNullOrEmpty(tableLabel))
            TableLabel = tableLabel;
        else if (seat != null && seat.parent != null)
            TableLabel = seat.parent.name;
    }

    public OrderLine AddItem(FoodItemData item, int amount = 1)
    {
        if (item == null || amount <= 0)
            return null;

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Item == item)
            {
                for (int n = 0; n < amount; n++)
                    lines[i].AddOne();
                return lines[i];
            }
        }

        OrderLine line = new OrderLine(item, amount);
        lines.Add(line);
        return line;
    }

    public bool RemoveItem(FoodItemData item)
    {
        if (item == null)
            return false;

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Item != item)
                continue;

            if (!lines[i].RemoveOne())
                lines.RemoveAt(i);
            return true;
        }

        return false;
    }

    public int GetQuantity(FoodItemData item)
    {
        if (item == null)
            return 0;

        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Item == item)
                return lines[i].Quantity;
        }

        return 0;
    }

    public int GetOutstandingQuantity(string itemId)
    {
        if (string.IsNullOrEmpty(itemId))
            return 0;

        int total = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            OrderLine line = lines[i];
            if (line == null || line.Item == null)
                continue;
            if (line.Item.ItemId == itemId)
                total += line.RemainingQuantity;
        }

        return total;
    }

    public int GetOutstandingItemCount()
    {
        int total = 0;
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i] != null)
                total += lines[i].RemainingQuantity;
        }

        return total;
    }

    public bool HasOutstandingItems => GetOutstandingItemCount() > 0;

    public bool IsFullyDelivered => lines.Count > 0 && GetOutstandingItemCount() == 0;

    public bool TryMarkItemDelivered(string itemId, int amount = 1)
    {
        if (string.IsNullOrEmpty(itemId) || amount <= 0)
            return false;

        int remaining = amount;
        for (int i = 0; i < lines.Count; i++)
        {
            OrderLine line = lines[i];
            if (line == null || line.Item == null || line.Item.ItemId != itemId)
                continue;

            int take = line.RemainingQuantity;
            if (take > remaining)
                take = remaining;
            if (take <= 0)
                continue;

            if (!line.TryMarkDelivered(take))
                return false;

            remaining -= take;
            if (remaining <= 0)
                return true;
        }

        return remaining < amount;
    }

    public void ReplaceLines(List<OrderLine> newLines)
    {
        lines.Clear();
        if (newLines == null)
            return;
        for (int i = 0; i < newLines.Count; i++)
        {
            if (newLines[i] != null)
                lines.Add(newLines[i]);
        }
    }

    internal void SetStatus(OrderStatus status)
    {
        Status = status;
    }
}
