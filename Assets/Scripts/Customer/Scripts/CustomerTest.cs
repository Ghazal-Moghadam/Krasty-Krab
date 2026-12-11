using UnityEngine;

/// <summary>
/// Optional scene harness. Prefer CustomerSpawner for the real flow.
/// </summary>
public class CustomerTest : MonoBehaviour
{
    [SerializeField] private CustomerSpawner spawner;
    [SerializeField] private Transform orderStandPoint;
    [SerializeField] private Transform counterFaceTarget;

    private void Start()
    {
        if (spawner == null)
            spawner = FindFirstObjectByType<CustomerSpawner>();

        Transform stand = orderStandPoint;
        Transform counter = counterFaceTarget;

        if (spawner != null)
        {
            if (stand == null)
                stand = spawner.OrderStandPoint;
            if (counter == null)
                counter = spawner.CounterFaceTarget;
        }

        if (spawner == null)
        {
            Debug.LogError("CustomerTest needs a CustomerSpawner.");
            return;
        }

        CustomerController controller = GetComponent<CustomerController>();
        if (controller == null)
            controller = gameObject.AddComponent<CustomerController>();

        controller.BeginVisit(spawner, stand, counter != null ? counter : stand);
    }
}
