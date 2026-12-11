using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Creates and stores all active customer orders.
/// Orders are keyed by stable CustomerId so they survive Restaurant scene reloads.
/// </summary>
public class OrderManager : MonoBehaviour
{
    public static OrderManager Instance { get; private set; }

    [SerializeField] private MenuData menu;
    [SerializeField, Min(1)] private int minItemsPerOrder = 1;
    [SerializeField, Min(1)] private int maxItemsPerOrder = 3;
    [SerializeField] private bool persistAcrossScenes = true;

    private readonly List<CustomerOrder> activeOrders = new List<CustomerOrder>();
    private readonly List<FoodItemData> unlockedBuffer = new List<FoodItemData>();
    private CustomerOrder orderBeingTaken;
    private int nextOrderNumber = 1;

    /// <summary>Fired only for legacy cashier-driven order starts. Seated registration does not use this.</summary>
    public event Action<CustomerOrder> OrderStarted;
    public event Action<CustomerOrder> OrderStatusChanged;
    public event Action<CustomerOrder> OrderContentsChanged;
    public event Action<CustomerOrder> OrderRemoved;
    public event Action OrdersChanged;

    public IReadOnlyList<CustomerOrder> ActiveOrders => activeOrders;
    public CustomerOrder OrderBeingTaken => orderBeingTaken;
    public bool IsTakingOrder => orderBeingTaken != null;
    public MenuData Menu => menu;

    public int CurrentLevel
    {
        get
        {
            if (GameSession.Instance != null)
                return GameSession.Instance.CurrentLevel;
            return 1;
        }
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        if (persistAcrossScenes)
            DontDestroyOnLoad(gameObject);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    /// <summary>
    /// Player registers a seated customer's order. Creates lines and marks Placed immediately.
    /// Does not invoke OrderStarted (Squidward stays idle).
    /// </summary>
    public CustomerOrder RegisterSeatedOrder(CustomerController customer)
    {
        if (customer == null)
            return null;

        CustomerOrder existing = GetOrderForCustomerId(customer.CustomerId);
        if (existing != null)
        {
            existing.BindCustomer(customer);
            if (existing.Status == OrderStatus.TakingOrder)
            {
                orderBeingTaken = null;
                SetOrderStatus(existing, OrderStatus.Placed);
            }
            OrdersChanged?.Invoke();
            return existing;
        }

        CustomerOrder order = new CustomerOrder(nextOrderNumber, customer.CustomerId, customer, GenerateOrderLines());
        nextOrderNumber++;
        order.AssignSeat(customer.ReservedSeat, customer.SeatIndex, customer.TableLabel);
        activeOrders.Add(order);
        orderBeingTaken = null;
        SetOrderStatus(order, OrderStatus.Placed);
        OrdersChanged?.Invoke();
        return order;
    }

    /// <summary>Legacy counter start. Prefer RegisterSeatedOrder for the sit-first flow.</summary>
    public CustomerOrder TryStartOrder(CustomerController customer)
    {
        if (customer == null)
            return null;

        if (orderBeingTaken != null)
            return orderBeingTaken.CustomerId == customer.CustomerId ? orderBeingTaken : null;

        CustomerOrder existing = GetOrderForCustomerId(customer.CustomerId);
        if (existing != null)
        {
            existing.BindCustomer(customer);
            return existing;
        }

        CustomerOrder order = new CustomerOrder(nextOrderNumber, customer.CustomerId, customer, GenerateOrderLines());
        nextOrderNumber++;
        activeOrders.Add(order);
        orderBeingTaken = order;
        OrderStarted?.Invoke(order);
        OrdersChanged?.Invoke();
        return order;
    }

    public bool PlaceOrder(CustomerOrder order)
    {
        if (order == null)
            return false;

        if (orderBeingTaken != null && order != orderBeingTaken)
            return false;

        orderBeingTaken = null;
        SetOrderStatus(order, OrderStatus.Placed);
        return true;
    }

    public void SetOrderStatus(CustomerOrder order, OrderStatus status)
    {
        if (order == null || order.Status == status)
            return;

        order.SetStatus(status);
        OrderStatusChanged?.Invoke(order);
        OrdersChanged?.Invoke();
    }

    public bool MarkDelivered(CustomerOrder order)
    {
        if (order == null)
            return false;
        if (order.Status != OrderStatus.Placed
            && order.Status != OrderStatus.Preparing
            && order.Status != OrderStatus.ReadyToServe)
            return false;

        SetOrderStatus(order, OrderStatus.Delivered);
        return true;
    }

    public bool MarkPaid(CustomerOrder order)
    {
        if (order == null)
            return false;
        if (order.Status != OrderStatus.Delivered && order.Status != OrderStatus.ReadyToServe)
            return false;

        SetOrderStatus(order, OrderStatus.Paid);
        return true;
    }

    public bool TryDeliverToCustomer(CustomerController customer)
    {
        if (customer == null || !customer.IsWaitingForFood)
            return false;

        CustomerOrder order = GetOrderForCustomerId(customer.CustomerId);
        if (order == null)
            return false;

        if (order.Status != OrderStatus.Placed
            && order.Status != OrderStatus.Preparing
            && order.Status != OrderStatus.ReadyToServe)
            return false;

        return customer.NotifyFoodDelivered();
    }

    public bool TryAddItemToCurrentOrder(FoodItemData item)
    {
        if (orderBeingTaken == null || item == null)
            return false;
        if (!item.IsUnlocked(CurrentLevel))
            return false;
        if (orderBeingTaken.Status != OrderStatus.TakingOrder)
            return false;

        orderBeingTaken.AddItem(item, 1);
        OrderContentsChanged?.Invoke(orderBeingTaken);
        OrdersChanged?.Invoke();
        return true;
    }

    public bool TryRemoveItemFromCurrentOrder(FoodItemData item)
    {
        if (orderBeingTaken == null || item == null)
            return false;
        if (orderBeingTaken.Status != OrderStatus.TakingOrder)
            return false;

        if (!orderBeingTaken.RemoveItem(item))
            return false;

        OrderContentsChanged?.Invoke(orderBeingTaken);
        OrdersChanged?.Invoke();
        return true;
    }

    public void RemoveOrder(CustomerOrder order)
    {
        if (order == null || !activeOrders.Remove(order))
            return;

        if (orderBeingTaken == order)
            orderBeingTaken = null;

        OrderRemoved?.Invoke(order);
        OrdersChanged?.Invoke();
    }

    public void RemoveOrderForCustomerId(int customerId)
    {
        CustomerOrder order = GetOrderForCustomerId(customerId);
        if (order != null)
            RemoveOrder(order);
    }

    public CustomerOrder GetOrderFor(CustomerController customer)
    {
        if (customer == null)
            return null;
        return GetOrderForCustomerId(customer.CustomerId);
    }

    public CustomerOrder GetOrderForCustomerId(int customerId)
    {
        for (int i = 0; i < activeOrders.Count; i++)
        {
            if (activeOrders[i].CustomerId == customerId)
                return activeOrders[i];
        }

        return null;
    }

    public CustomerOrder GetOrderForSeat(Transform seat)
    {
        for (int i = 0; i < activeOrders.Count; i++)
        {
            if (activeOrders[i].TableSeat == seat)
                return activeOrders[i];
        }

        return null;
    }

    public void RebindCustomer(CustomerController customer)
    {
        if (customer == null)
            return;

        CustomerOrder order = GetOrderForCustomerId(customer.CustomerId);
        if (order != null)
        {
            order.BindCustomer(customer);
            order.AssignSeat(customer.ReservedSeat, customer.SeatIndex, customer.TableLabel);
        }
    }

    public List<OrderLine> BuildLinesFromSnapshots(List<OrderLineSnapshot> snapshots)
    {
        List<OrderLine> lines = new List<OrderLine>();
        if (snapshots == null || menu == null)
            return lines;

        for (int i = 0; i < snapshots.Count; i++)
        {
            OrderLineSnapshot snap = snapshots[i];
            if (snap == null || string.IsNullOrEmpty(snap.ItemId) || snap.Quantity <= 0)
                continue;

            FoodItemData item = menu.GetItemById(snap.ItemId);
            if (item == null)
                continue;

            lines.Add(new OrderLine(item, snap.Quantity));
        }

        return lines;
    }

    public CustomerOrder RestoreOrderFromRecord(CustomerRuntimeRecord record, CustomerController customer)
    {
        if (record == null || !record.HasRegisteredOrder)
            return null;

        CustomerOrder existing = GetOrderForCustomerId(record.CustomerId);
        if (existing != null)
        {
            existing.BindCustomer(customer);
            existing.AssignSeat(customer != null ? customer.ReservedSeat : null, record.SeatIndex, record.TableLabel);
            return existing;
        }

        List<OrderLine> lines = BuildLinesFromSnapshots(record.OrderLines);
        CustomerOrder order = new CustomerOrder(
            record.OrderNumber > 0 ? record.OrderNumber : nextOrderNumber,
            record.CustomerId,
            customer,
            lines);

        if (record.OrderNumber >= nextOrderNumber)
            nextOrderNumber = record.OrderNumber + 1;

        order.AssignSeat(customer != null ? customer.ReservedSeat : null, record.SeatIndex, record.TableLabel);
        order.SetStatus(record.OrderStatus == OrderStatus.TakingOrder ? OrderStatus.Placed : record.OrderStatus);
        activeOrders.Add(order);
        OrdersChanged?.Invoke();
        return order;
    }

    public List<CustomerOrder> GetOrdersWithStatus(OrderStatus status)
    {
        List<CustomerOrder> result = new List<CustomerOrder>();
        for (int i = 0; i < activeOrders.Count; i++)
        {
            if (activeOrders[i].Status == status)
                result.Add(activeOrders[i]);
        }

        return result;
    }

    private List<OrderLine> GenerateOrderLines()
    {
        List<OrderLine> lines = new List<OrderLine>();
        if (menu == null)
        {
            Debug.LogWarning("OrderManager has no menu; generating an empty order.");
            return lines;
        }

        menu.GetUnlockedItems(CurrentLevel, unlockedBuffer);
        if (unlockedBuffer.Count == 0)
        {
            Debug.LogWarning("No unlocked menu items for level " + CurrentLevel + ".");
            return lines;
        }

        int itemCount = UnityEngine.Random.Range(minItemsPerOrder, Mathf.Max(minItemsPerOrder, maxItemsPerOrder) + 1);
        for (int i = 0; i < itemCount; i++)
        {
            FoodItemData item = unlockedBuffer[UnityEngine.Random.Range(0, unlockedBuffer.Count)];
            OrderLine existingLine = FindLine(lines, item);
            if (existingLine != null)
                existingLine.AddOne();
            else
                lines.Add(new OrderLine(item, 1));
        }

        return lines;
    }

    private static OrderLine FindLine(List<OrderLine> lines, FoodItemData item)
    {
        for (int i = 0; i < lines.Count; i++)
        {
            if (lines[i].Item == item)
                return lines[i];
        }

        return null;
    }
}
