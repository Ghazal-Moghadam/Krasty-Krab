using UnityEngine;

/// <summary>
/// Ordered list of level definitions used by LevelDirector.
/// Campaign levels are production entries with levelNumber &lt; 90.
/// Level 90+ entries are test-only and excluded from campaign progression.
/// </summary>
[CreateAssetMenu(fileName = "LevelCatalog", menuName = "Krusty Krab/Level Catalog")]
public class LevelCatalog : ScriptableObject
{
    [SerializeField] private LevelDefinition[] levels;

    /// <summary>Test-only levels use numbers at or above this threshold.</summary>
    public const int TestLevelNumberMin = 90;

    public LevelDefinition[] Levels => levels;

    public LevelDefinition GetLevel(int levelNumber)
    {
        if (levels == null || levels.Length == 0)
            return null;

        LevelDefinition best = null;
        for (int i = 0; i < levels.Length; i++)
        {
            LevelDefinition entry = levels[i];
            if (entry == null)
                continue;
            if (entry.levelNumber == levelNumber)
                return entry;
            if (entry.levelNumber <= levelNumber
                && (best == null || entry.levelNumber > best.levelNumber))
                best = entry;
        }

        return best;
    }

    /// <summary>Exact match only — no fallback to a lower level.</summary>
    public LevelDefinition GetExactLevel(int levelNumber)
    {
        if (levels == null)
            return null;

        for (int i = 0; i < levels.Length; i++)
        {
            LevelDefinition entry = levels[i];
            if (entry != null && entry.levelNumber == levelNumber)
                return entry;
        }

        return null;
    }

    public bool IsCampaignLevel(LevelDefinition definition)
    {
        return definition != null && definition.levelNumber < TestLevelNumberMin;
    }

    /// <summary>Highest production campaign level number, or 0 if none.</summary>
    public int GetMaxCampaignLevelNumber()
    {
        int max = 0;
        if (levels == null)
            return max;

        for (int i = 0; i < levels.Length; i++)
        {
            LevelDefinition entry = levels[i];
            if (entry == null || entry.levelNumber >= TestLevelNumberMin)
                continue;
            if (entry.levelNumber > max)
                max = entry.levelNumber;
        }

        return max;
    }

    public bool HasNextCampaignLevel(int currentLevelNumber)
    {
        if (currentLevelNumber >= TestLevelNumberMin)
            return false;
        return GetExactLevel(currentLevelNumber + 1) != null
            && GetExactLevel(currentLevelNumber + 1).levelNumber < TestLevelNumberMin;
    }
}
