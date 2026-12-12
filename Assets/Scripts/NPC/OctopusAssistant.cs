using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Level 2+ Squidward assistant. Uses the same storage/cook/order/delivery rules as the player
/// with an exclusive carry inventory and claim locks so actions are never duplicated.
/// </summary>
public class OctopusAssistant : MonoBehaviour
{
    public static OctopusAssistant Instance { get; private set; }

    public enum AssistantState
    {
        Inactive,
        Idle,
        RegisteringOrder,
        CollectingIngredient,
        CarryingToStation,
        PlacingOnStation,
        CollectingOutput,
        CollectingBurntOutput,
        DisposingBurnt,
        Assembling,
        Delivering,
        ReturningToCashier,
        AssistingPayment
    }

    private const string StationKeySinkWash = "sink_wash";
    private const string StationKeyChop = "worktop_potato_chop";
    private const string StationKeyCookStove = "cookstove_burger";
    private const string StationKeyFryer = "fryer_fries";
    private const string OrderItemKrabbyPatty = "krabby_patty";
    private const string OrderItemCoralFries = "coral_fries";
    private const string OrderItemSeafoamSoda = "seafoam_soda";

    [Header("Presence")]
    [SerializeField] private bool spawnEnabled = true;
    [SerializeField] private Vector3 restaurantIdlePosition = new Vector3(-8.5f, 0.05f, 0f);
    [SerializeField] private Vector3 cashierAssistPosition = new Vector3(-10.4f, 0.05f, 0f);
    [SerializeField] private Vector3 kitchenIdlePosition = new Vector3(-2f, -1f, 0f);

    [Header("Movement")]
    [SerializeField, Min(0.2f)] private float moveSpeed = 2.2f;
    [SerializeField, Min(0.01f)] private float arriveDistance = 0.12f;
    [SerializeField, Min(0.2f)] private float interactDistance = 1.1f;

    [Header("Task Priorities")]
    [Tooltip("Higher values are preferred when choosing the next task.")]
    [SerializeField] private int cashierPriority = 100;
    [SerializeField] private int registerPriority = 80;
    [SerializeField] private int deliverPriority = 70;
    [SerializeField] private int collectOutputPriority = 60;
    [SerializeField] private int burntRecoveryPriority = 58;
    [SerializeField] private int assembleBurgerPriority = 55;
    [SerializeField] private int placePattyPriority = 50;
    [SerializeField] private int placeFryerPriority = 50;
    [SerializeField] private int prepProcessPriority = 48;
    [SerializeField] private int sodaCollectPriority = 45;
    [SerializeField] private int collectBurgerIngredientPriority = 42;
    [SerializeField] private int collectPattyPriority = 40;

    [Header("Visuals")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private Animator animator;
    [SerializeField] private Sprite idleSprite;
    [SerializeField] private Sprite walkSprite;
    [SerializeField] private Sprite workSprite;

    [Header("Behavior")]
    [SerializeField, Min(0.2f)] private float thinkInterval = 0.55f;
    [SerializeField, Min(0.2f)] private float registerDuration = 1.1f;
    [SerializeField, Min(0.2f)] private float deliverDuration = 0.85f;
    [SerializeField, Min(0.15f)] private float stationActionDuration = 0.45f;
    [SerializeField, Min(1)] private int assistantCarryCapacity = 10;
    [SerializeField, Min(2f)] private float taskStuckTimeout = 12f;
    [SerializeField, Min(1f)] private float sceneChangeCooldown = 4f;

    private PlayerCarryInventory assistantCarry;
    private AssistantState state = AssistantState.Inactive;
    private float thinkTimer;
    private float actionTimer;
    private float stateEnteredAt;
    private float nextSceneChangeAllowed;
    private Vector3 moveTarget;
    private bool hasMoveTarget;
    private CustomerController claimedCustomer;
    private string claimedStationKey;
    private int claimedCustomerId = -1;
    private IngredientId pendingIngredient = IngredientId.BurgerPatty;
    private ProcessStation.Recipe pendingRecipe;
    private bool hasPendingRecipe;
    private bool enabledForLevel;
    private string debugLastAction = "none";
    private int debugActionCount;

    public AssistantState State => state;
    public bool IsActive => enabledForLevel && state != AssistantState.Inactive;
    public int ClaimedCustomerId => claimedCustomerId;
    public string ClaimedStationKey => claimedStationKey;
    public PlayerCarryInventory Carry => assistantCarry;
    public string DebugLastAction => debugLastAction;
    public int DebugActionCount => debugActionCount;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureCarry();
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        ApplyIdleVisual();
        gameObject.SetActive(false);
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (Instance == this)
            Instance = null;
        ReleaseClaims();
    }

    public static void SyncForLevel(LevelDefinition definition)
    {
        bool enable = definition != null && definition.enableAssistant;
        OctopusAssistant assistant = EnsureExists();
        if (!enable)
        {
            assistant.Deactivate();
            return;
        }

        assistant.Activate();
    }

    public static OctopusAssistant EnsureExists()
    {
        if (Instance != null)
            return Instance;

        OctopusAssistant existing = FindFirstObjectByType<OctopusAssistant>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("OctopusAssistant");
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        sr.sortingLayerName = "Characters";
        sr.sortingOrder = 40;
        return go.AddComponent<OctopusAssistant>();
    }

    public void Activate()
    {
        EnsureCarry();
        if (assistantCarry != null)
            assistantCarry.SetFixedCapacityOverride(assistantCarryCapacity);
        enabledForLevel = spawnEnabled;
        gameObject.SetActive(true);
        EnterState(AssistantState.Idle);
        ReleaseClaims();
        SnapToCurrentSceneIdle();
        ApplyIdleVisual();
        NoteAction("Activated");
    }

    public void Deactivate()
    {
        enabledForLevel = false;
        ReleaseClaims();
        if (assistantCarry != null)
            assistantCarry.Clear();
        state = AssistantState.Inactive;
        gameObject.SetActive(false);
    }

    public bool IsClaimingCustomer(int customerId)
    {
        return claimedCustomerId >= 0 && claimedCustomerId == customerId;
    }

    public bool IsClaimingStation(string stationKey)
    {
        return !string.IsNullOrEmpty(claimedStationKey)
            && claimedStationKey == stationKey;
    }

    private void Update()
    {
        if (!enabledForLevel || state == AssistantState.Inactive)
            return;

        if (GamePauseController.EnsureExists().IsPaused)
            return;

        float dt = Time.deltaTime;
        if (dt <= 0f)
            return;

        // Payment always outranks movement and prep.
        if (ShouldReturnToCashier()
            && state != AssistantState.AssistingPayment
            && state != AssistantState.ReturningToCashier)
        {
            BeginReturnToCashier();
            return;
        }

        if (state != AssistantState.Idle
            && state != AssistantState.AssistingPayment
            && state != AssistantState.ReturningToCashier
            && Time.time - stateEnteredAt > taskStuckTimeout)
        {
            NoteAction("StuckTimeout:" + state);
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
        {
            TickMove(dt);
            return;
        }

        switch (state)
        {
            case AssistantState.Idle:
                thinkTimer -= dt;
                if (thinkTimer <= 0f)
                {
                    thinkTimer = thinkInterval;
                    ChooseNextTask();
                }
                break;
            case AssistantState.RegisteringOrder:
                TickRegister(dt);
                break;
            case AssistantState.Delivering:
                TickDeliver(dt);
                break;
            case AssistantState.CollectingIngredient:
                TickCollectIngredient(dt);
                break;
            case AssistantState.CarryingToStation:
            case AssistantState.PlacingOnStation:
                TickPlaceOnStation(dt);
                break;
            case AssistantState.CollectingOutput:
                TickCollectOutput(dt);
                break;
            case AssistantState.CollectingBurntOutput:
                TickCollectBurntOutput(dt);
                break;
            case AssistantState.DisposingBurnt:
                TickDisposeBurnt(dt);
                break;
            case AssistantState.Assembling:
                TickAssemble(dt);
                break;
            case AssistantState.ReturningToCashier:
            case AssistantState.AssistingPayment:
                TickCashierAssist(dt);
                break;
        }
    }

    private void ChooseNextTask()
    {
        // Cashier urgency is handled before ChooseNextTask. Pick highest-priority available task.
        int bestPriority = int.MinValue;
        int bestTask = -1;

        if (CanBeginRegister() && registerPriority > bestPriority)
        {
            bestPriority = registerPriority;
            bestTask = 0;
        }
        if (CanBeginDeliver() && deliverPriority > bestPriority)
        {
            bestPriority = deliverPriority;
            bestTask = 1;
        }
        if (CanBeginCollectOutput() && collectOutputPriority > bestPriority)
        {
            bestPriority = collectOutputPriority;
            bestTask = 2;
        }
        if (CanBeginCollectBurntFryerOutput() && burntRecoveryPriority > bestPriority)
        {
            bestPriority = burntRecoveryPriority;
            bestTask = 10;
        }
        if (CanBeginDisposeBurntFries() && burntRecoveryPriority > bestPriority)
        {
            bestPriority = burntRecoveryPriority;
            bestTask = 11;
        }
        if (CanBeginAssembleBurger() && assembleBurgerPriority > bestPriority)
        {
            bestPriority = assembleBurgerPriority;
            bestTask = 6;
        }
        if (CanBeginPlacePatty() && placePattyPriority > bestPriority)
        {
            bestPriority = placePattyPriority;
            bestTask = 3;
        }
        if (CanBeginPlaceOnFryer() && placeFryerPriority > bestPriority)
        {
            bestPriority = placeFryerPriority;
            bestTask = 9;
        }
        if (CanBeginPrepProcess() && prepProcessPriority > bestPriority)
        {
            bestPriority = prepProcessPriority;
            bestTask = 7;
        }
        if (CanBeginCollectSoda() && sodaCollectPriority > bestPriority)
        {
            bestPriority = sodaCollectPriority;
            bestTask = 5;
        }
        if (CanBeginCollectBurgerIngredient() && collectBurgerIngredientPriority > bestPriority)
        {
            bestPriority = collectBurgerIngredientPriority;
            bestTask = 4;
        }
        if (CanBeginCollectPotato() && collectBurgerIngredientPriority > bestPriority)
        {
            bestPriority = collectBurgerIngredientPriority;
            bestTask = 8;
        }

        if (bestTask < 0)
        {
            if (IsKitchen() && NeedsRestaurantReturn() && !HasPendingKitchenWork())
                TryRequestSceneChange("Restaurant", "FromKitchen", "GotoRestaurant");
            else if (IsRestaurant() && NeedsKitchenWork() && !ShouldReturnToCashier())
                TryRequestSceneChange("Kitchen", "FromRestaurant", "GotoKitchen");
            return;
        }

        if (bestTask == 0) TryBeginRegister();
        else if (bestTask == 1) TryBeginDeliver();
        else if (bestTask == 2) TryBeginCollectOutput();
        else if (bestTask == 3) TryBeginPlacePatty();
        else if (bestTask == 4) TryBeginCollectBurgerIngredient();
        else if (bestTask == 5) TryBeginCollectSoda();
        else if (bestTask == 6) TryBeginAssembleBurger();
        else if (bestTask == 7) TryBeginPrepProcess();
        else if (bestTask == 8) TryBeginCollectPotato();
        else if (bestTask == 9) TryBeginPlaceOnFryer();
        else if (bestTask == 10) TryBeginCollectBurntFryerOutput();
        else if (bestTask == 11) TryBeginDisposeBurntFries();
    }

    private bool NeedsKitchenWork()
    {
        if (ShouldReturnToCashier())
            return false;

        // Deliver finished burgers before starting more kitchen work.
        if (ShouldPrioritizeBurgerDelivery())
            return false;

        // Burn-critical: return to kitchen for assistant fryer output even when fries are already carried.
        if (HasAssistantFryerOutputReady())
            return true;

        // Burnt recovery: return to kitchen to collect/dispose assistant-owned burnt fryer output.
        if (HasAssistantBurntFryerOutput() || HasBurntFriesAwaitingDisposal())
            return true;

        // Deliver carried cooked fries before more fries kitchen work.
        if (ShouldPrioritizeFriesDelivery())
            return false;

        if (assistantCarry != null && assistantCarry.Has(IngredientId.BurgerPatty, IngredientState.Raw))
            return true;

        if (CustomerNeedsSoda()
            && (assistantCarry == null || !assistantCarry.Has(IngredientId.Soda, IngredientState.Raw)))
            return true;

        if (NeedsMoreBurgers())
            return true;

        if (HasActionableFriesPotatoWork())
            return true;

        if (HasActionableFriesFryerWork())
            return true;

        return false;
    }

    private bool HasPendingKitchenWork()
    {
        if (ShouldPrioritizeBurgerDelivery())
            return false;

        // Allow leaving to deliver fries, but not while fryer output is waiting (burn risk).
        if (ShouldPrioritizeFriesDelivery())
            return CanBeginCollectOutput() || CanBeginCollectBurntFryerOutput() || CanBeginDisposeBurntFries();

        return HasPendingKitchenBurgerWork()
            || CanBeginCollectBurntFryerOutput()
            || CanBeginDisposeBurntFries()
            || CanBeginCollectPotato()
            || CanBeginPotatoPrepProcess()
            || CanBeginPlaceOnFryer();
    }

    private bool NeedsRestaurantReturn()
    {
        if (ShouldReturnToCashier())
            return true;
        if (assistantCarry == null)
            return false;

        // Leave kitchen as soon as a burger is ready for an outstanding order.
        if (ShouldPrioritizeBurgerDelivery())
            return true;

        // Burn-critical: do not leave kitchen while assistant fryer output is waiting.
        if (HasAssistantFryerOutputReady())
            return false;

        // Stay in kitchen until burnt assistant fryer output is collected/disposed.
        if (HasAssistantBurntFryerOutput() || HasBurntFriesAwaitingDisposal())
            return false;

        // Stay in kitchen while soda still needs collecting.
        if (CustomerNeedsSoda() && !assistantCarry.Has(IngredientId.Soda, IngredientState.Raw))
            return false;

        if (assistantCarry.Has(IngredientId.Soda, IngredientState.Raw))
            return true;
        if (assistantCarry.Has(IngredientId.FrenchFries, IngredientState.Cooked))
            return true;
        return false;
    }

    /// <summary>
    /// Completed burger + plate while any krabby_patty order is still outstanding.
    /// Delivery outranks further burger kitchen work.
    /// </summary>
    private bool ShouldPrioritizeBurgerDelivery()
    {
        if (assistantCarry == null)
            return false;
        if (!assistantCarry.Has(IngredientId.AssembledBurger, IngredientState.Cooked))
            return false;
        if (!HasCleanPlate(assistantCarry))
            return false;
        return GetOutstandingBurgerCount() > 0;
    }

    /// <summary>
    /// Cooked fries already carried for an outstanding coral_fries order.
    /// Delivery outranks starting more potato/fryer kitchen work (not fryer collect).
    /// </summary>
    private bool ShouldPrioritizeFriesDelivery()
    {
        if (assistantCarry == null)
            return false;
        if (!assistantCarry.Has(IngredientId.FrenchFries, IngredientState.Cooked))
            return false;
        return GetOutstandingFriesCount() > 0;
    }

    private bool HasPendingKitchenBurgerWork()
    {
        if (ShouldPrioritizeBurgerDelivery())
            return false;

        return CanBeginCollectOutput()
            || CanBeginAssembleBurger()
            || CanBeginPlacePatty()
            || CanBeginBurgerPrepProcess()
            || CanBeginCollectBurgerIngredient();
    }

    /// <summary>
    /// True when fries demand needs potato collect/wash/chop that Squidward can act on.
    /// </summary>
    private bool HasActionableFriesPotatoWork()
    {
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (!NeedsMoreFries())
            return false;

        if (!IsKitchen())
        {
            // From Restaurant: kitchen storage objects are unloaded — use pantry stock + carry only.
            if (CountPotatoesNeededToCollect() > 0)
                return InventoryStock.EnsureExists().GetQuantity(IngredientId.Potato) > 0;
            return HasPotatoNeedingWashOrChop();
        }

        return CanBeginCollectPotato() || CanBeginPotatoPrepProcess();
    }

    private bool HasActionableFriesFryerWork()
    {
        if (ShouldPrioritizeBurgerDelivery())
            return false;
        if (ShouldPrioritizeFriesDelivery())
            return HasAssistantFryerOutputReady();
        if (!NeedsMoreFries() && !HasAssistantFryerOutputReady())
            return false;

        if (!IsKitchen())
        {
            if (HasAssistantFryerOutputReady())
                return true;
            return assistantCarry != null
                && assistantCarry.Has(IngredientId.Potato, IngredientState.Chopped)
                && NeedsMoreFries();
        }

        return CanBeginPlaceOnFryer() || FindReadyFryerOutputStation() != null;
    }

    private bool CanBeginCollectSoda()
    {
        // Soda storage lives in the Kitchen scene.
        if (!IsKitchen() || assistantCarry == null || !assistantCarry.CanAdd(1))
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (HasAssistantBurntFryerOutput() || HasBurntFriesAwaitingDisposal())
            return false;
        if (assistantCarry.Has(IngredientId.Soda, IngredientState.Raw))
            return false;
        if (InventoryStock.EnsureExists().GetQuantity(IngredientId.Soda) <= 0)
            return false;
        if (FindStorageFor(IngredientId.Soda) == null)
            return false;

        return CustomerNeedsSoda();
    }

    private bool CustomerNeedsSoda()
    {
        OrderManager orders = OrderManager.Instance;
        if (orders == null)
            return false;

        IReadOnlyList<CustomerOrder> active = orders.ActiveOrders;
        for (int i = 0; i < active.Count; i++)
        {
            CustomerOrder order = active[i];
            if (order == null)
                continue;
            if (order.Status != OrderStatus.Placed
                && order.Status != OrderStatus.Preparing
                && order.Status != OrderStatus.ReadyToServe)
                continue;
            if (order.GetOutstandingQuantity(OrderItemSeafoamSoda) > 0)
                return true;
        }

        return false;
    }

    private bool CustomerNeedsBurger()
    {
        return GetOutstandingBurgerCount() > 0;
    }

    private int GetOutstandingBurgerCount()
    {
        return GetOutstandingItemCount(OrderItemKrabbyPatty);
    }

    private int GetOutstandingFriesCount()
    {
        return GetOutstandingItemCount(OrderItemCoralFries);
    }

    /// <summary>
    /// Outstanding quantity for one menu item across Placed / Preparing / ReadyToServe orders.
    /// </summary>
    private static int GetOutstandingItemCount(string itemId)
    {
        OrderManager orders = OrderManager.Instance;
        if (orders == null || string.IsNullOrEmpty(itemId))
            return 0;

        int total = 0;
        IReadOnlyList<CustomerOrder> active = orders.ActiveOrders;
        for (int i = 0; i < active.Count; i++)
        {
            CustomerOrder order = active[i];
            if (order == null)
                continue;
            if (order.Status != OrderStatus.Placed
                && order.Status != OrderStatus.Preparing
                && order.Status != OrderStatus.ReadyToServe)
                continue;
            total += order.GetOutstandingQuantity(itemId);
        }

        return total;
    }

    /// <summary>True when outstanding burger orders exceed assembled burgers already carried.</summary>
    private bool NeedsMoreBurgers()
    {
        int outstanding = GetOutstandingBurgerCount();
        if (outstanding <= 0)
            return false;
        int ready = assistantCarry != null
            ? assistantCarry.GetQuantity(IngredientId.AssembledBurger, IngredientState.Cooked)
            : 0;
        return outstanding > ready;
    }

    /// <summary>
    /// True when outstanding coral_fries demand exceeds cooked FrenchFries already carried.
    /// Burnt / uncooked potato states do not count. Does not schedule kitchen work in Phase 2B.1.
    /// </summary>
    private bool NeedsMoreFries()
    {
        int outstanding = GetOutstandingFriesCount();
        if (outstanding <= 0)
            return false;
        int ready = assistantCarry != null
            ? assistantCarry.GetQuantity(IngredientId.FrenchFries, IngredientState.Cooked)
            : 0;
        return outstanding > ready;
    }

    private bool TryBeginCollectSoda()
    {
        if (!CanBeginCollectSoda())
            return false;

        StorageStation storage = FindStorageFor(IngredientId.Soda);
        if (storage == null)
            return false;

        pendingIngredient = IngredientId.Soda;
        EnterState(AssistantState.CollectingIngredient);
        actionTimer = stationActionDuration;
        SetMoveTarget(storage.transform.position);
        ApplyWorkVisual();
        NoteAction("CollectSoda");
        return true;
    }

    private bool CanBeginRegister()
    {
        if (!IsRestaurant())
            return false;
        CustomerController[] customers = FindObjectsByType<CustomerController>(FindObjectsSortMode.None);
        for (int i = 0; i < customers.Length; i++)
        {
            CustomerController c = customers[i];
            if (c != null && c.NeedsOrderRegistration && !PlayerCustomerInteract.IsPlayerBusyWithCustomer(c))
                return true;
        }
        return false;
    }

    private bool CanBeginDeliver()
    {
        if (!IsRestaurant() || assistantCarry == null)
            return false;
        CustomerController[] customers = FindObjectsByType<CustomerController>(FindObjectsSortMode.None);
        for (int i = 0; i < customers.Length; i++)
        {
            CustomerController c = customers[i];
            if (c != null && c.IsWaitingForFood && !PlayerCustomerInteract.IsPlayerBusyWithCustomer(c) && AssistantCanDeliver(c))
                return true;
        }
        return false;
    }

    private bool CanBeginCollectOutput()
    {
        // Burger delivery still preempts kitchen collect; fries delivery does not preempt fryer collect (burn).
        if (ShouldPrioritizeBurgerDelivery())
            return false;
        return FindReadyOutputStation() != null;
    }

    private ProcessStation FindReadyOutputStation()
    {
        if (!IsKitchen() || assistantCarry == null || !assistantCarry.CanAdd(1))
            return null;

        // Prefer assistant fryer output first — 12s burn window is tighter than stove collect.
        ProcessStation fryerReady = FindReadyFryerOutputStation();
        if (fryerReady != null)
            return fryerReady;

        ProcessStation preferred = FindStationByKey(StationKeyCookStove);
        if (IsCollectableCookOutput(preferred))
            return preferred;

        ProcessStation[] stations = FindObjectsByType<ProcessStation>(FindObjectsSortMode.None);
        for (int i = 0; i < stations.Length; i++)
        {
            ProcessStation station = stations[i];
            if (!IsCollectableCookOutput(station))
                continue;
            return station;
        }

        return null;
    }

    private ProcessStation FindReadyFryerOutputStation()
    {
        if (!IsKitchen() || assistantCarry == null || !assistantCarry.CanAdd(1))
            return null;

        ProcessStation fryer = FindStationByKey(StationKeyFryer);
        return IsCollectableFryerOutput(fryer) ? fryer : null;
    }

    private bool IsCollectableCookOutput(ProcessStation station)
    {
        if (station == null || station.Kind != ProcessStation.StationKind.Cook)
            return false;
        if (!station.HasOutputReady || station.IsBurnt)
            return false;
        if (PlayerPrepInteractor.IsPlayerUsingStation(station))
            return false;
        ProcessStation.Recipe active = station.ActiveRecipe;
        return active.OutputId == IngredientId.BurgerPatty;
    }

    private bool IsCollectableFryerOutput(ProcessStation station)
    {
        if (station == null || station.Kind != ProcessStation.StationKind.Fry)
            return false;
        if (!station.HasOutputReady || station.IsBurnt)
            return false;
        if (PlayerPrepInteractor.IsPlayerUsingStation(station))
            return false;
        if (!station.IsOwnedBy(assistantCarry))
            return false;
        return station.ActiveRecipe.OutputId == IngredientId.FrenchFries;
    }

    /// <summary>
    /// Assistant-owned fryer with Burnt FrenchFries still sitting on the station.
    /// Distinct from Cooked collectable output / fries delivery priority.
    /// </summary>
    private bool HasAssistantBurntFryerOutput()
    {
        return FindBurntAssistantFryer() != null;
    }

    private ProcessStation FindBurntAssistantFryer()
    {
        if (!IsKitchen() || assistantCarry == null)
            return null;

        ProcessStation fryer = FindStationByKey(StationKeyFryer);
        if (fryer == null || fryer.Kind != ProcessStation.StationKind.Fry)
            return null;
        if (!fryer.HasOutputReady || !fryer.IsBurnt)
            return null;
        if (PlayerPrepInteractor.IsPlayerUsingStation(fryer))
            return null;
        if (!fryer.IsOwnedBy(assistantCarry))
            return null;
        if (fryer.ActiveRecipe.OutputId != IngredientId.FrenchFries)
            return null;
        return fryer;
    }

    private bool HasBurntFriesAwaitingDisposal()
    {
        return assistantCarry != null
            && assistantCarry.Has(IngredientId.FrenchFries, IngredientState.Burnt);
    }

    private bool CanBeginCollectBurntFryerOutput()
    {
        if (!IsKitchen() || assistantCarry == null || !assistantCarry.CanAdd(1))
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        return FindBurntAssistantFryer() != null;
    }

    private bool CanBeginDisposeBurntFries()
    {
        if (!IsKitchen() || assistantCarry == null)
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (!HasBurntFriesAwaitingDisposal())
            return false;
        return FindDisposalStation() != null;
    }

    private bool CanBeginPlacePatty()
    {
        return IsKitchen()
            && !ShouldPrioritizeBurgerDelivery()
            && !ShouldPrioritizeFriesDelivery()
            && NeedsMoreBurgers()
            && assistantCarry != null
            && assistantCarry.Has(IngredientId.BurgerPatty, IngredientState.Raw)
            && FindFreeCookStove() != null;
    }

    private bool CanBeginPlaceOnFryer()
    {
        if (!IsKitchen() || assistantCarry == null)
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (HasAssistantBurntFryerOutput() || HasBurntFriesAwaitingDisposal())
            return false;
        if (!NeedsMoreFries())
            return false;
        if (!assistantCarry.Has(IngredientId.Potato, IngredientState.Chopped))
            return false;

        ProcessStation fryer = FindFreeFryer();
        return fryer != null;
    }

    private bool CanBeginAssembleBurger()
    {
        if (!IsKitchen() || assistantCarry == null || !NeedsMoreBurgers())
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (FindAssemblyStation() == null)
            return false;

        string missing;
        return BurgerAssemblyStation.ValidateMandatory(assistantCarry, out missing);
    }

    private bool CanBeginBurgerPrepProcess()
    {
        ProcessStation station;
        ProcessStation.Recipe recipe;
        return TryPickBurgerPrepProcess(out station, out recipe);
    }

    private bool CanBeginPrepProcess()
    {
        ProcessStation station;
        ProcessStation.Recipe recipe;
        return TryPickPrepProcess(out station, out recipe);
    }

    private bool CanBeginPotatoPrepProcess()
    {
        ProcessStation station;
        ProcessStation.Recipe recipe;
        return TryPickPotatoPrepProcess(out station, out recipe);
    }

    private bool CanBeginCollectBurgerIngredient()
    {
        IngredientId id;
        return TryPickBurgerIngredientToCollect(out id);
    }

    private bool CanBeginCollectPotato()
    {
        if (!IsKitchen() || assistantCarry == null)
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (HasAssistantFryerOutputReady() || HasAssistantBurntFryerOutput() || HasBurntFriesAwaitingDisposal())
            return false;
        if (!NeedsMoreFries())
            return false;
        if (!assistantCarry.CanAdd(1))
            return false;
        if (CountPotatoesNeededToCollect() <= 0)
            return false;
        if (InventoryStock.EnsureExists().GetQuantity(IngredientId.Potato) <= 0)
            return false;
        return FindStorageFor(IngredientId.Potato) != null;
    }

    private bool TryBeginPlaceOnFryer()
    {
        if (!CanBeginPlaceOnFryer())
            return false;

        ProcessStation fryer = FindFreeFryer();
        if (fryer == null)
            return false;
        if (PlayerPrepInteractor.IsPlayerUsingStation(fryer))
            return false;

        ProcessStation.Recipe recipe;
        if (!TryGetStationRecipe(fryer, IngredientId.Potato, IngredientState.Chopped, out recipe))
            return false;

        return BeginPlaceOnStation(fryer, recipe, "PlaceFryer");
    }

    private bool TryBeginRegister()
    {
        if (!IsRestaurant())
            return false;

        CustomerController[] customers = FindObjectsByType<CustomerController>(FindObjectsSortMode.None);
        for (int i = 0; i < customers.Length; i++)
        {
            CustomerController c = customers[i];
            if (c == null || !c.NeedsOrderRegistration)
                continue;
            if (PlayerCustomerInteract.IsPlayerBusyWithCustomer(c))
                continue;

            claimedCustomer = c;
            claimedCustomerId = c.CustomerId;
            EnterState(AssistantState.RegisteringOrder);
            actionTimer = registerDuration;
            SetMoveTarget(c.transform.position);
            ApplyWorkVisual();
            NoteAction("Register:" + c.CustomerId);
            return true;
        }

        return false;
    }

    private void TickRegister(float dt)
    {
        if (claimedCustomer == null || !claimedCustomer.NeedsOrderRegistration)
        {
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        bool ok = claimedCustomer.TryRegisterOrderWithPlayer();
        NoteAction(ok ? "Registered:" + claimedCustomerId : "RegisterFail:" + claimedCustomerId);
        FinishActionToIdle(false);
    }

    private bool TryBeginDeliver()
    {
        if (!IsRestaurant())
            return false;

        OrderManager orders = OrderManager.Instance;
        if (orders == null || assistantCarry == null)
            return false;

        CustomerController[] customers = FindObjectsByType<CustomerController>(FindObjectsSortMode.None);
        for (int i = 0; i < customers.Length; i++)
        {
            CustomerController c = customers[i];
            if (c == null || !c.IsWaitingForFood)
                continue;
            if (PlayerCustomerInteract.IsPlayerBusyWithCustomer(c))
                continue;
            if (!AssistantCanDeliver(c))
                continue;

            claimedCustomer = c;
            claimedCustomerId = c.CustomerId;
            EnterState(AssistantState.Delivering);
            actionTimer = deliverDuration;
            SetMoveTarget(c.transform.position);
            ApplyWorkVisual();
            NoteAction("Deliver:" + c.CustomerId);
            return true;
        }

        return false;
    }

    private bool AssistantCanDeliver(CustomerController customer)
    {
        OrderManager orders = OrderManager.Instance;
        if (orders == null || customer == null || assistantCarry == null)
            return false;

        CustomerOrder order = orders.GetOrderForCustomerId(customer.CustomerId);
        if (order == null || !order.HasOutstandingItems)
            return false;

        bool canBurger = order.GetOutstandingQuantity(OrderItemKrabbyPatty) > 0
            && assistantCarry.Has(IngredientId.AssembledBurger, IngredientState.Cooked)
            && HasCleanPlate(assistantCarry);
        bool canFries = order.GetOutstandingQuantity(OrderItemCoralFries) > 0
            && assistantCarry.Has(IngredientId.FrenchFries, IngredientState.Cooked);
        bool canSoda = order.GetOutstandingQuantity(OrderItemSeafoamSoda) > 0
            && assistantCarry.Has(IngredientId.Soda, IngredientState.Raw);
        return canBurger || canFries || canSoda;
    }

    private static bool HasCleanPlate(PlayerCarryInventory carry)
    {
        if (carry == null)
            return false;
        return carry.Has(IngredientId.Plate, IngredientState.Raw)
            || carry.Has(IngredientId.Plate, IngredientState.Washed);
    }

    private void TickDeliver(float dt)
    {
        if (claimedCustomer == null || !claimedCustomer.IsWaitingForFood)
        {
            FinishActionToIdle(false);
            return;
        }

        if (!AssistantCanDeliver(claimedCustomer))
        {
            NoteAction("DeliverUnavailable");
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        OrderManager orders = OrderManager.Instance;
        bool ok = orders != null && orders.TryDeliverToCustomer(claimedCustomer, assistantCarry);
        NoteAction(ok ? "Delivered:" + claimedCustomerId : "DeliverFail:" + claimedCustomerId);
        if (!ok)
            HudToast.Show("Squidward could not deliver");

        FinishActionToIdle(false);
    }

    private bool TryBeginCollectOutput()
    {
        if (!IsKitchen())
            return false;

        ProcessStation station = FindReadyOutputStation();
        if (station == null)
            return false;
        if (assistantCarry == null || !assistantCarry.CanAdd(1))
            return false;

        claimedStationKey = station.StationKey;
        EnterState(AssistantState.CollectingOutput);
        actionTimer = stationActionDuration;
        SetMoveTarget(station.transform.position);
        ApplyWorkVisual();
        NoteAction("CollectOutput:" + station.StationKey);
        return true;
    }

    private void TickCollectOutput(float dt)
    {
        ProcessStation station = FindClaimedStation();
        if (station == null || !station.HasOutputReady || station.IsBurnt)
        {
            NoteAction("CollectOutputAbort");
            FinishActionToIdle(false);
            return;
        }

        if (assistantCarry == null || !assistantCarry.CanAdd(1))
        {
            NoteAction("CollectOutputCarryFull");
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        IngredientId id;
        IngredientState stateOut;
        bool ok = station.TryCollectOutput(assistantCarry, out id, out stateOut);
        NoteAction(ok ? "CollectedOutput:" + id : "CollectOutputFail");
        FinishActionToIdle(false);
    }

    private bool TryBeginCollectBurntFryerOutput()
    {
        if (!CanBeginCollectBurntFryerOutput())
            return false;

        ProcessStation fryer = FindBurntAssistantFryer();
        if (fryer == null)
            return false;

        claimedStationKey = fryer.StationKey;
        EnterState(AssistantState.CollectingBurntOutput);
        actionTimer = stationActionDuration;
        SetMoveTarget(fryer.transform.position);
        ApplyWorkVisual();
        NoteAction("CollectBurnt:" + fryer.StationKey);
        return true;
    }

    private void TickCollectBurntOutput(float dt)
    {
        ProcessStation station = FindClaimedStation();
        if (station == null || !station.HasOutputReady || !station.IsBurnt)
        {
            NoteAction("CollectBurntAbort");
            FinishActionToIdle(false);
            return;
        }

        if (!station.IsOwnedBy(assistantCarry))
        {
            NoteAction("CollectBurntNotOwned");
            FinishActionToIdle(false);
            return;
        }

        if (assistantCarry == null || !assistantCarry.CanAdd(1))
        {
            NoteAction("CollectBurntCarryFull");
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        IngredientId id;
        IngredientState stateOut;
        bool ok = station.TryCollectOutput(assistantCarry, out id, out stateOut);
        if (!ok || id != IngredientId.FrenchFries || stateOut != IngredientState.Burnt)
        {
            NoteAction(ok
                ? "CollectBurntUnexpected:" + id + ":" + stateOut
                : "CollectBurntFail");
            FinishActionToIdle(false);
            return;
        }

        NoteAction("CollectedBurnt:" + id);
        FinishActionToIdle(false);
    }

    private bool TryBeginDisposeBurntFries()
    {
        if (!CanBeginDisposeBurntFries())
            return false;

        DisposalStation disposal = FindDisposalStation();
        if (disposal == null)
        {
            NoteAction("DisposeBurntBlockedNoStation");
            return false;
        }

        EnterState(AssistantState.DisposingBurnt);
        actionTimer = stationActionDuration;
        SetMoveTarget(disposal.transform.position);
        ApplyWorkVisual();
        NoteAction("DisposeBurntFries");
        return true;
    }

    private void TickDisposeBurnt(float dt)
    {
        if (assistantCarry == null
            || !assistantCarry.Has(IngredientId.FrenchFries, IngredientState.Burnt))
        {
            NoteAction("DisposeBurntAbortMissing");
            FinishActionToIdle(false);
            return;
        }

        DisposalStation disposal = FindDisposalStation();
        if (disposal == null)
        {
            NoteAction("DisposeBurntBlockedNoStation");
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        DisposalStation.DisposeResult result = disposal.TryDisposeOne(
            assistantCarry,
            IngredientId.FrenchFries,
            IngredientState.Burnt);
        NoteAction("DisposeBurntResult:" + result);
        FinishActionToIdle(false);
    }

    private DisposalStation FindDisposalStation()
    {
        if (!IsKitchen())
            return null;

        DisposalStation[] bins = FindObjectsByType<DisposalStation>(FindObjectsSortMode.None);
        DisposalStation best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < bins.Length; i++)
        {
            DisposalStation bin = bins[i];
            if (bin == null)
                continue;
            float dist = Vector3.Distance(transform.position, bin.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = bin;
            }
        }

        return best;
    }

    private bool TryBeginPlacePatty()
    {
        if (!CanBeginPlacePatty())
            return false;

        ProcessStation stove = FindFreeCookStove();
        if (stove == null)
            return false;
        if (PlayerPrepInteractor.IsPlayerUsingStation(stove))
            return false;

        ProcessStation.Recipe recipe;
        if (!TryGetStationRecipe(stove, IngredientId.BurgerPatty, IngredientState.Raw, out recipe))
            return false;

        return BeginPlaceOnStation(stove, recipe, "PlacePatty");
    }

    private bool TryBeginPrepProcess()
    {
        ProcessStation station;
        ProcessStation.Recipe recipe;
        if (!TryPickPrepProcess(out station, out recipe))
            return false;
        if (PlayerPrepInteractor.IsPlayerUsingStation(station))
            return false;

        return BeginPlaceOnStation(station, recipe, "Prep:" + recipe.InputId + ":" + recipe.InputState);
    }

    private bool TryBeginCollectPotato()
    {
        if (!CanBeginCollectPotato())
            return false;

        StorageStation storage = FindStorageFor(IngredientId.Potato);
        if (storage == null)
            return false;

        pendingIngredient = IngredientId.Potato;
        EnterState(AssistantState.CollectingIngredient);
        actionTimer = stationActionDuration;
        SetMoveTarget(storage.transform.position);
        ApplyWorkVisual();
        NoteAction("CollectPotato");
        return true;
    }

    private bool BeginPlaceOnStation(ProcessStation station, ProcessStation.Recipe recipe, string note)
    {
        if (station == null)
            return false;

        claimedStationKey = station.StationKey;
        pendingIngredient = recipe.InputId;
        pendingRecipe = recipe;
        hasPendingRecipe = true;
        EnterState(AssistantState.PlacingOnStation);
        actionTimer = stationActionDuration;
        SetMoveTarget(station.transform.position);
        ApplyWorkVisual();
        NoteAction(note + ":" + station.StationKey);
        return true;
    }

    private void TickPlaceOnStation(float dt)
    {
        ProcessStation station = FindClaimedStation();
        if (station == null)
        {
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        if (station.IsBusy || station.HasOutputReady)
        {
            NoteAction("PlaceAbortOccupied");
            FinishActionToIdle(false);
            return;
        }

        if (pendingIngredient == IngredientId.Potato)
        {
            if (!NeedsMoreFries())
            {
                NoteAction("PlaceAbortFriesOrderGone");
                FinishActionToIdle(false);
                return;
            }
        }
        else if (!NeedsMoreBurgers())
        {
            NoteAction("PlaceAbortOrderGone");
            FinishActionToIdle(false);
            return;
        }

        ProcessStation.Recipe recipe = pendingRecipe;
        if (!hasPendingRecipe)
        {
            if (!station.TryGetEligibleRecipe(assistantCarry, 0, out recipe))
            {
                NoteAction("PlaceAbortNoRecipe");
                FinishActionToIdle(false);
                return;
            }
        }
        else if (assistantCarry == null || !assistantCarry.Has(recipe.InputId, recipe.InputState))
        {
            NoteAction("PlaceAbortMissing:" + recipe.InputId);
            FinishActionToIdle(false);
            return;
        }

        ProcessStation.StartResult start = station.TryStart(recipe, assistantCarry);
        NoteAction("PlaceResult:" + start);
        FinishActionToIdle(false);
    }

    private bool TryBeginAssembleBurger()
    {
        if (!CanBeginAssembleBurger())
            return false;

        BurgerAssemblyStation assembly = FindAssemblyStation();
        if (assembly == null)
            return false;

        EnterState(AssistantState.Assembling);
        actionTimer = stationActionDuration;
        SetMoveTarget(assembly.transform.position);
        ApplyWorkVisual();
        NoteAction("AssembleBurger");
        return true;
    }

    private void TickAssemble(float dt)
    {
        if (!NeedsMoreBurgers())
        {
            NoteAction("AssembleAbortOrderGone");
            FinishActionToIdle(false);
            return;
        }

        BurgerAssemblyStation assembly = FindAssemblyStation();
        if (assembly == null || assistantCarry == null)
        {
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        int platesBefore = assistantCarry.GetQuantity(IngredientId.Plate, IngredientState.Raw)
            + assistantCarry.GetQuantity(IngredientId.Plate, IngredientState.Washed);
        string missing;
        BurgerAssemblyStation.AssembleResult result = assembly.TryAssemble(assistantCarry, out missing);
        int platesAfter = assistantCarry.GetQuantity(IngredientId.Plate, IngredientState.Raw)
            + assistantCarry.GetQuantity(IngredientId.Plate, IngredientState.Washed);
        bool burgerReady = assistantCarry.Has(IngredientId.AssembledBurger, IngredientState.Cooked);
        NoteAction("AssembleResult:" + result + ":plates=" + platesAfter + "/" + platesBefore + ":burger=" + burgerReady);
        if (result != BurgerAssemblyStation.AssembleResult.Assembled && !string.IsNullOrEmpty(missing))
            HudToast.Show("Squidward: " + missing);

        FinishActionToIdle(false);
    }

    private bool TryBeginCollectBurgerIngredient()
    {
        IngredientId id;
        if (!TryPickBurgerIngredientToCollect(out id))
            return false;

        StorageStation storage = FindStorageFor(id);
        if (storage == null)
            return false;

        pendingIngredient = id;
        EnterState(AssistantState.CollectingIngredient);
        actionTimer = stationActionDuration;
        SetMoveTarget(storage.transform.position);
        ApplyWorkVisual();
        NoteAction("CollectBurgerIng:" + id);
        return true;
    }

    private bool TryPickBurgerIngredientToCollect(out IngredientId id)
    {
        id = default;
        if (!IsKitchen() || assistantCarry == null || !NeedsMoreBurgers())
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (!assistantCarry.CanAdd(1))
            return false;

        // Collect only what is still missing for the next outstanding burger.
        IngredientId[] order =
        {
            IngredientId.Plate,
            IngredientId.Lettuce,
            IngredientId.Tomato,
            IngredientId.BurgerBun,
            IngredientId.Cheese,
            IngredientId.BurgerPatty
        };

        InventoryStock stock = InventoryStock.EnsureExists();
        for (int i = 0; i < order.Length; i++)
        {
            IngredientId candidate = order[i];
            if (!IsBurgerIngredientMissing(candidate))
                continue;
            if (stock.GetQuantity(candidate) <= 0)
                continue;
            if (FindStorageFor(candidate) == null)
                continue;
            if (candidate == IngredientId.BurgerPatty && IsPattyAlreadyCookingOrReady())
                continue;

            id = candidate;
            return true;
        }

        return false;
    }

    private bool IsBurgerIngredientMissing(IngredientId id)
    {
        if (assistantCarry == null)
            return true;

        // Ingredient temporarily removed onto a Squidward-owned station still counts as owned.
        if (IsIngredientInAssistantProcess(id))
            return false;

        switch (id)
        {
            case IngredientId.Plate:
                return !HasCleanPlate(assistantCarry);
            case IngredientId.BurgerBun:
                return !assistantCarry.Has(IngredientId.BurgerBun, IngredientState.Raw);
            case IngredientId.Cheese:
                return !assistantCarry.Has(IngredientId.Cheese, IngredientState.Raw);
            case IngredientId.Lettuce:
                return !assistantCarry.Has(IngredientId.Lettuce, IngredientState.Washed)
                    && !assistantCarry.Has(IngredientId.Lettuce, IngredientState.Raw);
            case IngredientId.Tomato:
                return !assistantCarry.Has(IngredientId.Tomato, IngredientState.Chopped)
                    && !assistantCarry.Has(IngredientId.Tomato, IngredientState.Washed)
                    && !assistantCarry.Has(IngredientId.Tomato, IngredientState.Raw);
            case IngredientId.BurgerPatty:
                return !assistantCarry.Has(IngredientId.BurgerPatty, IngredientState.Cooked)
                    && !assistantCarry.Has(IngredientId.BurgerPatty, IngredientState.Raw)
                    && !IsPattyAlreadyCookingOrReady();
            default:
                return false;
        }
    }

    private bool IsIngredientInAssistantProcess(IngredientId id)
    {
        if (assistantCarry == null || !IsKitchen())
            return false;

        ProcessStation[] stations = FindObjectsByType<ProcessStation>(FindObjectsSortMode.None);
        for (int i = 0; i < stations.Length; i++)
        {
            ProcessStation station = stations[i];
            if (station == null)
                continue;
            if (!station.IsOwnedBy(assistantCarry))
                continue;
            if (station.IsActivelyProcessing(id))
                return true;
        }

        return false;
    }

    private bool TryPickPrepProcess(out ProcessStation station, out ProcessStation.Recipe recipe)
    {
        if (TryPickBurgerPrepProcess(out station, out recipe))
            return true;
        return TryPickPotatoPrepProcess(out station, out recipe);
    }

    private bool TryPickBurgerPrepProcess(out ProcessStation station, out ProcessStation.Recipe recipe)
    {
        station = null;
        recipe = default;
        if (!IsKitchen() || assistantCarry == null || !NeedsMoreBurgers())
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;

        // Lettuce wash
        if (assistantCarry.Has(IngredientId.Lettuce, IngredientState.Raw)
            && !assistantCarry.Has(IngredientId.Lettuce, IngredientState.Washed))
        {
            if (TryGetFreeProcess(StationKeySinkWash, IngredientId.Lettuce, IngredientState.Raw, out station, out recipe))
                return true;
        }

        // Tomato wash before chop
        if (assistantCarry.Has(IngredientId.Tomato, IngredientState.Raw)
            && !assistantCarry.Has(IngredientId.Tomato, IngredientState.Washed)
            && !assistantCarry.Has(IngredientId.Tomato, IngredientState.Chopped))
        {
            if (TryGetFreeProcess(StationKeySinkWash, IngredientId.Tomato, IngredientState.Raw, out station, out recipe))
                return true;
        }

        // Tomato chop
        if (assistantCarry.Has(IngredientId.Tomato, IngredientState.Washed)
            && !assistantCarry.Has(IngredientId.Tomato, IngredientState.Chopped))
        {
            if (TryGetFreeProcess(StationKeyChop, IngredientId.Tomato, IngredientState.Washed, out station, out recipe))
                return true;
        }

        return false;
    }

    private bool TryPickPotatoPrepProcess(out ProcessStation station, out ProcessStation.Recipe recipe)
    {
        station = null;
        recipe = default;
        if (!IsKitchen() || assistantCarry == null || !NeedsMoreFries())
            return false;
        if (ShouldPrioritizeBurgerDelivery() || ShouldPrioritizeFriesDelivery())
            return false;
        if (HasAssistantFryerOutputReady() || HasAssistantBurntFryerOutput() || HasBurntFriesAwaitingDisposal())
            return false;
        if (!HasPotatoNeedingWashOrChop())
            return false;

        // Potato wash
        if (assistantCarry.Has(IngredientId.Potato, IngredientState.Raw))
        {
            if (TryGetFreeProcess(StationKeySinkWash, IngredientId.Potato, IngredientState.Raw, out station, out recipe))
                return true;
        }

        // Potato chop
        if (assistantCarry.Has(IngredientId.Potato, IngredientState.Washed))
        {
            if (TryGetFreeProcess(StationKeyChop, IngredientId.Potato, IngredientState.Washed, out station, out recipe))
                return true;
        }

        return false;
    }

    /// <summary>Potatoes still required in the prep pipeline beyond what is already carried / in-process.</summary>
    private int CountPotatoesNeededToCollect()
    {
        int outstanding = GetOutstandingFriesCount();
        if (outstanding <= 0)
            return 0;

        int cooked = assistantCarry != null
            ? assistantCarry.GetQuantity(IngredientId.FrenchFries, IngredientState.Cooked)
            : 0;
        int stillNeeded = outstanding - cooked;
        if (stillNeeded <= 0)
            return 0;

        int inPipeline = CountPotatoesInPrepPipeline();
        int missing = stillNeeded - inPipeline;
        return missing > 0 ? missing : 0;
    }

    private int CountPotatoesInPrepPipeline()
    {
        int count = 0;
        if (assistantCarry != null)
        {
            count += assistantCarry.GetQuantity(IngredientId.Potato, IngredientState.Raw);
            count += assistantCarry.GetQuantity(IngredientId.Potato, IngredientState.Washed);
            count += assistantCarry.GetQuantity(IngredientId.Potato, IngredientState.Chopped);
        }

        if (IsIngredientInAssistantProcess(IngredientId.Potato))
            count += 1;

        return count;
    }

    private bool HasPotatoNeedingWashOrChop()
    {
        if (assistantCarry == null || !NeedsMoreFries())
            return false;

        // Enough chopped potatoes already staged for remaining demand — wait for fryer.
        int cooked = assistantCarry.GetQuantity(IngredientId.FrenchFries, IngredientState.Cooked);
        int chopped = assistantCarry.GetQuantity(IngredientId.Potato, IngredientState.Chopped);
        int outstanding = GetOutstandingFriesCount();
        int stillNeeded = outstanding - cooked;
        if (stillNeeded <= 0)
            return false;
        if (chopped >= stillNeeded)
            return false;
        // Potato currently on wash/chop still counts toward pipeline; don't force extra prep slots.
        if (IsIngredientInAssistantProcess(IngredientId.Potato))
            return false;

        return assistantCarry.Has(IngredientId.Potato, IngredientState.Raw)
            || assistantCarry.Has(IngredientId.Potato, IngredientState.Washed);
    }

    private bool TryGetFreeProcess(
        string stationKey,
        IngredientId inputId,
        IngredientState inputState,
        out ProcessStation station,
        out ProcessStation.Recipe recipe)
    {
        station = FindStationByKey(stationKey);
        recipe = default;
        if (station == null || station.IsBusy || station.HasOutputReady)
            return false;
        if (PlayerPrepInteractor.IsPlayerUsingStation(station))
            return false;
        return TryGetStationRecipe(station, inputId, inputState, out recipe);
    }

    private static bool TryGetStationRecipe(
        ProcessStation station,
        IngredientId inputId,
        IngredientState inputState,
        out ProcessStation.Recipe recipe)
    {
        recipe = default;
        if (station == null || station.Recipes == null)
            return false;

        ProcessStation.Recipe[] recipes = station.Recipes;
        for (int i = 0; i < recipes.Length; i++)
        {
            if (recipes[i].InputId == inputId && recipes[i].InputState == inputState)
            {
                recipe = recipes[i];
                return true;
            }
        }

        return false;
    }

    private bool IsPattyAlreadyCookingOrReady()
    {
        ProcessStation stove = FindStationByKey(StationKeyCookStove);
        if (stove == null)
            return false;
        if (!stove.IsBusy && !stove.HasOutputReady)
            return false;
        if (!stove.IsOwnedBy(assistantCarry))
            return false;

        ProcessStation.Recipe active = stove.ActiveRecipe;
        return active.InputId == IngredientId.BurgerPatty || active.OutputId == IngredientId.BurgerPatty;
    }

    private void TickCollectIngredient(float dt)
    {
        if (assistantCarry == null || !assistantCarry.CanAdd(1))
        {
            NoteAction("CollectAbortCarryFull");
            FinishActionToIdle(false);
            return;
        }

        // Drop burger-ingredient collection if the order is already satisfied/cancelled.
        if (IsBurgerPipelineIngredient(pendingIngredient) && !NeedsMoreBurgers())
        {
            NoteAction("CollectAbortOrderGone:" + pendingIngredient);
            FinishActionToIdle(false);
            return;
        }

        if (pendingIngredient == IngredientId.Potato && !NeedsMoreFries())
        {
            NoteAction("CollectAbortFriesOrderGone");
            FinishActionToIdle(false);
            return;
        }

        if (InventoryStock.EnsureExists().GetQuantity(pendingIngredient) <= 0)
        {
            NoteAction("CollectAbortEmpty:" + pendingIngredient);
            FinishActionToIdle(false);
            return;
        }

        if (hasMoveTarget)
            return;

        actionTimer -= dt;
        if (actionTimer > 0f)
            return;

        StorageStation storage = FindStorageFor(pendingIngredient);
        if (storage == null)
        {
            NoteAction("CollectAbortNoStorage");
            FinishActionToIdle(false);
            return;
        }

        int collected;
        StorageStation.CollectResult result = storage.TryCollect(pendingIngredient, assistantCarry, out collected);
        NoteAction("Collect:" + pendingIngredient + ":" + result + ":" + collected);
        FinishActionToIdle(false);
    }

    private static bool IsBurgerPipelineIngredient(IngredientId id)
    {
        return id == IngredientId.Plate
            || id == IngredientId.BurgerBun
            || id == IngredientId.Cheese
            || id == IngredientId.Lettuce
            || id == IngredientId.Tomato
            || id == IngredientId.BurgerPatty;
    }

    private ProcessStation FindFreeCookStove()
    {
        ProcessStation preferred = FindStationByKey(StationKeyCookStove);
        if (preferred != null
            && !preferred.IsBusy
            && !preferred.HasOutputReady
            && !PlayerPrepInteractor.IsPlayerUsingStation(preferred)
            && TryGetStationRecipe(preferred, IngredientId.BurgerPatty, IngredientState.Raw, out _))
            return preferred;

        ProcessStation[] stations = FindObjectsByType<ProcessStation>(FindObjectsSortMode.None);
        for (int i = 0; i < stations.Length; i++)
        {
            ProcessStation station = stations[i];
            if (station == null || station.Kind != ProcessStation.StationKind.Cook)
                continue;
            if (station.IsBusy || station.HasOutputReady)
                continue;
            if (PlayerPrepInteractor.IsPlayerUsingStation(station))
                continue;
            if (TryGetStationRecipe(station, IngredientId.BurgerPatty, IngredientState.Raw, out _))
                return station;
        }

        return null;
    }

    private ProcessStation FindFreeFryer()
    {
        ProcessStation fryer = FindStationByKey(StationKeyFryer);
        if (fryer == null || fryer.Kind != ProcessStation.StationKind.Fry)
            return null;
        if (fryer.IsBusy || fryer.HasOutputReady)
            return null;
        if (PlayerPrepInteractor.IsPlayerUsingStation(fryer))
            return null;
        if (!TryGetStationRecipe(fryer, IngredientId.Potato, IngredientState.Chopped, out _))
            return null;
        return fryer;
    }

    /// <summary>
    /// Assistant-owned fryer output is ready (or should be, via persistence when Kitchen is unloaded).
    /// Used for burn-timer priority — does not require free carry space.
    /// </summary>
    private bool HasAssistantFryerOutputReady()
    {
        if (assistantCarry == null)
            return false;

        if (IsKitchen())
        {
            ProcessStation fryer = FindStationByKey(StationKeyFryer);
            if (fryer == null || !fryer.HasOutputReady || fryer.IsBurnt)
                return false;
            if (!fryer.IsOwnedBy(assistantCarry))
                return false;
            return fryer.ActiveRecipe.OutputId == IngredientId.FrenchFries;
        }

        KitchenProcessPersistence persist = KitchenProcessPersistence.EnsureExists();
        KitchenProcessPersistence.ProcessRecord record = persist.Get(StationKeyFryer);
        if (record == null || record.OwnerIsPlayerCarry || record.IsBurnt)
            return false;
        if (record.OutputId != IngredientId.FrenchFries)
            return false;
        if (record.OutputReady)
            return true;

        float now = GameSession.EnsureExists().GameplayTime;
        return now >= record.StartGameplayTime + record.Duration;
    }

    private ProcessStation FindStationByKey(string stationKey)
    {
        if (string.IsNullOrEmpty(stationKey))
            return null;

        ProcessStation[] stations = FindObjectsByType<ProcessStation>(FindObjectsSortMode.None);
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i] != null && stations[i].StationKey == stationKey)
                return stations[i];
        }

        return null;
    }

    private BurgerAssemblyStation FindAssemblyStation()
    {
        return FindFirstObjectByType<BurgerAssemblyStation>();
    }

    private StorageStation FindStorageFor(IngredientId id)
    {
        StorageStation[] storages = FindObjectsByType<StorageStation>(FindObjectsSortMode.None);
        StorageStation best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < storages.Length; i++)
        {
            StorageStation storage = storages[i];
            if (storage == null || !storage.Collectable || !storage.Stores(id))
                continue;
            float dist = Vector3.Distance(transform.position, storage.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = storage;
            }
        }

        return best;
    }

    private bool ShouldReturnToCashier()
    {
        CustomerController[] customers = FindObjectsByType<CustomerController>(FindObjectsSortMode.None);
        for (int i = 0; i < customers.Length; i++)
        {
            CustomerController c = customers[i];
            if (c == null)
                continue;
            if (c.State == CustomerState.WalkingToCashier
                || c.State == CustomerState.WaitingAtCashier
                || c.State == CustomerState.Paying)
                return true;
        }

        return false;
    }

    private void BeginReturnToCashier()
    {
        hasMoveTarget = false;
        ReleaseClaims();
        EnterState(AssistantState.ReturningToCashier);
        NoteAction("ReturnCashier");
        if (IsRestaurant())
        {
            SetMoveTarget(cashierAssistPosition);
            return;
        }

        ApplyIdleVisual();
        TryRequestSceneChange("Restaurant", "FromKitchen", "GotoRestaurantForCashier");
    }

    private void TickCashierAssist(float dt)
    {
        if (!IsRestaurant())
        {
            ApplyIdleVisual();
            if (!ShouldReturnToCashier())
                FinishActionToIdle(false);
            else
                TryRequestSceneChange("Restaurant", "FromKitchen", "GotoRestaurantForCashier");
            return;
        }

        if (hasMoveTarget)
            return;

        if (state != AssistantState.AssistingPayment)
        {
            EnterState(AssistantState.AssistingPayment);
            NoteAction("AssistingPayment");
        }

        transform.position = cashierAssistPosition;
        ApplyIdleVisual();

        if (!ShouldReturnToCashier())
            FinishActionToIdle(false);
    }

    private ProcessStation FindClaimedStation()
    {
        if (string.IsNullOrEmpty(claimedStationKey))
            return null;

        ProcessStation[] stations = FindObjectsByType<ProcessStation>(FindObjectsSortMode.None);
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i] != null && stations[i].StationKey == claimedStationKey)
                return stations[i];
        }

        return null;
    }

    private void FinishActionToIdle(bool snapToIdle)
    {
        ReleaseClaims();
        EnterState(AssistantState.Idle);
        thinkTimer = 0.15f;
        hasMoveTarget = false;
        ApplyIdleVisual();
        if (snapToIdle)
            SnapToCurrentSceneIdle();
    }

    private void EnterState(AssistantState next)
    {
        state = next;
        stateEnteredAt = Time.time;
    }

    private void NoteAction(string action)
    {
        debugLastAction = action;
        debugActionCount++;
    }

    private bool TryRequestSceneChange(string sceneName, string spawnId, string reason)
    {
        if (Time.unscaledTime < nextSceneChangeAllowed)
            return false;

        SceneFader fader = SceneFader.EnsureExists();
        if (fader.IsTransitioning)
            return false;

        PlayerMovement player = FindFirstObjectByType<PlayerMovement>();
        if (player != null)
            PlayerSceneBridge.PrepareForSceneChange(player.transform.root.gameObject);

        nextSceneChangeAllowed = Time.unscaledTime + sceneChangeCooldown;
        NoteAction(reason);
        fader.FadeToScene(sceneName, spawnId);
        return true;
    }

    private void ReleaseClaims()
    {
        claimedCustomer = null;
        claimedCustomerId = -1;
        claimedStationKey = null;
        hasPendingRecipe = false;
        pendingRecipe = default;
    }

    private void SetMoveTarget(Vector3 target)
    {
        moveTarget = new Vector3(target.x, target.y, 0f);
        hasMoveTarget = true;
        ApplyWalkVisual();
    }

    private void TickMove(float dt)
    {
        Vector3 pos = transform.position;
        Vector3 next = Vector3.MoveTowards(pos, moveTarget, moveSpeed * dt);
        transform.position = next;
        if (spriteRenderer != null)
            spriteRenderer.flipX = next.x < pos.x;

        if (Vector3.Distance(next, moveTarget) <= arriveDistance)
            hasMoveTarget = false;
    }

    private void SnapToCurrentSceneIdle()
    {
        hasMoveTarget = false;
        if (IsRestaurant())
            transform.position = restaurantIdlePosition;
        else if (IsKitchen())
            transform.position = kitchenIdlePosition;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!enabledForLevel || state == AssistantState.Inactive)
            return;

        if (scene.name == CustomerManager.RestaurantSceneName)
        {
            NoteAction("SceneRestaurant");
            if (ShouldReturnToCashier())
            {
                EnterState(AssistantState.ReturningToCashier);
                SetMoveTarget(cashierAssistPosition);
            }
            else
            {
                transform.position = restaurantIdlePosition;
                FinishActionToIdle(false);
            }
        }
        else if (scene.name == "Kitchen")
        {
            NoteAction("SceneKitchen");
            transform.position = kitchenIdlePosition;
            if (state != AssistantState.ReturningToCashier && state != AssistantState.AssistingPayment)
                FinishActionToIdle(false);
        }
    }

    private void EnsureCarry()
    {
        if (assistantCarry != null)
            return;
        assistantCarry = GetComponent<PlayerCarryInventory>();
        if (assistantCarry == null)
            assistantCarry = gameObject.AddComponent<PlayerCarryInventory>();
    }

    private static bool IsRestaurant()
    {
        Scene scene = SceneManager.GetActiveScene();
        return scene.IsValid() && scene.name == CustomerManager.RestaurantSceneName;
    }

    private static bool IsKitchen()
    {
        Scene scene = SceneManager.GetActiveScene();
        return scene.IsValid() && scene.name == "Kitchen";
    }

    private void ApplyIdleVisual()
    {
        if (spriteRenderer != null && idleSprite != null)
            spriteRenderer.sprite = idleSprite;
        if (animator != null)
            animator.SetBool("IsWalking", false);
    }

    private void ApplyWalkVisual()
    {
        if (spriteRenderer != null && walkSprite != null)
            spriteRenderer.sprite = walkSprite;
        if (animator != null)
            animator.SetBool("IsWalking", true);
    }

    private void ApplyWorkVisual()
    {
        if (spriteRenderer != null && workSprite != null)
            spriteRenderer.sprite = workSprite;
        else
            ApplyIdleVisual();
    }
}
