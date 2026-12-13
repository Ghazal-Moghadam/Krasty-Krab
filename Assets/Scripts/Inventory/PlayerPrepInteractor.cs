using UnityEngine;

/// <summary>
/// Proximity detection for process stations, burger assembly, disposal, used-plate pickups,
/// and dirty restaurant tables. Opens StationActionPanel using the same touch conventions.
/// </summary>
public class PlayerPrepInteractor : MonoBehaviour
{
    [SerializeField, Min(0.1f)] private float reach = 1.0f;
    [SerializeField] private LayerMask interactMask = ~0;

    private readonly Collider2D[] hits = new Collider2D[32];
    private ProcessStation currentProcess;
    private BurgerAssemblyStation currentAssembly;
    private DisposalStation currentDisposal;
    private UsedPlatePickup currentPlate;
    private DirtyTableSpot currentDirtyTable;
    private bool lastProcessBusy;
    private bool lastProcessOutputReady;

    private enum Focus
    {
        None,
        Process,
        Assembly,
        Disposal,
        UsedPlate,
        DirtyTable
    }

    private Focus focus;

    public ProcessStation CurrentProcessStation => currentProcess;

    public static bool IsPlayerUsingStation(ProcessStation station)
    {
        if (station == null)
            return false;

        PlayerPrepInteractor interactor = FindFirstObjectByType<PlayerPrepInteractor>();
        return interactor != null && interactor.currentProcess == station;
    }

    public static bool IsPlayerUsingDirtyTable(DirtyTableSpot spot)
    {
        if (spot == null)
            return false;

        PlayerPrepInteractor interactor = FindFirstObjectByType<PlayerPrepInteractor>();
        return interactor != null && interactor.currentDirtyTable == spot;
    }

    private void Update()
    {
        RefreshFocus();
        HandleShortcuts();
    }

    private void OnDisable()
    {
        ClearFocus();
    }

    private void RefreshFocus()
    {
        ProcessStation process;
        BurgerAssemblyStation assembly;
        DisposalStation disposal;
        UsedPlatePickup plate;
        DirtyTableSpot dirtyTable;
        FindNearest(out process, out assembly, out disposal, out plate, out dirtyTable);

        if (plate != null)
        {
            if (focus != Focus.UsedPlate || currentPlate != plate)
            {
                focus = Focus.UsedPlate;
                currentPlate = plate;
                currentProcess = null;
                currentAssembly = null;
                currentDisposal = null;
                currentDirtyTable = null;
                if (StationActionPanel.Instance != null)
                    StationActionPanel.Instance.ShowUsedPlate(plate);
            }

            return;
        }

        if (dirtyTable != null)
        {
            if (focus != Focus.DirtyTable || currentDirtyTable != dirtyTable)
            {
                focus = Focus.DirtyTable;
                currentDirtyTable = dirtyTable;
                currentProcess = null;
                currentAssembly = null;
                currentDisposal = null;
                currentPlate = null;
                if (StationActionPanel.Instance != null)
                    StationActionPanel.Instance.ShowDirtyTable(dirtyTable);
            }

            return;
        }

        if (process != null)
        {
            bool stateChanged = process.IsBusy != lastProcessBusy || process.HasOutputReady != lastProcessOutputReady;
            if (focus != Focus.Process || currentProcess != process || stateChanged)
            {
                focus = Focus.Process;
                currentProcess = process;
                currentAssembly = null;
                currentDisposal = null;
                currentPlate = null;
                currentDirtyTable = null;
                lastProcessBusy = process.IsBusy;
                lastProcessOutputReady = process.HasOutputReady;
                if (StationActionPanel.Instance != null)
                    StationActionPanel.Instance.ShowProcess(process);
            }

            return;
        }

        if (assembly != null)
        {
            if (focus != Focus.Assembly || currentAssembly != assembly)
            {
                focus = Focus.Assembly;
                currentAssembly = assembly;
                currentProcess = null;
                currentDisposal = null;
                currentPlate = null;
                currentDirtyTable = null;
                if (StationActionPanel.Instance != null)
                    StationActionPanel.Instance.ShowAssembly(assembly);
            }

            return;
        }

        if (disposal != null)
        {
            if (focus != Focus.Disposal || currentDisposal != disposal)
            {
                focus = Focus.Disposal;
                currentDisposal = disposal;
                currentProcess = null;
                currentAssembly = null;
                currentPlate = null;
                currentDirtyTable = null;
                if (StationActionPanel.Instance != null)
                    StationActionPanel.Instance.ShowDisposal(disposal);
            }

            return;
        }

        if (focus != Focus.None)
            ClearFocus();
    }

    private void ClearFocus()
    {
        focus = Focus.None;
        currentProcess = null;
        currentAssembly = null;
        currentDisposal = null;
        currentPlate = null;
        currentDirtyTable = null;
        if (StationActionPanel.Instance != null)
            StationActionPanel.Instance.Hide();
    }

    private void HandleShortcuts()
    {
        if (focus == Focus.None || StationActionPanel.Instance == null)
            return;

        for (int i = 0; i < 9; i++)
        {
            if (Input.GetKeyDown(KeyCode.Alpha1 + i))
            {
                StationActionPanel.Instance.RequestAt(i);
                return;
            }
        }
    }

    private void FindNearest(
        out ProcessStation process,
        out BurgerAssemblyStation assembly,
        out DisposalStation disposal,
        out UsedPlatePickup plate,
        out DirtyTableSpot dirtyTable)
    {
        process = null;
        assembly = null;
        disposal = null;
        plate = null;
        dirtyTable = null;

        Vector2 origin = transform.position;
        ContactFilter2D filter = new ContactFilter2D();
        filter.SetLayerMask(interactMask);
        filter.useTriggers = true;

        int count = Physics2D.OverlapCircle(origin, reach, filter, hits);
        float bestProcess = float.MaxValue;
        float bestAssembly = float.MaxValue;
        float bestDisposal = float.MaxValue;
        float bestPlate = float.MaxValue;
        float bestDirty = float.MaxValue;

        for (int i = 0; i < count; i++)
        {
            Collider2D hit = hits[i];
            if (hit == null)
                continue;

            float dist = Vector2.Distance(origin, hit.ClosestPoint(origin));

            UsedPlatePickup pickup = hit.GetComponentInParent<UsedPlatePickup>();
            if (pickup != null && pickup.isActiveAndEnabled && dist <= Mathf.Max(reach, pickup.InteractRadius))
            {
                if (dist < bestPlate)
                {
                    bestPlate = dist;
                    plate = pickup;
                }
            }

            DirtyTableSpot dirty = hit.GetComponentInParent<DirtyTableSpot>();
            if (dirty != null && dirty.isActiveAndEnabled && dist <= Mathf.Max(reach, dirty.InteractRadius))
            {
                if (dist < bestDirty)
                {
                    bestDirty = dist;
                    dirtyTable = dirty;
                }
            }

            ProcessStation station = hit.GetComponentInParent<ProcessStation>();
            if (station != null && station.isActiveAndEnabled && dist <= Mathf.Max(reach, station.InteractRadius))
            {
                if (dist < bestProcess)
                {
                    bestProcess = dist;
                    process = station;
                }
            }

            BurgerAssemblyStation assemble = hit.GetComponentInParent<BurgerAssemblyStation>();
            if (assemble != null && assemble.isActiveAndEnabled && dist <= Mathf.Max(reach, assemble.InteractRadius))
            {
                if (dist < bestAssembly)
                {
                    bestAssembly = dist;
                    assembly = assemble;
                }
            }

            DisposalStation bin = hit.GetComponentInParent<DisposalStation>();
            if (bin != null && bin.isActiveAndEnabled && dist <= Mathf.Max(reach, bin.InteractRadius))
            {
                if (dist < bestDisposal)
                {
                    bestDisposal = dist;
                    disposal = bin;
                }
            }
        }
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.4f, 1f, 0.5f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, reach);
    }
#endif
}
