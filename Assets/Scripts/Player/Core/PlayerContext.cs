using UnityEngine;

public sealed class PlayerContext
{
    public readonly IPlayerInputSource Input;
    public readonly PlayerMotor Motor;
    public readonly PlayerSensors Sensors;
    public readonly PlayerConfigSO Config;
    public readonly PlayerMutableStatConfigSO StatConfig;
    public readonly PlayerRuntimeStats Stats;
    public readonly PlayerFacing FacingComponent;
    public readonly PlayerAnimatorDriver AnimDriver;
    public readonly PlayerColliderController ColliderController;
    public PlayerStatController StatController { get; set; }
    public PlayerInteractor Interactor { get; set; }
    public CombatController Combat { get; set; }
    public CombatEntryController CombatEntries { get; set; }
    public CombatResourceBank Resources { get; set; }
    public HitEffectController HitEffects { get; set; }
    public FxAfterimageEmitter AfterimageEmitter { get; set; }
    public LocomotionFxEmitter LocomotionFx { get; set; }
    public LocomotionAudioEmitter LocomotionAudio { get; set; }
    public PlayerCooldowns Cooldowns { get; } = new PlayerCooldowns();


    public int Facing { get; set; } = 1; // -1 left, +1 right

    // 计时器
    public float CoyoteTimer;
    public float JumpBufferTimer;
    public float JumpHoldTimer;
    public float JumpStartY;
    public float GroundedLockTimer;
    public float WallCoyoteTimer;
    public float WallDetachTimer;
    public float WallStickTimer;


    public bool ForceAirSpeedCap;
    public bool JumpLongGranted;
    public bool JumpShortActive;
    public bool PendingGroundJump;
    public bool IsExtraJump;
    public bool IsLedgeGrabbing;
    public bool LedgeClimbFinished;
    public int ExtraJumpsRemaining;
    public int LedgeSide;
    public Vector2 LedgePoint;
    public Vector2 LedgeSnapPoint;
    public bool ElementalFrozen;
    public float ElementalMoveSpeedMultiplier = 1f;

    public float DashCooldownTimer => Cooldowns.GetRemaining(PlayerCooldownIds.Dash);
    public float RollCooldownTimer => Cooldowns.GetRemaining(PlayerCooldownIds.Roll);
    public float SlideCooldownTimer => Cooldowns.GetRemaining(PlayerCooldownIds.Slide);
 


    public PlayerContext(
        IPlayerInputSource input,
        PlayerMotor motor,
        PlayerSensors sensors,
        PlayerFacing playerFacing,
        PlayerAnimatorDriver animDriver,
        PlayerColliderController colliderController,
        PlayerConfigSO config,
        PlayerMutableStatConfigSO statConfig)
    {
        Input = input;
        Motor = motor;
        Sensors = sensors;
        Config = config;
        StatConfig = statConfig;
        Stats = PlayerRuntimeStats.FromSources(config, statConfig);
        FacingComponent = playerFacing;
        AnimDriver = animDriver;
        ColliderController = colliderController;

        float dashCd = config != null ? config.dashCooldown : 0f;
        float rollCd = config != null ? config.rollCooldown : 0f;
        float slideCd = config != null ? config.slideCooldown : 0f;
        Cooldowns.Configure(PlayerCooldownIds.Dash, dashCd);
        Cooldowns.Configure(PlayerCooldownIds.Roll, rollCd);
        Cooldowns.Configure(PlayerCooldownIds.Slide, slideCd);
        Cooldowns.Configure(PlayerCooldownIds.Skill1, 0f);
        Cooldowns.Configure(PlayerCooldownIds.Skill2, 0f);
    }


    public void DoJump(bool consumeExtraJump)
    {
        JumpBufferTimer = 0f;

        IsExtraJump = consumeExtraJump;
        if (consumeExtraJump)
            ExtraJumpsRemaining = Mathf.Max(0, ExtraJumpsRemaining - 1);

        JumpHoldTimer = 0f;
        JumpLongGranted = false;
        JumpShortActive = false;
        JumpStartY = Motor.Rigidbody.position.y;
        Motor.SetY(Stats.JumpVelocity);

        AnimDriver?.TriggerJump();
        
        // 跳起一段时间仍可能检测到地面，消除抖动
        LockGrounded(Config.groundedLockTime);

        CoyoteTimer = 0f;
    }

    public void LockGrounded(float seconds)
    {
        if (seconds <= 0f) return;
        GroundedLockTimer = Mathf.Max(GroundedLockTimer, seconds);
    }

    public void ClearGroundLock()
    {
        GroundedLockTimer = 0f;
    }

    public float ApplyElementalMoveSpeed(float baseSpeed)
    {
        if (ElementalFrozen)
            return 0f;

        return baseSpeed * Mathf.Clamp01(ElementalMoveSpeedMultiplier);
    }

    public void TriggerDashCooldown()
    {
        float duration = Config != null ? Config.dashCooldown : 0f;
        Cooldowns.Start(PlayerCooldownIds.Dash, duration);
    }

    public void TriggerRollCooldown()
    {
        float duration = Config != null ? Config.rollCooldown : 0f;
        Cooldowns.Start(PlayerCooldownIds.Roll, duration);
    }

    public void TriggerSlideCooldown()
    {
        float duration = Config != null ? Config.slideCooldown : 0f;
        Cooldowns.Start(PlayerCooldownIds.Slide, duration);
    }

    public bool CanUseAirDash()
    {
        string permitId = Config != null ? InventoryService.NormalizeId(Config.dashRequiredPermitId) : string.Empty;
        if (string.IsNullOrEmpty(permitId))
            return true;

        InventoryService inventory = InventoryService.Instance;
        return inventory != null && inventory.HasPermit(permitId);
    }
}




