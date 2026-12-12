using UnityEngine;

/// <summary>
/// Squidward stays behind the counter breathing idle by default.
/// He only walks to the register when explicitly asked via BeginOrderService,
/// which the seated-player registration flow does not use.
/// </summary>
public class SquidwardCashier : MonoBehaviour
{
    private enum Phase
    {
        Idle,
        ToA,
        FaceCustomer,
        ToB,
        RegisterPause,
        ToIdle
    }

    [Header("World Positions")]
    [SerializeField] private Vector3 idlePosition = new Vector3(-10.10f, 0.05f, 0f);
    [SerializeField] private Vector3 positionA = new Vector3(-9.889f, 0.05f, 0f);
    [SerializeField] private Vector3 positionB = new Vector3(-10.64f, 0.05f, 0f);

    [Header("Movement")]
    [SerializeField] private float moveSpeed = 1.35f;
    [SerializeField] private float arriveDistance = 0.02f;
    [SerializeField] private float registerPause = 0.35f;
    [SerializeField] private float facePause = 0.18f;

    [Header("References")]
    [SerializeField] private OrderManager orderManager;
    [SerializeField] private Animator animator;
    [SerializeField] private SpriteRenderer spriteRenderer;

    private static readonly int IsWalkingHash = Animator.StringToHash("IsWalking");
    private static readonly int MoveXHash = Animator.StringToHash("MoveX");

    private Phase phase = Phase.Idle;
    private CustomerOrder activeOrder;
    private float phaseTimer;
    private float facingX = 1f;

    public bool IsBusy => phase != Phase.Idle;
    public Vector3 IdlePosition => idlePosition;
    public Vector3 PositionA => positionA;
    public Vector3 PositionB => positionB;
    public string CurrentPhase => phase.ToString();

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        idlePosition = new Vector3(transform.position.x, transform.position.y, 0f);
        SnapTo(idlePosition);
        SetAnim(false, facingX);
    }

    private void OnEnable()
    {
        if (orderManager == null)
            orderManager = FindFirstObjectByType<OrderManager>();
        // Intentionally NOT subscribed to OrderStarted — seated registration keeps Squidward idle.
    }

    private void Update()
    {
        float dt = Time.deltaTime;
        if (dt > 0f)
            Tick(dt);
    }

    /// <summary>
    /// Optional cashier walk for a specific order. Not used by seated E-to-register flow.
    /// </summary>
    public void BeginOrderService(CustomerOrder order)
    {
        if (order == null || phase != Phase.Idle)
            return;

        activeOrder = order;
        phase = Phase.ToA;
        phaseTimer = 0f;
    }

    /// <summary>
    /// Short register animation while a customer pays after eating.
    /// </summary>
    public void BeginPaymentService(CustomerOrder order)
    {
        if (phase != Phase.Idle)
            return;

        activeOrder = order;
        phase = Phase.ToA;
        phaseTimer = 0f;
    }

    public void DebugTick(float dt)
    {
        if (dt <= 0f)
            dt = 1f / 60f;
        Tick(dt);
    }

    private void Tick(float dt)
    {
        switch (phase)
        {
            case Phase.ToA:
                if (StepMove(positionA, dt))
                {
                    facingX = 1f;
                    SetAnim(false, facingX);
                    phase = Phase.FaceCustomer;
                    phaseTimer = 0f;
                }
                break;

            case Phase.FaceCustomer:
                SetAnim(false, facingX);
                phaseTimer += dt;
                if (phaseTimer >= facePause)
                {
                    phase = Phase.ToB;
                    phaseTimer = 0f;
                }
                break;

            case Phase.ToB:
                if (StepMove(positionB, dt))
                {
                    SetAnim(false, facingX);
                    phase = Phase.RegisterPause;
                    phaseTimer = 0f;
                }
                break;

            case Phase.RegisterPause:
                SetAnim(false, facingX);
                phaseTimer += dt;
                if (phaseTimer >= registerPause)
                {
                    if (orderManager != null && activeOrder != null && activeOrder.Status == OrderStatus.TakingOrder)
                        orderManager.PlaceOrder(activeOrder);

                    phase = Phase.ToIdle;
                    phaseTimer = 0f;
                }
                break;

            case Phase.ToIdle:
                if (StepMove(idlePosition, dt))
                {
                    facingX = 1f;
                    SetAnim(false, facingX);
                    activeOrder = null;
                    phase = Phase.Idle;
                }
                break;

            default:
                SetAnim(false, facingX);
                break;
        }
    }

    private bool StepMove(Vector3 destination, float dt)
    {
        destination.z = 0f;
        Vector3 next = Vector3.MoveTowards(transform.position, destination, moveSpeed * dt);
        float dx = next.x - transform.position.x;
        transform.position = next;

        if (Mathf.Abs(dx) > 0.0001f)
        {
            facingX = dx >= 0f ? 1f : -1f;
            SetAnim(true, facingX);
        }

        if (Vector2.Distance(transform.position, destination) <= arriveDistance)
        {
            SnapTo(destination);
            SetAnim(false, facingX);
            return true;
        }

        return false;
    }

    private void SnapTo(Vector3 position)
    {
        position.z = 0f;
        transform.position = position;
    }

    private void SetAnim(bool walking, float moveX)
    {
        if (animator == null)
            return;

        animator.SetBool(IsWalkingHash, walking);
        animator.SetFloat(MoveXHash, moveX);
        animator.Update(0f);

        if (spriteRenderer != null)
            spriteRenderer.flipX = false;
    }
}
