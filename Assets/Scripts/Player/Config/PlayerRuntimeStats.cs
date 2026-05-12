using UnityEngine;

public sealed class PlayerRuntimeStats
{
    public float WalkSpeed;
    public float RunSpeed;

    // Jump（计算结果）
    public float JumpVelocity;
    public float ShortJumpVelocity;

    // 起跳初速度
    public float RiseGravityScale;    // 上升阶段 gravityScale
    public float FallGravityScale;    // 下落阶段 gravityScale

    // Count
    public int MaxJumpCount;

    // Dash/Roll/Slide
    public float DashSpeed;
    public float RollSpeed;
    public Vector2 BackstepVelocity;
    public float SlideSpeed;

    public void CopyFrom(PlayerRuntimeStats other)
    {
        if (other == null)
            return;

        WalkSpeed = other.WalkSpeed;
        RunSpeed = other.RunSpeed;
        JumpVelocity = other.JumpVelocity;
        ShortJumpVelocity = other.ShortJumpVelocity;
        RiseGravityScale = other.RiseGravityScale;
        FallGravityScale = other.FallGravityScale;
        MaxJumpCount = other.MaxJumpCount;
        DashSpeed = other.DashSpeed;
        RollSpeed = other.RollSpeed;
        BackstepVelocity = other.BackstepVelocity;
        SlideSpeed = other.SlideSpeed;
    }

    public void ApplyModifier(PlayerStatModifierId statId, float value)
    {
        switch (statId)
        {
            case PlayerStatModifierId.RunSpeed:
                RunSpeed += value;
                break;
            case PlayerStatModifierId.DashSpeed:
                DashSpeed += value;
                break;
        }
    }

    public static PlayerRuntimeStats FromSources(PlayerConfigSO config, PlayerMutableStatConfigSO statConfig)
    {
        var stats = new PlayerRuntimeStats
        {
            WalkSpeed = config != null ? config.walkSpeed : 0f,
            RunSpeed = ResolveRunSpeed(config, statConfig),
            DashSpeed = ResolveDashSpeed(config, statConfig),
            RollSpeed = config != null ? config.rollSpeed : 0f,
            BackstepVelocity = config != null ? config.backstepVelocity : Vector2.zero,
            SlideSpeed = config != null ? config.slideSpeed : 0f,
            MaxJumpCount = config != null ? config.maxJumpCount : 0
        };

        if (config != null)
            stats.RecalculateJumpPhysics(config);

        return stats;
    }

    private static float ResolveRunSpeed(PlayerConfigSO config, PlayerMutableStatConfigSO statConfig)
    {
        if (statConfig != null)
            return statConfig.runSpeed;

        return config != null ? config.LegacyRunSpeedFallback : 5.5f;
    }

    private static float ResolveDashSpeed(PlayerConfigSO config, PlayerMutableStatConfigSO statConfig)
    {
        if (statConfig != null)
            return statConfig.dashSpeed;

        return config != null ? config.LegacyDashSpeedFallback : 12f;
    }

    // 根据 jumpHeight/timeToApex 和全局 Physics2D.gravity 反推 JumpVelocity Rise/Fall GravityScale
    public void RecalculateJumpPhysics(PlayerConfigSO config)
    {
        float gY = Mathf.Abs(Physics2D.gravity.y);
        // g_rise = 2h / t^2
        float riseG = 2f * config.jumpHeight / (config.timeToApex * config.timeToApex);

        RiseGravityScale = riseG / gY;
        FallGravityScale = RiseGravityScale * config.fallGravityMultiplier;

        // v0 = g_rise * t
        JumpVelocity = riseG * config.timeToApex;
        float shortMul = Mathf.Clamp01(config.shortJumpHeightMul);
        ShortJumpVelocity = JumpVelocity * Mathf.Sqrt(shortMul);
    }
}



