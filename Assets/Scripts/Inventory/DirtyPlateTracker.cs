using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Tracks clean-plate consumption for serving and used plates left on restaurant tables.
/// Total plates in the economy stay at the configured starting stock (10).
/// </summary>
public class DirtyPlateTracker : MonoBehaviour
{
    public static DirtyPlateTracker Instance { get; private set; }

    [Serializable]
    public class DirtyPlateDrop
    {
        public int DropId;
        public Vector3 Position;
        public int SeatIndex;
        public string TableLabel;
    }

    private readonly List<DirtyPlateDrop> drops = new List<DirtyPlateDrop>();
    private int nextDropId = 1;
    private int platesInUse;
    private bool sceneHooked;

    public int PlatesInUse => platesInUse;
    public IReadOnlyList<DirtyPlateDrop> Drops => drops;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(this);
            return;
        }

        Instance = this;
        HookScene();
    }

    private void OnDestroy()
    {
        UnhookScene();
        if (Instance == this)
            Instance = null;
    }

    public static DirtyPlateTracker EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameSession session = GameSession.EnsureExists();
        DirtyPlateTracker existing = session.GetComponent<DirtyPlateTracker>();
        if (existing != null)
            return existing;

        return session.gameObject.AddComponent<DirtyPlateTracker>();
    }

    public static bool TryConsumeCleanPlateFromCarry()
    {
        return TryConsumeCleanPlateFromCarry(InventoryStock.EnsureExists().Carry);
    }

    public static bool TryConsumeCleanPlateFromCarry(PlayerCarryInventory carry)
    {
        if (carry == null)
            return false;

        DirtyPlateTracker tracker = EnsureExists();
        if (carry.TryRemove(IngredientId.Plate, 1, IngredientState.Washed)
            || carry.TryRemove(IngredientId.Plate, 1, IngredientState.Raw))
        {
            tracker.platesInUse++;
            return true;
        }

        return false;
    }

    public static void RefundCleanPlateToCarry()
    {
        RefundCleanPlateToCarry(InventoryStock.EnsureExists().Carry);
    }

    public static void RefundCleanPlateToCarry(PlayerCarryInventory carry)
    {
        DirtyPlateTracker tracker = EnsureExists();
        if (carry == null)
            return;

        if (tracker.platesInUse > 0)
            tracker.platesInUse--;

        carry.TryAdd(IngredientId.Plate, 1, IngredientState.Raw);
    }

    /// <summary>
    /// Marks one plated meal as in-use at a table (e.g. after delivering an assembled burger
    /// whose plate was already consumed during assembly).
    /// </summary>
    public void NotifyPlatedMealServed()
    {
        platesInUse++;
    }

    public void UndoPlatedMealServed()
    {
        if (platesInUse > 0)
            platesInUse--;
    }

    /// <summary>
    /// Customer left a plated meal on the table that will transfer to carry when the table is cleaned.
    /// </summary>
    public void NotifyPlateLeftOnTable()
    {
        if (platesInUse > 0)
            platesInUse--;
    }

    public void DropUsedPlate(Vector3 worldPosition, int seatIndex, string tableLabel)
    {
        if (platesInUse > 0)
            platesInUse--;

        DirtyPlateDrop drop = new DirtyPlateDrop
        {
            DropId = nextDropId++,
            Position = worldPosition,
            SeatIndex = seatIndex,
            TableLabel = tableLabel
        };
        drops.Add(drop);

        if (IsRestaurantLoaded())
            SpawnPickup(drop);
    }

    public void ClearAll()
    {
        drops.Clear();
        platesInUse = 0;
        UsedPlatePickup[] existing = FindObjectsByType<UsedPlatePickup>(FindObjectsSortMode.None);
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null)
                Destroy(existing[i].gameObject);
        }
    }

    public bool TryCollectDrop(int dropId)
    {
        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        if (carry == null || !carry.CanAdd(1))
            return false;

        for (int i = 0; i < drops.Count; i++)
        {
            if (drops[i].DropId != dropId)
                continue;

            if (!carry.TryAdd(IngredientId.Plate, 1, IngredientState.Dirty))
                return false;

            drops.RemoveAt(i);
            DestroyPickupsWithId(dropId);
            return true;
        }

        return false;
    }

    private void HookScene()
    {
        if (sceneHooked)
            return;
        SceneManager.sceneLoaded += HandleSceneLoaded;
        sceneHooked = true;
    }

    private void UnhookScene()
    {
        if (!sceneHooked)
            return;
        SceneManager.sceneLoaded -= HandleSceneLoaded;
        sceneHooked = false;
    }

    private void HandleSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (scene.name != CustomerManager.RestaurantSceneName)
            return;

        for (int i = 0; i < drops.Count; i++)
            SpawnPickup(drops[i]);
    }

    private static bool IsRestaurantLoaded()
    {
        Scene scene = SceneManager.GetActiveScene();
        return scene.IsValid() && scene.name == CustomerManager.RestaurantSceneName;
    }

    private void SpawnPickup(DirtyPlateDrop drop)
    {
        UsedPlatePickup[] existing = FindObjectsByType<UsedPlatePickup>(FindObjectsSortMode.None);
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].DropId == drop.DropId)
                return;
        }

        GameObject go = new GameObject("UsedPlate_" + drop.DropId);
        go.transform.position = drop.Position;
        SpriteRenderer sr = go.AddComponent<SpriteRenderer>();
        IngredientData data = InventoryStock.EnsureExists().GetData(IngredientId.Plate);
        sr.sprite = data != null ? data.Icon : null;
        sr.color = new Color(0.55f, 0.45f, 0.35f, 1f);
        sr.sortingLayerName = "Characters";
        sr.sortingOrder = 35;
        go.transform.localScale = Vector3.one * 0.35f;

        CircleCollider2D col = go.AddComponent<CircleCollider2D>();
        col.isTrigger = true;
        col.radius = 0.45f;

        UsedPlatePickup pickup = go.AddComponent<UsedPlatePickup>();
        pickup.Initialize(drop.DropId, drop.SeatIndex, drop.TableLabel);
    }

    private static void DestroyPickupsWithId(int dropId)
    {
        UsedPlatePickup[] existing = FindObjectsByType<UsedPlatePickup>(FindObjectsSortMode.None);
        for (int i = 0; i < existing.Length; i++)
        {
            if (existing[i] != null && existing[i].DropId == dropId)
                Destroy(existing[i].gameObject);
        }
    }
}
