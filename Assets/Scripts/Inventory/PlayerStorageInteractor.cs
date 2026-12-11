using UnityEngine;

/// <summary>
/// Proximity detection for kitchen storages, following the same convention as PlayerCustomerInteract:
/// standing next to a storage opens the touch selection panel; walking away closes it.
/// Number keys 1-9 mirror the panel buttons for desktop testing.
/// </summary>
public class PlayerStorageInteractor : MonoBehaviour
{
    [Tooltip("Max distance from SpongeBob to the edge of a storage collider.")]
    [SerializeField, Min(0.1f)] private float reach = 0.9f;
    [SerializeField] private LayerMask storageMask = ~0;

    private readonly Collider2D[] hits = new Collider2D[32];
    private StorageStation current;

    public StorageStation Current => current;

    private void Update()
    {
        StorageStation nearest = FindNearestStation();
        if (nearest != current)
        {
            current = nearest;
            StorageCollectPanel panel = StorageCollectPanel.Instance;
            if (panel != null)
            {
                if (current != null)
                    panel.Show(current);
                else
                    panel.Hide();
            }
        }

        if (current != null)
            HandleShortcutKeys();
    }

    private void OnDisable()
    {
        if (current != null && StorageCollectPanel.Instance != null)
            StorageCollectPanel.Instance.Hide();
        current = null;
    }

    private void HandleShortcutKeys()
    {
        StorageCollectPanel panel = StorageCollectPanel.Instance;
        if (panel == null)
            return;

        for (int i = 0; i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
            {
                panel.RequestCollectAt(i);
                return;
            }
        }
    }

    private StorageStation FindNearestStation()
    {
        Vector2 origin = transform.position;
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(storageMask);
        filter.useTriggers = true;

        int count = Physics2D.OverlapCircle(origin, reach, filter, hits);
        StorageStation best = null;
        float bestDist = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null)
                continue;

            StorageStation station = hit.GetComponentInParent<StorageStation>();
            if (station == null || !station.Collectable || !station.isActiveAndEnabled)
                continue;

            float dist = Vector2.Distance(origin, hit.ClosestPoint(origin));
            if (dist > reach || dist >= bestDist)
                continue;

            bestDist = dist;
            best = station;
        }

        return best;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.8f, 0.2f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, reach);
    }
#endif
}
