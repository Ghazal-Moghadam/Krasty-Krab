using UnityEngine;

/// <summary>
/// Central pause/resume. Freezes timescale and gameplay clock.
/// </summary>
public class GamePauseController : MonoBehaviour
{
    public static GamePauseController Instance { get; private set; }

    private bool paused;
    private float previousTimeScale = 1f;

    public bool IsPaused => paused;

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

    public static GamePauseController EnsureExists()
    {
        if (Instance != null)
            return Instance;

        GameSession session = GameSession.EnsureExists();
        GamePauseController existing = session.GetComponent<GamePauseController>();
        if (existing != null)
            return existing;

        return session.gameObject.AddComponent<GamePauseController>();
    }

    public void Pause()
    {
        if (paused)
            return;

        paused = true;
        previousTimeScale = Time.timeScale > 0f ? Time.timeScale : 1f;
        Time.timeScale = 0f;
        GameSession.EnsureExists().SetGameplayClockSuspended(true);
    }

    public void Resume()
    {
        if (!paused)
            return;

        paused = false;
        Time.timeScale = previousTimeScale > 0f ? previousTimeScale : 1f;
        GameSession.EnsureExists().SetGameplayClockSuspended(false);
    }

    public void Toggle()
    {
        if (paused)
            Resume();
        else
            Pause();
    }
}
