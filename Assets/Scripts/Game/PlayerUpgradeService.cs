using UnityEngine;

/// <summary>
/// Purchasable SpongeBob upgrades: carry capacity bonus and combined prep-speed.
/// Persists on the GameSession object across Restaurant/Kitchen loads; saved via GameSaveSystem.
/// Unlocks with ingredient upgrades at Level 2+.
/// </summary>
public class PlayerUpgradeService : MonoBehaviour
{
    public static PlayerUpgradeService Instance { get; private set; }

    public enum UpgradeResult
    {
        Upgraded,
        CannotAfford,
        MaxLevel,
        Locked,
        Invalid
    }

    [Header("Availability")]
    [SerializeField, Min(1)] private int unlockLevel = 2;

    [Header("Carry Capacity")]
    [SerializeField, Min(1)] private int maxCarryUpgradeLevel = 5;
    [SerializeField, Min(0)] private int carryBonusPerLevel = 2;
    [SerializeField, Min(0)] private int carryBaseCost = 12;
    [SerializeField, Min(0)] private int carryCostPerLevel = 6;

    [Header("Preparation Speed (wash/chop/cook/fry)")]
    [SerializeField, Min(1)] private int maxPrepUpgradeLevel = 5;
    [Tooltip("Duration multiplier reduction per level. Level 1 => 0.90x time.")]
    [SerializeField, Range(0.02f, 0.2f)] private float prepSpeedBonusPerLevel = 0.08f;
    [Tooltip("Floor so stations never become instant.")]
    [SerializeField, Range(0.25f, 0.9f)] private float minPrepDurationMultiplier = 0.45f;
    [SerializeField, Min(0)] private int prepBaseCost = 15;
    [SerializeField, Min(0)] private int prepCostPerLevel = 8;

    private int carryUpgradeLevel;
    private int prepSpeedUpgradeLevel;
    private float nextUpgradeUnscaled = -999f;
    private int lastUpgradeFrame = -1;

    public event System.Action Changed;

    public int CarryUpgradeLevel => carryUpgradeLevel;
    public int PrepSpeedUpgradeLevel => prepSpeedUpgradeLevel;
    public int MaxCarryUpgradeLevel => maxCarryUpgradeLevel;
    public int MaxPrepUpgradeLevel => maxPrepUpgradeLevel;
    public int CarryBonusPerLevel => carryBonusPerLevel;

    public bool IsUnlocked
    {
        get
        {
            int level = GameSession.EnsureExists().CurrentLevel;
            return level >= unlockLevel;
        }
    }

    /// <summary>Extra carry slots from purchased upgrades (additive on top of level capacity).</summary>
    public int CarryCapacityBonus => carryUpgradeLevel * carryBonusPerLevel;

    /// <summary>
    /// Multiplier applied to wash/chop/cook/fry durations. 1 = no upgrade.
    /// Lower is faster; never below minPrepDurationMultiplier.
    /// </summary>
    public float PrepDurationMultiplier
    {
        get
        {
            if (prepSpeedUpgradeLevel <= 0)
                return 1f;
            float mult = 1f - prepSpeedBonusPerLevel * prepSpeedUpgradeLevel;
            return Mathf.Clamp(mult, minPrepDurationMultiplier, 1f);
        }
    }

    public int GetCarryUpgradeCost()
    {
        if (carryUpgradeLevel >= maxCarryUpgradeLevel)
            return 0;
        return Mathf.Max(0, carryBaseCost + carryCostPerLevel * carryUpgradeLevel);
    }

    public int GetPrepSpeedUpgradeCost()
    {
        if (prepSpeedUpgradeLevel >= maxPrepUpgradeLevel)
            return 0;
        return Mathf.Max(0, prepBaseCost + prepCostPerLevel * prepSpeedUpgradeLevel);
    }

    public int PreviewCarryCapacity(int baseCapacity)
    {
        return Mathf.Max(1, baseCapacity + CarryCapacityBonus);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public static PlayerUpgradeService EnsureExists()
    {
        if (Instance != null)
            return Instance;

        PlayerUpgradeService existing = FindFirstObjectByType<PlayerUpgradeService>();
        if (existing != null)
            return existing;

        if (!Application.isPlaying)
            return null;

        GameSession session = GameSession.EnsureExists();
        PlayerUpgradeService onSession = session.GetComponent<PlayerUpgradeService>();
        if (onSession != null)
            return onSession;

        return session.gameObject.AddComponent<PlayerUpgradeService>();
    }

    public UpgradeResult TryUpgradeCarry()
    {
        if (!CanAttemptPurchase())
            return UpgradeResult.Invalid;
        if (!IsUnlocked)
            return UpgradeResult.Locked;
        if (carryUpgradeLevel >= maxCarryUpgradeLevel)
            return UpgradeResult.MaxLevel;

        int cost = GetCarryUpgradeCost();
        GameSession session = GameSession.EnsureExists();
        if (cost > 0 && !session.TrySpendMoney(cost))
            return UpgradeResult.CannotAfford;

        carryUpgradeLevel++;
        Changed?.Invoke();
        GameSaveSystem.SaveNow();
        return UpgradeResult.Upgraded;
    }

    public UpgradeResult TryUpgradePrepSpeed()
    {
        if (!CanAttemptPurchase())
            return UpgradeResult.Invalid;
        if (!IsUnlocked)
            return UpgradeResult.Locked;
        if (prepSpeedUpgradeLevel >= maxPrepUpgradeLevel)
            return UpgradeResult.MaxLevel;

        int cost = GetPrepSpeedUpgradeCost();
        GameSession session = GameSession.EnsureExists();
        if (cost > 0 && !session.TrySpendMoney(cost))
            return UpgradeResult.CannotAfford;

        prepSpeedUpgradeLevel++;
        Changed?.Invoke();
        GameSaveSystem.SaveNow();
        return UpgradeResult.Upgraded;
    }

    public void ResetAll()
    {
        carryUpgradeLevel = 0;
        prepSpeedUpgradeLevel = 0;
        Changed?.Invoke();
    }

    public void ApplyLoadedLevels(int carryLevel, int prepLevel)
    {
        carryUpgradeLevel = Mathf.Clamp(carryLevel, 0, maxCarryUpgradeLevel);
        prepSpeedUpgradeLevel = Mathf.Clamp(prepLevel, 0, maxPrepUpgradeLevel);
        Changed?.Invoke();
    }

    private bool CanAttemptPurchase()
    {
        if (Time.frameCount == lastUpgradeFrame || Time.unscaledTime < nextUpgradeUnscaled)
            return false;
        lastUpgradeFrame = Time.frameCount;
        nextUpgradeUnscaled = Time.unscaledTime + 0.2f;
        return true;
    }
}
