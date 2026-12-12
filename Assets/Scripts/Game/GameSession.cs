using UnityEngine;

/// <summary>
/// Persistent game state that survives restaurant/kitchen scene loads.
/// Tracks level, money, satisfaction, and pause-aware gameplay time for patience.
/// </summary>
public class GameSession : MonoBehaviour
{
    public static GameSession Instance { get; private set; }

    [SerializeField, Min(1)] private int startingLevel = 1;
    [SerializeField] private LevelProgressionData levelProgression;
    [SerializeField] private LevelCatalog levelCatalog;
    [Tooltip("Money granted once when a new game starts. Not reset on scene or level changes.")]
    [SerializeField] private float startingMoney = 20f;

    private int currentLevel = 1;
    private float money;
    private int satisfactionScore;
    private int dissatisfiedCount;
    private float gameplayTime;
    private float lastRealtime = -1f;
    private bool suspendGameplayClock;
    private bool newGameInitialized;

    public int CurrentLevel => currentLevel;
    public LevelProgressionData LevelProgression => levelProgression;
    public LevelCatalog LevelCatalog => levelCatalog;
    public float Money => money;
    public float StartingMoney => startingMoney;
    public int SatisfactionScore => satisfactionScore;
    public int DissatisfiedCount => dissatisfiedCount;
    /// <summary>Elapsed unpaused gameplay seconds. Used for patience deadlines.</summary>
    public float GameplayTime => gameplayTime;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        currentLevel = Mathf.Max(1, startingLevel);
        if (!newGameInitialized)
        {
            money = startingMoney;
            newGameInitialized = true;
        }
        DontDestroyOnLoad(gameObject);
        GamePauseController.EnsureExists();
        LevelDirector.EnsureExists();
        AudioSettingsManager.EnsureExists();
    }

    /// <summary>
    /// Resets economy/satisfaction for an explicit new game only.
    /// Does not run on Restaurant/Kitchen transitions or Continue-to-next-level.
    /// </summary>
    public void ResetForNewGame()
    {
        currentLevel = Mathf.Max(1, startingLevel);
        money = startingMoney;
        satisfactionScore = 0;
        dissatisfiedCount = 0;
        gameplayTime = 0f;
        lastRealtime = -1f;
        newGameInitialized = true;
    }

    private void Update()
    {
        // Realtime-based clock so patience still advances when the Game view is unfocused,
        // but freezes while paused (timeScale == 0) or during scene fades/loads.
        float now = Time.realtimeSinceStartup;
        if (lastRealtime < 0f)
        {
            lastRealtime = now;
            return;
        }

        float dt = now - lastRealtime;
        lastRealtime = now;

        if (suspendGameplayClock || Time.timeScale <= 0f)
            return;

        // Clamp avoids scene-load hitches burning a large chunk of patience at once.
        if (dt > 0f)
            gameplayTime += Mathf.Min(dt, 0.1f);
    }

    public void SetGameplayClockSuspended(bool suspended)
    {
        suspendGameplayClock = suspended;
        lastRealtime = Time.realtimeSinceStartup;
    }

    public void SetLevel(int level)
    {
        currentLevel = Mathf.Max(1, level);
    }

    public void AddMoney(float amount)
    {
        if (amount <= 0f)
            return;
        money += amount;
    }

    public bool TrySpendMoney(float amount)
    {
        if (amount <= 0f)
            return true;
        if (money < amount)
            return false;
        money -= amount;
        return true;
    }

    public void AddSatisfaction(int amount)
    {
        satisfactionScore += amount;
    }

    public void ApplyDissatisfactionPenalty(float moneyPenalty, int scorePenalty)
    {
        dissatisfiedCount++;
        if (moneyPenalty > 0f)
            money = Mathf.Max(0f, money - moneyPenalty);
        if (scorePenalty > 0)
            satisfactionScore = Mathf.Max(0, satisfactionScore - scorePenalty);
    }

    public float GetPatienceForCurrentLevel()
    {
        LevelDefinition definition = TryGetActiveLevelDefinition();
        if (definition != null && definition.patienceSeconds > 0f)
            return definition.patienceSeconds;

        LevelSpawnSettings settings = GetSpawnSettings();
        if (settings != null && settings.patienceSeconds > 0f)
            return settings.patienceSeconds;
        return 120f;
    }

    public float GetRegistrationPatienceForCurrentLevel()
    {
        LevelDefinition definition = TryGetActiveLevelDefinition();
        if (definition != null && definition.registrationPatienceSeconds > 0f)
            return definition.registrationPatienceSeconds;

        LevelSpawnSettings settings = GetSpawnSettings();
        if (settings != null && settings.registrationPatienceSeconds > 0f)
            return settings.registrationPatienceSeconds;
        return 90f;
    }

    /// <summary>
    /// Active campaign LevelDefinition when a LevelDirector is running a level.
    /// Prefers the static Instance, then a scene/DDOL director (Instance can be unset
    /// if Awake has not run yet after EnsureExists in the Editor).
    /// </summary>
    private static LevelDefinition TryGetActiveLevelDefinition()
    {
        LevelDirector director = LevelDirector.Instance;
        if (director == null)
            director = FindFirstObjectByType<LevelDirector>();
        return director != null ? director.CurrentDefinition : null;
    }

    public LevelSpawnSettings GetSpawnSettings()
    {
        if (levelProgression != null)
            return levelProgression.GetSettings(currentLevel);

        return new LevelSpawnSettings
        {
            level = currentLevel,
            spawnInterval = 8f,
            maxCustomers = 3,
            patienceSeconds = 120f,
            registrationPatienceSeconds = 90f
        };
    }

    public static GameSession EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameSession existing = FindFirstObjectByType<GameSession>();
        if (existing != null)
            return existing;

        // Edit Mode must not spawn a scene GameSession (Awake does not run; dirties hierarchy).
        if (!Application.isPlaying)
            return null;

        GameObject go = new GameObject("GameSession");
        return go.AddComponent<GameSession>();
    }
}
