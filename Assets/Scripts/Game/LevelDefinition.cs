using UnityEngine;

/// <summary>
/// Configurable per-level objectives, order rules, assistant flag, and star thresholds.
/// </summary>
[CreateAssetMenu(fileName = "LevelDefinition", menuName = "Krusty Krab/Level Definition")]
public class LevelDefinition : ScriptableObject
{
    [Header("Identity")]
    [Min(1)] public int levelNumber = 1;

    [Header("Customers")]
    [Tooltip("Total customers that must visit during this level.")]
    [Min(1)] public int totalCustomers = 2;
    [Tooltip("Max customers present at once.")]
    [Min(1)] public int concurrentCustomerCap = 2;
    [Min(0.5f)] public float spawnInterval = 8f;
    [Min(5f)] public float patienceSeconds = 120f;
    [Min(5f)] public float registrationPatienceSeconds = 90f;
    [Tooltip("When true, customers have no patience bars and will not abandon from timeouts (Level 1 tutorial).")]
    public bool disableCustomerPatience;
    [Min(0)] public int carryCapacity = 10;

    [Header("Order Limits Per Customer")]
    [Min(0)] public int minBurgersPerCustomer = 0;
    [Min(0)] public int maxBurgersPerCustomer = 1;
    [Min(0)] public int minSodasPerCustomer = 0;
    [Min(0)] public int maxSodasPerCustomer = 1;
    [Min(0)] public int minFriesPerCustomer = 0;
    [Min(0)] public int maxFriesPerCustomer = 0;

    [Header("Exact Level Totals (optional)")]
    [Tooltip("When true, generated orders collectively match the required totals.")]
    public bool enforceExactTotals = true;
    [Min(0)] public int requiredTotalBurgers = 1;
    [Min(0)] public int requiredTotalSodas = 2;
    [Min(0)] public int requiredTotalFries = 0;

    [Header("Assistant")]
    public bool enableAssistant = false;

    [Header("Star Rating (satisfaction score thresholds)")]
    [Tooltip("Satisfaction delta needed for 1 star. Below this yields 0 stars.")]
    [Min(0)] public int oneStarMinSatisfaction = 1;
    [Min(0)] public int twoStarMinSatisfaction = 2;
    [Min(0)] public int threeStarMinSatisfaction = 3;

    public int EvaluateStars(int satisfactionScore)
    {
        if (satisfactionScore >= threeStarMinSatisfaction)
            return 3;
        if (satisfactionScore >= twoStarMinSatisfaction)
            return 2;
        if (satisfactionScore >= oneStarMinSatisfaction)
            return 1;
        return 0;
    }

    public LevelSpawnSettings ToSpawnSettings()
    {
        return new LevelSpawnSettings
        {
            level = levelNumber,
            spawnInterval = spawnInterval,
            maxCustomers = concurrentCustomerCap,
            patienceSeconds = patienceSeconds,
            registrationPatienceSeconds = registrationPatienceSeconds,
            carryCapacity = carryCapacity
        };
    }
}
