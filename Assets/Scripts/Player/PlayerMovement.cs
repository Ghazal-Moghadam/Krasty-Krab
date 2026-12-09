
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
        rb = GetComponent<Rigidbody2D>();

        animator = GetComponentInChildren<Animator>();
    }

    private void Update()
    {
        float x = Input.GetAxisRaw("Horizontal");
        float y = Input.GetAxisRaw("Vertical");

        movement = new Vector2(x, y).normalized;

        if (movement != Vector2.zero)
        {
            lastDirection = GetFacingDirection(movement);
        }

        UpdateAnimation();
    }

    private void FixedUpdate()
    {
        rb.MovePosition(
            rb.position + movement * moveSpeed * Time.fixedDeltaTime
        );
    }

    private Vector2 GetFacingDirection(Vector2 direction)
    {
        if (Mathf.Abs(direction.x) > Mathf.Abs(direction.y))
        {
            return direction.x > 0 ? Vector2.right : Vector2.left;
        }

        return direction.y > 0 ? Vector2.up : Vector2.down;
    }

    private void UpdateAnimation()
    {
        if (movement == Vector2.zero)
        {
            animator.SetInteger("AnimState", GetIdleState());
        }
        else
        {
            animator.SetInteger("AnimState", GetWalkState());
        }
    }

    private int GetIdleState()
    {
        if (lastDirection == Vector2.up) return 1;
        if (lastDirection == Vector2.left) return 2;
        if (lastDirection == Vector2.right) return 3;

        return 0;
    }

    private int GetWalkState()
    {
        if (lastDirection == Vector2.up) return 5;
        if (lastDirection == Vector2.left) return 6;
        if (lastDirection == Vector2.right) return 7;

        return 4;
    }
}
