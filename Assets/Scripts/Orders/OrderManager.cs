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

        LevelDirector director = LevelDirector.Instance;
        if (director != null && !director.AllowsGameplay)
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
        return TryDeliverItemsToCustomer(customer, IngredientId.AssembledBurger, allowAllReadyItems: true);
    }

    /// <summary>
    /// Deliver one prepared item type (burger / fries / soda) when that item is ready in carry
    /// and still outstanding on the customer's order. When allowAllReadyItems is true, delivers
    /// every ready matching category (legacy one-tap deliver).
    /// </summary>
    public bool TryDeliverItemToCustomer(CustomerController customer, IngredientId itemId)
    {
        return TryDeliverItemsToCustomer(customer, itemId, allowAllReadyItems: false);
    }

    private bool TryDeliverItemsToCustomer(
        CustomerController customer, IngredientId itemId, bool allowAllReadyItems)
    {
        if (customer == null || !customer.IsWaitingForFood)
            return false;

        LevelDirector director = LevelDirector.Instance;
        if (director != null && !director.AllowsGameplay)
            return false;

        CustomerOrder order = GetOrderForCustomerId(customer.CustomerId);
        if (order == null)
            return false;

        if (order.Status != OrderStatus.Placed
            && order.Status != OrderStatus.Preparing
            && order.Status != OrderStatus.ReadyToServe)
            return false;

        if (!order.HasOutstandingItems)
        {
            HudToast.Show("Order already complete!");
            return false;
        }

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        DeliveryConsumeResult consumed;
        string missing;
        if (!TryConsumeOutstandingDeliveryItems(
                order,
                carry,
                out consumed,
                out missing,
                allowAllReadyItems ? (IngredientId?)null : itemId))
        {
            HudToast.Show(string.IsNullOrEmpty(missing)
                ? "Nothing to deliver!"
                : missing);
            return false;
        }

        return CommitDeliveryAfterConsume(customer, order, carry, consumed, showPartialToast: true);
    }

    public bool CanDeliverToCustomer(CustomerController customer)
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

        string missing;
        DeliveryConsumeResult unused;
        return CanConsumeOutstandingDeliveryItems(order, InventoryStock.EnsureExists().Carry, out unused, out missing);
    }

    /// <summary>Deliver using a specific carry inventory (player or assistant).</summary>
    public bool TryDeliverToCustomer(CustomerController customer, PlayerCarryInventory carry)
    {
        if (customer == null || !customer.IsWaitingForFood || carry == null)
            return false;

        CustomerOrder order = GetOrderForCustomerId(customer.CustomerId);
        if (order == null)
            return false;

        if (order.Status != OrderStatus.Placed
            && order.Status != OrderStatus.Preparing
            && order.Status != OrderStatus.ReadyToServe)
            return false;

        if (!order.HasOutstandingItems)
            return false;

        DeliveryConsumeResult consumed;
        string missing;
        if (!TryConsumeOutstandingDeliveryItems(order, carry, out consumed, out missing))
            return false;

        return CommitDeliveryAfterConsume(customer, order, carry, consumed, showPartialToast: false);
    }

    /// <summary>
    /// Atomic post-consume commit: mark lines, accept customer when completing the order,
    /// then notify LevelDirector. Counters are never incremented unless the hand-off succeeds.
    /// </summary>
    private bool CommitDeliveryAfterConsume(
        CustomerController customer,
        CustomerOrder order,
        PlayerCarryInventory carry,
        DeliveryConsumeResult consumed,
        bool showPartialToast)
    {
        ApplyDeliveryMarks(order, consumed);

        customer.SyncRuntimeRecord();
        OrdersChanged?.Invoke();
        OrderContentsChanged?.Invoke(order);

        // Partial delivery: these items are already handed off; commit counters now.
        if (order.HasOutstandingItems)
        {
            LevelDirector.EnsureExists().NotifyProductsDelivered(
                consumed.Burgers, consumed.Sodas, consumed.Fries);
            if (showPartialToast)
                HudToast.Show("Delivered! Still need " + DescribeOutstanding(order));
            return true;
        }

        // Completing delivery: customer acceptance must succeed before level counters commit.
        if (!customer.NotifyFoodDelivered())
        {
            RefundConsumedDeliveryItems(consumed, carry);
            RollbackDeliveryMarks(order, consumed);
            OrdersChanged?.Invoke();
            OrderContentsChanged?.Invoke(order);
            return false;
        }

        LevelDirector.EnsureExists().NotifyProductsDelivered(
            consumed.Burgers, consumed.Sodas, consumed.Fries);
        return true;
    }

    private static void ApplyDeliveryMarks(CustomerOrder order, DeliveryConsumeResult consumed)
    {
        if (consumed.Burgers > 0)
            order.TryMarkItemDelivered("krabby_patty", consumed.Burgers);
        if (consumed.Fries > 0)
            order.TryMarkItemDelivered("coral_fries", consumed.Fries);
        if (consumed.Sodas > 0)
            order.TryMarkItemDelivered("seafoam_soda", consumed.Sodas);
    }

    private static void RollbackDeliveryMarks(CustomerOrder order, DeliveryConsumeResult consumed)
    {
        if (consumed.Burgers > 0)
            RollbackDeliveredMarks(order, "krabby_patty", consumed.Burgers);
        if (consumed.Fries > 0)
            RollbackDeliveredMarks(order, "coral_fries", consumed.Fries);
        if (consumed.Sodas > 0)
            RollbackDeliveredMarks(order, "seafoam_soda", consumed.Sodas);
    }

    private struct DeliveryConsumeResult
    {
        public int Burgers;
        public int Fries;
        public int Sodas;
        public int Plates;
    }

    private static bool CanConsumeOutstandingDeliveryItems(
        CustomerOrder order,
        PlayerCarryInventory carry,
        out DeliveryConsumeResult plan,
        out string missing,
        IngredientId? onlyItem = null)
    {
        plan = new DeliveryConsumeResult();
        missing = null;
        if (carry == null)
            return false;

        int outstandingBurgers = order.GetOutstandingQuantity("krabby_patty");
        int outstandingFries = order.GetOutstandingQuantity("coral_fries");
        int outstandingSodas = order.GetOutstandingQuantity("seafoam_soda");

        int carryBurgers = carry.GetQuantity(IngredientId.AssembledBurger, IngredientState.Cooked);
        int carryFries = carry.GetQuantity(IngredientId.FrenchFries, IngredientState.Cooked);
        int carrySodas = carry.GetQuantity(IngredientId.Soda, IngredientState.Raw);
        int cleanPlates = carry.GetQuantity(IngredientId.Plate, IngredientState.Raw)
            + carry.GetQuantity(IngredientId.Plate, IngredientState.Washed);

        bool wantBurger = onlyItem == null || onlyItem.Value == IngredientId.AssembledBurger;
        bool wantFries = onlyItem == null || onlyItem.Value == IngredientId.FrenchFries;
        bool wantSoda = onlyItem == null || onlyItem.Value == IngredientId.Soda;

        if (wantBurger)
        {
            plan.Burgers = outstandingBurgers < carryBurgers ? outstandingBurgers : carryBurgers;
            if (plan.Burgers > cleanPlates)
                plan.Burgers = cleanPlates;
            plan.Plates = plan.Burgers;
        }

        if (wantFries)
            plan.Fries = outstandingFries < carryFries ? outstandingFries : carryFries;

        if (wantSoda)
            plan.Sodas = outstandingSodas < carrySodas ? outstandingSodas : carrySodas;

        if (plan.Burgers + plan.Fries + plan.Sodas > 0)
            return true;

        System.Text.StringBuilder missingBuilder = new System.Text.StringBuilder();
        if (wantBurger && outstandingBurgers > 0 && carryBurgers <= 0)
            AppendMissingLabel(missingBuilder, "completed Krabby Patty");
        if (wantBurger && outstandingBurgers > 0 && carryBurgers > 0 && cleanPlates <= 0)
            AppendMissingLabel(missingBuilder, "clean plate");
        if (wantFries && outstandingFries > 0 && carryFries <= 0)
            AppendMissingLabel(missingBuilder, "cooked fries");
        if (wantSoda && outstandingSodas > 0 && carrySodas <= 0)
            AppendMissingLabel(missingBuilder, "soda");
        if (missingBuilder.Length == 0 && order.HasOutstandingItems)
            AppendMissingLabel(missingBuilder, "matching ordered food");

        missing = missingBuilder.Length > 0 ? "Need " + missingBuilder : "Nothing to deliver";
        return false;
    }

    private static bool TryConsumeOutstandingDeliveryItems(
        CustomerOrder order,
        PlayerCarryInventory carry,
        out DeliveryConsumeResult consumed,
        out string missing,
        IngredientId? onlyItem = null)
    {
        consumed = new DeliveryConsumeResult();
        if (!CanConsumeOutstandingDeliveryItems(order, carry, out DeliveryConsumeResult plan, out missing, onlyItem))
            return false;

        if (carry == null)
        {
            missing = "No carry inventory";
            return false;
        }

        // Consume plate only with each successful burger hand-off.
        for (int i = 0; i < plan.Burgers; i++)
        {
            if (!DirtyPlateTracker.TryConsumeCleanPlateFromCarry(carry))
            {
                RefundConsumedDeliveryItems(consumed, carry);
                missing = "Need a clean plate!";
                consumed = new DeliveryConsumeResult();
                return false;
            }

            if (!carry.TryRemove(IngredientId.AssembledBurger, 1, IngredientState.Cooked))
            {
                DirtyPlateTracker.RefundCleanPlateToCarry(carry);
                RefundConsumedDeliveryItems(consumed, carry);
                missing = "Need a completed Krabby Patty!";
                consumed = new DeliveryConsumeResult();
                return false;
            }

            consumed.Burgers++;
            consumed.Plates++;
        }

        for (int i = 0; i < plan.Fries; i++)
        {
            if (!carry.TryRemove(IngredientId.FrenchFries, 1, IngredientState.Cooked))
            {
                RefundConsumedDeliveryItems(consumed, carry);
                missing = "Need cooked fries!";
                consumed = new DeliveryConsumeResult();
                return false;
            }

            consumed.Fries++;
        }

        for (int i = 0; i < plan.Sodas; i++)
        {
            if (!carry.TryRemove(IngredientId.Soda, 1, IngredientState.Raw))
            {
                RefundConsumedDeliveryItems(consumed, carry);
                missing = "Need soda!";
                consumed = new DeliveryConsumeResult();
                return false;
            }

            consumed.Sodas++;
        }

        return consumed.Burgers + consumed.Fries + consumed.Sodas > 0;
    }

    private static void AppendMissingLabel(System.Text.StringBuilder builder, string label)
    {
        if (builder.Length > 0)
            builder.Append(", ");
        builder.Append(label);
    }

    private static void RefundConsumedDeliveryItems(DeliveryConsumeResult consumed)
    {
        RefundConsumedDeliveryItems(consumed, InventoryStock.EnsureExists().Carry);
    }

    private static void RefundConsumedDeliveryItems(DeliveryConsumeResult consumed, PlayerCarryInventory carry)
    {
        if (carry == null)
            return;

        for (int i = 0; i < consumed.Burgers; i++)
            carry.TryAdd(IngredientId.AssembledBurger, 1, IngredientState.Cooked);
        for (int i = 0; i < consumed.Fries; i++)
            carry.TryAdd(IngredientId.FrenchFries, 1, IngredientState.Cooked);
        for (int i = 0; i < consumed.Sodas; i++)
            carry.TryAdd(IngredientId.Soda, 1, IngredientState.Raw);
        for (int i = 0; i < consumed.Plates; i++)
            DirtyPlateTracker.RefundCleanPlateToCarry(carry);
    }

    private static void RollbackDeliveredMarks(CustomerOrder order, string itemId, int amount)
    {
        if (order == null || amount <= 0)
            return;

        for (int i = 0; i < order.Lines.Count; i++)
        {
            OrderLine line = order.Lines[i];
            if (line == null || line.Item == null || line.Item.ItemId != itemId)
                continue;

            int roll = amount < line.DeliveredQuantity ? amount : line.DeliveredQuantity;
            line.SetDeliveredQuantity(line.DeliveredQuantity - roll);
            amount -= roll;
            if (amount <= 0)
                return;
        }
    }

    private static string DescribeOutstanding(CustomerOrder order)
    {
        System.Text.StringBuilder sb = new System.Text.StringBuilder();
        AppendOutstandingLabel(sb, order, "krabby_patty", "Krabby Patty");
        AppendOutstandingLabel(sb, order, "coral_fries", "fries");
        AppendOutstandingLabel(sb, order, "seafoam_soda", "soda");
        return sb.Length > 0 ? sb.ToString() : "more food";
    }

    private static void AppendOutstandingLabel(
        System.Text.StringBuilder sb,
        CustomerOrder order,
        string itemId,
        string label)
    {
        int count = order.GetOutstandingQuantity(itemId);
        if (count <= 0)
            return;
        if (sb.Length > 0)
            sb.Append(", ");
        sb.Append(count);
        sb.Append("× ");
        sb.Append(label);
    }

    private static bool OrderContains(CustomerOrder order, string itemId)
    {
        return order != null && order.GetOutstandingQuantity(itemId) > 0;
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

            OrderLine line = new OrderLine(item, snap.Quantity);
            line.SetDeliveredQuantity(snap.DeliveredQuantity);
            lines.Add(line);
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
        LevelDirector director = LevelDirector.EnsureExists();
        if (director != null && director.CurrentDefinition != null)
            return SanitizeOrderLines(director.TakeNextPlannedOrder());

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

        // Build under global product rules: max 1 burger, soda/fries 1–3 when present.
        FoodItemData burger = menu.GetItemById("krabby_patty");
        FoodItemData soda = menu.GetItemById("seafoam_soda");
        FoodItemData fries = menu.GetItemById("coral_fries");

        bool wantBurger = burger != null && burger.IsUnlocked(CurrentLevel) && UnityEngine.Random.value < 0.55f;
        bool wantSoda = soda != null && soda.IsUnlocked(CurrentLevel) && UnityEngine.Random.value < 0.7f;
        bool wantFries = fries != null && fries.IsUnlocked(CurrentLevel) && UnityEngine.Random.value < 0.55f;

        LevelDefinition def = director != null ? director.CurrentDefinition : null;
        if (def != null)
        {
            if (def.maxBurgersPerCustomer <= 0) wantBurger = false;
            if (def.maxSodasPerCustomer <= 0) wantSoda = false;
            if (def.maxFriesPerCustomer <= 0) wantFries = false;
        }

        if (wantBurger)
            lines.Add(new OrderLine(burger, 1));
        if (wantSoda)
        {
            int maxS = def != null ? Mathf.Clamp(def.maxSodasPerCustomer, 1, 3) : 3;
            int qty = UnityEngine.Random.Range(1, maxS + 1);
            lines.Add(new OrderLine(soda, qty));
        }
        if (wantFries)
        {
            int maxF = def != null ? Mathf.Clamp(def.maxFriesPerCustomer, 1, 3) : 3;
            int qty = UnityEngine.Random.Range(1, maxF + 1);
            lines.Add(new OrderLine(fries, qty));
        }

        if (lines.Count == 0)
        {
            if (soda != null && soda.IsUnlocked(CurrentLevel))
                lines.Add(new OrderLine(soda, 1));
            else if (burger != null && burger.IsUnlocked(CurrentLevel))
                lines.Add(new OrderLine(burger, 1));
            else if (unlockedBuffer.Count > 0)
                lines.Add(new OrderLine(unlockedBuffer[0], 1));
        }

        return SanitizeOrderLines(lines);
    }

    /// <summary>
    /// Enforces global order limits regardless of planner source.
    /// </summary>
    public static List<OrderLine> SanitizeOrderLines(List<OrderLine> lines)
    {
        if (lines == null)
            return new List<OrderLine>();

        for (int i = lines.Count - 1; i >= 0; i--)
        {
            OrderLine line = lines[i];
            if (line == null || line.Item == null || line.Quantity <= 0)
            {
                lines.RemoveAt(i);
                continue;
            }

            string id = line.Item.ItemId ?? string.Empty;
            if (id == "krabby_patty")
            {
                if (line.Quantity > 1)
                    line.SetQuantity(1);
            }
            else if (id == "seafoam_soda" || id == "coral_fries")
            {
                int q = Mathf.Clamp(line.Quantity, 1, 3);
                if (q != line.Quantity)
                    line.SetQuantity(q);
            }
        }

        // Collapse duplicate burger lines into one.
        OrderLine firstBurger = null;
        for (int i = lines.Count - 1; i >= 0; i--)
        {
            if (lines[i].Item == null || lines[i].Item.ItemId != "krabby_patty")
                continue;
            if (firstBurger == null)
            {
                firstBurger = lines[i];
                firstBurger.SetQuantity(1);
            }
            else
                lines.RemoveAt(i);
        }

        return lines;
    }

    public void ClearAllForNewGame()
    {
        activeOrders.Clear();
        orderBeingTaken = null;
        nextOrderNumber = 1;
        OrdersChanged?.Invoke();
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
