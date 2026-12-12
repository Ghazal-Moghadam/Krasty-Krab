using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Tracks dirty restaurant seats and pending dirty plates after customers leave to pay.
/// Dirty seats cannot be assigned until cleaned. Lives on GameSession.
/// </summary>
public class DirtyTableTracker : MonoBehaviour
{
    public static DirtyTableTracker Instance { get; private set; }

    [Header("Table Sprites (assign in Inspector)")]
    [SerializeField] private Sprite dirtyTableSprite;
    [SerializeField] private Sprite cleanTableSprite;

    private readonly HashSet<int> dirtySeatIndices = new HashSet<int>();
    private readonly HashSet<int> pendingDirtyPlates = new HashSet<int>();
    private readonly Dictionary<int, DirtyTableSpot> spots = new Dictionary<int, DirtyTableSpot>();
    private readonly Dictionary<int, Vector3> dirtyPositions = new Dictionary<int, Vector3>();
    private readonly Dictionary<int, string> dirtyLabels = new Dictionary<int, string>();
    private readonly Dictionary<int, Sprite> cleanSpriteCache = new Dictionary<int, Sprite>();

    public IReadOnlyCollection<int> DirtySeatIndices => dirtySeatIndices;
    public int DirtyCount => dirtySeatIndices.Count;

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

    public static DirtyTableTracker EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameSession session = GameSession.EnsureExists();
        DirtyTableTracker existing = session.GetComponent<DirtyTableTracker>();
        if (existing != null)
            return existing;

        return session.gameObject.AddComponent<DirtyTableTracker>();
    }

    public bool IsDirty(int seatIndex)
    {
        return seatIndex >= 0 && dirtySeatIndices.Contains(seatIndex);
    }

    public bool HasPendingPlate(int seatIndex)
    {
        return seatIndex >= 0 && pendingDirtyPlates.Contains(seatIndex);
    }

    public void MarkDirty(int seatIndex, Vector3 worldPosition, string tableLabel, bool hasDirtyPlate)
    {
        if (seatIndex < 0)
            return;

        dirtySeatIndices.Add(seatIndex);
        dirtyPositions[seatIndex] = worldPosition;
        dirtyLabels[seatIndex] = tableLabel;
        if (hasDirtyPlate)
            pendingDirtyPlates.Add(seatIndex);
        else
            pendingDirtyPlates.Remove(seatIndex);

        EnsureSpot(seatIndex, worldPosition, tableLabel, hasDirtyPlate);
    }

    public void MarkDirty(int seatIndex, Vector3 worldPosition, string tableLabel)
    {
        MarkDirty(seatIndex, worldPosition, tableLabel, hasDirtyPlate: true);
    }

    public void ClearPendingPlate(int seatIndex)
    {
        pendingDirtyPlates.Remove(seatIndex);
    }

    public bool TryClean(int seatIndex)
    {
        if (!IsDirty(seatIndex))
            return false;

        dirtySeatIndices.Remove(seatIndex);
        pendingDirtyPlates.Remove(seatIndex);
        dirtyPositions.Remove(seatIndex);
        dirtyLabels.Remove(seatIndex);

        DirtyTableSpot spot;
        if (spots.TryGetValue(seatIndex, out spot) && spot != null)
            Destroy(spot.gameObject);
        spots.Remove(seatIndex);
        return true;
    }

    public void ClearAll()
    {
        List<int> keys = new List<int>(dirtySeatIndices);
        for (int i = 0; i < keys.Count; i++)
            TryClean(keys[i]);
        dirtySeatIndices.Clear();
        pendingDirtyPlates.Clear();
        dirtyPositions.Clear();
        dirtyLabels.Clear();
        spots.Clear();
        cleanSpriteCache.Clear();
    }

    public void SetTableSprites(Sprite dirtySprite, Sprite cleanSprite)
    {
        if (dirtySprite != null)
            dirtyTableSprite = dirtySprite;
        if (cleanSprite != null)
            cleanTableSprite = cleanSprite;

        foreach (KeyValuePair<int, DirtyTableSpot> pair in spots)
        {
            if (pair.Value != null)
                pair.Value.ConfigureSprites(dirtyTableSprite, ResolveCleanSprite(pair.Key), null);
        }
    }

    public void RebuildVisualsInRestaurant()
    {
        CustomerSpawner spawner = FindFirstObjectByType<CustomerSpawner>();
        if (spawner == null || spawner.SeatPoints == null)
            return;

        List<int> dirty = new List<int>(dirtySeatIndices);
        for (int i = 0; i < dirty.Count; i++)
        {
            int seatIndex = dirty[i];
            if (seatIndex < 0 || seatIndex >= spawner.SeatPoints.Length)
                continue;
            Transform seat = spawner.SeatPoints[seatIndex];
            if (seat == null)
                continue;
            Vector3 pos;
            if (!dirtyPositions.TryGetValue(seatIndex, out pos))
                pos = seat.position;
            string label;
            if (!dirtyLabels.TryGetValue(seatIndex, out label))
                label = seat.parent != null ? seat.parent.name : seat.name;
            EnsureSpot(seatIndex, pos, label, HasPendingPlate(seatIndex));
        }
    }

    private void EnsureSpot(int seatIndex, Vector3 worldPosition, string tableLabel, bool hasDirtyPlate)
    {
        SpriteRenderer tableRenderer = FindTableSpriteRenderer(seatIndex);
        // Anchor dirty visuals to the table top, never to chair seat points.
        Vector3 spotPosition = tableRenderer != null
            ? tableRenderer.bounds.center
            : worldPosition + Vector3.down * 0.15f;

        DirtyTableSpot existing;
        if (spots.TryGetValue(seatIndex, out existing) && existing != null)
        {
            existing.transform.position = spotPosition;
            existing.ConfigureSprites(ResolveDirtySprite(), ResolveCleanSprite(seatIndex), tableRenderer);
            return;
        }

        spots.Remove(seatIndex);

        GameObject go = new GameObject("DirtyTable_" + seatIndex);
        go.transform.position = spotPosition;
        DirtyTableSpot spot = go.AddComponent<DirtyTableSpot>();
        CacheCleanSprite(seatIndex, tableRenderer);
        spot.Initialize(seatIndex, tableLabel, hasDirtyPlate);
        spot.ConfigureSprites(ResolveDirtySprite(), ResolveCleanSprite(seatIndex), tableRenderer);
        spots[seatIndex] = spot;
    }

    private Sprite ResolveDirtySprite()
    {
        if (dirtyTableSprite != null)
            return dirtyTableSprite;

        // Fallback so dirty tables still show Restaurant_29 if the Inspector field was not wired yet.
#if UNITY_EDITOR
        UnityEngine.Object[] assets = UnityEditor.AssetDatabase.LoadAllAssetsAtPath(
            "Assets/Sprites/Environment/Restaurant.png");
        for (int i = 0; i < assets.Length; i++)
        {
            Sprite sprite = assets[i] as Sprite;
            if (sprite != null && sprite.name == "Restaurant_29")
            {
                dirtyTableSprite = sprite;
                return dirtyTableSprite;
            }
        }
#endif
        Sprite[] loaded = Resources.FindObjectsOfTypeAll<Sprite>();
        for (int i = 0; i < loaded.Length; i++)
        {
            if (loaded[i] != null && loaded[i].name == "Restaurant_29")
            {
                dirtyTableSprite = loaded[i];
                return dirtyTableSprite;
            }
        }

        return dirtyTableSprite;
    }

    private Sprite ResolveCleanSprite(int seatIndex)
    {
        Sprite cached;
        if (cleanSpriteCache.TryGetValue(seatIndex, out cached) && cached != null)
            return cached;
        return cleanTableSprite;
    }

    private void CacheCleanSprite(int seatIndex, SpriteRenderer tableRenderer)
    {
        if (tableRenderer == null || tableRenderer.sprite == null)
            return;
        if (!cleanSpriteCache.ContainsKey(seatIndex))
            cleanSpriteCache[seatIndex] = tableRenderer.sprite;
    }

    private static SpriteRenderer FindTableSpriteRenderer(int seatIndex)
    {
        CustomerSpawner spawner = UnityEngine.Object.FindFirstObjectByType<CustomerSpawner>();
        if (spawner == null || spawner.SeatPoints == null)
            return null;
        if (seatIndex < 0 || seatIndex >= spawner.SeatPoints.Length)
            return null;

        Transform seat = spawner.SeatPoints[seatIndex];
        if (seat == null)
            return null;

        Transform tableRoot = seat.parent != null ? seat.parent : seat;
        SpriteRenderer[] renderers = tableRoot.GetComponentsInChildren<SpriteRenderer>(true);
        SpriteRenderer fallback = null;
        for (int i = 0; i < renderers.Length; i++)
        {
            SpriteRenderer sr = renderers[i];
            if (sr == null)
                continue;

            // Never target chairs — DirtyIcon / dirty table sprites belong on table tops only.
            if (IsChairTransform(sr.transform))
                continue;

            if (sr.gameObject.name.IndexOf("TableSprite", System.StringComparison.OrdinalIgnoreCase) >= 0
                || sr.gameObject.name.IndexOf("Table", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return sr;

            if (fallback == null)
                fallback = sr;
        }

        return fallback;
    }

    private static bool IsChairTransform(Transform t)
    {
        while (t != null)
        {
            if (t.name.IndexOf("Chair", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return true;
            // Stop at table root; chairs are children of tables, not parents.
            if (t.name.IndexOf("Table_", System.StringComparison.OrdinalIgnoreCase) >= 0)
                return false;
            t = t.parent;
        }

        return false;
    }
}
