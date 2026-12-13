using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Drives level objectives, order generation plans, completion checks, and assistant spawn.
/// Lives on GameSession so it survives Restaurant/Kitchen transitions.
/// </summary>
public class LevelDirector : MonoBehaviour
{
    public static LevelDirector Instance { get; private set; }

    [SerializeField] private LevelCatalog catalog;
    [SerializeField] private MenuData menu;

    private LevelDefinition currentDefinition;
    private int customersSpawnedThisLevel;
    private int customersPaidThisLevel;
    private int customersLeftThisLevel;
    private int customersAbandonedThisLevel;
    private int burgersDeliveredThisLevel;
    private int sodasDeliveredThisLevel;
    private int friesDeliveredThisLevel;
    private bool levelCompleteShown;
    private bool levelFailedShown;
    private bool levelActive;
    private bool applyingPendingStart;
    private bool pendingRestartAfterRestaurantLoad;
    private int pendingRestartLevelNumber = 1;
    private readonly Queue<List<OrderLine>> plannedOrders = new Queue<List<OrderLine>>();
    private int levelStartSatisfaction;

    public LevelDefinition CurrentDefinition => currentDefinition;
    public bool LevelActive => levelActive;
    /// <summary>True while the level accepts spawns, orders, payments, and scoring.</summary>
    public bool AllowsGameplay => levelActive && !levelCompleteShown && !levelFailedShown;
    public bool LevelFailed => levelFailedShown;
    public int CustomersSpawnedThisLevel => customersSpawnedThisLevel;
    public int CustomersPaidThisLevel => customersPaidThisLevel;
    public int CustomersLeftThisLevel => customersLeftThisLevel;
    public int CustomersAbandonedThisLevel => customersAbandonedThisLevel;
    public int TotalCustomersThisLevel => currentDefinition != null ? Mathf.Max(0, currentDefinition.totalCustomers) : 0;
    public int RemainingCustomersToSpawn
    {
        get
        {
            if (currentDefinition == null)
                return 0;
            return Mathf.Max(0, currentDefinition.totalCustomers - customersSpawnedThisLevel);
        }
    }

    public event System.Action<LevelDefinition, int> LevelCompleted;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        ResolveMenuAndCatalog();
    }

    private void OnEnable()
    {
        if (Instance != this)
            return;

        // Late Main Menu Play: director already ran Start and survives the load.
        // sceneLoaded gives a reliable Restaurant-only chance to apply the request.
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        SceneManager.sceneLoaded += HandleSceneLoaded;
    }

    private void OnDisable()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
    }

    private void ResolveMenuAndCatalog()
    {
        if (menu == null)
        {
            menu = Resources.Load<MenuData>("Menu");
            if (menu == null && OrderManager.Instance != null)
                menu = OrderManager.Instance.Menu;
            if (menu == null)
            {
                OrderManager orders = FindFirstObjectByType<OrderManager>();
                if (orders != null)
                    menu = orders.Menu;
            }
        }

        if (catalog == null)
            catalog = Resources.Load<LevelCatalog>("LevelCatalog");
        if (catalog == null && GameSession.Instance != null)
            catalog = GameSession.Instance.LevelCatalog;
    }

    public void Configure(LevelCatalog levelCatalog, MenuData menuData)
    {
        if (levelCatalog != null)
            catalog = levelCatalog;
        if (menuData != null)
            menu = menuData;
    }

    private void OnDestroy()
    {
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        if (Instance == this)
            Instance = null;
    }

    public static LevelDirector EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameSession session = GameSession.EnsureExists();
        LevelDirector existing = session.GetComponent<LevelDirector>();
        if (existing != null)
            return existing;

        return session.gameObject.AddComponent<LevelDirector>();
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (Instance != this)
            return;
        if (!scene.IsValid() || scene.name != CustomerManager.RestaurantSceneName)
            return;

        if (TryApplyPendingRestart())
            return;

        if (!TryApplyPendingStartNewGame())
            TryApplyPendingContinueSave();
    }

    private void Start()
    {
        ResolveMenuAndCatalog();

        // Pending Main Menu request wins over levelActive — do not silently skip it.
        if (TryApplyPendingStartNewGame())
            return;
        if (TryApplyPendingContinueSave())
            return;

        if (levelActive)
            return;

        BeginLevel(GameSession.EnsureExists().CurrentLevel);
    }

    /// <summary>
    /// Consumes a Main Menu new-game request exactly once while Restaurant is active.
    /// Safe from Start and sceneLoaded; no-ops on MainMenu/Kitchen/no pending/re-entry.
    /// </summary>
    public bool TryApplyPendingStartNewGame()
    {
        if (applyingPendingStart)
            return false;
        if (!CampaignEntry.PendingStartNewGame)
            return false;

        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || active.name != CustomerManager.RestaurantSceneName)
            return false;

        // Consume before apply so a nested/re-entrant call cannot start twice.
        if (!CampaignEntry.ConsumePendingStartNewGame())
            return false;

        applyingPendingStart = true;
        try
        {
            StartNewGame();
        }
        finally
        {
            applyingPendingStart = false;
        }

        return true;
    }

    /// <summary>
    /// Continues a saved campaign without resetting upgrades/money.
    /// </summary>
    public bool TryApplyPendingContinueSave()
    {
        if (applyingPendingStart)
            return false;
        if (!CampaignEntry.PendingContinueSave)
            return false;

        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || active.name != CustomerManager.RestaurantSceneName)
            return false;

        if (!CampaignEntry.ConsumePendingContinueSave())
            return false;

        applyingPendingStart = true;
        try
        {
            GameSaveSystem.LoadIntoCache();
            GameSaveSystem.ApplyToRuntime();
            InventoryStock.EnsureExists().ResetToStartingStock();
            DirtyTableTracker.EnsureExists().ClearAll();
            DirtyPlateTracker.EnsureExists().ClearAll();
            CustomerManager.EnsureExists().ClearAllForNewGame();
            CustomerSpawner spawnerForClear = FindFirstObjectByType<CustomerSpawner>();
            if (spawnerForClear != null)
                spawnerForClear.ClearAllSeatReservations();
            OrderManager orders = OrderManager.Instance;
            if (orders != null)
                orders.ClearAllForNewGame();
            int level = Mathf.Max(1, GameSession.EnsureExists().CurrentLevel);
            BeginLevel(level);
        }
        finally
        {
            applyingPendingStart = false;
        }

        return true;
    }

    private void Update()
    {
        if (!levelActive || levelCompleteShown || levelFailedShown || currentDefinition == null)
            return;

        if (TryFailLevelFromRuntimeState())
            return;

        if (IsLevelCompleteNow())
            CompleteLevel();
    }

    public void BeginLevel(int levelNumber)
    {
        GameSession session = GameSession.EnsureExists();
        session.SetLevel(levelNumber);
        currentDefinition = catalog != null ? catalog.GetLevel(levelNumber) : null;
        customersSpawnedThisLevel = 0;
        customersPaidThisLevel = 0;
        customersLeftThisLevel = 0;
        customersAbandonedThisLevel = 0;
        burgersDeliveredThisLevel = 0;
        sodasDeliveredThisLevel = 0;
        friesDeliveredThisLevel = 0;
        levelCompleteShown = false;
        levelFailedShown = false;
        levelActive = true;
        levelStartSatisfaction = session.SatisfactionScore;
        session.BeginLevelEconomyTracking();
        plannedOrders.Clear();
        BuildOrderPlan();
        OctopusAssistant.SyncForLevel(currentDefinition);

        LevelCompleteUI completeUi = LevelCompleteUI.Instance;
        if (completeUi != null)
            completeUi.Hide();
        GameOverUI gameOverUi = GameOverUI.Instance;
        if (gameOverUi != null)
            gameOverUi.Hide();

        // Reset Patrick once-per-level allowance before any new spawns for this level.
        // Does not create a spawner; Kitchen↔Restaurant restores do not call BeginLevel.
        CustomerSpawner spawner = FindFirstObjectByType<CustomerSpawner>();
        if (spawner != null)
            spawner.ResetSkinSelectionForNewLevel();
    }

    public void StartNewGame()
    {
        GameSession session = GameSession.EnsureExists();
        session.ResetForNewGame();
        InventoryStock.EnsureExists().ResetToStartingStock();
        IngredientQualityService.EnsureExists().ResetAll();
        DirtyTableTracker.EnsureExists().ClearAll();
        DirtyPlateTracker.EnsureExists().ClearAll();
        CustomerManager.EnsureExists().ClearAllForNewGame();
        CustomerSpawner spawnerForClear = FindFirstObjectByType<CustomerSpawner>();
        if (spawnerForClear != null)
            spawnerForClear.ClearAllSeatReservations();
        OrderManager orders = OrderManager.Instance;
        if (orders != null)
            orders.ClearAllForNewGame();
        BeginLevel(1);
    }

    /// <summary>
    /// Restart the active campaign level without resetting campaign progress or jumping to Level 1.
    /// Restores money to the level-start snapshot so bankruptcy Retry does not instantly re-fail.
    /// If the player is in Kitchen, returns to Restaurant first, then begins the same level.
    /// </summary>
    public void RestartCurrentLevel()
    {
        GameSession session = GameSession.EnsureExists();
        int level = Mathf.Max(1, session.CurrentLevel);

        LevelCompleteUI completeUi = LevelCompleteUI.Instance;
        if (completeUi != null)
            completeUi.Hide();
        GameOverUI gameOverUi = GameOverUI.Instance;
        if (gameOverUi != null)
            gameOverUi.Hide();

        // Critical: bankrupt failures leave Money at $0. Without this restore,
        // BeginLevel → Update → TryFailLevelFromRuntimeState instantly shows Game Over again.
        session.RestoreMoneyForLevelRestart();

        ClearTransientGameplayState();

        Scene active = SceneManager.GetActiveScene();
        if (!active.IsValid() || active.name != CustomerManager.RestaurantSceneName)
        {
            pendingRestartAfterRestaurantLoad = true;
            pendingRestartLevelNumber = level;
            SceneFader.EnsureExists().FadeToScene(CustomerManager.RestaurantSceneName, null);
            return;
        }

        ApplyRestartInRestaurant(level);
    }

    private bool TryApplyPendingRestart()
    {
        if (!pendingRestartAfterRestaurantLoad)
            return false;

        pendingRestartAfterRestaurantLoad = false;
        ApplyRestartInRestaurant(Mathf.Max(1, pendingRestartLevelNumber));
        return true;
    }

    private void ApplyRestartInRestaurant(int level)
    {
        ClearTransientGameplayState();
        BeginLevel(level);
    }

    /// <summary>
    /// Clears customers, orders, dirty tables/plates, kitchen processes, carry, and seats.
    /// Safe to call from Restaurant or Kitchen (spawner may be missing in Kitchen).
    /// </summary>
    private void ClearTransientGameplayState()
    {
        InventoryStock stock = InventoryStock.EnsureExists();
        stock.ResetToStartingStock();
        if (stock.Carry != null)
            stock.Carry.Clear();

        DirtyTableTracker.EnsureExists().ClearAll();
        DirtyPlateTracker.EnsureExists().ClearAll();
        CustomerManager.EnsureExists().ClearAllForNewGame();
        KitchenProcessPersistence.EnsureExists().ClearAll();

        ProcessStation[] stations = FindObjectsByType<ProcessStation>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < stations.Length; i++)
        {
            if (stations[i] != null)
                stations[i].ForceClearForLevelRestart();
        }

        CustomerController[] leftovers = FindObjectsByType<CustomerController>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < leftovers.Length; i++)
        {
            if (leftovers[i] != null)
                Destroy(leftovers[i].gameObject);
        }

        CustomerSpawner spawnerForClear = FindFirstObjectByType<CustomerSpawner>();
        if (spawnerForClear != null)
            spawnerForClear.ResetRuntimeForLevelRestart();

        OrderManager orders = OrderManager.Instance;
        if (orders != null)
            orders.ClearAllForNewGame();
    }

    public bool CanSpawnMoreCustomers()
    {
        if (!AllowsGameplay)
            return false;
        if (currentDefinition == null)
            return true;
        return customersSpawnedThisLevel < currentDefinition.totalCustomers;
    }

    public void NotifyCustomerSpawned()
    {
        if (!AllowsGameplay)
            return;
        customersSpawnedThisLevel++;
    }

    public void NotifyCustomerPaid()
    {
        if (!AllowsGameplay)
            return;
        customersPaidThisLevel++;
    }

    public void NotifyCustomerLeft()
    {
        if (levelFailedShown)
            return;
        customersLeftThisLevel++;
    }

    /// <summary>
    /// Dissatisfied walk-out. Counts toward visit resolution without counting as paid.
    /// </summary>
    public void NotifyCustomerAbandoned()
    {
        if (levelCompleteShown || levelFailedShown)
            return;
        customersAbandonedThisLevel++;
        TryFailLevelFromRuntimeState();
    }

    /// <summary>
    /// Called after money changes so bankruptcy can end the level immediately.
    /// </summary>
    public void NotifyEconomyChanged()
    {
        if (!AllowsGameplay)
            return;
        TryFailLevelFromRuntimeState();
    }

    public void NotifyProductsDelivered(int burgers, int sodas, int fries)
    {
        burgersDeliveredThisLevel += Mathf.Max(0, burgers);
        sodasDeliveredThisLevel += Mathf.Max(0, sodas);
        friesDeliveredThisLevel += Mathf.Max(0, fries);
    }

    public List<OrderLine> TakeNextPlannedOrder()
    {
        if (plannedOrders.Count > 0)
            return plannedOrders.Dequeue();
        return GenerateFallbackOrder();
    }

    public LevelSpawnSettings GetSpawnSettingsOrFallback()
    {
        if (currentDefinition != null)
            return currentDefinition.ToSpawnSettings();
        return GameSession.EnsureExists().GetSpawnSettings();
    }

    /// <summary>True when the active definition is the last production campaign level.</summary>
    public bool IsFinalCampaignLevel
    {
        get
        {
            if (currentDefinition == null || catalog == null)
                return false;
            if (!catalog.IsCampaignLevel(currentDefinition))
                return false;
            return !catalog.HasNextCampaignLevel(currentDefinition.levelNumber);
        }
    }

    public void ContinueToNextLevel()
    {
        // Failed levels must never unlock the next campaign level.
        if (levelFailedShown)
            return;

        if (catalog == null)
            ResolveMenuAndCatalog();

        int current = GameSession.EnsureExists().CurrentLevel;
        if (catalog != null && !catalog.HasNextCampaignLevel(current))
            return;

        int next = current + 1;
        if (catalog != null && catalog.GetExactLevel(next) == null)
            return;

        BeginLevel(next);
    }

    /// <summary>
    /// Failure: strict majority of customers abandoned, or money reaches $0 (bankrupt).
    /// One abandon never fails a 2-customer level; both must walk out.
    /// </summary>
    private bool TryFailLevelFromRuntimeState()
    {
        if (!AllowsGameplay || currentDefinition == null)
            return false;

        if (GameSession.EnsureExists().Money <= 0f)
        {
            FailLevel("You ran out of money.");
            return true;
        }

        int total = Mathf.Max(0, currentDefinition.totalCustomers);
        if (total > 0 && customersAbandonedThisLevel * 2 > total)
        {
            FailLevel("Too many unhappy customers left.");
            return true;
        }

        return false;
    }

    private void FailLevel(string reason)
    {
        if (levelFailedShown || levelCompleteShown)
            return;

        levelFailedShown = true;
        levelActive = false;

        LevelCompleteUI completeUi = LevelCompleteUI.Instance;
        if (completeUi != null)
            completeUi.Hide();

        GameOverUI.EnsureExists().Show(reason);
    }

    private bool IsLevelCompleteNow()
    {
        if (currentDefinition == null)
            return false;

        int total = currentDefinition.totalCustomers;
        if (customersSpawnedThisLevel < total)
            return false;

        // Every customer must finish their visit (leave). Paid and abandoned are
        // mutually exclusive resolutions — abandoned walk-outs never call NotifyCustomerPaid.
        if (customersLeftThisLevel < total)
            return false;
        if (customersPaidThisLevel + customersAbandonedThisLevel < total)
            return false;

        if (currentDefinition.enforceExactTotals)
        {
            if (burgersDeliveredThisLevel < currentDefinition.requiredTotalBurgers)
                return false;
            if (sodasDeliveredThisLevel < currentDefinition.requiredTotalSodas)
                return false;
            if (friesDeliveredThisLevel < currentDefinition.requiredTotalFries)
                return false;
        }

        if (DirtyTableTracker.EnsureExists().DirtyCount > 0)
            return false;

        // No live customers remaining.
        if (CustomerManager.EnsureExists().CountLiveOrPending() > 0)
            return false;

        return true;
    }

    /// <summary>Short remaining-objective hint for HUD (empty when complete or inactive).</summary>
    public string BuildRemainingObjectivesHint()
    {
        if (!AllowsGameplay || currentDefinition == null)
            return string.Empty;

        int total = currentDefinition.totalCustomers;
        var parts = new List<string>();

        int remainingArrivals = Mathf.Max(0, total - customersSpawnedThisLevel);
        if (remainingArrivals > 0)
            parts.Add(remainingArrivals + " still arriving");

        int unresolved = Mathf.Max(0, total - (customersPaidThisLevel + customersAbandonedThisLevel));
        if (unresolved > 0)
            parts.Add(unresolved + " still in restaurant");

        if (currentDefinition.enforceExactTotals)
        {
            int needB = Mathf.Max(0, currentDefinition.requiredTotalBurgers - burgersDeliveredThisLevel);
            int needS = Mathf.Max(0, currentDefinition.requiredTotalSodas - sodasDeliveredThisLevel);
            int needF = Mathf.Max(0, currentDefinition.requiredTotalFries - friesDeliveredThisLevel);
            if (needB > 0)
                parts.Add("burgers " + burgersDeliveredThisLevel + "/" + currentDefinition.requiredTotalBurgers);
            if (needS > 0)
                parts.Add("sodas " + sodasDeliveredThisLevel + "/" + currentDefinition.requiredTotalSodas);
            if (needF > 0)
                parts.Add("fries " + friesDeliveredThisLevel + "/" + currentDefinition.requiredTotalFries);
        }

        int dirty = DirtyTableTracker.EnsureExists().DirtyCount;
        if (dirty > 0)
            parts.Add("dirty tables " + dirty);

        if (parts.Count == 0)
            return string.Empty;
        return "Need: " + string.Join(" · ", parts);
    }

    /// <summary>
    /// Beginner-friendly next-step hint for Level 1 onboarding. Empty outside Level 1
    /// or when the level is inactive/complete.
    /// </summary>
    public string BuildOnboardingHint()
    {
        if (!AllowsGameplay || currentDefinition == null)
            return string.Empty;
        if (currentDefinition.levelNumber != 1)
            return string.Empty;

        CustomerController[] customers = Object.FindObjectsByType<CustomerController>(FindObjectsSortMode.None);
        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        OrderManager orders = OrderManager.Instance;

        bool waitingForOrder = false;
        bool waitingForFood = false;
        CustomerOrder waitingOrder = null;
        for (int i = 0; i < customers.Length; i++)
        {
            CustomerController c = customers[i];
            if (c == null)
                continue;
            if (c.NeedsOrderRegistration)
                waitingForOrder = true;
            if (c.IsWaitingForFood)
            {
                waitingForFood = true;
                if (orders != null)
                    waitingOrder = orders.GetOrderForCustomerId(c.CustomerId);
            }
        }

        int dirty = DirtyTableTracker.EnsureExists().DirtyCount;
        if (dirty > 0)
            return "Clean dirty tables so new customers can sit.";

        if (waitingForOrder)
            return "Talk to the customer to take their order.";

        if (waitingForFood && waitingOrder != null)
        {
            bool needBurger = waitingOrder.GetOutstandingQuantity("krabby_patty") > 0;
            bool needSoda = waitingOrder.GetOutstandingQuantity("seafoam_soda") > 0;
            bool needFries = waitingOrder.GetOutstandingQuantity("coral_fries") > 0;

            bool hasBurger = carry != null && carry.Has(IngredientId.AssembledBurger, IngredientState.Cooked);
            bool hasSoda = carry != null && carry.Has(IngredientId.Soda, IngredientState.Raw);
            bool hasFries = carry != null && carry.Has(IngredientId.FrenchFries, IngredientState.Cooked);
            bool hasPlate = carry != null
                && (carry.Has(IngredientId.Plate, IngredientState.Raw)
                    || carry.Has(IngredientId.Plate, IngredientState.Washed));

            if ((needBurger && hasBurger && hasPlate) || (needSoda && hasSoda) || (needFries && hasFries))
                return "Walk to the customer and deliver the ready food.";

            if (needBurger && !hasBurger)
                return "Cook a patty, then assemble a Krabby Patty on a clean plate.";
            if (needFries && !hasFries)
                return "Wash, chop, and fry a potato for Coral Fries.";
            if (needSoda && !hasSoda)
                return "Grab a Seafoam Soda from the soda station.";
            if (needBurger && hasBurger && !hasPlate)
                return "Carry a clean plate with the Krabby Patty to deliver it.";
        }

        if (customersSpawnedThisLevel <= 0)
            return "Customers are on the way — explore the kitchen stations.";

        string objectives = BuildRemainingObjectivesHint();
        if (!string.IsNullOrEmpty(objectives))
            return objectives.Replace("Need: ", "Next: ");

        return "Keep customers happy and finish the remaining orders.";
    }

    private void CompleteLevel()
    {
        if (levelCompleteShown || levelFailedShown)
            return;

        // Majority abandonment must never present as a successful unlock.
        if (TryFailLevelFromRuntimeState())
            return;

        levelCompleteShown = true;
        levelActive = false;
        GameSession session = GameSession.EnsureExists();
        int satisfactionDelta = session.SatisfactionScore - levelStartSatisfaction;
        int stars = currentDefinition != null
            ? currentDefinition.EvaluateStars(satisfactionDelta)
            : 1;
        int levelNum = currentDefinition != null ? currentDefinition.levelNumber : session.CurrentLevel;
        bool campaignDone = IsFinalCampaignLevel;
        if (!campaignDone)
            session.NotifyLevelUnlocked(levelNum + 1);
        else
            session.NotifyLevelUnlocked(levelNum);

        GameSaveSystem.RecordLevelResult(new GameSaveSystem.LevelResultRecord
        {
            LevelNumber = levelNum,
            Stars = stars,
            RevenueEarned = session.LevelRevenueEarned,
            MoneySpent = session.LevelMoneySpent,
            FinalBalance = session.Money,
            CustomersServed = customersPaidThisLevel,
            CustomersAbandoned = customersAbandonedThisLevel,
            SatisfactionScore = session.SatisfactionScore,
            CampaignComplete = campaignDone,
            CompletedUnix = System.DateTimeOffset.UtcNow.ToUnixTimeSeconds()
        });
        GameSaveSystem.SaveNow();

        LevelCompleted?.Invoke(currentDefinition, stars);
        GameOverUI gameOverUi = GameOverUI.Instance;
        if (gameOverUi != null)
            gameOverUi.Hide();
        LevelCompleteUI.EnsureExists().ShowResults(
            currentDefinition,
            stars,
            satisfactionDelta,
            session.LevelRevenueEarned,
            session.LevelMoneySpent,
            session.Money,
            customersPaidThisLevel,
            customersAbandonedThisLevel,
            session.SatisfactionScore,
            campaignDone);
    }

    private void BuildOrderPlan()
    {
        plannedOrders.Clear();
        if (currentDefinition == null || menu == null)
            return;

        FoodItemData burger = menu.GetItemById("krabby_patty");
        FoodItemData soda = menu.GetItemById("seafoam_soda");
        FoodItemData fries = menu.GetItemById("coral_fries");

        int n = currentDefinition.totalCustomers;
        int[] burgers = new int[n];
        int[] sodas = new int[n];
        int[] friesQty = new int[n];

        if (currentDefinition.enforceExactTotals)
        {
            DistributeExact(burgers, currentDefinition.requiredTotalBurgers,
                currentDefinition.minBurgersPerCustomer, currentDefinition.maxBurgersPerCustomer);
            DistributeExact(sodas, currentDefinition.requiredTotalSodas,
                currentDefinition.minSodasPerCustomer, currentDefinition.maxSodasPerCustomer);
            DistributeExact(friesQty, currentDefinition.requiredTotalFries,
                currentDefinition.minFriesPerCustomer, currentDefinition.maxFriesPerCustomer);
        }
        else
        {
            for (int i = 0; i < n; i++)
            {
                burgers[i] = Random.Range(currentDefinition.minBurgersPerCustomer, currentDefinition.maxBurgersPerCustomer + 1);
                sodas[i] = Random.Range(currentDefinition.minSodasPerCustomer, currentDefinition.maxSodasPerCustomer + 1);
                friesQty[i] = Random.Range(currentDefinition.minFriesPerCustomer, currentDefinition.maxFriesPerCustomer + 1);
            }
        }

        for (int i = 0; i < n; i++)
        {
            // Global order rules: burger 0 or 1; soda/fries 0 or 1–3 when included.
            int burgerQty = Mathf.Clamp(burgers[i], 0, 1);
            int sodaQty = sodas[i] <= 0 ? 0 : Mathf.Clamp(sodas[i], 1, 3);
            int friesAmount = friesQty[i] <= 0 ? 0 : Mathf.Clamp(friesQty[i], 1, 3);

            // Honor level-authored unlock / fries restriction (e.g. Level 2 max fries = 0).
            if (currentDefinition.maxBurgersPerCustomer <= 0)
                burgerQty = 0;
            if (currentDefinition.maxSodasPerCustomer <= 0)
                sodaQty = 0;
            if (currentDefinition.maxFriesPerCustomer <= 0)
                friesAmount = 0;
            else
                friesAmount = Mathf.Min(friesAmount, currentDefinition.maxFriesPerCustomer);
            if (currentDefinition.maxSodasPerCustomer > 0)
                sodaQty = Mathf.Min(sodaQty, currentDefinition.maxSodasPerCustomer);

            List<OrderLine> lines = new List<OrderLine>();
            int levelNum = currentDefinition.levelNumber;
            if (burgerQty > 0 && burger != null && burger.IsUnlocked(levelNum))
                lines.Add(new OrderLine(burger, 1));
            if (sodaQty > 0 && soda != null && soda.IsUnlocked(levelNum))
                lines.Add(new OrderLine(soda, sodaQty));
            if (friesAmount > 0 && fries != null && fries.IsUnlocked(levelNum))
                lines.Add(new OrderLine(fries, friesAmount));
            if (lines.Count == 0 && soda != null && soda.IsUnlocked(levelNum))
                lines.Add(new OrderLine(soda, 1));
            else if (lines.Count == 0 && burger != null && burger.IsUnlocked(levelNum))
                lines.Add(new OrderLine(burger, 1));
            plannedOrders.Enqueue(lines);
        }
    }

    private static void DistributeExact(int[] slots, int total, int minPer, int maxPer)
    {
        for (int i = 0; i < slots.Length; i++)
            slots[i] = minPer;

        int used = minPer * slots.Length;
        int remaining = total - used;
        if (remaining < 0)
        {
            // Totals incompatible with mins; clamp to mins and stop.
            return;
        }

        int guard = 0;
        while (remaining > 0 && guard < 10000)
        {
            guard++;
            int idx = Random.Range(0, slots.Length);
            if (slots[idx] >= maxPer)
                continue;
            slots[idx]++;
            remaining--;
        }
    }

    private List<OrderLine> GenerateFallbackOrder()
    {
        List<OrderLine> lines = new List<OrderLine>();
        if (menu == null)
            return lines;

        FoodItemData soda = menu.GetItemById("seafoam_soda");
        if (soda != null)
            lines.Add(new OrderLine(soda, 1));
        return lines;
    }
}
