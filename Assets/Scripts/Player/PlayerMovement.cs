
using UnityEngine;

[RequireComponent(typeof(Rigidbody2D))]
public class PlayerMovement : MonoBehaviour
{
    [SerializeField] private float moveSpeed = 4f;

    private Rigidbody2D rb;
    private Animator animator;

    private Vector2 movement;
    private Vector2 lastDirection = Vector2.down;

    private void Awake()
    {
        MobileTouchControls.EnsureExists();
        rb = GetComponent<Rigidbody2D>();
        // Dynamic so the physics solver stops the player at walls, counters and customers;
        // kinematic bodies ignore collision response.
        rb.bodyType = RigidbodyType2D.Dynamic;
        rb.gravityScale = 0f;
        rb.freezeRotation = true;
        rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        rb.interpolation = RigidbodyInterpolation2D.Interpolate;

        Transform visual = transform.Find("Visual");

        if (visual == null)
        {
            Debug.LogError("Visual child not found!");
            enabled = false;
            return;
        }

        animator = visual.GetComponent<Animator>();

        if (animator == null)
        {
            Debug.LogError("Animator is missing on Visual!");
            enabled = false;
        }
    }

    private void Update()
    {
        if (GamePauseController.Instance != null && GamePauseController.Instance.IsPaused)
        {
            movement = Vector2.zero;
            UpdateAnimation();
            return;
        }

        Vector2 keyboard = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
        Vector2 touch = MobileTouchInput.MoveAxis;
        Vector2 combined = keyboard.sqrMagnitude >= touch.sqrMagnitude ? keyboard : touch;
        movement = combined.sqrMagnitude > 0.0001f ? combined.normalized : Vector2.zero;

        if (movement != Vector2.zero)
        {
            lastDirection = GetFacingDirection(movement);
        }

        UpdateAnimation();
    }

    private void FixedUpdate()
    {
        if (GamePauseController.Instance != null && GamePauseController.Instance.IsPaused)
        {
            rb.linearVelocity = Vector2.zero;
            return;
        }

        rb.linearVelocity = movement * moveSpeed;
    }

    private Vector2 GetFacingDirection(Vector2 direction)
    {
        if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
            return direction.x > 0 ? Vector2.right : Vector2.left;

        return direction.y > 0 ? Vector2.up : Vector2.down;
    }

    private void UpdateAnimation()
    {
        if (animator == null) return;

        // 0 = Idle, 1 = Walk (controller: velocity < 1 Idle, velocity >= 1 Walk)
        float velocity = movement.sqrMagnitude > 0f ? 1f : 0f;

        animator.SetFloat("velocity", velocity);
        animator.SetInteger("Direction", GetDirectionIndex());
    }

    private int GetDirectionIndex()
    {
        if (lastDirection == Vector2.up) return 1;
        if (lastDirection == Vector2.left) return 2;
        if (lastDirection == Vector2.right) return 3;

        return 0;
    }
}
