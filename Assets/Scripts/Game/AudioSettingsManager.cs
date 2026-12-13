using System.Collections;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Persistent music/SFX/anim-audio toggles and scene-based BGM (MainMenu vs Game).
/// Exactly two background tracks; SpongeBob animation audio is independent.
/// </summary>
public class AudioSettingsManager : MonoBehaviour
{
    public static AudioSettingsManager Instance { get; private set; }

    private const string MusicKey = "kk_music_on";
    private const string SfxKey = "kk_sfx_on";
    private const string AnimAudioKey = "kk_anim_audio_on";
    private const string MainMenuSceneName = "MainMenu";
    /// <summary>Editor/boot start scene treated as menu so it never plays GameSong.</summary>
    private const string StartMenuSceneName = "SampleScene";
    private const string RestaurantSceneName = "Restaurant";
    private const string KitchenSceneName = "Kitchen";
    private const float MainMenuStartSeconds = 5f;

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;
    [SerializeField] private AudioSource animAudioSource;

    [Header("Background Music Clips")]
    [SerializeField] private AudioClip mainMenuMusic;
    [SerializeField] private AudioClip gameMusic;

    [Header("SpongeBob Animation Audio")]
    [Tooltip("Optional one-shot clip for SpongeBob animation. Leave empty until provided.")]
    [SerializeField] private AudioClip spongeBobAnimClip;

    private bool musicEnabled = true;
    private bool sfxEnabled = true;
    private bool animAudioEnabled = true;
    private bool sceneHooked;
    private bool usingMenuTrack;
    private string activeSceneName = string.Empty;
    private Coroutine retryRoutine;

    public bool MusicEnabled => musicEnabled;
    public bool SfxEnabled => sfxEnabled;
    public bool AnimAudioEnabled => animAudioEnabled;
    public bool HasSpongeBobAnimClip => spongeBobAnimClip != null;
    public AudioSource MusicSource => musicSource;
    public AudioSource SfxSource => sfxSource;
    public AudioClip SpongeBobAnimClip => spongeBobAnimClip;

    public event System.Action SettingsChanged;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;
        DontDestroyOnLoad(gameObject);
        musicEnabled = PlayerPrefs.GetInt(MusicKey, 1) != 0;
        sfxEnabled = PlayerPrefs.GetInt(SfxKey, 1) != 0;
        animAudioEnabled = PlayerPrefs.GetInt(AnimAudioKey, 1) != 0;
        EnsureSources();
        ResolveClips();
        HookScene();
        RefreshForActiveScene(forceRestart: true);
    }

    private void Start()
    {
        // Second chance after all scene Awake/OnEnable — catches MainMenu cold-start races.
        RefreshForActiveScene(forceRestart: false);
        if (usingMenuTrack && musicEnabled && musicSource != null && musicSource.isPlaying)
            SeekMenuStartIfNeeded(force: false);
    }

    private void OnDestroy()
    {
        UnhookScene();
        if (Instance == this)
            Instance = null;
    }

    public static AudioSettingsManager EnsureExists()
    {
        if (Instance != null)
            return Instance;

        AudioSettingsManager existing = FindFirstObjectByType<AudioSettingsManager>();
        if (existing != null)
            return existing;

        GameObject go = new GameObject("AudioSettingsManager");
        return go.AddComponent<AudioSettingsManager>();
    }

    /// <summary>Re-evaluate BGM for the active scene. Safe to call from MainMenu OnEnable.</summary>
    public void RefreshForActiveScene(bool forceRestart = true)
    {
        ApplyForActiveScene(forceRestart);
        ApplyMuteState();
    }

    public void SetMusicSource(AudioSource source)
    {
        // Prefer the dedicated persistent source; ignore scene-local overrides that would fork BGM.
        if (source == null || source == musicSource)
            return;
        if (musicSource != null && musicSource.gameObject == gameObject)
            return;
        musicSource = source;
        ApplyMuteState();
    }

    public void SetSfxSource(AudioSource source)
    {
        if (source == null)
            return;
        sfxSource = source;
        ApplyMuteState();
    }

    public void SetSpongeBobAnimClip(AudioClip clip)
    {
        spongeBobAnimClip = clip;
        SettingsChanged?.Invoke();
    }

    public void ToggleMusic()
    {
        SetMusicEnabled(!musicEnabled);
    }

    public void ToggleSfx()
    {
        SetSfxEnabled(!sfxEnabled);
    }

    public void ToggleAnimAudio()
    {
        SetAnimAudioEnabled(!animAudioEnabled);
    }

    public void SetMusicEnabled(bool enabled)
    {
        musicEnabled = enabled;
        PlayerPrefs.SetInt(MusicKey, musicEnabled ? 1 : 0);
        PlayerPrefs.Save();
        ApplyMuteState();
        SettingsChanged?.Invoke();
    }

    public void SetSfxEnabled(bool enabled)
    {
        sfxEnabled = enabled;
        PlayerPrefs.SetInt(SfxKey, sfxEnabled ? 1 : 0);
        PlayerPrefs.Save();
        ApplyMuteState();
        SettingsChanged?.Invoke();
    }

    public void SetAnimAudioEnabled(bool enabled)
    {
        animAudioEnabled = enabled;
        PlayerPrefs.SetInt(AnimAudioKey, animAudioEnabled ? 1 : 0);
        PlayerPrefs.Save();
        if (!animAudioEnabled && animAudioSource != null && animAudioSource.isPlaying)
            animAudioSource.Stop();
        SettingsChanged?.Invoke();
    }

    public void PlaySfx(AudioClip clip, float volume = 1f)
    {
        if (!sfxEnabled || clip == null)
            return;
        if (sfxSource != null)
            sfxSource.PlayOneShot(clip, volume);
        else
            AudioSource.PlayClipAtPoint(clip, Vector3.zero, volume);
    }

    /// <summary>
    /// Plays the SpongeBob animation clip once if enabled and assigned.
    /// Safe no-op when the clip is missing.
    /// </summary>
    public void PlaySpongeBobAnimAudio(float volume = 1f)
    {
        if (!animAudioEnabled || spongeBobAnimClip == null)
            return;

        EnsureSources();
        if (animAudioSource == null)
            return;

        if (animAudioSource.isPlaying && animAudioSource.clip == spongeBobAnimClip)
            return;

        animAudioSource.clip = spongeBobAnimClip;
        animAudioSource.volume = Mathf.Clamp01(volume);
        animAudioSource.loop = false;
        animAudioSource.Play();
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
        // Restaurant ↔ Kitchen share GameSong — continue from the same playback position.
        // Menu ↔ gameplay (or menu ↔ menu) may still need a track switch / restart.
        bool forceRestart = !ShouldContinueGameplayMusic(scene.name);
        RefreshForActiveScene(forceRestart);
        if (retryRoutine != null)
            StopCoroutine(retryRoutine);
        retryRoutine = StartCoroutine(RetryBgmAfterSceneSettle(forceRestart));
    }

    private IEnumerator RetryBgmAfterSceneSettle(bool forceRestart)
    {
        // Restaurant/Kitchen cameras + AudioListeners often appear one frame after sceneLoaded.
        yield return null;
        EnsureAudioListener();
        if (musicEnabled && musicSource != null && musicSource.clip != null && !musicSource.isPlaying)
            RefreshForActiveScene(forceRestart);
        yield return null;
        EnsureAudioListener();
        if (musicEnabled && musicSource != null && musicSource.clip != null && !musicSource.isPlaying)
            RefreshForActiveScene(forceRestart);
        retryRoutine = null;
    }

    /// <summary>
    /// True when staying on gameplay BGM across Restaurant/Kitchen so we must not restart the clip.
    /// </summary>
    private bool ShouldContinueGameplayMusic(string loadedSceneName)
    {
        if (IsMenuOrStartScene(loadedSceneName))
            return false;
        if (usingMenuTrack)
            return false;
        if (musicSource == null || musicSource.clip == null)
            return false;
        // Include muted/paused GameSong — Pause keeps time, but isPlaying is false.
        if (gameMusic != null && musicSource.clip != gameMusic && musicSource.clip.name != "GameSong")
            return false;
        return loadedSceneName == RestaurantSceneName || loadedSceneName == KitchenSceneName;
    }

    private void EnsureSources()
    {
        if (musicSource == null)
        {
            musicSource = gameObject.AddComponent<AudioSource>();
            musicSource.playOnAwake = false;
            musicSource.loop = true;
            musicSource.spatialBlend = 0f;
            musicSource.ignoreListenerPause = true;
            musicSource.volume = 1f;
        }

        if (sfxSource == null)
        {
            sfxSource = gameObject.AddComponent<AudioSource>();
            sfxSource.playOnAwake = false;
            sfxSource.loop = false;
            sfxSource.spatialBlend = 0f;
            sfxSource.ignoreListenerPause = true;
        }

        if (animAudioSource == null)
        {
            animAudioSource = gameObject.AddComponent<AudioSource>();
            animAudioSource.playOnAwake = false;
            animAudioSource.loop = false;
            animAudioSource.spatialBlend = 0f;
            animAudioSource.ignoreListenerPause = true;
        }
    }

    private void ResolveClips()
    {
        if (mainMenuMusic == null)
            mainMenuMusic = Resources.Load<AudioClip>("Audio/MainMenuSong");
        if (gameMusic == null)
            gameMusic = Resources.Load<AudioClip>("Audio/GameSong");

        EnsureClipLoaded(mainMenuMusic);
        EnsureClipLoaded(gameMusic);
    }

    private static void EnsureClipLoaded(AudioClip clip)
    {
        if (clip == null)
            return;
        if (clip.loadState == AudioDataLoadState.Loaded)
            return;
        clip.LoadAudioData();
    }

    private void ApplyForActiveScene(bool forceRestart)
    {
        EnsureSources();
        ResolveClips();

        Scene scene = SceneManager.GetActiveScene();
        string sceneName = scene.name;
        bool wantMenu = IsMenuOrStartScene(sceneName);

        if (!forceRestart
            && sceneName == activeSceneName
            && wantMenu == usingMenuTrack
            && musicSource != null
            && musicSource.clip != null
            && (musicSource.isPlaying || !musicEnabled))
        {
            StopForeignMenuOrGameTracks();
            return;
        }

        activeSceneName = sceneName;
        usingMenuTrack = wantMenu;

        AudioClip next = wantMenu ? mainMenuMusic : gameMusic;
        if (next == null)
        {
            if (musicSource != null && musicSource.isPlaying)
                musicSource.Stop();
            if (musicSource != null)
                musicSource.clip = null;
            return;
        }

        EnsureClipLoaded(next);
        StopForeignMenuOrGameTracks();
        StartTrack(next, wantMenu, forceRestart);
    }

    /// <summary>
    /// Main Menu and Start/boot menu scenes share MainMenuSong; only Restaurant/Kitchen use GameSong.
    /// </summary>
    private static bool IsMenuOrStartScene(string sceneName)
    {
        if (string.IsNullOrEmpty(sceneName))
            return true;
        if (sceneName == MainMenuSceneName || sceneName == StartMenuSceneName)
            return true;
        // Any non-gameplay scene stays on menu music (never GameSong on menus).
        if (sceneName != RestaurantSceneName && sceneName != KitchenSceneName)
            return true;
        return false;
    }

    /// <summary>Stops extra looping BGM AudioSources so only the manager source plays.</summary>
    private void StopForeignMenuOrGameTracks()
    {
        AudioSource[] sources = Object.FindObjectsByType<AudioSource>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        for (int i = 0; i < sources.Length; i++)
        {
            AudioSource source = sources[i];
            if (source == null || source == musicSource || source == sfxSource || source == animAudioSource)
                continue;
            if (!source.loop || source.clip == null)
                continue;
            bool isBgmClip = source.clip == mainMenuMusic || source.clip == gameMusic
                || source.clip.name == "MainMenuSong" || source.clip.name == "GameSong";
            if (!isBgmClip)
                continue;
            if (source.isPlaying)
                source.Stop();
            source.clip = null;
        }
    }

    private void StartTrack(AudioClip next, bool wantMenu, bool forceRestart)
    {
        if (musicSource == null || next == null)
            return;

        bool sameClip = musicSource.clip == next;
        // Same gameplay clip across Restaurant↔Kitchen: keep exact playback head (playing or paused/muted).
        if (sameClip && !forceRestart
            && (musicSource.isPlaying || musicSource.time > 0.001f || !musicEnabled))
            return;

        EnsureAudioListener();

        musicSource.Stop();
        musicSource.clip = next;
        musicSource.loop = true;
        musicSource.spatialBlend = 0f;
        musicSource.volume = 1f;
        musicSource.mute = !musicEnabled;

        if (!musicEnabled)
            return;

        // Compressed / non-preloaded clips: Play first, then seek. Setting time before Play is unreliable.
        musicSource.Play();
        if (wantMenu)
            SeekMenuStartIfNeeded(force: true);

        // If Play did not stick (listener missing / data race), retry once after ensuring listener.
        if (!musicSource.isPlaying)
        {
            EnsureAudioListener();
            musicSource.Play();
            if (wantMenu)
                SeekMenuStartIfNeeded(force: true);
        }
    }

    private static void EnsureAudioListener()
    {
        AudioListener existing = Object.FindFirstObjectByType<AudioListener>();
        if (existing != null)
        {
            if (!existing.enabled)
                existing.enabled = true;
            return;
        }

        Camera cam = Camera.main;
        if (cam == null)
            cam = Object.FindFirstObjectByType<Camera>();
        if (cam != null)
        {
            cam.gameObject.AddComponent<AudioListener>();
            return;
        }

        GameObject go = new GameObject("AudioListener");
        go.AddComponent<AudioListener>();
        Object.DontDestroyOnLoad(go);
    }

    private void SeekMenuStartIfNeeded(bool force)
    {
        if (musicSource == null || musicSource.clip == null || !usingMenuTrack)
            return;

        float start = Mathf.Min(MainMenuStartSeconds, Mathf.Max(0f, musicSource.clip.length - 0.05f));
        if (!force && musicSource.time >= start - 0.25f)
            return;

        try
        {
            musicSource.time = start;
        }
        catch (System.Exception)
        {
            // Some compressed formats reject seeks until fully decoded; ignore safely.
        }
    }

    private void ApplyMuteState()
    {
        EnsureSources();
        EnsureAudioListener();

        if (musicSource != null)
        {
            musicSource.mute = !musicEnabled;
            if (musicEnabled)
            {
                if (musicSource.clip != null && !musicSource.isPlaying)
                {
                    // Resume / preference restore — keep position for game track; menu seeks to intro offset.
                    musicSource.UnPause();
                    if (!musicSource.isPlaying)
                        musicSource.Play();
                    if (!musicSource.isPlaying)
                        StartTrack(musicSource.clip, usingMenuTrack, forceRestart: true);
                    else if (usingMenuTrack)
                        SeekMenuStartIfNeeded(force: true);
                }
            }
            else if (musicSource.isPlaying)
            {
                // Pause keeps playback position for Resume / preference restore.
                musicSource.Pause();
            }
        }

        if (sfxSource != null)
            sfxSource.mute = !sfxEnabled;
    }
}
