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
    [Tooltip("Phase 1: time to finish cooking/frying.")]
    [SerializeField, Min(0.1f)] private float durationSeconds = 4f;
    [Tooltip("Phase 2 (cook/fry only): time after cooked before the food burns if not collected.")]
    [SerializeField, Min(0.1f)] private float burnDurationSeconds = 12f;

    [Header("Burn Warning Flash (cook/fry)")]
    [SerializeField] private SpriteRenderer warningFlashTarget;
    [SerializeField, Min(0.05f)] private float flashInterval = 0.35f;
    [SerializeField, Range(0f, 1f)] private float flashIntensity = 0.55f;
    [SerializeField] private Color flashColor = new Color(1f, 0.15f, 0.1f, 1f);
    [SerializeField] private Vector3 progressBarOffset = new Vector3(0f, 1.2f, 0f);
    [SerializeField] private Vector3 playerProgressBarOffset = new Vector3(0f, 1.35f, 0f);
    [SerializeField] private Vector2 progressBarSize = new Vector2(1.1f, 0.14f);
    [SerializeField] private Vector3 contentOffset = new Vector3(0f, 0.35f, 0f);
    [SerializeField] private Vector3 contentScale = new Vector3(0.35f, 0.35f, 0.35f);
    [Tooltip("Extra world scale used only for potato icons at wash/chop stations.")]
    [SerializeField] private Vector3 potatoContentScale = new Vector3(0.48f, 0.48f, 0.48f);
    [Tooltip("Extra world Y nudge applied to tomato/potato icons on the chopping worktop.")]
    [SerializeField] private float chopIconYNudge = -0.18f;
    [Tooltip("Keep StationContent upright in world space. Required for stations whose transforms are rotated.")]
    [SerializeField] private bool keepContentUpright = true;
    [SerializeField, Min(0.1f)] private float interactRadius = 1.2f;

    private WorldProgressBar progressBar;
    private SpriteRenderer contentRenderer;
    private bool busy;
    private bool outputReady;
    private bool isBurnt;
    private float startGameplayTime;
    private float activeDuration;
    private float burnStartGameplayTime;
    private float activeBurnDuration;
    private Recipe activeRecipe;
    private bool restored;
    private bool detachedCookVisuals;
    private Color warningFlashBaseColor = Color.white;
    private bool warningFlashBaseCaptured;
    private bool warningFlashing;
    /// <summary>Carry that supplied the input for the active process (player or assistant).</summary>
    private PlayerCarryInventory processOwnerCarry;
    /// <summary>Persisted owner flag for wash/chop restore after Kitchen scene reloads.</summary>
    private bool processOwnerIsPlayerCarry = true;

    public StationKind Kind => kind;
    public string StationKey => string.IsNullOrEmpty(stationKey) ? name : stationKey;
    public float DurationSeconds => durationSeconds;
    public float BurnDurationSeconds => burnDurationSeconds;
    public float InteractRadius => interactRadius;
    public bool IsBusy => busy;
    public bool HasOutputReady => outputReady;
    public bool IsBurnt => isBurnt;
    public bool IsBurnCountdownActive => KeepsOutputOnStation && outputReady && !isBurnt;
    public Recipe ActiveRecipe => activeRecipe;
    public Recipe[] Recipes => recipes;
    public bool ProgressFollowsPlayer => kind == StationKind.Wash || kind == StationKind.Chop;
    public bool KeepsOutputOnStation => kind == StationKind.Cook || kind == StationKind.Fry;

    /// <summary>
    /// True when this station has an in-progress or ready process owned by the given carry.
    /// Used by Squidward planning so mid-process items are not treated as missing from carry.
    /// </summary>
    public bool IsOwnedBy(PlayerCarryInventory carry)
    {
        if (carry == null || (!busy && !outputReady))
            return false;

        if (processOwnerCarry != null)
            return processOwnerCarry == carry;

        if (processOwnerIsPlayerCarry)
        {
            InventoryStock stock = InventoryStock.Instance;
            return stock != null && stock.Carry == carry;
        }

        OctopusAssistant assistant = OctopusAssistant.Instance;
        return assistant != null && assistant.Carry == carry;
    }

    /// <summary>True when the active process involves this ingredient as input or output.</summary>
    public bool IsActivelyProcessing(IngredientId id)
    {
        if (!busy && !outputReady)
            return false;
        return activeRecipe.InputId == id || activeRecipe.OutputId == id;
    }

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

    private void OnDisable()
    {
        // Persist cooking state before the Kitchen scene unloads so cook/fry continue via GameplayTime.
        if (busy || outputReady)
            Persist();
    }

    private void OnDestroy()
    {
        DestroyDetachedCookVisuals();
    }

    private void LateUpdate()
    {
        if (!busy && !outputReady)
            return;

        // Keep content/progress anchored to this station every frame while it holds an item.
        // Cook/fry visuals stay on the stove/fryer even when SpongeBob walks away.
        RefreshStationVisual();

        float now = GameSession.EnsureExists().GameplayTime;

        if (outputReady)
        {
            if (KeepsOutputOnStation)
            {
                TickBurnPhase(now);
                TickWarningFlash(now);
            }
            else
                UpdateProgressBar(1f, visible: false);
            return;
        }

        StopWarningFlash();

        if (!busy)
            return;

        float elapsed = now - startGameplayTime;
        float amount = activeDuration > 0f ? Mathf.Clamp01(elapsed / activeDuration) : 1f;
        UpdateProgressBar(amount, visible: true, depleting: false);

        if (amount < 1f)
            return;

        CompleteProcess();
    }

    private void TickBurnPhase(float now)
    {
        if (isBurnt)
        {
            UpdateProgressBar(0f, visible: true, depleting: true);
            return;
        }

        float burnElapsed = now - burnStartGameplayTime;
        float remaining01 = activeBurnDuration > 0f
            ? Mathf.Clamp01(1f - burnElapsed / activeBurnDuration)
            : 0f;
        UpdateProgressBar(remaining01, visible: true, depleting: true);

        if (remaining01 > 0f)
            return;

        BecomeBurnt();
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
        return TryStart(recipe, InventoryStock.EnsureExists().Carry);
    }

    /// <summary>
    /// Places one carried input onto this station and starts processing.
    /// Consumes from the provided carry exactly once on success — never auto-teleports from storage.
    /// </summary>
    public StartResult TryStart(Recipe recipe, PlayerCarryInventory carry)
    {
        if (outputReady)
            return StartResult.OutputWaiting;
        if (busy)
            return StartResult.Busy;

        Recipe stationRecipe;
        if (!TryGetKnownRecipe(recipe, out stationRecipe))
            return StartResult.InvalidRecipe;

        if (carry == null || !carry.TryRemove(stationRecipe.InputId, 1, stationRecipe.InputState))
            return StartResult.MissingIngredient;

        busy = true;
        outputReady = false;
        isBurnt = false;
        activeRecipe = stationRecipe;
        processOwnerCarry = carry;
        processOwnerIsPlayerCarry = IsPlayerCarry(carry);
        float speedMult = 1f;
        PlayerUpgradeService upgrades = PlayerUpgradeService.Instance;
        if (upgrades == null && Application.isPlaying)
            upgrades = PlayerUpgradeService.EnsureExists();
        if (upgrades != null)
            speedMult = upgrades.PrepDurationMultiplier;
        // Speed upgrade shortens process time; burn window stays authored so food can still burn.
        activeDuration = Mathf.Max(0.1f, durationSeconds * Mathf.Clamp(speedMult, 0.25f, 1f));
        activeBurnDuration = Mathf.Max(0.1f, burnDurationSeconds);
        startGameplayTime = GameSession.EnsureExists().GameplayTime;
        burnStartGameplayTime = 0f;
        EnsureProgressBar();
        EnsureContentVisual();
        UpdateProgressBar(0f, visible: true, depleting: false);
        RefreshStationVisual();
        Persist();
        return StartResult.Started;
    }

    public bool TryCollectOutput(out IngredientId id, out IngredientState state)
    {
        return TryCollectOutput(InventoryStock.EnsureExists().Carry, out id, out state);
    }

    public bool TryCollectOutput(PlayerCarryInventory carry, out IngredientId id, out IngredientState state)
    {
        id = default;
        state = default;
        if (!outputReady)
            return false;

        if (carry == null || !carry.CanAdd(1))
            return false;

        IngredientState collectState = isBurnt ? IngredientState.Burnt : activeRecipe.OutputState;
        if (!carry.TryAdd(activeRecipe.OutputId, 1, collectState))
            return false;

        id = activeRecipe.OutputId;
        state = collectState;
        ClearProcess();
        return true;
    }

    public float GetProgress01()
    {
        if (outputReady)
        {
            if (!KeepsOutputOnStation || isBurnt)
                return isBurnt ? 0f : 1f;
            float burnElapsed = GameSession.EnsureExists().GameplayTime - burnStartGameplayTime;
            return activeBurnDuration > 0f
                ? Mathf.Clamp01(1f - burnElapsed / activeBurnDuration)
                : 0f;
        }

        if (!busy)
            return 0f;
        float elapsed = GameSession.EnsureExists().GameplayTime - startGameplayTime;
        return activeDuration > 0f ? Mathf.Clamp01(elapsed / activeDuration) : 1f;
    }

    private void CompleteProcess()
    {
        outputReady = true;
        busy = true;
        isBurnt = false;

        if (KeepsOutputOnStation)
        {
            burnStartGameplayTime = GameSession.EnsureExists().GameplayTime;
            activeBurnDuration = Mathf.Max(0.1f, burnDurationSeconds);
            UpdateProgressBar(1f, visible: true, depleting: true);
            RefreshStationVisual();
            Persist();
            return;
        }

        if (progressBar != null)
            progressBar.SetVisible(false);
        RefreshStationVisual();
        Persist();

        // Washed plates return directly to plate storage (not carry).
        if (activeRecipe.OutputId == IngredientId.Plate)
        {
            InventoryStock.EnsureExists().Add(IngredientId.Plate, 1);
            ClearProcess();
            HudToast.Show("Clean plate returned to storage");
            return;
        }

        // Wash/chop finish into the same carry that started the process.
        PlayerCarryInventory ownerCarry = ResolveOwnerCarryForCollect();
        if (ownerCarry == null)
        {
            // Do not redirect assistant output into the player carry.
            UpdateProgressBar(1f, visible: true, depleting: false);
            RefreshStationVisual();
            Persist();
            return;
        }

        IngredientId id;
        IngredientState state;
        if (!TryCollectOutput(ownerCarry, out id, out state))
        {
            // Owner carry full or unavailable — keep output waiting for a later collect.
            UpdateProgressBar(1f, visible: true, depleting: false);
            RefreshStationVisual();
            Persist();
        }
    }

    private void BecomeBurnt()
    {
        if (isBurnt || !outputReady)
            return;

        isBurnt = true;
        StopWarningFlash();
        UpdateProgressBar(0f, visible: true, depleting: true);
        RefreshStationVisual();
        Persist();
    }

    /// <summary>Aborts any in-progress work for level Retry / new game.</summary>
    public void ForceClearForLevelRestart()
    {
        ClearProcess();
    }

    private void ClearProcess()
    {
        busy = false;
        outputReady = false;
        isBurnt = false;
        startGameplayTime = 0f;
        activeDuration = 0f;
        burnStartGameplayTime = 0f;
        activeBurnDuration = 0f;
        processOwnerCarry = null;
        processOwnerIsPlayerCarry = true;
        StopWarningFlash();
        if (progressBar != null)
            progressBar.SetVisible(false);
        RefreshStationVisual();
        KitchenProcessPersistence.EnsureExists().Clear(StationKey);
    }

    private static bool IsPlayerCarry(PlayerCarryInventory carry)
    {
        if (carry == null)
            return true;
        InventoryStock stock = InventoryStock.Instance;
        return stock != null && stock.Carry == carry;
    }

    private PlayerCarryInventory ResolveOwnerCarryForCollect()
    {
        if (processOwnerCarry != null)
            return processOwnerCarry;

        if (processOwnerIsPlayerCarry)
            return InventoryStock.EnsureExists().Carry;

        // Assistant-owned process after scene reload / lost reference.
        OctopusAssistant assistant = OctopusAssistant.Instance;
        if (assistant != null && assistant.Carry != null)
        {
            processOwnerCarry = assistant.Carry;
            return processOwnerCarry;
        }

        return null;
    }

    private void TickWarningFlash(float now)
    {
        if (!KeepsOutputOnStation || !outputReady || isBurnt)
        {
            StopWarningFlash();
            return;
        }

        EnsureWarningFlashTarget();
        if (warningFlashTarget == null)
            return;

        if (!warningFlashBaseCaptured)
        {
            warningFlashBaseColor = warningFlashTarget.color;
            warningFlashBaseCaptured = true;
        }

        warningFlashing = true;
        float wave = Mathf.PingPong(now / Mathf.Max(0.05f, flashInterval), 1f);
        warningFlashTarget.color = Color.Lerp(warningFlashBaseColor, flashColor, wave * flashIntensity);
    }

    private void StopWarningFlash()
    {
        if (!warningFlashing)
            return;

        if (warningFlashTarget != null && warningFlashBaseCaptured)
            warningFlashTarget.color = warningFlashBaseColor;

        warningFlashing = false;
        warningFlashBaseCaptured = false;
    }

    private void EnsureWarningFlashTarget()
    {
        if (warningFlashTarget != null)
            return;

        warningFlashTarget = GetComponent<SpriteRenderer>();
        if (warningFlashTarget == null)
            warningFlashTarget = GetComponentInChildren<SpriteRenderer>();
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
            OutputReady = outputReady,
            IsBurnt = isBurnt,
            BurnStartGameplayTime = burnStartGameplayTime,
            BurnDuration = activeBurnDuration,
            OwnerIsPlayerCarry = processOwnerIsPlayerCarry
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
        isBurnt = record.IsBurnt;
        startGameplayTime = record.StartGameplayTime;
        activeDuration = Mathf.Max(0.1f, record.Duration);
        burnStartGameplayTime = record.BurnStartGameplayTime;
        activeBurnDuration = record.BurnDuration > 0.1f
            ? record.BurnDuration
            : Mathf.Max(0.1f, burnDurationSeconds);
        activeRecipe = FindRecipe(record.InputId, record.InputState, record.OutputId, record.OutputState);
        processOwnerIsPlayerCarry = record.OwnerIsPlayerCarry;
        processOwnerCarry = ResolveOwnerCarryForCollect();

        EnsureProgressBar();
        EnsureContentVisual();
        if (outputReady)
        {
            if (KeepsOutputOnStation)
            {
                // Catch up burn expiry that happened while the Kitchen scene was unloaded.
                if (!isBurnt && activeBurnDuration > 0f)
                {
                    float burnElapsed = GameSession.EnsureExists().GameplayTime - burnStartGameplayTime;
                    if (burnElapsed >= activeBurnDuration)
                        isBurnt = true;
                }

                UpdateProgressBar(GetProgress01(), visible: true, depleting: true);
                RefreshStationVisual();
                Persist();
            }
            else
            {
                if (progressBar != null)
                    progressBar.SetVisible(false);
                RefreshStationVisual();

                if (activeRecipe.OutputId == IngredientId.Plate)
                {
                    InventoryStock.EnsureExists().Add(IngredientId.Plate, 1);
                    ClearProcess();
                }
                else
                {
                    PlayerCarryInventory ownerCarry = ResolveOwnerCarryForCollect();
                    if (ownerCarry != null)
                    {
                        IngredientId id;
                        IngredientState state;
                        TryCollectOutput(ownerCarry, out id, out state);
                    }
                    // If owner carry is unavailable, leave output waiting (do not dump into player).
                }
            }
        }
        else
        {
            UpdateProgressBar(GetProgress01(), visible: true, depleting: false);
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

    private void UpdateProgressBar(float amount, bool visible = true, bool depleting = false)
    {
        EnsureProgressBar();
        if (progressBar == null)
            return;

        PlaceProgressBar();
        progressBar.SetDepleting(depleting);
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
            // Plate washing only: Y rotation -90. Other wash bars stay unrotated.
            bool plateWash = busy && activeRecipe.InputId == IngredientId.Plate;
            barTransform.rotation = plateWash
                ? Quaternion.Euler(0f, -90f, 0f)
                : Quaternion.identity;
            ApplyCompensatedScale(barTransform, Vector3.one);
        }
        else
        {
            // Cook/fry bars stay above the stove/fryer in world space so walking away never hides them.
            DetachCookVisual(barTransform);
            barTransform.position = transform.position + progressBarOffset;
            barTransform.rotation = Quaternion.identity;
            barTransform.localScale = Vector3.one;
        }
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
        Vector3 offset = ResolveContentOffset();
        Quaternion rotation = Quaternion.Euler(0f, ResolveContentYawDegrees(), 0f);

        if (KeepsOutputOnStation)
        {
            // Detach from the rotated stove/fryer so the icon stays visible while the player walks away.
            DetachCookVisual(contentTransform);
            contentTransform.position = transform.position + offset;
            contentTransform.rotation = rotation;
            contentTransform.localScale = scale;
            return;
        }

        if (keepContentUpright)
        {
            // World placement above the station so rotated kitchen props don't spin/hide the item.
            // Yaw is applied per station kind (wash / cook / fry) without rotating the station itself.
            contentTransform.position = transform.position + offset;
            contentTransform.rotation = rotation;
            ApplyCompensatedScale(contentTransform, scale);
        }
        else
        {
            contentTransform.localPosition = offset;
            contentTransform.localRotation = rotation;
            contentTransform.localScale = scale;
        }
    }

    private void DetachCookVisual(Transform visual)
    {
        if (visual == null)
            return;
        if (visual.parent != null)
            visual.SetParent(null, true);
        detachedCookVisuals = true;
    }

    private void DestroyDetachedCookVisuals()
    {
        if (!detachedCookVisuals)
            return;

        if (contentRenderer != null)
            Destroy(contentRenderer.gameObject);
        contentRenderer = null;

        if (progressBar != null)
            Destroy(progressBar.gameObject);
        progressBar = null;
        detachedCookVisuals = false;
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

    private Vector3 ResolveContentOffset()
    {
        Vector3 offset = contentOffset;
        if (kind != StationKind.Chop || (!busy && !outputReady))
            return offset;

        IngredientId id = outputReady ? activeRecipe.OutputId : activeRecipe.InputId;
        if (id == IngredientId.Tomato || id == IngredientId.Potato)
            offset.y += chopIconYNudge;

        return offset;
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
                IngredientState visualState = isBurnt ? IngredientState.Burnt : activeRecipe.OutputState;
                sprite = outData.GetIcon(visualState);
                tint = outData.GetIconTint(visualState);
            }
        }
        else
        {
            IngredientData inData = InventoryStock.EnsureExists().GetData(activeRecipe.InputId);
            // Show raw/input as soon as placed; switch to CookingSprite once progress advances.
            float cookProgress = 0f;
            if (activeDuration > 0f)
            {
                float elapsed = GameSession.EnsureExists().GameplayTime - startGameplayTime;
                cookProgress = Mathf.Clamp01(elapsed / activeDuration);
            }

            if (activeRecipe.CookingSprite != null && cookProgress > 0.02f)
            {
                // CookingSprite is authored at full brightness — never darken/tint it.
                sprite = activeRecipe.CookingSprite;
                tint = Color.white;
            }
            else if (inData != null)
            {
                sprite = inData.GetIcon(activeRecipe.InputState);
                tint = inData.GetIconTint(activeRecipe.InputState);
            }

            // Absolute fallback so the stove/fryer never looks empty while busy.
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
