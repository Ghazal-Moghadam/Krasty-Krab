using System;
using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class CustomerMovement : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 2f;
    [SerializeField] private float arriveDistance = 0.1f;
    [SerializeField] private float castRadius = 0.5f;
    [SerializeField] private float skinWidth = 0.02f;
    [SerializeField] private LayerMask blockingLayers;
    [SerializeField] private float stuckRepathTime = 1f;

    private Rigidbody2D rb;
    private Animator animator;
    private CustomerSkinApplier skinApplier;
    private readonly Queue<Vector2> waypoints = new Queue<Vector2>();
    private readonly List<Vector2> pathBuffer = new List<Vector2>();
    private bool isMoving;
    private bool isSitting;
    private Vector2 lastDirection = Vector2.down;
    private Vector2 sitFacing = Vector2.right;
    private Vector2? arriveFacing;
    private Transform currentSeat;
    private Vector2 navGoal;
    private bool hasNavGoal;
    private Vector2 progressAnchor;
    private float stuckTimer;

    public bool IsMoving => isMoving;
    public bool IsSitting => isSitting;
    public event Action Arrived;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
        rb.bodyType = RigidbodyType2D.Kinematic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.useFullKinematicContacts = false;

        if (blockingLayers.value == 0)
        {
            int obstacle = LayerMask.NameToLayer("Obstacle");
            int defaultLayer = LayerMask.NameToLayer("Default");
            blockingLayers = (1 << defaultLayer);
            if (obstacle >= 0)
                blockingLayers |= (1 << obstacle);
        }

        skinApplier = GetComponent<CustomerSkinApplier>();
        ResolveAnimator();
    }

    /// <summary>Rebinds the animator after a skin is applied at runtime.</summary>
    public void RefreshAnimatorBinding()
    {
        if (skinApplier == null)
            skinApplier = GetComponent<CustomerSkinApplier>();
        ResolveAnimator();
    }

    private void ResolveAnimator()
    {
        if (skinApplier != null)
            skinApplier.EnsureVisualRefs();

        if (skinApplier != null && skinApplier.Animator != null)
        {
            animator = skinApplier.Animator;
            return;
        }

        Transform visual = transform.Find("Visuals");
        if (visual == null)
            visual = transform.Find("Visual");

        if (visual == null)
        {
            Debug.LogError("Visual/Visuals child not found on " + name + "!");
            return;
        }

        animator = visual.GetComponent<Animator>();
        if (animator == null)
            Debug.LogError("Animator is missing on " + visual.name + "!");
    }

    public void MoveTo(Vector2 destination)
    {
        MoveTo(destination, useAisleRouting: false, faceOnArrive: null);
    }

    public void MoveTo(Vector2 destination, bool useAisleRouting, Vector2? faceOnArrive = null)
    {
        currentSeat = null;
        isSitting = false;
        arriveFacing = faceOnArrive;
        SetSittingAnimator(false);
        ResolveBlockingOverlap();

        waypoints.Clear();
        hasNavGoal = useAisleRouting;
        navGoal = destination;

        if (useAisleRouting)
            EnqueueNavPath(destination);
        else
            waypoints.Enqueue(destination);

        BeginMoving();
    }

    public void GoToSeat(Transform seat)
    {
        if (seat == null)
        {
            Debug.LogError("GoToSeat called with null seat on " + name);
            return;
        }

        currentSeat = seat;
        isSitting = false;
        arriveFacing = null;
        SetSittingAnimator(false);
        ResolveBlockingOverlap();

        Transform table = seat.parent;
        Vector2 seatPos = seat.position;

        Vector2 approach = seatPos + Vector2.down;
        if (table != null)
        {
            Vector2 tablePos = table.position;
            Vector2 awayFromTable = (Vector2)seatPos - tablePos;
            if (awayFromTable.sqrMagnitude < 0.0001f)
                awayFromTable = Vector2.down;
            awayFromTable.Normalize();

            sitFacing = GetFacingDirection(-awayFromTable);
            approach = seatPos + awayFromTable * 1.1f;
        }
        else
        {
            sitFacing = Vector2.right;
        }

        // Keep the final approach in clear floor when possible.
        approach = FindNearestClearPoint(approach, 8);

        waypoints.Clear();
        hasNavGoal = true;
        navGoal = approach;
        EnqueueNavPath(approach);
        waypoints.Enqueue(seatPos);
        BeginMoving();
    }

    public void FaceDirection(Vector2 direction)
    {
        if (direction.sqrMagnitude < 0.0001f)
            return;

        lastDirection = GetFacingDirection(direction);
        UpdateAnimation();
    }

    public void StandUp()
    {
        isSitting = false;
        currentSeat = null;
        SetSittingAnimator(false);
    }

    /// <summary>
    /// Instantly seats the customer at a restored seat after a scene reload.
    /// </summary>
    public void SnapSitAtSeat(Transform seat)
    {
        if (seat == null)
            return;

        currentSeat = seat;
        waypoints.Clear();
        isMoving = false;
        hasNavGoal = false;
        SetPosition(seat.position);

        Transform table = seat.parent;
        if (table != null)
        {
            Vector2 awayFromTable = (Vector2)seat.position - (Vector2)table.position;
            if (awayFromTable.sqrMagnitude < 0.0001f)
                awayFromTable = Vector2.down;
            sitFacing = GetFacingDirection(-awayFromTable.normalized);
        }
        else
        {
            sitFacing = Vector2.right;
        }

        lastDirection = sitFacing;
        isSitting = true;
        SetSittingAnimator(true);
        UpdateAnimation();
    }

    private void Update()
    {
        UpdateAnimation();
    }

    private void FixedUpdate()
    {
        if (!isMoving)
            return;

        if (waypoints.Count == 0)
        {
            FinishMovement();
            return;
        }

        Vector2 target = waypoints.Peek();
        Vector2 toTarget = target - rb.position;
        float distance = toTarget.magnitude;

        if (distance <= arriveDistance)
        {
            SetPosition(target);
            waypoints.Dequeue();
            if (waypoints.Count == 0)
                FinishMovement();
            return;
        }

        Vector2 direction = toTarget / distance;
        float step = Mathf.Min(moveSpeed * Time.fixedDeltaTime, distance);
        Vector2 movement = direction * step;

        RaycastHit2D hit = CastBlocking(rb.position, direction, step + skinWidth);

        if (hit.collider != null)
        {
            float travel = Mathf.Max(0f, hit.distance - skinWidth);
            if (travel <= 0.0001f)
            {
                ResolveBlockingOverlap();
                return;
            }

            Vector2 partial = direction * travel;
            lastDirection = GetFacingDirection(partial);
            SetPosition(rb.position + partial);

            Vector2 tangent = new Vector2(-hit.normal.y, hit.normal.x);
            Vector2 slide = Vector2.Dot(movement, tangent) * tangent;
            if (slide.sqrMagnitude > 0.0001f)
            {
                RaycastHit2D slideHit = CastBlocking(
                    rb.position,
                    slide.normalized,
                    slide.magnitude + skinWidth
                );

                if (slideHit.collider == null)
                {
                    lastDirection = GetFacingDirection(slide);
                    SetPosition(rb.position + slide);
                }
            }
        }
        else
        {
            lastDirection = GetFacingDirection(movement);
            SetPosition(rb.position + movement);
        }

        UpdateStuckDetection();
    }

    private void EnqueueNavPath(Vector2 destination)
    {
        Vector2 start = rb != null ? rb.position : (Vector2)transform.position;

        if (CustomerNavGrid.TryFindPath(start, destination, blockingLayers, castRadius, pathBuffer))
        {
            for (int i = 0; i < pathBuffer.Count; i++)
                waypoints.Enqueue(pathBuffer[i]);
            return;
        }

        Debug.LogWarning("No navigation path from " + start + " to " + destination + " for " + name);
        waypoints.Enqueue(destination);
    }

    private void BeginMoving()
    {
        isMoving = true;
        stuckTimer = 0f;
        progressAnchor = rb != null ? rb.position : (Vector2)transform.position;
    }

    private void UpdateStuckDetection()
    {
        if (!hasNavGoal)
            return;

        if (Vector2.Distance(rb.position, progressAnchor) > 0.05f)
        {
            progressAnchor = rb.position;
            stuckTimer = 0f;
            return;
        }

        stuckTimer += Time.fixedDeltaTime;
        if (stuckTimer < stuckRepathTime)
            return;

        stuckTimer = 0f;

        // The final step onto a seat is allowed through table tops, so only re-plan
        // the obstacle-respecting part of the route.
        int trailing = currentSeat != null ? 1 : 0;
        if (waypoints.Count <= trailing)
            return;

        waypoints.Clear();
        EnqueueNavPath(navGoal);
        if (currentSeat != null)
            waypoints.Enqueue(currentSeat.position);
    }

    private Vector2 FindNearestClearPoint(Vector2 origin, int maxSteps)
    {
        if (!IsOverlappingBlockers(origin))
            return origin;

        Vector2[] dirs =
        {
            Vector2.right, Vector2.left, Vector2.up, Vector2.down,
            new Vector2(1f, 1f).normalized, new Vector2(-1f, 1f).normalized,
            new Vector2(1f, -1f).normalized, new Vector2(-1f, -1f).normalized
        };

        for (int step = 1; step <= maxSteps; step++)
        {
            float dist = step * 0.25f;
            for (int i = 0; i < dirs.Length; i++)
            {
                Vector2 candidate = origin + dirs[i] * dist;
                if (!IsOverlappingBlockers(candidate))
                    return candidate;
            }
        }

        return origin;
    }

    private void ResolveBlockingOverlap()
    {
        if (rb == null)
            return;

        if (!IsOverlappingBlockers(rb.position))
            return;

        Vector2 clear = FindNearestClearPoint(rb.position, 12);
        lastDirection = GetFacingDirection(clear - rb.position);
        SetPosition(clear);
    }

    private bool IsOverlappingBlockers(Vector2 position)
    {
        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(blockingLayers);
        filter.useLayerMask = true;

        Collider2D[] results = new Collider2D[8];
        int count = Physics2D.OverlapCircle(position, castRadius, filter, results);
        for (int i = 0; i < count; i++)
        {
            if (results[i] != null && !IsOwnCollider(results[i]))
                return true;
        }

        return false;
    }

    private RaycastHit2D CastBlocking(Vector2 origin, Vector2 direction, float distance)
    {
        LayerMask mask = blockingLayers;

        // Final step into a seat: ignore table tops so the customer can reach the chair
        // without getting stuck on the table edge. Chairs are triggers and do not block.
        if (currentSeat != null && waypoints.Count <= 1)
        {
            int obstacle = LayerMask.NameToLayer("Obstacle");
            if (obstacle >= 0)
                mask &= ~(1 << obstacle);
        }

        ContactFilter2D filter = new ContactFilter2D();
        filter.useTriggers = false;
        filter.SetLayerMask(mask);
        filter.useLayerMask = true;

        RaycastHit2D[] results = new RaycastHit2D[4];
        int count = Physics2D.CircleCast(origin, castRadius, direction, filter, results, distance);
        for (int i = 0; i < count; i++)
        {
            if (results[i].collider != null && !IsOwnCollider(results[i].collider))
                return results[i];
        }

        return default;
    }

    private void FinishMovement()
    {
        isMoving = false;
        hasNavGoal = false;

        if (currentSeat != null)
        {
            SetPosition(currentSeat.position);
            lastDirection = sitFacing;
            isSitting = true;
            SetSittingAnimator(true);
        }
        else if (arriveFacing.HasValue)
        {
            lastDirection = GetFacingDirection(arriveFacing.Value);
        }

        Arrived?.Invoke();
    }

    private void SetPosition(Vector2 position)
    {
        rb.position = position;
        transform.position = new Vector3(position.x, position.y, transform.position.z);
    }

    private void UpdateAnimation()
    {
        if (animator == null)
            ResolveAnimator();
        if (animator == null)
            return;

        bool walking = !isSitting && isMoving;
        if (skinApplier != null)
            skinApplier.SetLocomotion(walking);

        float velocity = walking ? 1f : 0f;
        animator.SetFloat("velocity", velocity);
        animator.SetInteger("Direction", GetDirectionIndex());
        SetSittingAnimator(isSitting);
    }

    private void SetSittingAnimator(bool sitting)
    {
        if (animator == null)
            return;

        foreach (var parameter in animator.parameters)
        {
            if (parameter.name == "isSitting" && parameter.type == AnimatorControllerParameterType.Bool)
            {
                animator.SetBool("isSitting", sitting);
                break;
            }
        }
    }

    private bool IsOwnCollider(Collider2D collider)
    {
        return collider != null && collider.transform.IsChildOf(transform);
    }

    private Vector2 GetFacingDirection(Vector2 direction)
    {
        if (Mathf.Abs(direction.x) >= Mathf.Abs(direction.y))
            return direction.x >= 0f ? Vector2.right : Vector2.left;

        return direction.y >= 0f ? Vector2.up : Vector2.down;
    }

    private int GetDirectionIndex()
    {
        if (lastDirection == Vector2.up) return 1;
        if (lastDirection == Vector2.left) return 2;
        if (lastDirection == Vector2.right) return 3;
        return 0;
    }
}
