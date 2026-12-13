using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Trigger that fades into another scene and places the player at a named spawn point.
/// Prevents repeated loads while the player stays inside the trigger, and ignores
/// the first contact after a scene load so spawn points inside door volumes cannot loop.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class SceneDoor : MonoBehaviour
{
    [SerializeField] private string targetSceneName = "Kitchen";
    [SerializeField] private string targetSpawnPointId = "FromRestaurant";
    [SerializeField] private string requiredTag = "Player";
    [SerializeField, Min(0f)] private float postLoadIgnoreSeconds = 0.75f;

    private bool occupied;
    private float ignoreTriggersUntil = -1f;
    private bool sceneHooked;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        col.isTrigger = true;
    }

    private void OnEnable()
    {
        HookScene();
        // Do NOT mark occupied here — that permanently blocked the first walk-in for
        // doors the player was not spawned inside. Grace window covers post-load contact.
        occupied = false;
        ignoreTriggersUntil = Time.unscaledTime + postLoadIgnoreSeconds;
    }

    private void OnDisable()
    {
        UnhookScene();
    }

    private void OnDestroy()
    {
        UnhookScene();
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
        occupied = false;
        ignoreTriggersUntil = Time.unscaledTime + postLoadIgnoreSeconds;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (!IsPlayerCollider(other))
            return;

        // Spawn / bridge placement into the door during the grace window: remember
        // occupancy so we wait for a real exit before allowing a transition.
        if (Time.unscaledTime < ignoreTriggersUntil)
        {
            occupied = true;
            return;
        }

        if (occupied)
            return;

        SceneFader fader = SceneFader.EnsureExists();
        if (fader.IsTransitioning)
            return;

        occupied = true;
        PlayerSceneBridge.PrepareForSceneChange(other.transform.root.gameObject);
        fader.FadeToScene(targetSceneName, targetSpawnPointId);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (!IsPlayerCollider(other))
            return;

        occupied = false;
    }

    private bool IsPlayerCollider(Collider2D other)
    {
        if (other == null)
            return false;

        if (!string.IsNullOrEmpty(requiredTag) && other.CompareTag(requiredTag))
            return true;

        // Child colliders under a parent Rigidbody2D / PlayerMovement root.
        return other.GetComponentInParent<PlayerMovement>() != null;
    }
}
