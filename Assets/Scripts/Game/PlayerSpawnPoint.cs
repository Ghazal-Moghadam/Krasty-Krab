using UnityEngine;

/// <summary>
/// Named spawn marker used after a SceneDoor transition.
/// </summary>
public class PlayerSpawnPoint : MonoBehaviour
{
    [SerializeField] private string spawnId = "Default";

    public string SpawnId => spawnId;
}
