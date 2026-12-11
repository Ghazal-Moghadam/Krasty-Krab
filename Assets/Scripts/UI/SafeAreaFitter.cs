using UnityEngine;

/// <summary>
/// Pins a RectTransform inside the device Safe Area so HUD stays visible on notched phones.
/// Place on a full-screen container under the Canvas; children (order HUD) keep their anchors.
/// </summary>
[RequireComponent(typeof(RectTransform))]
public class SafeAreaFitter : MonoBehaviour
{
    [SerializeField] private RectTransform target;
    [SerializeField] private bool applyOnUpdate = true;

    private Rect lastSafeArea;
    private Vector2Int lastResolution;
    private ScreenOrientation lastOrientation;

    private void Awake()
    {
        if (target == null)
            target = GetComponent<RectTransform>();
        ApplySafeArea();
    }

    private void OnEnable()
    {
        ApplySafeArea();
    }

    private void Update()
    {
        if (!applyOnUpdate)
            return;

        if (Screen.safeArea == lastSafeArea
            && Screen.width == lastResolution.x
            && Screen.height == lastResolution.y
            && Screen.orientation == lastOrientation)
            return;

        ApplySafeArea();
    }

    public void ApplySafeArea()
    {
        if (target == null)
            return;

        Rect safe = Screen.safeArea;
        lastSafeArea = safe;
        lastResolution = new Vector2Int(Screen.width, Screen.height);
        lastOrientation = Screen.orientation;

        Vector2 min = safe.position;
        Vector2 max = safe.position + safe.size;
        min.x /= Screen.width;
        min.y /= Screen.height;
        max.x /= Screen.width;
        max.y /= Screen.height;

        target.anchorMin = min;
        target.anchorMax = max;
        target.offsetMin = Vector2.zero;
        target.offsetMax = Vector2.zero;
    }
}
