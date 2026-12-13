using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Authoritative persistent store for restaurant customers and their order/patience data.
/// Restaurant visuals are rebuilt from these records after scene loads.
/// </summary>
public class CustomerManager : MonoBehaviour
{
    public static CustomerManager Instance { get; private set; }

    public const string RestaurantSceneName = "Restaurant";

    private readonly List<CustomerRuntimeRecord> records = new List<CustomerRuntimeRecord>();
    private readonly Dictionary<int, CustomerController> liveControllers = new Dictionary<int, CustomerController>();
    private int nextCustomerId = 1;
    private bool preservingForSceneUnload;
    private bool restoreScheduled;

    public event Action RecordsChanged;

    public IReadOnlyList<CustomerRuntimeRecord> Records => records;
    public bool IsPreservingForSceneUnload => preservingForSceneUnload;

    public static CustomerManager EnsureExists()
    {
        if (Instance != null)
            return Instance;

        CustomerManager existing = FindFirstObjectByType<CustomerManager>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("CustomerManager");
        return go.AddComponent<CustomerManager>();
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += HandleSceneLoaded;
        SceneManager.sceneUnloaded += HandleSceneUnloaded;
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            SceneManager.sceneLoaded -= HandleSceneLoaded;
            SceneManager.sceneUnloaded -= HandleSceneUnloaded;
            Instance = null;
        }
    }

    public int AllocateCustomerId()
    {
        int id = nextCustomerId;
        nextCustomerId++;
        return id;
    }

    public CustomerRuntimeRecord CreateRecord(int customerId, string displayName)
    {
        CustomerRuntimeRecord record = new CustomerRuntimeRecord
        {
            CustomerId = customerId,
            DisplayName = displayName,
            State = CustomerState.Entering,
            SeatIndex = -1
        };
        records.Add(record);
        NotifyChanged();
        return record;
    }

    public CustomerRuntimeRecord GetRecord(int customerId)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].CustomerId == customerId)
                return records[i];
        }

        return null;
    }

    public void BindController(CustomerController controller)
    {
        if (controller == null)
            return;
        liveControllers[controller.CustomerId] = controller;
    }

    public void UnbindController(CustomerController controller)
    {
        if (controller == null)
            return;

        if (liveControllers.TryGetValue(controller.CustomerId, out CustomerController current)
            && current == controller)
        {
            liveControllers.Remove(controller.CustomerId);
        }
    }

    public CustomerController GetLiveController(int customerId)
    {
        CustomerController controller;
        if (liveControllers.TryGetValue(customerId, out controller))
            return controller;
        return null;
    }

    public void UpsertFromController(CustomerController controller)
    {
        if (controller == null)
            return;

        CustomerRuntimeRecord record = GetRecord(controller.CustomerId);
        if (record == null)
            return;

        record.State = controller.State;
        // Never wipe a persisted skin with an empty value (restore syncs before skin re-apply).
        string skinId = controller.SkinId;
        if (!string.IsNullOrWhiteSpace(skinId))
            record.SkinId = skinId;
        record.Position = controller.transform.position;
        record.IsSitting = controller.GetComponent<CustomerMovement>() != null
            && controller.GetComponent<CustomerMovement>().IsSitting;
        record.SeatIndex = controller.SeatIndex;
        record.SeatName = controller.ReservedSeat != null ? controller.ReservedSeat.name : record.SeatName;
        record.TableLabel = controller.TableLabel;
        record.HasRegisteredOrder = controller.HasRegisteredOrder;
        record.HasReceivedFood = controller.HasReceivedFood;
        record.HasPaid = controller.HasPaid;
        record.DirtySeatIndex = controller.DirtySeatIndex;
        record.MaxPatienceSeconds = controller.MaxPatience;
        record.PatienceDeadlineGameplay = controller.PatienceDeadlineGameplay;
        record.MaxRegistrationPatienceSeconds = controller.MaxRegistrationPatience;
        record.RegistrationPatienceDeadlineGameplay = controller.RegistrationPatienceDeadlineGameplay;

        CustomerOrder order = controller.Order;
        if (order != null)
        {
            record.OrderNumber = order.OrderNumber;
            record.OrderStatus = order.Status;
            record.OrderLines.Clear();
            for (int i = 0; i < order.Lines.Count; i++)
            {
                OrderLine line = order.Lines[i];
                if (line == null || line.Item == null)
                    continue;
                record.OrderLines.Add(new OrderLineSnapshot
                {
                    ItemId = line.Item.ItemId,
                    Quantity = line.Quantity,
                    DeliveredQuantity = line.DeliveredQuantity
                });
            }
        }

        NotifyChanged();
    }

    public void RemoveCustomer(int customerId)
    {
        for (int i = records.Count - 1; i >= 0; i--)
        {
            if (records[i].CustomerId == customerId)
                records.RemoveAt(i);
        }

        liveControllers.Remove(customerId);
        NotifyChanged();
    }

    public int CountLiveOrPending()
    {
        return records.Count;
    }

    public void ClearAllForNewGame()
    {
        List<CustomerController> live = new List<CustomerController>(liveControllers.Values);
        for (int i = 0; i < live.Count; i++)
        {
            if (live[i] != null)
                Destroy(live[i].gameObject);
        }

        liveControllers.Clear();
        records.Clear();
        nextCustomerId = 1;
        NotifyChanged();
    }

    public bool IsSeatIndexReserved(int seatIndex)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].SeatIndex == seatIndex
                && records[i].State != CustomerState.Leaving)
                return true;
        }

        return false;
    }

    public List<CustomerRuntimeRecord> GetWaitingForRegistration()
    {
        List<CustomerRuntimeRecord> list = new List<CustomerRuntimeRecord>();
        for (int i = 0; i < records.Count; i++)
        {
            CustomerRuntimeRecord r = records[i];
            if (r.State == CustomerState.WaitingForOrderRegistration && !r.HasRegisteredOrder)
                list.Add(r);
        }

        return list;
    }

    public List<CustomerRuntimeRecord> GetActiveWaitingOrders()
    {
        List<CustomerRuntimeRecord> list = new List<CustomerRuntimeRecord>();
        for (int i = 0; i < records.Count; i++)
        {
            CustomerRuntimeRecord r = records[i];
            if (!r.HasRegisteredOrder)
                continue;
            if (r.State == CustomerState.WaitingForFood
                || r.State == CustomerState.PlacingOrder
                || r.OrderStatus == OrderStatus.Placed
                || r.OrderStatus == OrderStatus.Preparing
                || r.OrderStatus == OrderStatus.ReadyToServe)
            {
                if (r.State != CustomerState.Leaving
                    && r.State != CustomerState.Dissatisfied
                    && r.State != CustomerState.ReceivingFood
                    && r.State != CustomerState.Eating
                    && r.State != CustomerState.WalkingToCashier
                    && r.State != CustomerState.WaitingAtCashier
                    && r.State != CustomerState.Paying)
                    list.Add(r);
            }
        }

        return list;
    }

    public float GetPatienceRemaining(CustomerRuntimeRecord record)
    {
        if (record == null || record.PatienceDeadlineGameplay < 0f)
            return record != null ? record.MaxPatienceSeconds : 0f;

        GameSession session = GameSession.EnsureExists();
        return Mathf.Max(0f, record.PatienceDeadlineGameplay - session.GameplayTime);
    }

    public float GetPatienceNormalized(CustomerRuntimeRecord record)
    {
        if (record == null || record.MaxPatienceSeconds <= 0f)
            return 0f;
        return Mathf.Clamp01(GetPatienceRemaining(record) / record.MaxPatienceSeconds);
    }

    public float GetRegistrationPatienceRemaining(CustomerRuntimeRecord record)
    {
        if (record == null || record.RegistrationPatienceDeadlineGameplay < 0f)
            return record != null ? record.MaxRegistrationPatienceSeconds : 0f;

        GameSession session = GameSession.EnsureExists();
        return Mathf.Max(0f, record.RegistrationPatienceDeadlineGameplay - session.GameplayTime);
    }

    public float GetRegistrationPatienceNormalized(CustomerRuntimeRecord record)
    {
        if (record == null || record.MaxRegistrationPatienceSeconds <= 0f)
            return 0f;
        return Mathf.Clamp01(GetRegistrationPatienceRemaining(record) / record.MaxRegistrationPatienceSeconds);
    }

    private void HandleSceneUnloaded(Scene scene)
    {
        if (scene.name != RestaurantSceneName)
            return;

        preservingForSceneUnload = true;
        liveControllers.Clear();
        preservingForSceneUnload = false;
        NotifyChanged();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != RestaurantSceneName)
            return;

        if (restoreScheduled)
            return;

        restoreScheduled = true;
        StartCoroutine(RestoreCustomersNextFrame());
    }

    private System.Collections.IEnumerator RestoreCustomersNextFrame()
    {
        // Wait a couple frames so the Restaurant spawner / seats finish Awake/Start.
        yield return null;
        yield return null;

        int attempts = 0;
        while (attempts < 10)
        {
            attempts++;
            CustomerSpawner spawner = FindFirstObjectByType<CustomerSpawner>();
            if (spawner != null)
            {
                spawner.RestoreFromManager(this);
                restoreScheduled = false;
                NotifyChanged();
                yield break;
            }

            yield return null;
        }

        restoreScheduled = false;
        Debug.LogWarning("CustomerManager could not find CustomerSpawner to restore customers.");
    }

    public void NotifyChanged()
    {
        RecordsChanged?.Invoke();
    }

    public void BeginPreserveUnload()
    {
        preservingForSceneUnload = true;
    }

    public void EndPreserveUnload()
    {
        preservingForSceneUnload = false;
    }
}
