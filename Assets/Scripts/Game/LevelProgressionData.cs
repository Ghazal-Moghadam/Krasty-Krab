using UnityEngine;

/// <summary>
/// Configurable per-level customer spawn pacing. Create via Assets > Create > Krusty Krab > Level Progression.
/// </summary>
[CreateAssetMenu(fileName = "LevelProgression", menuName = "Krusty Krab/Level Progression")]
public class LevelProgressionData : ScriptableObject
{
    [SerializeField] private LevelSpawnSettings[] levels =
    {
        new LevelSpawnSettings { level = 1, spawnInterval = 8f, maxCustomers = 3, patienceSeconds = 120f, registrationPatienceSeconds = 90f },
        new LevelSpawnSettings { level = 2, spawnInterval = 6.5f, maxCustomers = 4, patienceSeconds = 100f, registrationPatienceSeconds = 75f },
        new LevelSpawnSettings { level = 3, spawnInterval = 5f, maxCustomers = 5, patienceSeconds = 80f, registrationPatienceSeconds = 60f },
        new LevelSpawnSettings { level = 4, spawnInterval = 4f, maxCustomers = 6, patienceSeconds = 60f, registrationPatienceSeconds = 45f },
        new LevelSpawnSettings { level = 5, spawnInterval = 3.2f, maxCustomers = 8, patienceSeconds = 45f, registrationPatienceSeconds = 35f }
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
