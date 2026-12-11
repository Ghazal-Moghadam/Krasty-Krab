using UnityEngine;

/// <summary>
/// Defines the camera-visible room rectangle using the OUTER edges of the walls
/// so wall thickness stays visible without showing empty space beyond.
/// </summary>
[RequireComponent(typeof(BoxCollider2D))]
public class RoomCameraBounds : MonoBehaviour
{
    [SerializeField] private BoxCollider2D area;

    public Bounds WorldBounds
    {
        get
        {
            if (area == null)
                area = GetComponent<BoxCollider2D>();
            return area != null ? area.bounds : new Bounds(transform.position, Vector3.one);
        }
    }

    private void Reset()
    {
        area = GetComponent<BoxCollider2D>();
        area.isTrigger = true;
    }

    private void Awake()
    {
        if (area == null)
            area = GetComponent<BoxCollider2D>();
        if (area != null)
            area.isTrigger = true;
    }

    public void SetWorldRect(Vector2 min, Vector2 max)
    {
        if (area == null)
            area = GetComponent<BoxCollider2D>();

        Vector2 center = (min + max) * 0.5f;
        Vector2 size = max - min;
        transform.position = new Vector3(center.x, center.y, 0f);
        area.offset = Vector2.zero;
        area.size = size;
        area.isTrigger = true;
    }
}
