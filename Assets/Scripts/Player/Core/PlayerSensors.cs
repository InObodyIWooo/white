using UnityEngine;

public sealed class PlayerSensors : MonoBehaviour
{
    [Header("Ground Check")]
    [SerializeField] private Transform groundCheck;
    [SerializeField] private Vector2 groundCheckSize = new Vector2(0.5f, 0.08f);
    [SerializeField] private LayerMask groundMask;

    [Header("Wall Check")]
    [SerializeField] private Transform wallCheck;
    [SerializeField] private Vector2 wallCheckSize = new Vector2(0.1f, 0.8f);
    [SerializeField] private LayerMask wallMask;
    [SerializeField] private PlayerFacing facing;

    [Header("Ledge Check")]
    [SerializeField] private Transform ledgeCheck;
    [SerializeField] private Vector2 ledgeCheckSize = new Vector2(0.1f, 0.2f);
    [SerializeField] private PlayerConfigSO config;

    [Header("Chest Check")]
    [SerializeField] private Transform chestCheck;
    [SerializeField] private float chestRayLength = 0.25f;

    [Header("Stand Clearance Check")]
    [SerializeField] private Transform standCheck;
    [SerializeField] private Vector2 standCheckSize = new Vector2(0.6f, 0.9f);
    [SerializeField] private LayerMask standMask;

    public bool IsTouchingWall { get; private set; }
    public bool IsLedge { get; private set; }
    public Vector2 LedgePoint { get; private set; }
    public bool IsChestOnWall { get; private set; }

    public bool RawIsGrounded { get; private set; }
    public bool IsGrounded { get; private set; }

    public float GroundLockTimer { get; set; }
    public float GroundLockRemaining => GroundLockTimer;

    public bool IsHeadBlockedForStand()
    {
        if (!standCheck) return false;
        LayerMask mask = standMask.value != 0 ? standMask : wallMask;
        return Physics2D.OverlapBox(standCheck.position, standCheckSize, 0f, mask);
    }

    public bool CanStand()
    {
        return !IsHeadBlockedForStand();
    }

    public void Tick()
    {
        RawIsGrounded = Physics2D.OverlapBox(groundCheck.position, groundCheckSize, 0f, groundMask);

        bool wallHit = wallCheck && Physics2D.OverlapBox(wallCheck.position, wallCheckSize, 0f, wallMask);
        bool ledgeHit = ledgeCheck && Physics2D.OverlapBox(ledgeCheck.position, ledgeCheckSize, 0f, wallMask);

        int facingDir = facing != null ? facing.Facing : (transform.localScale.x >= 0f ? 1 : -1);
        Vector2 frontDir = facingDir < 0 ? Vector2.left : Vector2.right;

        bool chestHit = chestCheck && Physics2D.Raycast(chestCheck.position, frontDir, chestRayLength, wallMask);
        bool canLedge = chestHit && ledgeCheck && !ledgeHit;

        IsTouchingWall = wallHit;
        IsChestOnWall = chestHit;
        IsLedge = canLedge;
        LedgePoint = ledgeCheck ? (Vector2)ledgeCheck.position : Vector2.zero;

        IsGrounded = RawIsGrounded && GroundLockTimer <= 0f;
    }

#if UNITY_EDITOR
    private void OnDrawGizmos()
    {
        if (!groundCheck) return;
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireCube(groundCheck.position, groundCheckSize);

        Gizmos.color = Color.cyan;
        if (wallCheck) Gizmos.DrawWireCube(wallCheck.position, wallCheckSize);

        Gizmos.color = Color.green;
        if (ledgeCheck) Gizmos.DrawWireCube(ledgeCheck.position, ledgeCheckSize);

        Gizmos.color = new Color(1f, 0.6f, 0.2f);
        if (chestCheck)
        {
            Vector3 dir = (facing != null && facing.Facing < 0) ? Vector3.left : Vector3.right;
            Gizmos.DrawLine(chestCheck.position, chestCheck.position + dir * chestRayLength);
        }

        Gizmos.color = Color.red;
        if (standCheck) Gizmos.DrawWireCube(standCheck.position, standCheckSize);

        if (config != null && ledgeCheck)
        {
            int dir = facing != null ? facing.Facing : 1;
            Vector2 p = ledgeCheck.position;
            Vector2 grab = p + new Vector2(config.ledgeGrabOffset.x * -dir, config.ledgeGrabOffset.y);
            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(grab, 0.05f);
        }
    }
#endif
}
