using UnityEngine;

public class CameraFollow2D : MonoBehaviour
{
    [SerializeField] private Transform target;
    [SerializeField] private float smoothTime = 0.08f;
    [SerializeField] private float maxSpeed = 40f;
    [SerializeField] private Vector2 offset;

    [Header("Camera Bounds")]
    [SerializeField] private bool useBounds = true;
    [SerializeField] private bool fitOrthoToBounds = true;
    [SerializeField] private Vector2 boundsMin = new Vector2(-12.5f, -10f);
    [SerializeField] private Vector2 boundsMax = new Vector2(14f, 10f);
    [SerializeField] private RoomCameraBounds roomBounds;

    private Vector3 velocity;
    private Camera cam;
    private float defaultOrthoSize = 7f;

    public Transform Target => target;
    public Vector2 BoundsMin => boundsMin;
    public Vector2 BoundsMax => boundsMax;

    private void Awake()
    {
        cam = GetComponent<Camera>();
        if (cam == null)
            cam = Camera.main;

        if (cam != null)
            defaultOrthoSize = cam.orthographicSize;

        ResolveRoomBounds();
        ApplyOrthoFit();
    }

    public void SetTarget(Transform newTarget)
    {
        target = newTarget;
        velocity = Vector3.zero;
    }

    public void SetBounds(Vector2 min, Vector2 max)
    {
        boundsMin = min;
        boundsMax = max;
        useBounds = true;
        ApplyOrthoFit();
    }

    public void SnapToTarget()
    {
        if (target == null)
            return;

        velocity = Vector3.zero;
        ResolveRoomBounds();
        ApplyOrthoFit();
        Vector3 pos = new Vector3(
            target.position.x + offset.x,
            target.position.y + offset.y,
            transform.position.z
        );
        transform.position = ClampToBounds(pos);
    }

    private void LateUpdate()
    {
        if (target == null)
            return;

        ApplyOrthoFit();

        Vector3 current = transform.position;
        Vector3 desired = new Vector3(
            target.position.x + offset.x,
            target.position.y + offset.y,
            current.z
        );

        Vector3 smoothed = Vector3.SmoothDamp(
            current,
            desired,
            ref velocity,
            Mathf.Max(0.01f, smoothTime),
            maxSpeed
        );

        transform.position = ClampToBounds(smoothed);
    }

    private void ResolveRoomBounds()
    {
        if (roomBounds == null)
            roomBounds = FindFirstObjectByType<RoomCameraBounds>();

        if (roomBounds == null)
            return;

        Bounds b = roomBounds.WorldBounds;
        boundsMin = new Vector2(b.min.x, b.min.y);
        boundsMax = new Vector2(b.max.x, b.max.y);
        useBounds = true;
    }

    private void ApplyOrthoFit()
    {
        if (!useBounds || !fitOrthoToBounds || cam == null || !cam.orthographic)
            return;

        float width = Mathf.Max(0.01f, boundsMax.x - boundsMin.x);
        float height = Mathf.Max(0.01f, boundsMax.y - boundsMin.y);
        float maxOrthoByHeight = height * 0.5f;
        float maxOrthoByWidth = (width * 0.5f) / Mathf.Max(0.01f, cam.aspect);
        // Never exceed the default design size, and never exceed the room so the
        // viewport cannot be larger than the outer wall rectangle.
        float fitted = Mathf.Min(defaultOrthoSize, maxOrthoByHeight, maxOrthoByWidth);
        cam.orthographicSize = Mathf.Max(0.5f, fitted);
    }

    private Vector3 ClampToBounds(Vector3 position)
    {
        if (!useBounds || cam == null || !cam.orthographic)
            return position;

        // Clamp the CAMERA CENTER so each viewport edge lands on the outer wall edge:
        // leftEdge  = center.x - halfWidth  == boundsMin.x
        // rightEdge = center.x + halfWidth  == boundsMax.x
        float halfHeight = cam.orthographicSize;
        float halfWidth = halfHeight * cam.aspect;

        float minX = boundsMin.x + halfWidth;
        float maxX = boundsMax.x - halfWidth;
        float minY = boundsMin.y + halfHeight;
        float maxY = boundsMax.y - halfHeight;

        if (minX > maxX)
            position.x = (boundsMin.x + boundsMax.x) * 0.5f;
        else
            position.x = Mathf.Clamp(position.x, minX, maxX);

        if (minY > maxY)
            position.y = (boundsMin.y + boundsMax.y) * 0.5f;
        else
            position.y = Mathf.Clamp(position.y, minY, maxY);

        return position;
    }

    /// <summary>Current orthographic viewport half-extents in world units.</summary>
    public void GetViewportHalfExtents(out float halfWidth, out float halfHeight)
    {
        halfHeight = cam != null ? cam.orthographicSize : 1f;
        halfWidth = halfHeight * (cam != null ? cam.aspect : 1f);
    }
}
