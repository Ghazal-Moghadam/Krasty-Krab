using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Lazily built walkability grid over the restaurant's static blockers, with A* search and
/// line-of-sight smoothing. Customers query it so they route around counters and tables.
/// </summary>
public static class CustomerNavGrid
{
    private const float CellSize = 0.25f;
    private const int MaxCells = 200000;

    private static bool built;
    private static int builtMask;
    private static float builtRadius;
    private static Vector2 origin;
    private static int width;
    private static int height;
    private static bool[] walkable;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        built = false;
        walkable = null;
    }

    public static void Invalidate()
    {
        built = false;
    }

    public static bool TryFindPath(Vector2 start, Vector2 goal, LayerMask mask, float radius, List<Vector2> result)
    {
        result.Clear();
        EnsureBuilt(mask, radius);
        if (walkable == null)
            return false;

        int startIndex = NearestWalkable(WorldToCell(start));
        int goalIndex = NearestWalkable(WorldToCell(goal));
        if (startIndex < 0 || goalIndex < 0)
            return false;

        List<int> cells = AStar(startIndex, goalIndex);
        if (cells == null)
            return false;

        List<Vector2> raw = new List<Vector2>(cells.Count + 1);
        for (int i = 0; i < cells.Count; i++)
            raw.Add(CellToWorld(cells[i]));

        if (!IsBlocked(goal, mask, radius))
            raw[raw.Count - 1] = goal;

        Smooth(start, raw, mask, radius, result);
        return result.Count > 0;
    }

    public static bool IsBlocked(Vector2 position, LayerMask mask, float radius)
    {
        ContactFilter2D filter = CreateFilter(mask);
        Collider2D[] hits = new Collider2D[4];
        return Physics2D.OverlapCircle(position, radius, filter, hits) > 0;
    }

    public static bool HasLineOfSight(Vector2 from, Vector2 to, LayerMask mask, float radius)
    {
        Vector2 delta = to - from;
        float distance = delta.magnitude;
        if (distance < 0.0001f)
            return true;

        ContactFilter2D filter = CreateFilter(mask);
        RaycastHit2D[] hits = new RaycastHit2D[1];
        return Physics2D.CircleCast(from, radius, delta / distance, filter, hits, distance) == 0;
    }

    private static void EnsureBuilt(LayerMask mask, float radius)
    {
        if (built && builtMask == mask.value && Mathf.Approximately(builtRadius, radius))
            return;

        built = true;
        builtMask = mask.value;
        builtRadius = radius;
        walkable = null;

        Bounds bounds = new Bounds();
        bool hasBounds = false;
        Collider2D[] colliders = Object.FindObjectsByType<Collider2D>(FindObjectsSortMode.None);
        for (int i = 0; i < colliders.Length; i++)
        {
            Collider2D collider = colliders[i];
            if (collider.isTrigger || ((1 << collider.gameObject.layer) & mask.value) == 0)
                continue;

            if (!hasBounds)
            {
                bounds = collider.bounds;
                hasBounds = true;
            }
            else
            {
                bounds.Encapsulate(collider.bounds);
            }
        }

        if (!hasBounds)
            return;

        origin = bounds.min;
        width = Mathf.CeilToInt(bounds.size.x / CellSize) + 1;
        height = Mathf.CeilToInt(bounds.size.y / CellSize) + 1;
        if (width * height > MaxCells)
        {
            Debug.LogWarning("CustomerNavGrid: blocker bounds too large for navigation grid.");
            return;
        }

        walkable = new bool[width * height];
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
                walkable[y * width + x] = !IsBlocked(CellToWorld(x, y), mask, radius);
        }
    }

    private static List<int> AStar(int startIndex, int goalIndex)
    {
        int count = walkable.Length;
        float[] gScore = new float[count];
        int[] cameFrom = new int[count];
        bool[] closed = new bool[count];
        for (int i = 0; i < count; i++)
        {
            gScore[i] = float.MaxValue;
            cameFrom[i] = -1;
        }

        MinHeap open = new MinHeap(256);
        gScore[startIndex] = 0f;
        open.Push(startIndex, Heuristic(startIndex, goalIndex));

        while (open.Count > 0)
        {
            int current = open.Pop();
            if (current == goalIndex)
                return Reconstruct(cameFrom, current);

            if (closed[current])
                continue;
            closed[current] = true;

            int cx = current % width;
            int cy = current / width;
            for (int dy = -1; dy <= 1; dy++)
            {
                for (int dx = -1; dx <= 1; dx++)
                {
                    if (dx == 0 && dy == 0)
                        continue;

                    int nx = cx + dx;
                    int ny = cy + dy;
                    if (nx < 0 || ny < 0 || nx >= width || ny >= height)
                        continue;

                    int neighbor = ny * width + nx;
                    if (!walkable[neighbor] || closed[neighbor])
                        continue;

                    // No corner cutting past blockers.
                    if (dx != 0 && dy != 0 &&
                        (!walkable[cy * width + nx] || !walkable[ny * width + cx]))
                        continue;

                    float tentative = gScore[current] + ((dx != 0 && dy != 0) ? 1.4142f : 1f);
                    if (tentative >= gScore[neighbor])
                        continue;

                    gScore[neighbor] = tentative;
                    cameFrom[neighbor] = current;
                    open.Push(neighbor, tentative + Heuristic(neighbor, goalIndex));
                }
            }
        }

        return null;
    }

    private static List<int> Reconstruct(int[] cameFrom, int current)
    {
        List<int> path = new List<int>();
        while (current >= 0)
        {
            path.Add(current);
            current = cameFrom[current];
        }

        path.Reverse();
        return path;
    }

    private static void Smooth(Vector2 start, List<Vector2> raw, LayerMask mask, float radius, List<Vector2> result)
    {
        Vector2 anchor = start;
        int index = 0;
        while (index < raw.Count)
        {
            int furthest = index;
            for (int j = raw.Count - 1; j > index; j--)
            {
                if (HasLineOfSight(anchor, raw[j], mask, radius))
                {
                    furthest = j;
                    break;
                }
            }

            result.Add(raw[furthest]);
            anchor = raw[furthest];
            index = furthest + 1;
        }
    }

    private static float Heuristic(int a, int b)
    {
        int dx = Mathf.Abs(a % width - b % width);
        int dy = Mathf.Abs(a / width - b / width);
        return (dx + dy) + (1.4142f - 2f) * Mathf.Min(dx, dy);
    }

    private static int NearestWalkable(Vector2Int cell)
    {
        int maxRing = Mathf.Max(width, height);
        for (int ring = 0; ring < maxRing; ring++)
        {
            int best = -1;
            float bestDistance = float.MaxValue;
            for (int dy = -ring; dy <= ring; dy++)
            {
                for (int dx = -ring; dx <= ring; dx++)
                {
                    if (Mathf.Max(Mathf.Abs(dx), Mathf.Abs(dy)) != ring)
                        continue;

                    int x = cell.x + dx;
                    int y = cell.y + dy;
                    if (x < 0 || y < 0 || x >= width || y >= height)
                        continue;

                    int index = y * width + x;
                    if (!walkable[index])
                        continue;

                    float distance = dx * dx + dy * dy;
                    if (distance < bestDistance)
                    {
                        bestDistance = distance;
                        best = index;
                    }
                }
            }

            if (best >= 0)
                return best;
        }

        return -1;
    }

    private static Vector2Int WorldToCell(Vector2 position)
    {
        int x = Mathf.Clamp(Mathf.RoundToInt((position.x - origin.x) / CellSize), 0, width - 1);
        int y = Mathf.Clamp(Mathf.RoundToInt((position.y - origin.y) / CellSize), 0, height - 1);
        return new Vector2Int(x, y);
    }

    private static Vector2 CellToWorld(int index)
    {
        return CellToWorld(index % width, index / width);
    }

    private static Vector2 CellToWorld(int x, int y)
    {
        return origin + new Vector2(x * CellSize, y * CellSize);
    }

    private static ContactFilter2D CreateFilter(LayerMask mask)
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(mask);
        filter.useLayerMask = true;
        return filter;
    }

    private class MinHeap
    {
        private readonly List<int> items;
        private readonly List<float> priorities;

        public MinHeap(int capacity)
        {
            items = new List<int>(capacity);
            priorities = new List<float>(capacity);
        }

        public int Count => items.Count;

        public void Push(int item, float priority)
        {
            items.Add(item);
            priorities.Add(priority);
            int i = items.Count - 1;
            while (i > 0)
            {
                int parent = (i - 1) / 2;
                if (priorities[parent] <= priorities[i])
                    break;
                Swap(i, parent);
                i = parent;
            }
        }

        public int Pop()
        {
            int top = items[0];
            int last = items.Count - 1;
            items[0] = items[last];
            priorities[0] = priorities[last];
            items.RemoveAt(last);
            priorities.RemoveAt(last);

            int i = 0;
            while (true)
            {
                int left = i * 2 + 1;
                int right = left + 1;
                int smallest = i;
                if (left < items.Count && priorities[left] < priorities[smallest])
                    smallest = left;
                if (right < items.Count && priorities[right] < priorities[smallest])
                    smallest = right;
                if (smallest == i)
                    break;
                Swap(i, smallest);
                i = smallest;
            }

            return top;
        }

        private void Swap(int a, int b)
        {
            int item = items[a];
            items[a] = items[b];
            items[b] = item;
            float priority = priorities[a];
            priorities[a] = priorities[b];
            priorities[b] = priority;
        }
    }
}
