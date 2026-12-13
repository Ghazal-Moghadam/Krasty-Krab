using UnityEngine;

/// <summary>
/// Proximity-based customer interaction:
/// - Automatically registers a seated customer's order while SpongeBob stays in range (progress bar).
/// - Leaving the radius cancels registration progress.
/// - Only one registration runs at a time.
/// - Touch "Deliver" panel (and E-key) delivers to waiting customers.
/// </summary>
public class PlayerCustomerInteract : MonoBehaviour
{
    [SerializeField] private float interactRadius = 1.85f;
    [SerializeField] private KeyCode deliverKey = KeyCode.E;
    [SerializeField] private LayerMask customerMask = ~0;
    [SerializeField] private OrderManager orderManager;

    private CustomerController activeRegistration;
    private CustomerController activeDelivery;

    public float InteractRadius => interactRadius;
    public CustomerController ActiveRegistration => activeRegistration;
    public CustomerController ActiveDelivery => activeDelivery;

    public static bool IsPlayerBusyWithCustomer(CustomerController customer)
    {
        if (customer == null)
            return false;

        PlayerCustomerInteract interact = FindFirstObjectByType<PlayerCustomerInteract>();
        if (interact == null)
            return false;

        return interact.activeRegistration == customer || interact.activeDelivery == customer;
    }

    private void Update()
    {
        if (orderManager == null)
            orderManager = OrderManager.Instance;

        UpdateAutomaticRegistration();
        UpdateDeliveryTarget();
        UpdateDeliveryKey();
    }

    private void UpdateAutomaticRegistration()
    {
        CustomerController nearest = FindNearestNeedingRegistration();

        if (activeRegistration != null)
        {
            if (!IsStillValid(activeRegistration) || !IsInRange(activeRegistration) || nearest != activeRegistration)
            {
                activeRegistration.CancelOrderRegistration();
                activeRegistration = null;
            }
        }

        if (activeRegistration == null && nearest != null)
            activeRegistration = nearest;

        if (activeRegistration == null)
            return;

        if (activeRegistration.AdvanceOrderRegistration(Time.deltaTime))
            activeRegistration = null;
    }

    private void UpdateDeliveryTarget()
    {
        CustomerController nearest = FindNearestWaitingForFood();
        if (nearest == activeDelivery)
        {
            if (activeDelivery != null && StationActionPanel.Instance != null && !StationActionPanel.Instance.IsOpen)
                StationActionPanel.Instance.ShowDeliver(activeDelivery);
            return;
        }

        CustomerController previous = activeDelivery;
        activeDelivery = nearest;
        if (activeDelivery == null)
        {
            if (previous != null && StationActionPanel.Instance != null)
                StationActionPanel.Instance.Hide();
            return;
        }

        if (StationActionPanel.Instance != null)
            StationActionPanel.Instance.ShowDeliver(activeDelivery);
    }

    private void UpdateDeliveryKey()
    {
        bool pressed = Input.GetKeyDown(deliverKey) || MobileTouchInput.GetInteractDown();
        if (!pressed || orderManager == null)
            return;

        CustomerController deliverTarget = activeDelivery != null
            ? activeDelivery
            : FindNearestWaitingForFood();
        if (deliverTarget != null)
            orderManager.TryDeliverToCustomer(deliverTarget);
    }

    private bool IsStillValid(CustomerController customer)
    {
        return customer != null && customer.NeedsOrderRegistration;
    }

    private bool IsInRange(CustomerController customer)
    {
        if (customer == null)
            return false;
        return Vector2.Distance(transform.position, customer.transform.position) <= interactRadius;
    }

    private CustomerController FindNearestNeedingRegistration()
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, interactRadius, customerMask);
        CustomerController best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            CustomerController customer = hits[i].GetComponentInParent<CustomerController>();
            if (customer == null || !customer.NeedsOrderRegistration)
                continue;

            float dist = Vector2.Distance(transform.position, customer.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = customer;
            }
        }

        return best;
    }

    private CustomerController FindNearestWaitingForFood()
    {
        Collider2D[] hits = Physics2D.OverlapCircleAll(transform.position, interactRadius, customerMask);
        CustomerController best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < hits.Length; i++)
        {
            CustomerController customer = hits[i].GetComponentInParent<CustomerController>();
            if (customer == null || !customer.IsWaitingForFood)
                continue;

            float dist = Vector2.Distance(transform.position, customer.transform.position);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = customer;
            }
        }

        return best;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.8f, 1f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, interactRadius);
    }
#endif
}
