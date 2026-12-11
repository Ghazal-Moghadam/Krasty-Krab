using UnityEngine;

/// <summary>
/// Builds a world AABB from the visual OUTER edges of wall sprites.
/// Prefers SpriteRenderer bounds under a Walls/Wall root so collider padding
/// beyond the artwork cannot open empty space outside the room.
/// </summary>
public static class OuterWallBoundsUtility
{
    public static bool TryComputeOuterWallBounds(out Vector2 min, out Vector2 max)
    {
        min = Vector2.zero;
        max = Vector2.zero;

        if (TryComputeFromWallsRootSprites(out min, out max))
            return true;

        if (TryComputeFromNamedSprites(out min, out max))
            return true;

        return TryComputeFromNamedColliders(out min, out max);
    }

    public static bool ApplyToRoomBounds(RoomCameraBounds room)
    {
        if (room == null)
            return false;

        Vector2 min;
        Vector2 max;
        if (!TryComputeOuterWallBounds(out min, out max))
            return false;

        room.SetWorldRect(min, max);

        CameraFollow2D follow = Object.FindFirstObjectByType<CameraFollow2D>();
        if (follow != null)
            follow.SetBounds(min, max);

        return true;
    }

    private static bool TryComputeFromWallsRootSprites(out Vector2 min, out Vector2 max)
    {
        min = Vector2.zero;
        max = Vector2.zero;

        Transform wallsRoot = FindWallsRoot();
        if (wallsRoot == null)
            return false;

        SpriteRenderer[] sprites = wallsRoot.GetComponentsInChildren<SpriteRenderer>(true);
        return AccumulateSpriteBounds(sprites, true, out min, out max);
    }

    private static bool TryComputeFromNamedSprites(out Vector2 min, out Vector2 max)
    {
        SpriteRenderer[] sprites = Object.FindObjectsByType<SpriteRenderer>(FindObjectsSortMode.None);
        return AccumulateSpriteBounds(sprites, false, out min, out max);
    }

    private static bool TryComputeFromNamedColliders(out Vector2 min, out Vector2 max)
    {
        min = Vector2.zero;
        max = Vector2.zero;

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        int count = 0;

        Collider2D[] colliders = Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D c = colliders[i];
            if (c == null || !c.enabled)
                continue;
            if (!IsWallObject(c.gameObject))
                continue;

            Bounds b = c.bounds;
            if (b.min.x < minX) minX = b.min.x;
            if (b.min.y < minY) minY = b.min.y;
            if (b.max.x > maxX) maxX = b.max.x;
            if (b.max.y > maxY) maxY = b.max.y;
            count++;
        }

        if (count == 0)
            return false;

        min = new Vector2(minX, minY);
        max = new Vector2(maxX, maxY);
        return max.x > min.x && max.y > min.y;
    }

    private static bool AccumulateSpriteBounds(SpriteRenderer[] sprites, bool alreadyFiltered, out Vector2 min, out Vector2 max)
    {
        min = Vector2.zero;
        max = Vector2.zero;

        float minX = float.MaxValue;
        float minY = float.MaxValue;
        float maxX = float.MinValue;
        float maxY = float.MinValue;
        int count = 0;

        if (sprites == null)
            return false;

        for (int i = 0; i < sprites.Length; i++)
        {
            SpriteRenderer sr = sprites[i];
            if (sr == null || !sr.enabled || sr.sprite == null)
                continue;
            if (!alreadyFiltered && !IsWallObject(sr.gameObject))
                continue;

            Bounds b = sr.bounds;
            if (b.min.x < minX) minX = b.min.x;
            if (b.min.y < minY) minY = b.min.y;
            if (b.max.x > maxX) maxX = b.max.x;
            if (b.max.y > maxY) maxY = b.max.y;
            count++;
        }

        if (count == 0)
            return false;

        min = new Vector2(minX, minY);
        max = new Vector2(maxX, maxY);
        return max.x > min.x && max.y > min.y;
    }

    private static Transform FindWallsRoot()
    {
        Transform[] transforms = Object.FindObjectsByType<Transform>(FindObjectsSortMode.None);
        Transform namedWall = null;
        for (int i = 0; i < transforms.Length; i++)
        {
            if (transforms[i] == null)
                continue;
            string n = transforms[i].name.ToLowerInvariant();
            if (n == "walls")
                return transforms[i];
            if (n == "wall" && namedWall == null)
                namedWall = transforms[i];
        }

        return namedWall;
    }

    private static bool IsWallObject(GameObject go)
    {
        if (go == null)
            return false;

        string n = go.name.ToLowerInvariant();
        if (n.Contains("wall") || n.Contains("border") || n.Contains("perimeter"))
            return true;

        Transform parent = go.transform.parent;
        while (parent != null)
        {
            string pn = parent.name.ToLowerInvariant();
            if (pn.Contains("wall") || pn.Contains("walls") || pn.Contains("border"))
                return true;
            parent = parent.parent;
        }

        return false;
    }
}
