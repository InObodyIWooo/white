using UnityEngine;

[CreateAssetMenu(menuName = "Game/Player/PlayerConfig")]
public sealed class PlayerConfigSO : ScriptableObject
{
    [Header("Ground Move")]
    public float walkSpeed = 3.0f;
    public float acceleration = 60f;
    public float deceleration = 70f;

    // Legacy serialized fallback values kept hidden so old assets continue to load.
    // New tuning should use PlayerMutableStatConfigSO instead.
    [SerializeField, HideInInspector] private float runSpeed = 5.5f;

    [Header("Jump")]
    public float jumpHeight = 3.0f;     // 跳跃高度（世界单位）
    public float shortJumpHeightMul = 0.6f;
    public float jumpHoldTime = 0.1f;
    public float timeToApex = 0.35f;     // 上升到最高点所需时间（上升时间）
    public float coyoteTime = 0.1f;
    public float jumpBufferTime = 0.1f;
    public int maxJumpCount = 1;
    public float fallGravityMultiplier = 1.6f;     // 下落更快
    public float groundedLockTime = 0.08f; // 50~100ms
    public float jumpCutGravityMultiplier  = 0.1f;
    
    [Header("Air Move")]
    public float airAccel = 25f;
    public float airDrag = 8f;
    public float airAccelHeldMul = 0.6f;  // Jump held: less air control
    public float airAccelReleaseMul = 1.4f; // Jump released: more air control

    [Header("Dash (Air)")]
    public float dashDuration = 0.18f;
    public float dashCooldown = 0.25f;
    public string dashRequiredPermitId = string.Empty;
    [SerializeField, HideInInspector] private float dashSpeed = 12f;

    [Header("Roll (Ground)")]
    public float rollSpeed = 7.5f;
    public Vector2 backstepVelocity = new Vector2(4.5f, 0f);
    public float rollDuration = 0.28f;
    public float rollCooldown = 0.3f;

    [Header("Crouch / Slide")]
    public float crouchSpeed = 3.0f;
    public float slideSpeed = 8.0f;
    public float slideDuration = 0.35f;
    public float slideCooldown = 0.3f;

    [Header("Wall Slide")]
    public float wallSlideSpeed = 2.5f;
    public float wallJumpHorizontalSpeed = 6.0f;
    public float wallCoyoteTime = 0.12f;
    public float wallDetachTime = 0.1f;
    public float wallStickTime = 0.08f;

    [Header("Ledge Grab")]
    public Vector2 ledgeGrabOffset = new Vector2(0.3f, -0.2f);
    public Vector2 ledgeClimbOffset = new Vector2(0.2f, 0.6f);

    public float LegacyRunSpeedFallback => runSpeed;
    public float LegacyDashSpeedFallback => dashSpeed;
}






