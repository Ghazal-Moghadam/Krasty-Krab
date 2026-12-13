using UnityEngine;

/// <summary>
/// FALLBACK-ONLY spawn pacing when no LevelCatalog LevelDefinition is active.
/// Authoritative campaign values live on Assets/Data/Levels/Level1–Level4
/// (LevelDefinition via LevelDirector.CurrentDefinition). Keep these entries
/// synchronized with those assets so accidental fallback use matches production.
/// </summary>
[CreateAssetMenu(fileName = "LevelProgression", menuName = "Krusty Krab/Level Progression")]
public class LevelProgressionData : ScriptableObject
{
    [SerializeField] private LevelSpawnSettings[] levels =
    {
        // Mirrored from Level1–Level4.asset (concurrentCustomerCap → maxCustomers).
        new LevelSpawnSettings { level = 1, spawnInterval = 6f, maxCustomers = 2, patienceSeconds = 180f, registrationPatienceSeconds = 135f, carryCapacity = 10 },
        new LevelSpawnSettings { level = 2, spawnInterval = 5.5f, maxCustomers = 3, patienceSeconds = 150f, registrationPatienceSeconds = 110f, carryCapacity = 13 },
        new LevelSpawnSettings { level = 3, spawnInterval = 5f, maxCustomers = 3, patienceSeconds = 80f, registrationPatienceSeconds = 60f, carryCapacity = 16 },
        new LevelSpawnSettings { level = 4, spawnInterval = 4.5f, maxCustomers = 4, patienceSeconds = 65f, registrationPatienceSeconds = 50f, carryCapacity = 19 }
    };

    public LevelSpawnSettings GetSettings(int level)
    {
        if (levels == null || levels.Length == 0)
        {
            return new LevelSpawnSettings
            {
                level = Mathf.Max(1, level),
                spawnInterval = 6f,
                maxCustomers = 4,
                patienceSeconds = 90f,
                registrationPatienceSeconds = 70f
            };
        }

        LevelSpawnSettings best = levels[0];
        for (int i = 0; i < levels.Length; i++)
        {
            LevelSpawnSettings entry = levels[i];
            if (entry == null)
                continue;

            if (entry.level <= level && entry.level >= best.level)
                best = entry;
        }

        return best;
    }
}
