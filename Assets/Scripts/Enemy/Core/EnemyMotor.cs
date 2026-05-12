using UnityEngine;

public sealed class EnemyMotor : MonoBehaviour
{
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private Transform visualRoot;
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private bool useSpriteFlipX = true;
    [SerializeField] private bool facingLocked;

    public Rigidbody2D Body => body;
    public int FacingSign { get; private set; } = 1;

    public Vector2 Velocity
    {
        get => body != null ? body.velocity : Vector2.zero;
        set
        {
            if (body != null)
                body.velocity = value;
        }
    }

    private void Awake()
    {
        if (body == null)
            body = GetComponentInParent<Rigidbody2D>();
        if (visualRoot == null)
            visualRoot = transform;
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>();

        if (visualRoot != null)
            FacingSign = visualRoot.localScale.x < 0f ? -1 : 1;
    }

    public void MoveTowardsX(float targetX, float acceleration, float deceleration)
    {
        if (body == null) return;

        float currentX = body.velocity.x;
        float rate = Mathf.Abs(targetX) > 0.01f ? acceleration : deceleration;
        float nextX = Mathf.MoveTowards(currentX, targetX, Mathf.Max(0f, rate) * Time.fixedDeltaTime);
        body.velocity = new Vector2(nextX, body.velocity.y);
    }

    public void StopHorizontal(float deceleration)
    {
        MoveTowardsX(0f, deceleration, deceleration);
    }

    public void SetHorizontal(float x)
    {
        if (body == null) return;
        body.velocity = new Vector2(x, body.velocity.y);
    }

    public void Face(float xDirection)
    {
        if (facingLocked)
            return;

        if (Mathf.Abs(xDirection) <= 0.0001f)
            return;

        int sign = xDirection >= 0f ? 1 : -1;
        if (sign == FacingSign)
            return;

        FacingSign = sign;
        ApplyFacing();
    }

    public void SetFacingLocked(bool locked)
    {
        facingLocked = locked;
    }

    private void ApplyFacing()
    {
        if (useSpriteFlipX && spriteRenderer != null)
        {
            spriteRenderer.flipX = FacingSign < 0;
            return;
        }

        if (visualRoot == null)
            return;

        Vector3 scale = visualRoot.localScale;
        scale.x = Mathf.Abs(scale.x) * FacingSign;
        visualRoot.localScale = scale;
    }
}
