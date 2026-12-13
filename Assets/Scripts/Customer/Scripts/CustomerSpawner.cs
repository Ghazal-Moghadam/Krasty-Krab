using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public class CustomerSpawner : MonoBehaviour
{
    /// <summary>
    /// Hard restaurant capacity: maximum simultaneous customers inside the restaurant.
    /// Level concurrent caps may be lower, never higher than this.
    /// </summary>
    public const int GlobalMaxSimultaneousCustomers = 6;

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
    private bool patrickUsedThisLevel;
    private bool mrKrabUsedThisLevel;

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
        if (pendingOrLive >= GetEffectiveConcurrentCap())
            return;

        if (GetFreeSeatIndex() < 0)
            return;

        spawnTimer -= Time.deltaTime;
        if (spawnTimer > 0f)
            return;

        SpawnCustomer();
        spawnTimer = activeSpawnInterval;
    }

    /// <summary>
    /// Effective simultaneous customer cap: min(level concurrent, seat count, global 12).
    /// </summary>
    public int GetEffectiveConcurrentCap()
    {
        int seatCap = seatPoints != null ? seatPoints.Length : 0;
        int levelCap = Mathf.Max(0, activeMaxCustomers);
        int cap = Mathf.Min(levelCap, GlobalMaxSimultaneousCustomers);
        if (seatCap > 0)
            cap = Mathf.Min(cap, seatCap);
        return Mathf.Max(0, cap);
    }

    public int ConfiguredSeatCount => seatPoints != null ? seatPoints.Length : 0;

    private void RefreshLevelSettings()
    {
        LevelDirector director = LevelDirector.EnsureExists();
        if (director != null && director.CurrentDefinition != null)
        {
            LevelSpawnSettings settings = director.GetSpawnSettingsOrFallback();
            activeSpawnInterval = settings.spawnInterval;
            activeMaxCustomers = ClampConcurrentCap(settings.maxCustomers);
            return;
        }

        GameSession session = GameSession.Instance;
        if (useLevelProgression && session != null)
        {
            LevelSpawnSettings settings = session.GetSpawnSettings();
            activeSpawnInterval = settings.spawnInterval;
            activeMaxCustomers = ClampConcurrentCap(settings.maxCustomers);
        }
        else
        {
            activeSpawnInterval = spawnInterval;
            activeMaxCustomers = ClampConcurrentCap(maxCustomers);
        }
    }

    private static int ClampConcurrentCap(int requested)
    {
        return Mathf.Clamp(requested, 0, GlobalMaxSimultaneousCustomers);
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

    /// <summary>
    /// Clears special-customer once-per-level allowances for a new campaign level.
    /// Safe to call when no spawner exists; does not create objects.
    /// </summary>
    public void ResetSkinSelectionForNewLevel()
    {
        patrickUsedThisLevel = false;
        mrKrabUsedThisLevel = false;
    }

    /// <summary>
    /// Uniform random among regular customer skins only (Patrick / Mr. Krab excluded).
    /// Same regular skin may repeat; no anti-repeat / alternating bias.
    /// Weighted duplicates in <see cref="customerSkins"/> are intentional.
    /// </summary>
    public CustomerSkinDefinition PickRandomSkin()
    {
        if (customerSkins == null || customerSkins.Length == 0)
            return null;

        List<int> valid = new List<int>();
        for (int i = 0; i < customerSkins.Length; i++)
        {
            CustomerSkinDefinition candidate = customerSkins[i];
            if (candidate == null || !candidate.IsConfigured)
                continue;
            if (IsExcludedNamedCharacter(candidate))
                continue;
            if (IsSpecialCustomerSkin(candidate))
                continue;
            valid.Add(i);
        }

        if (valid.Count == 0)
            return null;
        if (valid.Count == 1)
            return customerSkins[valid[0]];

        int pick = Random.Range(0, valid.Count);
        return customerSkins[valid[pick]];
    }

    /// <summary>
    /// Mr. Krab appears once on every third campaign level (3, 6, 9, …).
    /// Patrick remains a probabilistic once-per-level special on every level.
    /// </summary>
    private CustomerSkinDefinition TryPickSpecialCustomerSkin()
    {
        // Guaranteed single appearance on eligible campaign levels only.
        if (!mrKrabUsedThisLevel && IsMrKrabEligibleCampaignLevel())
        {
            CustomerSkinDefinition mrKrab = FindMrKrabSkin();
            if (mrKrab != null)
                return mrKrab;
        }

        if (patrickUsedThisLevel)
            return null;

        CustomerSkinDefinition patrick = FindSpecialSkinByToken("patrick");
        if (patrick == null || !patrick.IsConfigured)
            return null;

        int regularCount = CountRegularSkins();
        int slots = Mathf.Max(1, regularCount) + 1;
        int roll = Random.Range(0, slots);
        if (roll >= 1)
            return null;

        return patrick;
    }

    /// <summary>
    /// Campaign level index (not scene-load count). Levels 3, 6, 9, …
    /// Prefers LevelDirector's active definition, then GameSession.CurrentLevel.
    /// </summary>
    public static bool IsMrKrabEligibleCampaignLevel()
    {
        return IsMrKrabEligibleCampaignLevel(ResolveCampaignLevelNumber());
    }

    public static bool IsMrKrabEligibleCampaignLevel(int campaignLevel)
    {
        return campaignLevel > 0 && campaignLevel % 3 == 0;
    }

    private static int ResolveCampaignLevelNumber()
    {
        // Campaign index lives on GameSession (BeginLevel / SetLevel). Prefer it over any
        // leftover LevelDirector definition so eligibility tracks the active campaign level.
        GameSession session = GameSession.Instance != null
            ? GameSession.Instance
            : GameSession.EnsureExists();
        if (session != null)
            return Mathf.Max(1, session.CurrentLevel);

        LevelDirector director = LevelDirector.Instance;
        if (director == null)
            director = FindFirstObjectByType<LevelDirector>();
        if (director != null && director.CurrentDefinition != null)
            return Mathf.Max(1, director.CurrentDefinition.levelNumber);

        return 1;
    }

    private CustomerSkinDefinition FindMrKrabSkin()
    {
        CustomerSkinDefinition mrKrab = FindSpecialSkinByToken("mr_krab");
        if (mrKrab == null)
            mrKrab = FindSpecialSkinByToken("mrkrab");
        if (mrKrab != null && mrKrab.IsConfigured)
            return mrKrab;
        return null;
    }

    private int CountRegularSkins()
    {
        if (customerSkins == null)
            return 0;

        int count = 0;
        for (int i = 0; i < customerSkins.Length; i++)
        {
            CustomerSkinDefinition candidate = customerSkins[i];
            if (candidate == null || !candidate.IsConfigured)
                continue;
            if (IsExcludedNamedCharacter(candidate) || IsSpecialCustomerSkin(candidate))
                continue;
            count++;
        }

        return count;
    }

    private CustomerSkinDefinition FindSpecialSkinByToken(string token)
    {
        if (customerSkins == null || string.IsNullOrEmpty(token))
            return null;

        for (int i = 0; i < customerSkins.Length; i++)
        {
            CustomerSkinDefinition candidate = customerSkins[i];
            if (candidate != null && candidate.IsConfigured && MatchesSkinToken(candidate, token))
                return candidate;
        }

        return null;
    }

    private void MarkSpecialSkinUsed(CustomerSkinDefinition skin)
    {
        if (skin == null)
            return;
        if (IsPatrickSkin(skin))
            patrickUsedThisLevel = true;
        if (IsMrKrabSkin(skin))
            mrKrabUsedThisLevel = true;
    }

    public void ApplyRandomSkin(GameObject customer)
    {
        if (customer == null)
            return;

        CustomerSkinDefinition skin = TryPickSpecialCustomerSkin();
        if (skin == null)
            skin = PickRandomSkin();
        if (skin == null)
            return;

        CustomerSkinApplier applier = customer.GetComponent<CustomerSkinApplier>();
        if (applier == null)
            applier = customer.AddComponent<CustomerSkinApplier>();

        if (!applier.ApplySkin(skin))
            return;

        MarkSpecialSkinUsed(skin);
        MaybeAnnounceMrKrabArrival(skin);

        CustomerController controller = customer.GetComponent<CustomerController>();
        if (controller != null)
            controller.NotifySkinApplied();
    }

    /// <summary>
    /// Fresh spawn only (not Kitchen↔Restaurant restore). Shows once per Mr. Krab arrival.
    /// </summary>
    private static void MaybeAnnounceMrKrabArrival(CustomerSkinDefinition skin)
    {
        if (!IsMrKrabSkin(skin))
            return;

        // Exact player-facing copy — do not translate or rewrite.
        HudToast.Show("Mr. Krab doesn't pay. It's his restaurant!", 3.5f);
    }

    public void ApplySkinToCustomer(GameObject customer, string skinId)
    {
        if (customer == null)
            return;

        CustomerSkinApplier applier = customer.GetComponent<CustomerSkinApplier>();
        if (applier == null)
            applier = customer.AddComponent<CustomerSkinApplier>();

        if (!string.IsNullOrEmpty(skinId))
        {
            if (applier.ApplySkinById(this, skinId))
            {
                // Restore path: keep special skin, but consume once-per-level allowance.
                if (TryGetSkin(skinId, out CustomerSkinDefinition restored))
                    MarkSpecialSkinUsed(restored);

                CustomerController controller = customer.GetComponent<CustomerController>();
                if (controller != null)
                {
                    controller.NotifySkinApplied();
                    if (controller.IsEating)
                        applier.SetEating(true);
                }
                return;
            }

            // Known assignment failed to resolve — do not reroll; keep identity stable across scenes.
            Debug.LogWarning(
                "CustomerSpawner: could not restore skin '" + skinId + "' on " + customer.name
                + "; leaving assignment unchanged rather than rolling a new skin.");
            CustomerController failedController = customer.GetComponent<CustomerController>();
            if (failedController != null)
                failedController.NotifySkinApplied();
            return;
        }

        // No persisted id (new customer) — pick a fresh random skin.
        ApplyRandomSkin(customer);
    }

    private static bool IsExcludedNamedCharacter(CustomerSkinDefinition skin)
    {
        if (skin == null)
            return true;

        return MatchesSkinToken(skin, "spongebob")
            || MatchesSkinToken(skin, "squidward");
    }

    private static bool IsSpecialCustomerSkin(CustomerSkinDefinition skin)
    {
        return IsPatrickSkin(skin) || IsMrKrabSkin(skin);
    }

    private static bool IsPatrickSkin(CustomerSkinDefinition skin)
    {
        return MatchesSkinToken(skin, "patrick");
    }

    private static bool IsMrKrabSkin(CustomerSkinDefinition skin)
    {
        return MatchesSkinToken(skin, "mr_krab")
            || MatchesSkinToken(skin, "mrkrab")
            || MatchesSkinToken(skin, "mr. krab")
            || MatchesSkinToken(skin, "mr krab");
    }

    /// <summary>Public wrapper for payment / owner checks outside the spawner.</summary>
    public static bool IsMrKrabSkinPublic(CustomerSkinDefinition skin)
    {
        return IsMrKrabSkin(skin);
    }

    private static bool MatchesSkinToken(CustomerSkinDefinition skin, string token)
    {
        if (skin == null || string.IsNullOrEmpty(token))
            return false;

        return SkinFieldEquals(skin.skinId, token)
            || SkinFieldEquals(skin.skinName, token)
            || SkinFieldEquals(skin.ResolvedId, token);
    }

    private static bool SkinFieldEquals(string value, string token)
    {
        return !string.IsNullOrEmpty(value)
            && string.Equals(value.Trim(), token, System.StringComparison.OrdinalIgnoreCase);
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

            // Capture before RestoreFromRecord: SyncRecord can run while ActiveSkinId is still empty.
            string preservedSkinId = record.SkinId;
            controller.RestoreFromRecord(this, record, seat);
            ApplySkinToCustomer(customer, preservedSkinId);
        }
    }

    public Transform TryReserveSeat()
    {
        int index;
        return TryReserveSeat(out index);
    }

    public Transform TryReserveSeat(out int seatIndex)
    {
        seatIndex = -1;
        // Hard restaurant occupancy: never seat more than GlobalMax simultaneous customers.
        if (CountOccupiedOrReservedSeats() >= GlobalMaxSimultaneousCustomers)
            return null;

        seatIndex = GetFreeSeatIndex();
        if (seatIndex < 0)
            return null;

        Transform seat = seatPoints[seatIndex];
        occupiedSeats.Add(seat);
        return seat;
    }

    private int CountOccupiedOrReservedSeats()
    {
        int count = occupiedSeats.Count;
        CustomerManager manager = CustomerManager.Instance;
        if (manager == null || seatPoints == null)
            return count;

        // Include manager-reserved seats not yet mirrored into occupiedSeats.
        for (int i = 0; i < seatPoints.Length; i++)
        {
            if (seatPoints[i] == null)
                continue;
            if (occupiedSeats.Contains(seatPoints[i]))
                continue;
            if (manager.IsSeatIndexReserved(i))
                count++;
        }

        return count;
    }

    private int GetFreeSeatIndex()
    {
        if (seatPoints == null)
            return -1;

        if (CountOccupiedOrReservedSeats() >= GlobalMaxSimultaneousCustomers)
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

    /// <summary>
    /// Clears every seat reservation. Call on Retry / Main Menu so force-destroyed
    /// customers (which suppress OnDestroy seat release for scene transitions) do not leave stale locks.
    /// </summary>
    public void ClearAllSeatReservations()
    {
        occupiedSeats.Clear();
    }

    /// <summary>
    /// Full local reset for Retry: destroy leftover customer objects, clear queues/seats,
    /// and reset special-skin once-per-level flags so the restarted level can spawn cleanly.
    /// </summary>
    public void ResetRuntimeForLevelRestart()
    {
        for (int i = 0; i < activeCustomers.Count; i++)
        {
            if (activeCustomers[i] != null)
                Destroy(activeCustomers[i]);
        }

        activeCustomers.Clear();
        orderQueue.Clear();
        payQueue.Clear();
        occupiedSeats.Clear();
        patrickUsedThisLevel = false;
        mrKrabUsedThisLevel = false;
        spawnTimer = 0f;
        restoredThisLoad = true;
    }

    public int OccupiedSeatCount => occupiedSeats.Count;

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
