using UnityEngine;

/// <summary>
/// Persistent music/SFX toggles across Restaurant/Kitchen loads.
/// </summary>
public class AudioSettingsManager : MonoBehaviour
{
    public static AudioSettingsManager Instance { get; private set; }

    private const string MusicKey = "kk_music_on";
    private const string SfxKey = "kk_sfx_on";

    [Header("Audio Sources")]
    [SerializeField] private AudioSource musicSource;
    [SerializeField] private AudioSource sfxSource;

    private bool musicEnabled = true;
    private bool sfxEnabled = true;

    public bool MusicEnabled => musicEnabled;
    public bool SfxEnabled => sfxEnabled;
    public AudioSource MusicSource => musicSource;
    public AudioSource SfxSource => sfxSource;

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
        Apply();
    }

    private void OnDestroy()
    {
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

    public void SetMusicSource(AudioSource source)
    {
        musicSource = source;
        Apply();
    }

    public void SetSfxSource(AudioSource source)
    {
        sfxSource = source;
        Apply();
    }

    public void ToggleMusic()
    {
        SetMusicEnabled(!musicEnabled);
    }

    public void ToggleSfx()
    {
        SetSfxEnabled(!sfxEnabled);
    }

    public void SetMusicEnabled(bool enabled)
    {
        musicEnabled = enabled;
        PlayerPrefs.SetInt(MusicKey, musicEnabled ? 1 : 0);
        PlayerPrefs.Save();
        Apply();
    }

    public void SetSfxEnabled(bool enabled)
    {
        sfxEnabled = enabled;
        PlayerPrefs.SetInt(SfxKey, sfxEnabled ? 1 : 0);
        PlayerPrefs.Save();
        Apply();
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

    private void Apply()
    {
        if (musicSource != null)
        {
            musicSource.mute = !musicEnabled;
            if (musicEnabled && !musicSource.isPlaying && musicSource.clip != null)
                musicSource.Play();
            if (!musicEnabled && musicSource.isPlaying)
                musicSource.Pause();
        }

        if (sfxSource != null)
            sfxSource.mute = !sfxEnabled;
    }
}
