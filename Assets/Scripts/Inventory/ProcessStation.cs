using System;
using UnityEngine;

/// <summary>
/// Shared wash / chop / cook / fry station.
/// Wash/chop: progress follows SpongeBob and finished items return to carry.
/// Cook/fry: progress stays on the station, cooking continues while the player walks away,
/// and finished items remain on the station until collected.
/// </summary>
public class ProcessStation : MonoBehaviour
{
    public enum StationKind
    {
        Wash = 0,
        Chop = 1,
        Cook = 2,
        Fry = 3
    }

    public enum StartResult
    {
        Started,
        Busy,
        MissingIngredient,
        InvalidRecipe,
        OutputWaiting
    }

    [Serializable]
    public struct Recipe
    {
        public IngredientId InputId;
        public IngredientState InputState;
        public IngredientId OutputId;
        public IngredientState OutputState;
        [Tooltip("Optional in-progress sprite shown on the station (e.g. patty on the grill).")]
        public Sprite CookingSprite;
    }

    [SerializeField] private StationKind kind = StationKind.Wash;
    [SerializeField] private string stationKey;
    [SerializeField] private Recipe[] recipes;
    [SerializeField, Min(0.1f)] private float durationSeconds = 3f;
    [SerializeField] private Vector3 progressBarOffset = new Vector3(0f, 1.2f, 0f);
    [SerializeField] private Vector3 playerProgressBarOffset = new Vector3(0f, 1.35f, 0f);
    [SerializeField] private Vector2 progressBarSize = new Vector2(1.1f, 0.14f);
    [SerializeField] private Vector3 contentOffset = new Vector3(0f, 0.35f, 0f);
    [SerializeField] private Vector3 contentScale = new Vector3(0.35f, 0.35f, 0.35f);
    [Tooltip("Extra world scale used only for potato icons at wash/chop stations.")]
    [SerializeField] private Vector3 potatoContentScale = new Vector3(0.48f, 0.48f, 0.48f);
    [Tooltip("Keep StationContent upright in world space. Required for stations whose transforms are rotated.")]
    [SerializeField] private bool keepContentUpright = true;
    [SerializeField, Min(0.1f)] private float interactRadius = 1.2f;

    private WorldProgressBar progressBar;
    private SpriteRenderer contentRenderer;
    private bool busy;
    private bool outputReady;
    private float startGameplayTime;
    private float activeDuration;
    private Recipe activeRecipe;
    private bool restored;

    public StationKind Kind => kind;
    public string StationKey => string.IsNullOrEmpty(stationKey) ? name : stationKey;
    public float DurationSeconds => durationSeconds;
    public float InteractRadius => interactRadius;
    public bool IsBusy => busy;
    public bool HasOutputReady => outputReady;
    public Recipe ActiveRecipe => activeRecipe;
    public Recipe[] Recipes => recipes;
    public bool ProgressFollowsPlayer => kind == StationKind.Wash || kind == StationKind.Chop;
    public bool KeepsOutputOnStation => kind == StationKind.Cook || kind == StationKind.Fry;

    private void Awake()
    {
        if (string.IsNullOrEmpty(stationKey))
            stationKey = name;
        EnsureProgressBar();
        EnsureContentVisual();
        RefreshStationVisual();
    }

    private void OnEnable()
    {
        RestoreFromPersistence();
    }

    private void LateUpdate()
    {
        if (!busy && !outputReady)
            return;

        // Keep content/progress upright every frame while the station holds an item.
        // Parent stations are often rotated 270°, which would otherwise hide or skew sprites.
        RefreshStationVisual();
        if (outputReady)
        {
            UpdateProgressBar(1f, visible: false);
            return;
        }

        if (!busy)
            return;

        float now = GameSession.EnsureExists().GameplayTime;
        float elapsed = now - startGameplayTime;
        float amount = activeDuration > 0f ? Mathf.Clamp01(elapsed / activeDuration) : 1f;
        UpdateProgressBar(amount, visible: true);

        if (amount < 1f)
            return;

        CompleteProcess();
    }

    public int CountEligibleRecipes(PlayerCarryInventory carry)
    {
        if (carry == null || recipes == null)
            return 0;

        int count = 0;
        for (int i = 0; i < recipes.Length; i++)
        {
            if (carry.Has(recipes[i].InputId, recipes[i].InputState))
                count++;
        }

        return count;
    }

    public bool TryGetEligibleRecipe(PlayerCarryInventory carry, int eligibleIndex, out Recipe recipe)
    {
        recipe = default;
        if (carry == null || recipes == null || eligibleIndex < 0)
            return false;

        int seen = 0;
        for (int i = 0; i < recipes.Length; i++)
        {
            if (!carry.Has(recipes[i].InputId, recipes[i].InputState))
                continue;
            if (seen == eligibleIndex)
            {
                recipe = recipes[i];
                return true;
            }

            seen++;
        }

        return false;
    }

    public StartResult TryStart(Recipe recipe)
    {
        if (outputReady)
            return StartResult.OutputWaiting;
        if (busy)
            return StartResult.Busy;

        Recipe stationRecipe;
        if (!TryGetKnownRecipe(recipe, out stationRecipe))
            return StartResult.InvalidRecipe;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        if (carry == null || !carry.TryRemove(stationRecipe.InputId, 1, stationRecipe.InputState))
            return StartResult.MissingIngredient;

        busy = true;
        outputReady = false;
        activeRecipe = stationRecipe;
        activeDuration = Mathf.Max(0.1f, durationSeconds);
        startGameplayTime = GameSession.EnsureExists().GameplayTime;
        EnsureProgressBar();
        EnsureContentVisual();
        UpdateProgressBar(0f);
        RefreshStationVisual();
        Persist();
        return StartResult.Started;
    }

    public bool TryCollectOutput(out IngredientId id, out IngredientState state)
    {
        id = default;
        state = default;
        if (!outputReady)
            return false;

        PlayerCarryInventory carry = InventoryStock.EnsureExists().Carry;
        if (carry == null || !carry.CanAdd(1))
            return false;

        if (!carry.TryAdd(activeRecipe.OutputId, 1, activeRecipe.OutputState))
            return false;

        id = activeRecipe.OutputId;
        state = activeRecipe.OutputState;
        ClearProcess();
        return true;
    }

    public float GetProgress01()
    {
        if (outputReady)
            return 1f;
        if (!busy)
            return 0f;
        float elapsed = GameSession.EnsureExists().GameplayTime - startGameplayTime;
        return activeDuration > 0f ? Mathf.Clamp01(elapsed / activeDuration) : 1f;
    }

    private void CompleteProcess()
    {
        outputReady = true;
        busy = true;
        if (progressBar != null)
            progressBar.SetVisible(false);
        RefreshStationVisual();
        Persist();

        // Wash/chop finish into carry. Cook/fry stay on the station until collected.
        if (!KeepsOutputOnStation)
        {
            IngredientId id;
            IngredientState state;
            TryCollectOutput(out id, out state);
        }
    }

    private void ClearProcess()
    {
        busy = false;
        outputReady = false;
        startGameplayTime = 0f;
        activeDuration = 0f;
        if (progressBar != null)
            progressBar.SetVisible(false);
        RefreshStationVisual();
        KitchenProcessPersistence.EnsureExists().Clear(StationKey);
    }

    private void Persist()
    {
        KitchenProcessPersistence.ProcessRecord record = new KitchenProcessPersistence.ProcessRecord
        {
            StationKey = StationKey,
            InputId = activeRecipe.InputId,
            InputState = activeRecipe.InputState,
            OutputId = activeRecipe.OutputId,
            OutputState = activeRecipe.OutputState,
            StartGameplayTime = startGameplayTime,
            Duration = activeDuration,
            OutputReady = outputReady
        };
        KitchenProcessPersistence.EnsureExists().Save(record);
    }

    private void RestoreFromPersistence()
    {
        if (restored)
            return;
        restored = true;

        KitchenProcessPersistence.ProcessRecord record = KitchenProcessPersistence.EnsureExists().Get(StationKey);
        if (record == null)
            return;

        busy = true;
        outputReady = record.OutputReady;
        startGameplayTime = record.StartGameplayTime;
        activeDuration = Mathf.Max(0.1f, record.Duration);
        activeRecipe = FindRecipe(record.InputId, record.InputState, record.OutputId, record.OutputState);

        EnsureProgressBar();
        EnsureContentVisual();
        if (outputReady)
        {
            if (progressBar != null)
                progressBar.SetVisible(false);
            RefreshStationVisual();
            if (!KeepsOutputOnStation)
            {
                IngredientId id;
                IngredientState state;
                TryCollectOutput(out id, out state);
            }
        }
        else
        {
            UpdateProgressBar(GetProgress01());
            RefreshStationVisual();
        }
    }

    private Recipe FindRecipe(IngredientId inId, IngredientState inState, IngredientId outId, IngredientState outState)
    {
        if (recipes == null)
            return default;

        for (int i = 0; i < recipes.Length; i++)
        {
            if (recipes[i].InputId == inId
                && recipes[i].InputState == inState
                && recipes[i].OutputId == outId
                && recipes[i].OutputState == outState)
                return recipes[i];
        }

        return new Recipe
        {
            InputId = inId,
            InputState = inState,
            OutputId = outId,
            OutputState = outState
        };
    }

    private bool TryGetKnownRecipe(Recipe recipe, out Recipe stationRecipe)
    {
        stationRecipe = default;
        if (recipes == null)
            return false;

        for (int i = 0; i < recipes.Length; i++)
        {
            if (recipes[i].InputId == recipe.InputId
                && recipes[i].InputState == recipe.InputState
                && recipes[i].OutputId == recipe.OutputId
                && recipes[i].OutputState == recipe.OutputState)
            {
                stationRecipe = recipes[i];
                return true;
            }
        }

        return false;
    }

    private void UpdateProgressBar(float amount, bool visible = true)
    {
        EnsureProgressBar();
        if (progressBar == null)
            return;

        PlaceProgressBar();
        progressBar.SetVisible(visible);
        if (visible)
            progressBar.SetAmount(amount);
    }

    private void PlaceProgressBar()
    {
        if (progressBar == null)
            return;

        Transform barTransform = progressBar.transform;
        if (ProgressFollowsPlayer)
        {
            PlayerMovement player = FindFirstObjectByType<PlayerMovement>();
            if (player != null)
                barTransform.position = player.transform.position + playerProgressBarOffset;
            // Plate washing only: rotate the player-followed bar by -90 degrees.
            bool plateWash = busy && activeRecipe.InputId == IngredientId.Plate;
            barTransform.rotation = plateWash
                ? Quaternion.Euler(0f, 0f, -90f)
                : Quaternion.identity;
        }
        else
        {
            // Cook/fry bars stay above the station, upright despite parent rotation.
            barTransform.position = transform.position + progressBarOffset;
            barTransform.rotation = Quaternion.identity;
        }

        ApplyCompensatedScale(barTransform, Vector3.one);
    }

    private void EnsureProgressBar()
    {
        if (progressBar != null)
            return;

        Transform existing = transform.Find("ProcessProgressBar");
        GameObject barGo;
        if (existing != null)
            barGo = existing.gameObject;
        else
        {
            barGo = new GameObject("ProcessProgressBar");
            barGo.transform.SetParent(transform, false);
        }

        barGo.transform.localPosition = progressBarOffset;
        progressBar = barGo.GetComponent<WorldProgressBar>();
        if (progressBar == null)
            progressBar = barGo.AddComponent<WorldProgressBar>();
        progressBar.Configure(progressBarSize, false, 60);
        progressBar.SetVisible(false);
    }

    private void EnsureContentVisual()
    {
        if (contentRenderer != null)
            return;

        Transform existing = transform.Find("StationContent");
        GameObject go;
        if (existing != null)
            go = existing.gameObject;
        else
        {
            go = new GameObject("StationContent");
            go.transform.SetParent(transform, false);
        }

        contentRenderer = go.GetComponent<SpriteRenderer>();
        if (contentRenderer == null)
            contentRenderer = go.AddComponent<SpriteRenderer>();
        contentRenderer.sortingLayerName = "Characters";
        contentRenderer.sortingOrder = 55;
        contentRenderer.enabled = false;
        PlaceContentVisual();
    }

    private void PlaceContentVisual()
    {
        if (contentRenderer == null)
            return;

        Transform contentTransform = contentRenderer.transform;
        Vector3 scale = ResolveContentScale();
        Quaternion rotation = Quaternion.Euler(0f, ResolveContentYawDegrees(), 0f);

        if (keepContentUpright)
        {
            // World placement above the station so rotated kitchen props don't spin/hide the item.
            // Yaw is applied per station kind (wash / cook / fry) without rotating the station itself.
            contentTransform.position = transform.position + contentOffset;
            contentTransform.rotation = rotation;
            ApplyCompensatedScale(contentTransform, scale);
        }
        else
        {
            contentTransform.localPosition = contentOffset;
            contentTransform.localRotation = rotation;
            contentTransform.localScale = scale;
        }
    }

    private float ResolveContentYawDegrees()
    {
        // Wash icons: Y = 90. Stove/fryer icons: Y = -90. Chop stays unyawed.
        if (kind == StationKind.Wash)
            return 90f;
        if (kind == StationKind.Cook || kind == StationKind.Fry)
            return -90f;
        return 0f;
    }

    private Vector3 ResolveContentScale()
    {
        // Potato art reads small at wash/chop; enlarge only those station overlays.
        if ((kind == StationKind.Wash || kind == StationKind.Chop) && (busy || outputReady))
        {
            IngredientId id = outputReady ? activeRecipe.OutputId : activeRecipe.InputId;
            if (id == IngredientId.Potato)
                return potatoContentScale;
        }

        return contentScale;
    }

    private void ApplyCompensatedScale(Transform target, Vector3 desiredWorldScale)
    {
        Vector3 lossy = transform.lossyScale;
        target.localScale = new Vector3(
            desiredWorldScale.x / Mathf.Max(0.001f, Mathf.Abs(lossy.x)),
            desiredWorldScale.y / Mathf.Max(0.001f, Mathf.Abs(lossy.y)),
            desiredWorldScale.z / Mathf.Max(0.001f, Mathf.Abs(lossy.z)));
    }

    private void RefreshStationVisual()
    {
        EnsureContentVisual();
        if (contentRenderer == null)
            return;

        PlaceContentVisual();

        if (!busy && !outputReady)
        {
            contentRenderer.enabled = false;
            contentRenderer.sprite = null;
            return;
        }

        Sprite sprite = null;
        Color tint = Color.white;

        if (outputReady)
        {
            IngredientData outData = InventoryStock.EnsureExists().GetData(activeRecipe.OutputId);
            if (outData != null)
            {
                sprite = outData.GetIcon(activeRecipe.OutputState);
                tint = outData.GetIconTint(activeRecipe.OutputState);
            }
        }
        else
        {
            IngredientData inData = InventoryStock.EnsureExists().GetData(activeRecipe.InputId);
            // Show raw/input as soon as placed; switch to CookingSprite once progress advances.
            float progress = GetProgress01();
            if (activeRecipe.CookingSprite != null && progress > 0.02f)
                sprite = activeRecipe.CookingSprite;

            if (sprite == null && inData != null)
            {
                sprite = inData.GetIcon(activeRecipe.InputState);
                tint = inData.GetIconTint(activeRecipe.InputState);
            }

            // Absolute fallback so the stove never looks empty while busy.
            if (sprite == null && inData != null)
                sprite = inData.Icon;
        }

        contentRenderer.sprite = sprite;
        contentRenderer.color = tint;
        contentRenderer.enabled = sprite != null;
    }

#if UNITY_EDITOR
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.3f, 0.9f, 0.5f, 0.3f);
        Gizmos.DrawWireSphere(transform.position, interactRadius);
    }
#endif
}
