using UnityEngine;

/// <summary>
/// Trigger that fades into another scene and places the player at a named spawn point.
/// Prevents repeated loads while the player stays inside the trigger.
/// </summary>
[RequireComponent(typeof(Collider2D))]
public class SceneDoor : MonoBehaviour
{
    [SerializeField] private string targetSceneName = "Kitchen";
    [SerializeField] private string targetSpawnPointId = "FromRestaurant";
    [SerializeField] private string requiredTag = "Player";

    private bool occupied;

    private void Reset()
    {
        Collider2D col = GetComponent<Collider2D>();
        col.isTrigger = true;
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (occupied)
            return;

        if (!string.IsNullOrEmpty(requiredTag) && !other.CompareTag(requiredTag))
        {
            // Fallback: accept PlayerMovement even if the tag is missing.
            if (other.GetComponentInParent<PlayerMovement>() == null)
                return;
        }

        SceneFader fader = SceneFader.EnsureExists();
        if (fader.IsTransitioning)
            return;

        occupied = true;
        PlayerSceneBridge.PrepareForSceneChange(other.transform.root.gameObject);
        fader.FadeToScene(targetSceneName, targetSpawnPointId);
    }

    private void OnTriggerExit2D(Collider2D other)
    {
        if (other.GetComponentInParent<PlayerMovement>() != null ||
            (!string.IsNullOrEmpty(requiredTag) && other.CompareTag(requiredTag)))
        {
            occupied = false;
        }
    }
}
