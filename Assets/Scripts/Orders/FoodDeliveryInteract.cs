using UnityEngine;

/// <summary>
/// Temporary player hook: press the interact key near a waiting customer to deliver food.
/// Replace later with the full kitchen tray / serve interaction.
/// </summary>
public class FoodDeliveryInteract : MonoBehaviour
{
    [SerializeField] private KeyCode interactKey = KeyCode.E;
    [SerializeField] private float interactRadius = 1.6f;
    [SerializeField] private LayerMask customerMask = ~0;
    [SerializeField] private OrderManager orderManager;

    private void Update()
    {
        if (!Input.GetKeyDown(interactKey) && !MobileTouchInput.GetInteractDown())
            return;

        if (orderManager == null)
            orderManager = OrderManager.Instance;

        if (orderManager == null)
            return;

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

        if (best != null)
            orderManager.TryDeliverToCustomer(best);
    }
}
