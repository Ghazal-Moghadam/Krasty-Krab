using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

/// <summary>
/// Local JSON save/load for campaign progression, economy, upgrades, and level results.
/// Does not store scene object references. Safe defaults when missing/corrupt.
/// </summary>
public static class GameSaveSystem
{
    private const string FileName = "krusty_krab_save.json";
    private const int CurrentVersion = 1;

    [Serializable]
    public class LevelResultRecord
    {
        public int LevelNumber;
        public int Stars;
        public float RevenueEarned;
        public float MoneySpent;
        public float FinalBalance;
        public int CustomersServed;
        public int CustomersAbandoned;
        public int SatisfactionScore;
        public bool CampaignComplete;
        public long CompletedUnix;
    }

    [Serializable]
    public class QualityEntry
    {
        public string Id;
        public int Level;
    }

    [Serializable]
    public class SaveData
    {
        public int Version = CurrentVersion;
        public int HighestUnlockedLevel = 1;
        public int CurrentLevel = 1;
        public float Money = 20f;
        public int SatisfactionScore;
        public int DissatisfiedCount;
        public int CarryUpgradeLevel;
        public int PrepSpeedUpgradeLevel;
        public List<QualityEntry> IngredientQuality = new List<QualityEntry>();
        public List<LevelResultRecord> LevelResults = new List<LevelResultRecord>();
        public bool HasCampaignProgress;
    }

    private static SaveData cached;
    private static bool loadedThisSession;

    public static string SavePath => Path.Combine(Application.persistentDataPath, FileName);

    public static SaveData Current
    {
        get
        {
            if (!loadedThisSession)
                LoadIntoCache();
            return cached ?? CreateDefault();
        }
    }

    public static bool HasSaveFile()
    {
        try
        {
            return File.Exists(SavePath);
        }
        catch
        {
            return false;
        }
    }

    public static SaveData CreateDefault()
    {
        return new SaveData
        {
            Version = CurrentVersion,
            HighestUnlockedLevel = 1,
            CurrentLevel = 1,
            Money = 20f,
            IngredientQuality = new List<QualityEntry>(),
            LevelResults = new List<LevelResultRecord>(),
            HasCampaignProgress = false
        };
    }

    public static void LoadIntoCache()
    {
        loadedThisSession = true;
        cached = TryReadFile();
        if (cached == null)
            cached = CreateDefault();
        Sanitize(cached);
    }

    public static void ApplyToRuntime()
    {
        SaveData data = Current;
        GameSession session = GameSession.EnsureExists();
        session.ApplyLoadedSave(
            data.CurrentLevel,
            data.Money,
            data.SatisfactionScore,
            data.DissatisfiedCount,
            data.HighestUnlockedLevel);

        IngredientQualityService quality = IngredientQualityService.EnsureExists();
        if (quality != null)
        {
            var ids = new List<string>();
            var levels = new List<int>();
            if (data.IngredientQuality != null)
            {
                for (int i = 0; i < data.IngredientQuality.Count; i++)
                {
                    if (data.IngredientQuality[i] == null)
                        continue;
                    ids.Add(data.IngredientQuality[i].Id);
                    levels.Add(data.IngredientQuality[i].Level);
                }
            }
            quality.ApplyLoadedQualities(ids, levels);
        }

        PlayerUpgradeService upgrades = PlayerUpgradeService.EnsureExists();
        if (upgrades != null)
            upgrades.ApplyLoadedLevels(data.CarryUpgradeLevel, data.PrepSpeedUpgradeLevel);
    }

    public static void SaveNow()
    {
        SaveData data = CaptureFromRuntime();
        cached = data;
        loadedThisSession = true;
        try
        {
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(SavePath, json);
        }
        catch (Exception ex)
        {
            Debug.LogWarning("GameSaveSystem: failed to write save — " + ex.Message);
        }
    }

    public static SaveData CaptureFromRuntime()
    {
        SaveData data = cached != null ? cached : CreateDefault();
        GameSession session = GameSession.Instance;
        if (session != null)
        {
            data.CurrentLevel = Mathf.Max(1, session.CurrentLevel);
            data.Money = session.Money;
            data.SatisfactionScore = session.SatisfactionScore;
            data.DissatisfiedCount = session.DissatisfiedCount;
            data.HighestUnlockedLevel = Mathf.Max(data.HighestUnlockedLevel, session.HighestUnlockedLevel);
            data.HasCampaignProgress = true;
        }

        IngredientQualityService quality = IngredientQualityService.Instance;
        if (quality != null)
        {
            var ids = new List<string>();
            var levels = new List<int>();
            quality.ExportQualities(ids, levels);
            data.IngredientQuality = new List<QualityEntry>();
            for (int i = 0; i < ids.Count; i++)
            {
                data.IngredientQuality.Add(new QualityEntry { Id = ids[i], Level = levels[i] });
            }
        }

        PlayerUpgradeService upgrades = PlayerUpgradeService.Instance;
        if (upgrades != null)
        {
            data.CarryUpgradeLevel = upgrades.CarryUpgradeLevel;
            data.PrepSpeedUpgradeLevel = upgrades.PrepSpeedUpgradeLevel;
        }

        data.Version = CurrentVersion;
        Sanitize(data);
        return data;
    }

    public static void RecordLevelResult(LevelResultRecord result)
    {
        if (result == null)
            return;

        SaveData data = Current;
        if (data.LevelResults == null)
            data.LevelResults = new List<LevelResultRecord>();

        // Replace existing record for the same level so retries do not stack history incorrectly.
        for (int i = data.LevelResults.Count - 1; i >= 0; i--)
        {
            if (data.LevelResults[i] != null && data.LevelResults[i].LevelNumber == result.LevelNumber)
                data.LevelResults.RemoveAt(i);
        }

        data.LevelResults.Add(result);
        data.HighestUnlockedLevel = Mathf.Max(data.HighestUnlockedLevel, result.LevelNumber + (result.CampaignComplete ? 0 : 1));
        if (result.CampaignComplete)
            data.HighestUnlockedLevel = Mathf.Max(data.HighestUnlockedLevel, result.LevelNumber);
        data.HasCampaignProgress = true;
        cached = data;
        SaveNow();
    }

    /// <summary>
    /// Starts a fresh campaign runtime without deleting the save file history.
    /// Call SaveNow after BeginLevel if progress should overwrite current campaign fields.
    /// </summary>
    public static void BeginNewCampaignRuntime()
    {
        SaveData data = Current;
        // Keep LevelResults history; reset active campaign fields to defaults.
        data.CurrentLevel = 1;
        data.Money = GameSession.EnsureExists().StartingMoney;
        data.SatisfactionScore = 0;
        data.DissatisfiedCount = 0;
        data.CarryUpgradeLevel = 0;
        data.PrepSpeedUpgradeLevel = 0;
        data.IngredientQuality = new List<QualityEntry>();
        data.HasCampaignProgress = true;
        // Do not lower HighestUnlockedLevel — player keeps unlocks for Results browsing.
        cached = data;
    }

    public static IReadOnlyList<LevelResultRecord> GetLevelResults()
    {
        SaveData data = Current;
        if (data.LevelResults == null)
            return Array.Empty<LevelResultRecord>();
        return data.LevelResults;
    }

    private static SaveData TryReadFile()
    {
        try
        {
            if (!File.Exists(SavePath))
                return null;
            string json = File.ReadAllText(SavePath);
            if (string.IsNullOrWhiteSpace(json))
                return null;
            SaveData data = JsonUtility.FromJson<SaveData>(json);
            return data;
        }
        catch (Exception ex)
        {
            Debug.LogWarning("GameSaveSystem: corrupt/unreadable save — using defaults. " + ex.Message);
            return null;
        }
    }

    private static void Sanitize(SaveData data)
    {
        if (data == null)
            return;
        data.Version = CurrentVersion;
        data.HighestUnlockedLevel = Mathf.Clamp(data.HighestUnlockedLevel, 1, 99);
        data.CurrentLevel = Mathf.Clamp(data.CurrentLevel, 1, 99);
        data.Money = Mathf.Max(0f, data.Money);
        data.SatisfactionScore = Mathf.Max(0, data.SatisfactionScore);
        data.DissatisfiedCount = Mathf.Max(0, data.DissatisfiedCount);
        data.CarryUpgradeLevel = Mathf.Clamp(data.CarryUpgradeLevel, 0, 20);
        data.PrepSpeedUpgradeLevel = Mathf.Clamp(data.PrepSpeedUpgradeLevel, 0, 20);
        if (data.IngredientQuality == null)
            data.IngredientQuality = new List<QualityEntry>();
        if (data.LevelResults == null)
            data.LevelResults = new List<LevelResultRecord>();
    }
}
