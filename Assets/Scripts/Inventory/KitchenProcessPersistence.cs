using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Stores in-progress kitchen station work on the persistent GameSession object
/// so items are not lost during Restaurant/Kitchen scene transitions.
/// </summary>
public class KitchenProcessPersistence : MonoBehaviour
{
    public static KitchenProcessPersistence Instance { get; private set; }

    [Serializable]
    public class ProcessRecord
    {
        public string StationKey;
        public IngredientId InputId;
        public IngredientState InputState;
        public IngredientId OutputId;
        public IngredientState OutputState;
        public float StartGameplayTime;
        public float Duration;
        public bool OutputReady;
    }

    private readonly List<ProcessRecord> records = new List<ProcessRecord>();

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

    public static KitchenProcessPersistence EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameSession session = GameSession.EnsureExists();
        KitchenProcessPersistence existing = session.GetComponent<KitchenProcessPersistence>();
        if (existing != null)
            return existing;

        return session.gameObject.AddComponent<KitchenProcessPersistence>();
    }

    public ProcessRecord Get(string stationKey)
    {
        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].StationKey == stationKey)
                return records[i];
        }

        return null;
    }

    public void Save(ProcessRecord record)
    {
        if (record == null || string.IsNullOrEmpty(record.StationKey))
            return;

        for (int i = 0; i < records.Count; i++)
        {
            if (records[i].StationKey != record.StationKey)
                continue;
            records[i] = record;
            return;
        }

        records.Add(record);
    }

    public void Clear(string stationKey)
    {
        for (int i = records.Count - 1; i >= 0; i--)
        {
            if (records[i].StationKey == stationKey)
                records.RemoveAt(i);
        }
    }
}
