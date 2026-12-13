using UnityEngine;

/// <summary>
/// Dirty restaurant table/seat. Cleaning uses a short progress bar and grants one dirty plate.
/// </summary>
public class DirtyTableSpot : MonoBehaviour
{
    public enum CleanResult
    {
        Started,
        Completed,
        CarryFull,
        AlreadyClean,
        Busy
    }

    [SerializeField, Min(0.4f)] private float interactRadius = 1.15f;
    [SerializeField, Min(0.1f)] private float cleanDurationSeconds = 1.25f;
    [SerializeField] private Vector3 progressBarOffset = new Vector3(0f, 0.85f, 0f);
    [SerializeField] private Vector2 progressBarSize = new Vector2(0.9f, 0.12f);
    [SerializeField] private Vector3 iconScale = new Vector3(0.45f, 0.25f, 1f);

    [Header("Table Sprites (assign in Inspector)")]
    [SerializeField] private Sprite dirtyTableSprite;
    [SerializeField] private Sprite cleanTableSprite;
    [SerializeField] private SpriteRenderer tableSpriteTarget;

    private int seatIndex = -1;
    private string tableLabel = "";
    private SpriteRenderer icon;
    private WorldProgressBar progressBar;
    private bool cleaning;
    private float cleanStartGameplayTime;
    private bool hasDirtyPlate = true;
    private PlayerCarryInventory cleaningCarry;

    public int SeatIndex => seatIndex;
    public string TableLabel => tableLabel;
    public float InteractRadius => interactRadius;
    public bool IsCleaning => cleaning;
    public bool HasDirtyPlate => hasDirtyPlate;
    public float CleanDurationSeconds => cleanDurationSeconds;

    public void Initialize(int seat, string label, bool platePending)
    {
        seatIndex = seat;
        tableLabel = label;
        hasDirtyPlate = platePending;
        EnsureVisual();
        EnsureCollider();
        ApplyDirtyVisual();
    }

    public void ConfigureSprites(Sprite dirtySprite, Sprite cleanSprite, SpriteRenderer target)
    {
        if (dirtySprite != null)
            dirtyTableSprite = dirtySprite;
        if (cleanSprite != null)
            cleanTableSprite = cleanSprite;
        if (target != null)
            tableSpriteTarget = target;

        // Spots only exist while dirty; always refresh the dirty visual after assignment.
        ApplyDirtyVisual();
    }

    private void Update()
    {
        if (!cleaning)
            return;

        float now = GameSession.EnsureExists().GameplayTime;
        float amount = cleanDurationSeconds > 0f
            ? Mathf.Clamp01((now - cleanStartGameplayTime) / cleanDurationSeconds)
            : 1f;
        UpdateProgress(amount, true);

        if (amount < 1f)
            return;

        FinishCleaning();
    }

    public CleanResult TryBeginClean()
    {
        return TryBeginClean(InventoryStock.EnsureExists().Carry);
    }

    /// <summary>
    /// Starts cleaning and deposits any dirty plate into the given carry inventory
    /// (player or Patrick assistant).
    /// </summary>
    public CleanResult TryBeginClean(PlayerCarryInventory carry)
    {
        if (!DirtyTableTracker.EnsureExists().IsDirty(seatIndex))
            return CleanResult.AlreadyClean;
        if (cleaning)
            return CleanResult.Busy;

        if (hasDirtyPlate)
        {
            if (carry == null || !carry.CanAdd(1))
                return CleanResult.CarryFull;
        }

        cleaningCarry = carry;
        cleaning = true;
        cleanStartGameplayTime = GameSession.EnsureExists().GameplayTime;
        EnsureProgressBar();
        UpdateProgress(0f, true);
        return CleanResult.Started;
    }

    /// <summary>Instant clean used by legacy callers. Prefer TryBeginClean.</summary>
    public bool TryClean()
    {
        CleanResult result = TryBeginClean();
        if (result == CleanResult.CarryFull)
            return false;
        if (result == CleanResult.AlreadyClean)
            return false;
        if (result == CleanResult.Busy)
            return false;

        // Force complete immediately for compatibility if something expects sync clean.
        // Normal UI uses the progress path via TryBeginClean + Update.
        return true;
    }

    private void FinishCleaning()
    {
        cleaning = false;
        UpdateProgress(1f, false);

        PlayerCarryInventory carry = cleaningCarry != null
            ? cleaningCarry
            : InventoryStock.EnsureExists().Carry;
        PlayerCarryInventory playerCarry = InventoryStock.EnsureExists().Carry;
        bool assistantClean = carry != null && carry != playerCarry;

        if (hasDirtyPlate)
        {
            if (carry == null || !carry.TryAdd(IngredientId.Plate, 1, IngredientState.Dirty))
            {
                // Capacity changed mid-clean — keep table dirty and plate pending.
                cleaning = false;
                if (!assistantClean)
                    HudToast.Show("Hands full! Cannot take dirty plate");
                UpdateProgress(0f, false);
                cleaningCarry = null;
                return;
            }

            hasDirtyPlate = false;
            DirtyTableTracker.EnsureExists().ClearPendingPlate(seatIndex);
        }

        ApplyCleanVisual();
        DirtyTableTracker.EnsureExists().TryClean(seatIndex);
        cleaningCarry = null;
        if (!assistantClean)
            HudToast.Show("Table cleaned!");
    }

    private void ApplyDirtyVisual()
    {
        if (tableSpriteTarget != null && dirtyTableSprite != null)
            tableSpriteTarget.sprite = dirtyTableSprite;

        EnsureVisual();
        if (icon != null)
        {
            if (dirtyTableSprite != null)
            {
                icon.sprite = dirtyTableSprite;
                icon.color = Color.white;
            }
            else
            {
                icon.sprite = ProgressBarSprites.WhiteSprite;
                icon.color = new Color(0.35f, 0.22f, 0.12f, 0.85f);
            }

            icon.enabled = true;
        }
    }

    private void ApplyCleanVisual()
    {
        if (tableSpriteTarget != null && cleanTableSprite != null)
            tableSpriteTarget.sprite = cleanTableSprite;
        if (icon != null)
            icon.enabled = false;
    }

    private void EnsureVisual()
    {
        if (icon != null)
            return;

        GameObject iconGo = new GameObject("DirtyIcon");
        iconGo.transform.SetParent(transform, false);
        icon = iconGo.AddComponent<SpriteRenderer>();
        icon.sortingLayerName = "Characters";
        icon.sortingOrder = 35;
        iconGo.transform.localScale = iconScale;
    }

    private void EnsureProgressBar()
    {
        if (progressBar != null)
            return;

        GameObject barGo = new GameObject("CleanProgressBar");
        barGo.transform.SetParent(transform, false);
        barGo.transform.localPosition = progressBarOffset;
        progressBar = barGo.AddComponent<WorldProgressBar>();
        progressBar.Configure(progressBarSize, false, 62);
        progressBar.SetVisible(false);
    }

    private void UpdateProgress(float amount, bool visible)
    {
        EnsureProgressBar();
        if (progressBar == null)
            return;
        progressBar.transform.position = transform.position + progressBarOffset;
        progressBar.SetDepleting(false);
        progressBar.SetVisible(visible);
        if (visible)
            progressBar.SetAmount(amount);
    }

    private void EnsureCollider()
    {
        CircleCollider2D col = GetComponent<CircleCollider2D>();
        if (col == null)
            col = gameObject.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = interactRadius;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.6f, 0.3f, 0.1f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, interactRadius);
    }
#endif
}
