using UnityEngine;

[RequireComponent(typeof(CustomerMovement))]
public class CustomerController : MonoBehaviour
{
    [Header("Patience")]
    [SerializeField, Min(0f)] private float dissatisfactionMoneyPenalty = 5f;
    [SerializeField, Min(0)] private int dissatisfactionScorePenalty = 1;

    [Header("Timing")]
    [SerializeField, Min(0.05f)] private float sitBeforeReadyDuration = 0.35f;
    [SerializeField, Min(0.25f)] private float orderRegistrationDuration = 1.4f;
    [SerializeField, Min(0.1f)] private float receiveFoodDuration = 0.8f;
    [Tooltip("How long the customer stays seated eating after receiving food.")]
    [SerializeField, Min(0.5f)] private float eatDuration = 5f;
    [SerializeField, Min(0.1f)] private float payDuration = 0.85f;
    [SerializeField, Min(0.5f)] private float dissatisfactionFlashDuration = 1f;

    private CustomerMovement movement;
    private CustomerSpawner spawner;
    private Transform exitPoint;
    private Transform reservedSeat;
    private CustomerSeatReservation seatReservation;
    private CustomerOverheadDisplay overhead;
    private CustomerSkinApplier skinApplier;
    private SpriteRenderer[] bodySprites;

    private CustomerState state = CustomerState.Entering;
    private bool waitingForArrival;
    private CustomerOrder order;
    private float phaseTimer;
    private bool leftRestaurant;
    private bool preserveOnDestroy;
    private Color[] originalSpriteColors;
    private bool flashingRed;

    private int customerId;
    private int seatIndex = -1;
    private string tableLabel = "";
    private float maxPatienceSeconds = 120f;
    private float patienceDeadlineGameplay = -1f;
    private float maxRegistrationPatienceSeconds = 90f;
    private float registrationPatienceDeadlineGameplay = -1f;
    private bool hasRegisteredOrder;
    private bool hasReceivedFood;
    private bool hasPaid;
    private bool isRegisteringOrder;
    private float registrationProgress;
    private float registrationPatiencePausedRemaining = -1f;
    private int dirtySeatIndex = -1;

    public int CustomerId => customerId;
    public CustomerState State => state;
    public Transform ReservedSeat => reservedSeat;
    public int SeatIndex => seatIndex;
    public string TableLabel => tableLabel;
    public CustomerOrder Order => order;
    public bool HasRegisteredOrder => hasRegisteredOrder;
    public bool HasReceivedFood => hasReceivedFood;
    public float MaxPatience => maxPatienceSeconds;
    public float PatienceDeadlineGameplay => patienceDeadlineGameplay;
    public float MaxRegistrationPatience => maxRegistrationPatienceSeconds;
    public float PatienceRemaining
    {
        get
        {
            if (patienceDeadlineGameplay < 0f)
                return maxPatienceSeconds;
            return Mathf.Max(0f, patienceDeadlineGameplay - GameSession.EnsureExists().GameplayTime);
        }
    }
    public float PatienceNormalized => maxPatienceSeconds > 0f ? Mathf.Clamp01(PatienceRemaining / maxPatienceSeconds) : 0f;
    /// <summary>True when food-wait patience has entered the late warning window.</summary>
    public bool IsOrderLate
    {
        get
        {
            if (IsPatienceDisabledForLevel())
                return false;
            if (!IsWaitingForFood || patienceDeadlineGameplay < 0f)
                return false;
            return PatienceNormalized <= 0.35f;
        }
    }
    public bool IsRegistrationLate
    {
        get
        {
            if (IsPatienceDisabledForLevel())
                return false;
            if (!NeedsOrderRegistration || registrationPatienceDeadlineGameplay < 0f)
                return false;
            return RegistrationPatienceNormalized <= 0.35f;
        }
    }
    public float RegistrationPatienceDeadlineGameplay => registrationPatienceDeadlineGameplay;
    public float RegistrationPatienceRemaining
    {
        get
        {
            if (isRegisteringOrder && registrationPatiencePausedRemaining >= 0f)
                return registrationPatiencePausedRemaining;
            if (registrationPatienceDeadlineGameplay < 0f)
                return maxRegistrationPatienceSeconds;
            return Mathf.Max(0f, registrationPatienceDeadlineGameplay - GameSession.EnsureExists().GameplayTime);
        }
    }
    public float RegistrationPatienceNormalized =>
        maxRegistrationPatienceSeconds > 0f
            ? Mathf.Clamp01(RegistrationPatienceRemaining / maxRegistrationPatienceSeconds)
            : 0f;
    public bool NeedsOrderRegistration => state == CustomerState.WaitingForOrderRegistration && !hasRegisteredOrder;
    public bool IsWaitingForFood => state == CustomerState.WaitingForFood;
    public bool IsEating => state == CustomerState.Eating;
    public bool IsRegisteringOrder => isRegisteringOrder && NeedsOrderRegistration;
    public bool HasPaid => hasPaid;
    public int DirtySeatIndex => dirtySeatIndex;
    public float RegistrationProgress => Mathf.Clamp01(registrationProgress);
    public float OrderRegistrationDuration => orderRegistrationDuration;
    public float EatDuration => eatDuration;
    public string SkinId => skinApplier != null ? skinApplier.ActiveSkinId : string.Empty;

    private OrderManager Orders => OrderManager.Instance != null
        ? OrderManager.Instance
        : (spawner != null ? spawner.OrderManager : null);

    private void Awake()
    {
        movement = GetComponent<CustomerMovement>();
        overhead = GetComponent<CustomerOverheadDisplay>();
        if (overhead == null)
            overhead = gameObject.AddComponent<CustomerOverheadDisplay>();
        skinApplier = GetComponent<CustomerSkinApplier>();
        if (skinApplier == null)
            skinApplier = gameObject.AddComponent<CustomerSkinApplier>();
        RefreshBodySprites();
    }

    /// <summary>Called after a skin is applied so flash colors and animator bindings stay correct.</summary>
    public void NotifySkinApplied()
    {
        if (skinApplier == null)
            skinApplier = GetComponent<CustomerSkinApplier>();
        if (movement != null)
            movement.RefreshAnimatorBinding();
        RefreshBodySprites();
        SyncRecord();
    }

    private void RefreshBodySprites()
    {
        bodySprites = GetComponentsInChildren<SpriteRenderer>(true);
        CacheSpriteColors();
    }

    private void OnEnable()
    {
        if (movement != null)
            movement.Arrived += HandleArrived;
    }

    private void OnDisable()
    {
        if (movement != null)
            movement.Arrived -= HandleArrived;
    }

    public void BeginVisit(CustomerSpawner owner, Transform orderStand, Transform counterVisual)
    {
        CustomerManager manager = CustomerManager.EnsureExists();
        customerId = manager.AllocateCustomerId();
        spawner = owner;
        exitPoint = owner != null && owner.SpawnPoint != null ? owner.SpawnPoint : null;
        reservedSeat = null;
        seatIndex = -1;
        tableLabel = "";
        order = null;
        hasRegisteredOrder = false;
        hasReceivedFood = false;
        hasPaid = false;
        isRegisteringOrder = false;
        registrationProgress = 0f;
        leftRestaurant = false;
        preserveOnDestroy = false;
        flashingRed = false;
        dirtySeatIndex = -1;
        patienceDeadlineGameplay = -1f;
        registrationPatienceDeadlineGameplay = -1f;
        maxPatienceSeconds = GameSession.EnsureExists().GetPatienceForCurrentLevel();
        maxRegistrationPatienceSeconds = GameSession.EnsureExists().GetRegistrationPatienceForCurrentLevel();
        phaseTimer = 0f;

        gameObject.name = "Customer " + customerId;
        manager.CreateRecord(customerId, gameObject.name);
        manager.BindController(this);

        SetState(CustomerState.Entering);
        BeginSearchingForTable();
        SyncRecord();
    }

    /// <summary>
    /// Rebuilds a seated/waiting customer after the Restaurant scene reloads.
    /// </summary>
    public void RestoreFromRecord(CustomerSpawner owner, CustomerRuntimeRecord record, Transform seat)
    {
        CustomerManager manager = CustomerManager.EnsureExists();
        customerId = record.CustomerId;
        spawner = owner;
        exitPoint = owner != null && owner.SpawnPoint != null ? owner.SpawnPoint : null;
        reservedSeat = seat;
        seatIndex = record.SeatIndex;
        tableLabel = record.TableLabel;
        hasRegisteredOrder = record.HasRegisteredOrder;
        hasReceivedFood = record.HasReceivedFood;
        hasPaid = record.HasPaid;
        dirtySeatIndex = record.DirtySeatIndex;
        maxPatienceSeconds = record.MaxPatienceSeconds;
        patienceDeadlineGameplay = record.PatienceDeadlineGameplay;
        maxRegistrationPatienceSeconds = record.MaxRegistrationPatienceSeconds > 0f
            ? record.MaxRegistrationPatienceSeconds
            : GameSession.EnsureExists().GetRegistrationPatienceForCurrentLevel();
        registrationPatienceDeadlineGameplay = record.RegistrationPatienceDeadlineGameplay;
        leftRestaurant = false;
        preserveOnDestroy = false;
        flashingRed = false;
        phaseTimer = 0f;
        waitingForArrival = false;

        gameObject.name = string.IsNullOrEmpty(record.DisplayName) ? "Customer " + customerId : record.DisplayName;
        transform.position = record.Position;

        if (seat != null)
        {
            seatReservation = gameObject.AddComponent<CustomerSeatReservation>();
            seatReservation.Initialize(spawner, seat);
        }

        if (hasRegisteredOrder && Orders != null)
            order = Orders.RestoreOrderFromRecord(record, this);
        else
            order = null;

        manager.BindController(this);

        CustomerState restoreState = record.State;
        if (restoreState == CustomerState.Entering
            || restoreState == CustomerState.SearchingForTable
            || restoreState == CustomerState.MovingToTable)
            restoreState = hasRegisteredOrder ? CustomerState.WaitingForFood : CustomerState.WaitingForOrderRegistration;

        if (restoreState == CustomerState.Dissatisfied)
            restoreState = CustomerState.Dissatisfied;

        // Mid-cashier flow after a scene reload: resume walking/waiting at the register.
        if (restoreState == CustomerState.WalkingToCashier
            || restoreState == CustomerState.WaitingAtCashier
            || restoreState == CustomerState.Paying)
        {
            SetState(restoreState);
            if (movement != null)
                movement.StandUp();
            if (restoreState == CustomerState.Paying && hasPaid)
                BeginLeavingAfterPayment();
            else
                ResumeCashierFlowAfterRestore();
            RefreshOverhead();
            SyncRecord();
            return;
        }

        SetState(restoreState);

        if (restoreState == CustomerState.WaitingForOrderRegistration
            && registrationPatienceDeadlineGameplay < 0f)
        {
            maxRegistrationPatienceSeconds = GameSession.EnsureExists().GetRegistrationPatienceForCurrentLevel();
            registrationPatienceDeadlineGameplay =
                GameSession.EnsureExists().GameplayTime + maxRegistrationPatienceSeconds;
        }

        if (restoreState == CustomerState.Eating)
            phaseTimer = 0f;

        if (movement != null)
        {
            if (seat != null && restoreState != CustomerState.Leaving)
                movement.SnapSitAtSeat(seat);
            else if (record.IsSitting && restoreState == CustomerState.Eating)
                movement.SnapSitAtSeat(seat);
            else if (!record.IsSitting)
                movement.StandUp();
        }

        RefreshOverhead();
        SyncRecord();
    }

    public void OnQueueChanged()
    {
        if (state == CustomerState.WaitingAtCashier)
            TryAdvanceCashierQueue();
        else if (state == CustomerState.WalkingToCashier && !waitingForArrival)
            MoveToCurrentPaySlot();
    }

    /// <summary>
    /// Advances automatic proximity registration. Returns true when the order is registered.
    /// Progress cancels if the player leaves before completion (caller stops calling).
    /// </summary>
    public bool AdvanceOrderRegistration(float deltaTime)
    {
        if (!NeedsOrderRegistration)
            return false;

        if (!isRegisteringOrder)
        {
            isRegisteringOrder = true;
            registrationProgress = 0f;
            registrationPatiencePausedRemaining = RegistrationPatienceRemaining;
        }

        float duration = Mathf.Max(0.25f, orderRegistrationDuration);
        registrationProgress = Mathf.Clamp01(registrationProgress + deltaTime / duration);
        RefreshOverhead();

        if (registrationProgress < 1f)
            return false;

        return CompleteOrderRegistration();
    }

    public void CancelOrderRegistration()
    {
        if (!isRegisteringOrder)
            return;

        isRegisteringOrder = false;
        registrationProgress = 0f;
        if (registrationPatiencePausedRemaining >= 0f)
        {
            registrationPatienceDeadlineGameplay =
                GameSession.EnsureExists().GameplayTime + registrationPatiencePausedRemaining;
            registrationPatiencePausedRemaining = -1f;
        }
        RefreshOverhead();
    }

    /// <summary>
    /// Instantly registers the default order (used by tests / completion of the progress bar).
    /// </summary>
    public bool TryRegisterOrderWithPlayer()
    {
        return CompleteOrderRegistration();
    }

    private bool CompleteOrderRegistration()
    {
        if (hasRegisteredOrder)
            return false;
        if (state != CustomerState.WaitingForOrderRegistration)
            return false;

        LevelDirector director = LevelDirector.Instance;
        if (director != null && !director.AllowsGameplay)
            return false;

        OrderManager orders = Orders;
        if (orders == null)
            return false;

        order = orders.RegisterSeatedOrder(this);
        if (order == null)
            return false;

        hasRegisteredOrder = true;
        isRegisteringOrder = false;
        registrationProgress = 1f;
        registrationPatiencePausedRemaining = -1f;
        registrationPatienceDeadlineGameplay = -1f;
        if (IsPatienceDisabledForLevel())
        {
            maxPatienceSeconds = 0f;
            patienceDeadlineGameplay = -1f;
        }
        else
        {
            maxPatienceSeconds = GameSession.EnsureExists().GetPatienceForCurrentLevel();
            patienceDeadlineGameplay = GameSession.EnsureExists().GameplayTime + maxPatienceSeconds;
        }
        SetState(CustomerState.WaitingForFood);
        RefreshOverhead();
        SyncRecord();
        return true;
    }

    public bool NotifyFoodDelivered()
    {
        if (state != CustomerState.WaitingForFood || order == null)
            return false;

        OrderManager orders = Orders;
        if (orders == null || !orders.MarkDelivered(order))
            return false;

        hasReceivedFood = true;
        patienceDeadlineGameplay = -1f;
        SetState(CustomerState.ReceivingFood);
        phaseTimer = 0f;
        RefreshOverhead();
        SyncRecord();
        return true;
    }

    public void BeginLeaving()
    {
        BeginLeavingToExit(null);
    }

    public void BeginLeaving(Vector2 exit)
    {
        BeginLeavingToExit(exit);
    }

    private void BeginLeavingToExit(Vector2? exitOverride)
    {
        if (state == CustomerState.Leaving)
            return;

        if (spawner != null)
            spawner.LeavePayQueue(this);

        // Dissatisfied walk-outs never call BeginLeavingAfterPayment, so they must still
        // count as a finished visit for level completion (left + abandoned, not paid).
        bool abandoning = state == CustomerState.Dissatisfied;
        if (abandoning)
        {
            LevelDirector.EnsureExists().NotifyCustomerAbandoned();
            LevelDirector.EnsureExists().NotifyCustomerLeft();
        }

        // Dissatisfied customers that never ate still free the seat without dirtying it.
        if (hasReceivedFood && !hasPaid)
            LeaveTableAsDirty();
        else
            ReleaseSeatReservation();

        if (skinApplier != null)
            skinApplier.SetEating(false);

        SetState(CustomerState.Leaving);
        waitingForArrival = true;
        if (movement != null)
            movement.StandUp();

        Vector2 exit = exitOverride.HasValue
            ? exitOverride.Value
            : (exitPoint != null
                ? (Vector2)exitPoint.position
                : (Vector2)transform.position + Vector2.right * 8f);
        movement.MoveTo(exit, useAisleRouting: true);
        RefreshOverhead();
        SyncRecord();
    }

    private void BeginLeavingAfterPayment()
    {
        if (spawner != null)
            spawner.LeavePayQueue(this);

        if (state != CustomerState.Leaving)
            LevelDirector.EnsureExists().NotifyCustomerLeft();

        if (skinApplier != null)
            skinApplier.SetEating(false);

        SetState(CustomerState.Leaving);
        waitingForArrival = true;
        if (movement != null)
            movement.StandUp();

        Vector2 exit = exitPoint != null
            ? (Vector2)exitPoint.position
            : (Vector2)transform.position + Vector2.right * 8f;
        movement.MoveTo(exit, useAisleRouting: true);
        RefreshOverhead();
        SyncRecord();
    }

    /// <summary>
    /// Customer stands up after eating: mark the table dirty, drop the used plate,
    /// free the seat reservation, and walk to Squidward to pay.
    /// </summary>
    private void LeaveTableAndGoToCashier()
    {
        if (skinApplier != null)
            skinApplier.SetEating(false);

        LeaveTableAsDirty();

        if (movement != null)
            movement.StandUp();

        if (spawner != null)
            spawner.JoinPayQueue(this);

        SetState(CustomerState.WalkingToCashier);
        waitingForArrival = true;
        MoveToCurrentPaySlot();
        RefreshOverhead();
        SyncRecord();
    }

    private void LeaveTableAsDirty()
    {
        int seatForDirty = seatIndex;
        Vector3 dropPos = reservedSeat != null
            ? reservedSeat.position
            : transform.position + Vector3.down * 0.35f;
        string label = tableLabel;

        bool platePending = hasReceivedFood;
        if (hasReceivedFood)
        {
            // Plate stays tied to the dirty table until the player cleans it into carry.
            DirtyPlateTracker.EnsureExists().NotifyPlateLeftOnTable();
            hasReceivedFood = false;
        }

        if (seatForDirty >= 0)
        {
            dirtySeatIndex = seatForDirty;
            DirtyTableTracker.EnsureExists().MarkDirty(seatForDirty, dropPos, label, platePending);
        }

        ReleaseSeatReservation();
    }

    private void MoveToCurrentPaySlot()
    {
        if (spawner == null || movement == null)
            return;

        int index = Mathf.Max(0, spawner.GetPayQueueIndex(this));
        Vector2 slot = spawner.GetPaySlotPosition(index);
        waitingForArrival = true;
        movement.MoveTo(slot, useAisleRouting: true);
    }

    private void ResumeCashierFlowAfterRestore()
    {
        if (spawner == null)
            return;

        if (spawner.GetPayQueueIndex(this) < 0)
            spawner.JoinPayQueue(this);

        if (state == CustomerState.Paying)
        {
            phaseTimer = 0f;
            return;
        }

        SetState(CustomerState.WalkingToCashier);
        waitingForArrival = true;
        MoveToCurrentPaySlot();
    }

    private void TryAdvanceCashierQueue()
    {
        if (spawner == null)
            return;

        int index = spawner.GetPayQueueIndex(this);
        if (index > 0)
        {
            MoveToCurrentPaySlot();
            return;
        }

        if (index == 0)
            BeginCashierPayment();
    }

    public void MarkPreserveOnDestroy()
    {
        preserveOnDestroy = true;
        if (seatReservation != null)
            seatReservation.SuppressRelease();
        SyncRecord();
    }

    private void Update()
    {
        switch (state)
        {
            case CustomerState.SearchingForTable:
                TryReserveAndMoveToTable();
                break;

            case CustomerState.Sitting:
                phaseTimer += Time.deltaTime;
                if (phaseTimer >= sitBeforeReadyDuration)
                    BeginWaitingForOrderRegistration();
                break;

            case CustomerState.WaitingForOrderRegistration:
                UpdateRegistrationPatience();
                RefreshOverhead();
                break;

            case CustomerState.WaitingForFood:
                UpdatePatience();
                RefreshOverhead();
                break;

            case CustomerState.ReceivingFood:
                phaseTimer += Time.deltaTime;
                if (phaseTimer >= receiveFoodDuration)
                    BeginEating();
                break;

            case CustomerState.Eating:
                phaseTimer += Time.deltaTime;
                if (phaseTimer >= eatDuration)
                    LeaveTableAndGoToCashier();
                break;

            case CustomerState.WaitingAtCashier:
                TryAdvanceCashierQueue();
                break;

            case CustomerState.Paying:
                phaseTimer += Time.deltaTime;
                if (phaseTimer >= payDuration)
                    FinishCashierPaymentAndLeave();
                break;

            case CustomerState.Dissatisfied:
                phaseTimer += Time.deltaTime;
                if (!flashingRed)
                {
                    flashingRed = true;
                    ApplyRedFlash(true);
                }

                if (phaseTimer >= dissatisfactionFlashDuration)
                {
                    ApplyRedFlash(false);
                    BeginLeaving();
                }
                break;

            case CustomerState.Leaving:
                if (!waitingForArrival && !leftRestaurant)
                    FinishLeave();
                break;
        }
    }

    private void BeginSearchingForTable()
    {
        SetState(CustomerState.SearchingForTable);
        TryReserveAndMoveToTable();
    }

    private void TryReserveAndMoveToTable()
    {
        if (spawner == null)
            return;

        if (reservedSeat != null)
            return;

        int index;
        Transform seat = spawner.TryReserveSeat(out index);
        if (seat == null)
            return;

        reservedSeat = seat;
        seatIndex = index;
        tableLabel = BuildTableLabel(seat, index);
        seatReservation = gameObject.AddComponent<CustomerSeatReservation>();
        seatReservation.Initialize(spawner, seat);

        SetState(CustomerState.MovingToTable);
        waitingForArrival = true;
        movement.GoToSeat(seat);
        SyncRecord();
    }

    private void BeginWaitingForOrderRegistration()
    {
        SetState(CustomerState.WaitingForOrderRegistration);
        if (IsPatienceDisabledForLevel())
        {
            maxRegistrationPatienceSeconds = 0f;
            registrationPatienceDeadlineGameplay = -1f;
        }
        else
        {
            maxRegistrationPatienceSeconds = GameSession.EnsureExists().GetRegistrationPatienceForCurrentLevel();
            registrationPatienceDeadlineGameplay =
                GameSession.EnsureExists().GameplayTime + maxRegistrationPatienceSeconds;
        }
        isRegisteringOrder = false;
        registrationProgress = 0f;
        RefreshOverhead();
        SyncRecord();
    }

    private void UpdateRegistrationPatience()
    {
        if (IsPatienceDisabledForLevel())
            return;
        if (registrationPatienceDeadlineGameplay < 0f || hasRegisteredOrder)
            return;

        // While the player is actively registering, freeze registration patience.
        if (isRegisteringOrder)
            return;

        if (RegistrationPatienceRemaining > 0f)
            return;

        BecomeDissatisfied();
    }

    private void UpdatePatience()
    {
        if (IsPatienceDisabledForLevel())
            return;
        if (patienceDeadlineGameplay < 0f)
            return;

        if (PatienceRemaining > 0f)
            return;

        BecomeDissatisfied();
    }

    public static bool IsPatienceDisabledForLevel()
    {
        LevelDirector director = LevelDirector.Instance;
        if (director != null && director.CurrentDefinition != null)
            return director.CurrentDefinition.disableCustomerPatience;
        return GameSession.EnsureExists().CurrentLevel <= 1;
    }

    private void BecomeDissatisfied()
    {
        if (state == CustomerState.Dissatisfied || state == CustomerState.Leaving)
            return;

        SetState(CustomerState.Dissatisfied);
        phaseTimer = 0f;
        flashingRed = false;

        GameSession.EnsureExists().ApplyDissatisfactionPenalty(dissatisfactionMoneyPenalty, dissatisfactionScorePenalty);

        if (Orders != null && order != null)
            Orders.RemoveOrder(order);
        order = null;
        hasRegisteredOrder = false;
        isRegisteringOrder = false;
        registrationProgress = 0f;
        patienceDeadlineGameplay = -1f;
        registrationPatienceDeadlineGameplay = -1f;

        RefreshOverhead();
        SyncRecord();
        CustomerManager.EnsureExists().NotifyChanged();
    }

    private void BeginEating()
    {
        SetState(CustomerState.Eating);
        phaseTimer = 0f;
        if (skinApplier != null)
            skinApplier.SetEating(true);
        RefreshOverhead();
        SyncRecord();
    }

    private void BeginCashierPayment()
    {
        if (hasPaid || state == CustomerState.Paying || state == CustomerState.Leaving)
            return;
        if (state != CustomerState.WaitingAtCashier && state != CustomerState.WalkingToCashier)
            return;

        SquidwardCashier cashier = FindFirstObjectByType<SquidwardCashier>();
        if (cashier != null && cashier.IsBusy)
        {
            SetState(CustomerState.WaitingAtCashier);
            RefreshOverhead();
            SyncRecord();
            return;
        }

        if (cashier != null)
            cashier.BeginPaymentService(order);

        SetState(CustomerState.Paying);
        phaseTimer = 0f;
        RefreshOverhead();
        SyncRecord();
    }

    private void FinishCashierPaymentAndLeave()
    {
        if (state != CustomerState.Paying)
            return;

        if (!hasPaid)
        {
            LevelDirector director = LevelDirector.EnsureExists();
            // After Game Over, cashier may finish leaving but must not change money/score.
            if (director != null && director.AllowsGameplay)
            {
                float payment = ResolveCashierPaymentAmount();
                GameSession session = GameSession.EnsureExists();
                // Owner / doesNotPay resolves to 0; AddMoney no-ops on non-positive amounts.
                session.AddMoney(payment);
                session.AddSatisfaction(1);
                hasPaid = true;
                director.NotifyCustomerPaid();

                if (Orders != null && order != null)
                {
                    Orders.MarkPaid(order);
                    Orders.RemoveOrder(order);
                }

                order = null;
                hasRegisteredOrder = false;
            }
            else
            {
                hasPaid = true;
                if (Orders != null && order != null)
                {
                    Orders.RemoveOrder(order);
                }

                order = null;
                hasRegisteredOrder = false;
            }
        }

        BeginLeavingAfterPayment();
    }

    /// <summary>
    /// Cashier payout once: owner skins pay $0; Patrick uses paymentMultiplier (2x); others 1x.
    /// </summary>
    private float ResolveCashierPaymentAmount()
    {
        if (DoesNotPay())
            return 0f;

        float payment = order != null ? order.TotalPrice : 0f;
        return payment * ResolvePaymentMultiplier();
    }

    private bool DoesNotPay()
    {
        if (skinApplier != null && skinApplier.ActiveSkin != null)
        {
            if (skinApplier.ActiveSkin.doesNotPay)
                return true;
            // Mr. Krab always owns the restaurant even if the authored flag was missed.
            if (CustomerSpawner.IsMrKrabSkinPublic(skinApplier.ActiveSkin))
                return true;
        }

        return false;
    }

    /// <summary>
    /// Special customers (Patrick 2x) multiply cashier payout once. Owner skins never reach here.
    /// Falls back to 1x when no skin multiplier is authored.
    /// </summary>
    private float ResolvePaymentMultiplier()
    {
        if (skinApplier != null && skinApplier.ActiveSkin != null)
            return Mathf.Max(1f, skinApplier.ActiveSkin.paymentMultiplier);
        return 1f;
    }

    private void HandleArrived()
    {
        if (!waitingForArrival)
            return;

        waitingForArrival = false;

        switch (state)
        {
            case CustomerState.MovingToTable:
                SetState(CustomerState.Sitting);
                phaseTimer = 0f;
                SyncRecord();
                break;

            case CustomerState.WalkingToCashier:
                SetState(CustomerState.WaitingAtCashier);
                SyncRecord();
                TryAdvanceCashierQueue();
                break;

            case CustomerState.Leaving:
                FinishLeave();
                break;
        }
    }

    private void ReleaseSeatReservation()
    {
        if (reservedSeat != null && spawner != null)
        {
            spawner.ReleaseSeat(reservedSeat);
            reservedSeat = null;
        }

        seatIndex = -1;

        if (seatReservation != null)
        {
            seatReservation.SuppressRelease();
            Destroy(seatReservation);
            seatReservation = null;
        }
    }

    private void FinishLeave()
    {
        if (leftRestaurant)
            return;

        leftRestaurant = true;
        ReleaseSeatReservation();

        if (Orders != null && order != null)
            Orders.RemoveOrder(order);
        order = null;

        CustomerManager.EnsureExists().RemoveCustomer(customerId);
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        CustomerManager manager = CustomerManager.Instance;
        if (manager != null)
            manager.UnbindController(this);

        // Scene unload / transition: keep records + orders; do not free seats in persistent data.
        if (!leftRestaurant)
        {
            if (seatReservation != null)
                seatReservation.SuppressRelease();
            UpsertBeforeDestroy();
            if (manager != null)
                manager.NotifyChanged();
            return;
        }

        if (spawner != null)
            spawner.LeaveQueue(this);

        if (reservedSeat != null && spawner != null)
            spawner.ReleaseSeat(reservedSeat);

        if (Orders != null && order != null)
            Orders.RemoveOrder(order);
    }

    private void UpsertBeforeDestroy()
    {
        CustomerManager manager = CustomerManager.Instance;
        if (manager == null)
            return;

        CustomerRuntimeRecord record = manager.GetRecord(customerId);
        if (record == null)
            return;

        record.State = state;
        if (!string.IsNullOrWhiteSpace(SkinId))
            record.SkinId = SkinId;
        record.Position = transform.position;
        record.IsSitting = movement != null && movement.IsSitting;
        record.SeatIndex = seatIndex;
        record.SeatName = reservedSeat != null ? reservedSeat.name : record.SeatName;
        record.TableLabel = tableLabel;
        record.HasRegisteredOrder = hasRegisteredOrder;
        record.HasReceivedFood = hasReceivedFood;
        record.HasPaid = hasPaid;
        record.DirtySeatIndex = dirtySeatIndex >= 0 ? dirtySeatIndex : record.DirtySeatIndex;
        record.MaxPatienceSeconds = maxPatienceSeconds;
        record.PatienceDeadlineGameplay = patienceDeadlineGameplay;
        record.MaxRegistrationPatienceSeconds = maxRegistrationPatienceSeconds;
        record.RegistrationPatienceDeadlineGameplay = registrationPatienceDeadlineGameplay;
        if (order != null)
        {
            record.OrderNumber = order.OrderNumber;
            record.OrderStatus = order.Status;
        }
    }

    private void SyncRecord()
    {
        CustomerManager.EnsureExists().UpsertFromController(this);
    }

    /// <summary>Public sync used when order line delivery progress changes without a state change.</summary>
    public void SyncRuntimeRecord()
    {
        SyncRecord();
        RefreshOverhead();
    }

    private void RefreshOverhead()
    {
        if (overhead != null)
            overhead.Refresh(this);
    }

    private void SetState(CustomerState next)
    {
        state = next;
    }

    private void CacheSpriteColors()
    {
        if (bodySprites == null)
            return;
        originalSpriteColors = new Color[bodySprites.Length];
        for (int i = 0; i < bodySprites.Length; i++)
        {
            if (bodySprites[i] != null)
                originalSpriteColors[i] = bodySprites[i].color;
        }
    }

    private void ApplyRedFlash(bool enabled)
    {
        if (bodySprites == null)
            return;

        for (int i = 0; i < bodySprites.Length; i++)
        {
            if (bodySprites[i] == null)
                continue;
            if (enabled)
                bodySprites[i].color = Color.red;
            else if (originalSpriteColors != null && i < originalSpriteColors.Length)
                bodySprites[i].color = originalSpriteColors[i];
        }
    }

    private static string BuildTableLabel(Transform seat, int index)
    {
        if (seat != null && seat.parent != null)
            return seat.parent.name;
        return "Seat " + (index + 1);
    }
}
