using UnityEngine;

public sealed class AirState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;

    public AirState(StateMachine sm, PlayerContext ctx)
    {
        _sm = sm; _ctx = ctx;
    }

    public void Enter()
    {
        if (_ctx.PendingGroundJump)
        {
            _ctx.PendingGroundJump = false;
            _ctx.DoJump(consumeExtraJump: false);
        }
    }

    public void Exit() { }

    public void Tick()
    {
        // 落地
        if (_ctx.Sensors.IsGrounded && _ctx.Motor.Velocity.y <= 0.01f)
        {
            _ctx.AnimDriver?.TriggerLand();
            _sm.ChangeState<GroundState>();
            return;
        }

        // 空中冲刺
        if (_ctx.Input.DashOrRollPressed && _ctx.DashCooldownTimer <= 0f && _ctx.CanUseAirDash())
        {
            _sm.ChangeState<DashState>();
            return;
        }

        // 贴墙信息：记录墙侧并刷新墙体宽容时间
        const float wallInputDeadZone = 0.2f;
        bool touchingWall = _ctx.Sensors.IsTouchingWall;
        float wallInputX = _ctx.Input.Move.x;
        float wallAbsInputX = Mathf.Abs(wallInputX);
        int wallInputDir = wallAbsInputX > wallInputDeadZone ? (wallInputX > 0f ? 1 : -1) : 0;

        int wallSideNow = 0;
        if (touchingWall)
        {
            if (_ctx.Facing != 0) wallSideNow = _ctx.Facing;
            else wallSideNow = wallInputDir != 0 ? wallInputDir : 1;
        }

        // 跳跃判定（优先墙跳，其次土狼跳，再次空中额外跳）
        if (_ctx.JumpBufferTimer > 0f)
        {
            // 墙跳（贴墙或墙体宽容内）：不消耗额外跳跃次数
            if (touchingWall || _ctx.WallCoyoteTimer > 0f)
            {
                int jumpDir = touchingWall 
                        ? (_ctx.WallCoyoteTimer > 0f ? _ctx.Facing : -_ctx.Facing) 
                        : _ctx.Facing;
                _ctx.DoJump(consumeExtraJump: false);
                _ctx.Motor.SetX(jumpDir * _ctx.Config.wallJumpHorizontalSpeed);
                _ctx.FacingComponent.SetFacing(jumpDir);
                _ctx.Facing = _ctx.FacingComponent.Facing;
                _ctx.ForceAirSpeedCap = true;
                _ctx.WallCoyoteTimer = 0f;
                _ctx.WallDetachTimer = _ctx.Config.wallDetachTime;
                return;
            }

            // 土狼跳：离地后短时间仍可当作地面跳，不消耗额外跳跃次数
            if (_ctx.CoyoteTimer > 0f)
            {
                _ctx.DoJump(consumeExtraJump: false);
                return;
            }

            // 空中额外跳：消耗额外跳跃次数
            if (_ctx.ExtraJumpsRemaining > 0)
            {
                _ctx.DoJump(consumeExtraJump: true);
                return;
            }
        }

        // 边缘抓取：自动抓取，按上爬
        bool ledge = _ctx.Sensors.IsLedge;
        if (_ctx.WallDetachTimer <= 0f && ledge)
        {
            float inputX = _ctx.Input.Move.x;
            int inputDir = Mathf.Abs(inputX) > 0.2f ? (inputX > 0f ? 1 : -1) : 0;
            if (inputDir != 0)
            {
                int side = inputDir;
                if (side == (_ctx.Facing >= 0 ? 1 : -1))
                {
                    Vector2 ledgePoint = _ctx.Sensors.LedgePoint;
                    Vector2 offset = new Vector2(_ctx.Config.ledgeGrabOffset.x * -side, _ctx.Config.ledgeGrabOffset.y);
                    _ctx.LedgeSide = side;
                    _ctx.LedgePoint = ledgePoint;
                    _ctx.LedgeSnapPoint = ledgePoint + offset;
                    _sm.ChangeState<LedgeGrabState>();
                    return;
                }
            }
        }

        // 滑墙：只有朝墙输入才进入
        if (_ctx.WallDetachTimer <= 0f && wallSideNow != 0 && _ctx.Motor.Velocity.y <= 0f && wallInputDir == wallSideNow)
        {
            _sm.ChangeState<WallSlideState>();
            return;
        }

    }

    public void FixedTick()
    {
        // 空中水平控制
        ApplyAirMove();
        ApplyJumpGravity();
    }
    private void ApplyAirMove()
    {
        const float inputDeadZone = 0.2f;
        float inputX = _ctx.Input.Move.x;
        var v = _ctx.Motor.Velocity;

        float cap = _ctx.ApplyElementalMoveSpeed(_ctx.Input.RunIntent ? _ctx.Stats.RunSpeed : _ctx.Stats.WalkSpeed);
        float accel = _ctx.Config.airAccel * (_ctx.Input.JumpHeld ? _ctx.Config.airAccelHeldMul : _ctx.Config.airAccelReleaseMul);

        float absInput = Mathf.Abs(inputX);
        float absVx = Mathf.Abs(v.x);

        if (_ctx.ForceAirSpeedCap && absVx > cap + 0.01f)
        {
            float target = cap * Mathf.Sign(v.x);
            v.x = Mathf.MoveTowards(v.x, target, _ctx.Config.airDrag * Time.fixedDeltaTime);
            _ctx.Motor.Velocity = v;
            if (Mathf.Abs(v.x) <= cap + 0.01f) _ctx.ForceAirSpeedCap = false;
            return;
        }
        else if (_ctx.ForceAirSpeedCap)
        {
            _ctx.ForceAirSpeedCap = false;
        }

        if (absVx <= cap + 0.01f)
        {
            if (absInput > inputDeadZone)
            {
                float desiredX = cap * Mathf.Sign(inputX);
                v.x = Mathf.MoveTowards(v.x, desiredX, accel * Time.fixedDeltaTime);
            }
            else
            {
                v.x = Mathf.MoveTowards(v.x, 0f, _ctx.Config.airDrag * Time.fixedDeltaTime);
            }
        }
        else
        {
            if (absInput <= inputDeadZone)
            {
                float target = cap * Mathf.Sign(v.x);
                v.x = Mathf.MoveTowards(v.x, target, _ctx.Config.airDrag * Time.fixedDeltaTime);
            }
            else if (Mathf.Sign(inputX) != Mathf.Sign(v.x))
            {
                float desiredX = cap * Mathf.Sign(inputX);
                v.x = Mathf.MoveTowards(v.x, desiredX, accel * Time.fixedDeltaTime);
            }
        }

        _ctx.Motor.Velocity = v;

    }
    private void ApplyJumpGravity()
    {
        float vy = _ctx.Motor.Velocity.y;

        if (vy > 0.01f)
        {
            float g = _ctx.Stats.RiseGravityScale;

            if (!_ctx.JumpLongGranted)
            {
                if (_ctx.JumpShortActive)
                {
                    float gY = Mathf.Abs(Physics2D.gravity.y);
                    float riseG = _ctx.Stats.RiseGravityScale * gY;
                    float shortMul = Mathf.Clamp01(_ctx.Config.shortJumpHeightMul);
                    float shortHeight = _ctx.Config.jumpHeight * shortMul;
                    float currentHeight = _ctx.Motor.Rigidbody.position.y - _ctx.JumpStartY;
                    float remaining = shortHeight - currentHeight;

                    float targetVy = remaining <= 0f ? 0f : Mathf.Sqrt(2f * riseG * remaining);
                    float maxDelta = riseG * _ctx.Config.jumpCutGravityMultiplier * Time.fixedDeltaTime;
                    if (vy > targetVy)
                        _ctx.Motor.SetY(Mathf.MoveTowards(vy, targetVy, maxDelta));

                    if (vy <= targetVy + 0.01f)
                    {
                        _ctx.JumpShortActive = false;
                        _ctx.JumpLongGranted = true;
                    }
                }
                else
                {
                    _ctx.JumpHoldTimer += Time.fixedDeltaTime;

                    if (_ctx.Input.JumpHeld)
                    {
                        if (_ctx.JumpHoldTimer >= _ctx.Config.jumpHoldTime)
                            _ctx.JumpLongGranted = true;
                    }
                    else
                    {
                        _ctx.JumpShortActive = true;
                    }
                }
            }

            _ctx.Motor.SetGravityScale(g);
        }
        else
        {
            _ctx.Motor.SetGravityScale(_ctx.Stats.FallGravityScale);
        }
    }
}




