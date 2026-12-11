using System;
using UnityEngine;

/// <summary>
/// Spawn pacing for one restaurant level. Later levels can raise capacity and shorten patience.
/// </summary>
[Serializable]
public class LevelSpawnSettings
{
    [Min(1)] public int level = 1;
    [Min(0.5f)] public float spawnInterval = 8f;
    [Min(1)] public int maxCustomers = 3;
    [Tooltip("Patience while waiting for food after the order is registered.")]
    [Min(5f)] public float patienceSeconds = 120f;
    [Tooltip("Patience while seated waiting for SpongeBob to register the order.")]
    [Min(5f)] public float registrationPatienceSeconds = 90f;
}
