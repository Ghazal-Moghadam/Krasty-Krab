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
    [SerializeField, Min(0.1f)] private float payDuration = 0.6f;
    [SerializeField, Min(0.5f)] private float dissatisfactionFlashDuration = 1f;

    private CustomerMovement movement;
    private CustomerSpawner spawner;
    private Transform exitPoint;
    private Transform reservedSeat;
    private CustomerSeatReservation seatReservation;
    private CustomerOverheadDisplay overhead;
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
    private bool isRegisteringOrder;
    private float registrationProgress;
    private float registrationPatiencePausedRemaining = -1f;

    public int CustomerId => customerId;
    public CustomerState State => state;
    public Transform ReservedSeat => reservedSeat;
    public int SeatIndex => seatIndex;
    public string TableLabel => tableLabel;
    public CustomerOrder Order => order;
    public bool HasRegisteredOrder => hasRegisteredOrder;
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
    public bool IsRegisteringOrder => isRegisteringOrder && NeedsOrderRegistration;
    public float RegistrationProgress => Mathf.Clamp01(registrationProgress);
    public float OrderRegistrationDuration => orderRegistrationDuration;

    private OrderManager Orders => OrderManager.Instance != null
        ? OrderManager.Instance
        : (spawner != null ? spawner.OrderManager : null);

    private void Awake()
    {
        movement = GetComponent<CustomerMovement>();
        overhead = GetComponent<CustomerOverheadDisplay>();
        if (overhead == null)
            overhead = gameObject.AddComponent<CustomerOverheadDisplay>();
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
        isRegisteringOrder = false;
        registrationProgress = 0f;
        leftRestaurant = false;
        preserveOnDestroy = false;
        flashingRed = false;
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

        SetState(restoreState);

        if (restoreState == CustomerState.WaitingForOrderRegistration
            && registrationPatienceDeadlineGameplay < 0f)
        {
            maxRegistrationPatienceSeconds = GameSession.EnsureExists().GetRegistrationPatienceForCurrentLevel();
            registrationPatienceDeadlineGameplay =
                GameSession.EnsureExists().GameplayTime + maxRegistrationPatienceSeconds;
        }

        if (movement != null)
        {
            if (seat != null)
                movement.SnapSitAtSeat(seat);
            else if (record.IsSitting)
                movement.StandUp();
        }

        RefreshOverhead();
        SyncRecord();
    }

    public void OnQueueChanged()
    {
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
        maxPatienceSeconds = GameSession.EnsureExists().GetPatienceForCurrentLevel();
        patienceDeadlineGameplay = GameSession.EnsureExists().GameplayTime + maxPatienceSeconds;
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

        patienceDeadlineGameplay = -1f;
        SetState(CustomerState.ReceivingFood);
        phaseTimer = 0f;
        RefreshOverhead();
        SyncRecord();
        return true;
    }

    public void BeginLeaving()
    {
        if (state == CustomerState.Leaving)
            return;

        ReleaseSeatReservation();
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

    public void BeginLeaving(Vector2 exit)
    {
        if (state == CustomerState.Leaving)
            return;

        ReleaseSeatReservation();
        SetState(CustomerState.Leaving);
        waitingForArrival = true;
        if (movement != null)
            movement.StandUp();
        movement.MoveTo(exit, useAisleRouting: true);
        RefreshOverhead();
        SyncRecord();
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
                    BeginPaying();
                break;

            case CustomerState.Paying:
                phaseTimer += Time.deltaTime;
                if (phaseTimer >= payDuration)
                    FinishPaymentAndLeave();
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
        maxRegistrationPatienceSeconds = GameSession.EnsureExists().GetRegistrationPatienceForCurrentLevel();
        registrationPatienceDeadlineGameplay =
            GameSession.EnsureExists().GameplayTime + maxRegistrationPatienceSeconds;
        isRegisteringOrder = false;
        registrationProgress = 0f;
        RefreshOverhead();
        SyncRecord();
    }

    private void UpdateRegistrationPatience()
    {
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
        if (patienceDeadlineGameplay < 0f)
            return;

        if (PatienceRemaining > 0f)
            return;

        BecomeDissatisfied();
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

    private void BeginPaying()
    {
        SetState(CustomerState.Paying);
        phaseTimer = 0f;
        if (Orders != null && order != null)
            Orders.MarkPaid(order);
        RefreshOverhead();
        SyncRecord();
    }

    private void FinishPaymentAndLeave()
    {
        float payment = order != null ? order.TotalPrice : 0f;
        GameSession session = GameSession.EnsureExists();
        session.AddMoney(payment);
        session.AddSatisfaction(1);

        if (Orders != null && order != null)
            Orders.RemoveOrder(order);
        order = null;
        hasRegisteredOrder = false;
        BeginLeaving();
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
        record.Position = transform.position;
        record.IsSitting = movement != null && movement.IsSitting;
        record.SeatIndex = seatIndex;
        record.SeatName = reservedSeat != null ? reservedSeat.name : record.SeatName;
        record.TableLabel = tableLabel;
        record.HasRegisteredOrder = hasRegisteredOrder;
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
