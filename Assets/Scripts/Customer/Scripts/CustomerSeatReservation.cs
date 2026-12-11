using UnityEngine;

public class CustomerSeatReservation : MonoBehaviour
{
    private CustomerSpawner spawner;
    private Transform seat;
    private bool suppressRelease;

    public void Initialize(CustomerSpawner spawner, Transform seat)
    {
        this.spawner = spawner;
        this.seat = seat;
        suppressRelease = false;
    }

    public void SuppressRelease()
    {
        suppressRelease = true;
    }

    private void OnDestroy()
    {
        if (suppressRelease)
            return;

        CustomerManager manager = CustomerManager.Instance;
        if (manager != null && manager.IsPreservingForSceneUnload)
            return;

        if (spawner != null)
            spawner.ReleaseSeat(seat);
    }
}
