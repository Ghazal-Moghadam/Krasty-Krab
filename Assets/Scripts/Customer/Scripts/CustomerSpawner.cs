using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CustomerSpawner : MonoBehaviour
{
    [SerializeField] private GameObject customerPrefab;
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private Transform orderStandPoint;
    [SerializeField] private Transform counterFaceTarget;
    [SerializeField] private Transform kitchenEntrance;
    [SerializeField] private Transform[] seatPoints;
    [SerializeField] private float spawnInterval = 8f;
    [SerializeField] private int maxCustomers = 3;
    [SerializeField] private bool spawnOnStart = true;
    [SerializeField] private Vector2 queueDirection = Vector2.right;
    [SerializeField] private float queueSpacing = 1.1f;
    [SerializeField] private OrderManager orderManager;
    [SerializeField] private bool useLevelProgression = true;

    [Header("Customer Skins")]
    [Tooltip("Configured customer appearances. Spawn picks one at random and keeps it for the whole visit.")]
    [SerializeField] private CustomerSkinDefinition[] customerSkins;

    private readonly HashSet<Transform> occupiedSeats = new HashSet<Transform>();
    private readonly List<GameObject> activeCustomers = new List<GameObject>();
    private readonly List<CustomerController> orderQueue = new List<CustomerController>();
    private readonly List<CustomerController> payQueue = new List<CustomerController>();
    private float spawnTimer;
    private float activeSpawnInterval;
    private int activeMaxCustomers;
    private bool restoredThisLoad;
    private int lastPickedSkinIndex = -1;

    public Transform SpawnPoint => spawnPoint;
    public Transform KitchenEntrance => kitchenEntrance;
    public Transform OrderStandPoint => orderStandPoint;
    public Transform CounterFaceTarget => counterFaceTarget;
    public OrderManager OrderManager => orderManager;
    public Transform[] SeatPoints => seatPoints;
    public IReadOnlyList<CustomerSkinDefinition> CustomerSkins => customerSkins;

    private void Awake()
    {
        CustomerManager.EnsureExists();
        GameSession.EnsureExists();
        if (orderManager == null)
            orderManager = OrderManager.Instance;
    }

    private void OnEnable()
    {
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void Start()
    {
        RefreshLevelSettings();
        spawnTimer = spawnOnStart ? 0f : activeSpawnInterval;
        TryRestoreNow();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != CustomerManager.RestaurantSceneName)
            return;
        TryRestoreNow();
    }

    private void TryRestoreNow()
    {
        if (restoredThisLoad)
            return;
        CustomerManager manager = CustomerManager.EnsureExists();
        RestoreFromManager(manager);
        DirtyTableTracker.EnsureExists().RebuildVisualsInRestaurant();
        restoredThisLoad = true;
    }

    private void OnDestroy()
    {
        // Mark live customers so OnDestroy does not wipe persistent records/orders.
        for (int i = 0; i < activeCustomers.Count; i++)
        {
            if (activeCustomers[i] == null)
                continue;
            CustomerController controller = activeCustomers[i].GetComponent<CustomerController>();
            if (controller != null)
            {
                controller.MarkPreserveOnDestroy();
                CustomerManager.EnsureExists().UpsertFromController(controller);
            }
        }

        CustomerManager manager = CustomerManager.Instance;
        if (manager != null)
        {
            manager.BeginPreserveUnload();
            manager.EndPreserveUnload();
        }
    }

    private void Update()
    {
        CleanupDestroyedCustomers();
        RefreshLevelSettings();

        if (customerPrefab == null || spawnPoint == null)
            return;

        if (seatPoints == null || seatPoints.Length == 0)
            return;

        LevelDirector director = LevelDirector.EnsureExists();
        if (director != null && !director.CanSpawnMoreCustomers())
            return;

        int pendingOrLive = CustomerManager.EnsureExists().CountLiveOrPending();
        if (pendingOrLive >= activeMaxCustomers)
            return;

        if (GetFreeSeatIndex() < 0)
            return;

        spawnTimer -= Time.deltaTime;
        if (spawnTimer > 0f)
            return;

        SpawnCustomer();
        spawnTimer = activeSpawnInterval;
    }

    private void RefreshLevelSettings()
    {
        LevelDirector director = LevelDirector.Instance;
        if (director != null && director.CurrentDefinition != null)
        {
            LevelSpawnSettings settings = director.GetSpawnSettingsOrFallback();
            activeSpawnInterval = settings.spawnInterval;
            activeMaxCustomers = settings.maxCustomers;
            return;
        }

        if (useLevelProgression && GameSession.Instance != null)
        {
            LevelSpawnSettings settings = GameSession.Instance.GetSpawnSettings();
            activeSpawnInterval = settings.spawnInterval;
            activeMaxCustomers = settings.maxCustomers;
        }
        else
        {
            activeSpawnInterval = spawnInterval;
            activeMaxCustomers = maxCustomers;
        }
    }

    private void SpawnCustomer()
    {
        GameObject customer = Instantiate(
            customerPrefab,
            spawnPoint.position,
            Quaternion.identity
        );

        activeCustomers.Add(customer);

        CustomerController controller = customer.GetComponent<CustomerController>();
        if (controller == null)
            controller = customer.AddComponent<CustomerController>();

        // Apply skin before the visit starts so the first rendered frame uses the chosen look.
        ApplyRandomSkin(customer);
        controller.BeginVisit(this, orderStandPoint, counterFaceTarget);
        controller.NotifySkinApplied();
        LevelDirector.EnsureExists().NotifyCustomerSpawned();
    }

    public bool TryGetSkin(string skinId, out CustomerSkinDefinition skin)
    {
        skin = null;
        if (string.IsNullOrEmpty(skinId) || customerSkins == null)
            return false;

        for (int i = 0; i < customerSkins.Length; i++)
        {
            CustomerSkinDefinition candidate = customerSkins[i];
            if (candidate == null || !candidate.IsConfigured)
                continue;
            if (candidate.ResolvedId == skinId)
            {
                skin = candidate;
                return true;
            }
        }

        return false;
    }

    public CustomerSkinDefinition PickRandomSkin()
    {
        if (customerSkins == null || customerSkins.Length == 0)
            return null;

        List<int> valid = new List<int>();
        for (int i = 0; i < customerSkins.Length; i++)
        {
            if (customerSkins[i] != null && customerSkins[i].IsConfigured)
                valid.Add(i);
        }

        if (valid.Count == 0)
            return null;
        if (valid.Count == 1)
        {
            lastPickedSkinIndex = valid[0];
            return customerSkins[valid[0]];
        }

        int pick = Random.Range(0, valid.Count);
        int index = valid[pick];
        if (index == lastPickedSkinIndex)
        {
            // Prefer a different skin than the previous spawn when possible.
            pick = (pick + 1 + Random.Range(0, valid.Count - 1)) % valid.Count;
            index = valid[pick];
        }

        lastPickedSkinIndex = index;
        return customerSkins[index];
    }

    public void ApplyRandomSkin(GameObject customer)
    {
        if (customer == null)
            return;

        CustomerSkinDefinition skin = PickRandomSkin();
        if (skin == null)
            return;

        CustomerSkinApplier applier = customer.GetComponent<CustomerSkinApplier>();
        if (applier == null)
            applier = customer.AddComponent<CustomerSkinApplier>();

        applier.ApplySkin(skin);

        CustomerController controller = customer.GetComponent<CustomerController>();
        if (controller != null)
            controller.NotifySkinApplied();
    }

    public void ApplySkinToCustomer(GameObject customer, string skinId)
    {
        if (customer == null)
            return;

        CustomerSkinApplier applier = customer.GetComponent<CustomerSkinApplier>();
        if (applier == null)
            applier = customer.AddComponent<CustomerSkinApplier>();

        if (!string.IsNullOrEmpty(skinId) && applier.ApplySkinById(this, skinId))
        {
            CustomerController controller = customer.GetComponent<CustomerController>();
            if (controller != null)
            {
                controller.NotifySkinApplied();
                if (controller.IsEating)
                    applier.SetEating(true);
            }
            return;
        }

        // Missing / unknown id — fall back to a fresh random skin.
        ApplyRandomSkin(customer);
    }

    public void RestoreFromManager(CustomerManager manager)
    {
        restoredThisLoad = true;
        if (manager == null || customerPrefab == null)
            return;

        occupiedSeats.Clear();

        IReadOnlyList<CustomerRuntimeRecord> records = manager.Records;
        for (int i = 0; i < records.Count; i++)
        {
            CustomerRuntimeRecord record = records[i];
            if (record == null)
                continue;
            if (record.State == CustomerState.Leaving)
                continue;

            // Skip if a live controller already exists for this id.
            if (manager.GetLiveController(record.CustomerId) != null)
                continue;

            Transform seat = null;
            if (record.SeatIndex >= 0 && seatPoints != null && record.SeatIndex < seatPoints.Length)
                seat = seatPoints[record.SeatIndex];

            if (seat == null && !string.IsNullOrEmpty(record.SeatName) && seatPoints != null)
            {
                for (int s = 0; s < seatPoints.Length; s++)
                {
                    if (seatPoints[s] != null && seatPoints[s].name == record.SeatName && !occupiedSeats.Contains(seatPoints[s]))
                    {
                        seat = seatPoints[s];
                        record.SeatIndex = s;
                        break;
                    }
                }
            }

            if (seat != null)
                occupiedSeats.Add(seat);

            Vector3 spawnPos = seat != null ? seat.position : (Vector3)record.Position;
            GameObject customer = Instantiate(customerPrefab, spawnPos, Quaternion.identity);
            customer.name = string.IsNullOrEmpty(record.DisplayName) ? "Customer " + record.CustomerId : record.DisplayName;
            activeCustomers.Add(customer);

            CustomerController controller = customer.GetComponent<CustomerController>();
            if (controller == null)
                controller = customer.AddComponent<CustomerController>();

            controller.RestoreFromRecord(this, record, seat);
            ApplySkinToCustomer(customer, record.SkinId);
        }
    }

    public Transform TryReserveSeat()
    {
        int index;
        return TryReserveSeat(out index);
    }

    public Transform TryReserveSeat(out int seatIndex)
    {
        seatIndex = GetFreeSeatIndex();
        if (seatIndex < 0)
            return null;

        Transform seat = seatPoints[seatIndex];
        occupiedSeats.Add(seat);
        return seat;
    }

    private int GetFreeSeatIndex()
    {
        if (seatPoints == null)
            return -1;

        CustomerManager manager = CustomerManager.Instance;
        DirtyTableTracker dirtyTables = DirtyTableTracker.EnsureExists();
        for (int i = 0; i < seatPoints.Length; i++)
        {
            Transform seat = seatPoints[i];
            if (seat == null || occupiedSeats.Contains(seat))
                continue;
            if (dirtyTables.IsDirty(i))
                continue;
            if (manager != null && manager.IsSeatIndexReserved(i))
                continue;
            return i;
        }

        return -1;
    }

    private Transform GetFreeSeat()
    {
        int index = GetFreeSeatIndex();
        if (index < 0)
            return null;
        return seatPoints[index];
    }

    public void ReleaseSeat(Transform seat)
    {
        if (seat != null)
            occupiedSeats.Remove(seat);
    }

    public int JoinQueue(CustomerController customer)
    {
        if (!orderQueue.Contains(customer))
            orderQueue.Add(customer);

        return orderQueue.IndexOf(customer);
    }

    public int GetQueueIndex(CustomerController customer)
    {
        return orderQueue.IndexOf(customer);
    }

    public Vector2 GetQueueSlotPosition(int index)
    {
        Vector2 direction = queueDirection.sqrMagnitude > 0.0001f ? queueDirection.normalized : Vector2.right;
        return (Vector2)orderStandPoint.position + direction * queueSpacing * Mathf.Max(0, index);
    }

    public void LeaveQueue(CustomerController customer)
    {
        if (!orderQueue.Remove(customer))
            return;

        NotifyQueueChanged();
    }

    public int JoinPayQueue(CustomerController customer)
    {
        if (customer == null)
            return -1;
        if (!payQueue.Contains(customer))
            payQueue.Add(customer);
        return payQueue.IndexOf(customer);
    }

    public int GetPayQueueIndex(CustomerController customer)
    {
        return payQueue.IndexOf(customer);
    }

    public Vector2 GetPaySlotPosition(int index)
    {
        Transform stand = orderStandPoint != null ? orderStandPoint : spawnPoint;
        Vector2 origin = stand != null ? (Vector2)stand.position : Vector2.zero;
        Vector2 direction = queueDirection.sqrMagnitude > 0.0001f ? queueDirection.normalized : Vector2.right;
        return origin + direction * queueSpacing * Mathf.Max(0, index);
    }

    public void LeavePayQueue(CustomerController customer)
    {
        if (!payQueue.Remove(customer))
            return;

        for (int i = 0; i < payQueue.Count; i++)
        {
            if (payQueue[i] != null)
                payQueue[i].OnQueueChanged();
        }
    }

    private void NotifyQueueChanged()
    {
        for (int i = 0; i < orderQueue.Count; i++)
        {
            if (orderQueue[i] != null)
                orderQueue[i].OnQueueChanged();
        }
    }

    private void CleanupDestroyedCustomers()
    {
        for (int i = activeCustomers.Count - 1; i >= 0; i--)
        {
            if (activeCustomers[i] == null)
                activeCustomers.RemoveAt(i);
        }

        if (orderQueue.RemoveAll(customer => customer == null) > 0)
            NotifyQueueChanged();
    }
}
