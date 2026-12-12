using UnityEngine;

/// <summary>
/// World pickup for a dirty plate left on a table after its customer leaves.
/// </summary>
public class UsedPlatePickup : MonoBehaviour
{
    [SerializeField] private int dropId;
    [SerializeField] private int seatIndex = -1;
    [SerializeField] private string tableLabel;
    [SerializeField, Min(0.1f)] private float interactRadius = 1.1f;

    public int DropId => dropId;
    public int SeatIndex => seatIndex;
    public string TableLabel => tableLabel;
    public float InteractRadius => interactRadius;

    public void Initialize(int id, int seat, string table)
    {
        dropId = id;
        seatIndex = seat;
        tableLabel = table;
    }

    public bool TryCollect()
    {
        return DirtyPlateTracker.EnsureExists().TryCollectDrop(dropId);
    }
}
