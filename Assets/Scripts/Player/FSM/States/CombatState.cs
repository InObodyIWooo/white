using UnityEngine;

public sealed class CombatState : IState
{
    private readonly StateMachine _sm;
    private readonly PlayerContext _ctx;
    private readonly CombatController _combat;
    private CombatActionSO _moveAction;
    private int _movePhaseIndex;
    private bool _oneShotApplied;
    private float _moveWindowElapsed;
    private bool _wasMoveWindowOpen;
    private bool _gravityOverridden;
    private float _cachedGravityScale;

    public CombatState(StateMachine sm, PlayerContext ctx, CombatController combat)
    {
        _sm = sm;
        _ctx = ctx;
        _combat = combat;
    }

    public void Enter()
    {
        _combat.TryStartPending();
        _moveAction = _combat.CurrentActionData;
        _movePhaseIndex = _combat.CurrentActionPhaseIndex;
        _oneShotApplied = false;
        _moveWindowElapsed = 0f;
        _wasMoveWindowOpen = false;
        _gravityOverridden = false;
        _cachedGravityScale = _ctx != null && _ctx.Motor != null && _ctx.Motor.Rigidbody != null
            ? _ctx.Motor.Rigidbody.gravityScale
            : 1f;
    }

    public void Exit()
    {
        RestoreDrivenGravityOverride();
        _combat.SetHitboxActive(false);
    }

    public void Tick()
    {
        if (_combat == null) return;

        _combat.TickAction();

        if (!_combat.HasAction)
        {
            if (_combat.ConsumeCombatBufferedInputForLocomotion(out bool jumpRequested, out bool dashOrRollRequested))
            {
                ReturnToLocomotion(dashOrRollRequested, jumpRequested);
                return;
            }

            if (_combat.TryStartPending()) return;
            ReturnToLocomotion();
        }
    }

    public void FixedTick()
    {
        if (_combat == null || !_combat.HasAction) return;
        if (_ctx == null || _ctx.Motor == null) return;

        CombatActionSO action = _combat.CurrentActionData;
        CombatActionPhase phase = _combat.CurrentActionPhase;
        if (action == null) return;

        SyncMoveRuntime(action, phase);
        TickMoveWindowTimer();

        bool controlsBase = ApplyPhaseMovement(action, phase);
        UpdateDrivenGravityOverride(phase);
        ApplyKnockback(controlsBase);
    }

    private void SyncMoveRuntime(CombatActionSO action, CombatActionPhase phase)
    {
        int phaseIndex = _combat.CurrentActionPhaseIndex;
        if (_moveAction == action && _movePhaseIndex == phaseIndex)
            return;

        _moveAction = action;
        _movePhaseIndex = phaseIndex;
        _oneShotApplied = false;
        _moveWindowElapsed = 0f;
        _wasMoveWindowOpen = false;
    }

    private bool ApplyPhaseMovement(CombatActionSO action, CombatActionPhase phase)
    {
        if (phase == null || phase.moveMode == CombatMoveMode.None)
            return false;

        switch (phase.moveMode)
        {
            case CombatMoveMode.Driven:
                if (phase.moveApplyMode == CombatMoveApplyMode.OneShot)
                {
                    if (IsMoveActive(action, phase) && !_oneShotApplied)
                    {
                        Vector2 impulse = EvaluateMoveVelocity(action, phase, scaleForDistance: true);
                        _ctx.Motor.Velocity = ApplyOneShotDrivenVelocity(phase, _ctx.Motor.Velocity, impulse);
                        _oneShotApplied = true;
                    }
                }
                else
                {
                    if (IsMoveActive(action, phase))
                    {
                        _ctx.Motor.Velocity = EvaluateMoveVelocity(action, phase, scaleForDistance: true);
                    }
                    else
                    {
                        ApplyHorizontalDeceleration();
                    }
                }
                return true;

            case CombatMoveMode.InputDriven:
                if (!IsMoveActive(action, phase))
                {
                    ApplyHorizontalDeceleration();
                    return true;
                }

                float maxInputSpeed = Mathf.Abs(EvaluateMoveVelocity(action, phase, scaleForDistance: true).x);
                if (maxInputSpeed <= 0.0001f)
                    maxInputSpeed = _ctx.Input.RunIntent ? _ctx.Stats.RunSpeed : _ctx.Stats.WalkSpeed;

                float inputX = _ctx.Input.Move.x;
                float targetX = inputX * maxInputSpeed;
                _ctx.Motor.MoveTowardsX(targetX, _ctx.Config.acceleration, _ctx.Config.deceleration);
                return true;
        }

        return false;
    }

    private bool IsMoveActive(CombatActionSO action, CombatActionPhase phase)
    {
        if (phase == null || _combat.Context == null)
            return false;

        if (!_combat.Context.MoveWindowOpen)
            return false;

        if (phase.moveDuration <= 0f)
            return true;

        float elapsed = GetMoveElapsed(action, phase);
        return elapsed <= phase.moveDuration;
    }

    private Vector2 EvaluateMoveVelocity(CombatActionSO action, CombatActionPhase phase, bool scaleForDistance)
    {
        Vector2 moveVel = phase.moveVelocity;
        if (phase.useMoveCurve)
        {
            float t = GetMoveCurveTime01(action, phase);
            moveVel.x *= EvaluateCurve(phase.moveCurveX, t, 1f);
            moveVel.y *= EvaluateCurve(phase.moveCurveY, t, 1f);
        }

        if (phase.moveUseFacing)
            moveVel.x *= _ctx.Facing;

        if (scaleForDistance)
            moveVel.x *= ResolveMoveSpeedScale(action, phase);

        moveVel.x = _ctx.ApplyElementalMoveSpeed(moveVel.x);
        return moveVel;
    }

    private float GetMoveCurveTime01(CombatActionSO action, CombatActionPhase phase)
    {
        if (_combat.Context == null || phase == null)
            return 0f;

        if (phase.moveUseWindowEvents)
            return Mathf.Max(0f, GetMoveElapsed(action, phase));

        float duration = phase.moveCurveDuration;
        if (duration <= 0f)
            duration = phase.moveDuration;
        if (duration <= 0f)
            duration = phase.sustainDuration;
        if (duration <= 0f)
            return 0f;

        return Mathf.Clamp01(GetMoveElapsed(action, phase) / duration);
    }

    private float GetMoveElapsed(CombatActionSO action, CombatActionPhase phase)
    {
        if (_combat.Context == null || phase == null)
            return 0f;

        if (phase.moveUseWindowEvents)
            return _moveWindowElapsed * ResolveMoveSpeedScale(action, phase);

        return _combat.Context.ActionTime;
    }

    private void TickMoveWindowTimer()
    {
        var combatCtx = _combat.Context;
        if (combatCtx == null)
        {
            _moveWindowElapsed = 0f;
            _wasMoveWindowOpen = false;
            return;
        }

        if (!combatCtx.MoveWindowOpen)
        {
            _moveWindowElapsed = 0f;
            _wasMoveWindowOpen = false;
            return;
        }

        if (!_wasMoveWindowOpen)
        {
            _moveWindowElapsed = 0f;
            _wasMoveWindowOpen = true;
            return;
        }

        _moveWindowElapsed += Time.fixedDeltaTime;
    }

    private static float EvaluateCurve(AnimationCurve curve, float t, float fallback)
    {
        if (curve == null || curve.length == 0)
            return fallback;
        return curve.Evaluate(t);
    }

    private void UpdateDrivenGravityOverride(CombatActionPhase phase)
    {
        if (_ctx == null || _ctx.Motor == null || _ctx.Motor.Rigidbody == null)
            return;

        bool drivenContinuousActive =
            phase != null &&
            phase.moveMode == CombatMoveMode.Driven &&
            phase.moveApplyMode == CombatMoveApplyMode.Continuous &&
            IsMoveActive(_combat.CurrentActionData, phase);

        if (!drivenContinuousActive)
        {
            RestoreDrivenGravityOverride();
            return;
        }

        if (!_gravityOverridden)
        {
            _cachedGravityScale = _ctx.Motor.Rigidbody.gravityScale;
            _gravityOverridden = true;
        }

        _ctx.Motor.SetGravityScale(0f);
    }

    private void RestoreDrivenGravityOverride()
    {
        if (!_gravityOverridden || _ctx == null || _ctx.Motor == null)
            return;

        _ctx.Motor.SetGravityScale(_cachedGravityScale);
        _gravityOverridden = false;
    }

    private void ApplyHorizontalDeceleration()
    {
        float decel = _ctx.Config != null ? _ctx.Config.deceleration : 0f;
        if (decel <= 0f)
            return;

        _ctx.Motor.MoveTowardsX(0f, decel, decel);
    }

    private void ReturnToLocomotion(bool preferDashOrRoll = false, bool preferJump = false)
    {
        if (_ctx == null || _ctx.Sensors == null)
            return;

        if (preferJump && _ctx.Config != null)
            _ctx.JumpBufferTimer = Mathf.Max(_ctx.JumpBufferTimer, _ctx.Config.jumpBufferTime);

        bool grounded = _ctx.Sensors.IsGrounded;
        bool requestDashOrRoll = preferDashOrRoll || (_ctx.Input != null && _ctx.Input.DashOrRollPressed);
        if (requestDashOrRoll)
        {
            if (grounded && _ctx.RollCooldownTimer <= 0f)
            {
                float moveX = _ctx.Input != null ? _ctx.Input.Move.x : 0f;
                if (Mathf.Abs(moveX) > 0.2f)
                    _sm.ChangeState<RollState>();
                else
                    _sm.ChangeState<BackstepState>();
                return;
            }

            if (!grounded && _ctx.DashCooldownTimer <= 0f && _ctx.CanUseAirDash())
            {
                _sm.ChangeState<DashState>();
                return;
            }
        }

        if (grounded)
            _sm.ChangeState<GroundState>();
        else
            _sm.ChangeState<AirState>();
    }

    private static Vector2 ApplyOneShotDrivenVelocity(CombatActionPhase phase, Vector2 current, Vector2 impulse)
    {
        Vector2 result = current + impulse;
        if (phase == null) return result;

        if (phase.impulseXMode == CombatImpulseXMode.Override)
        {
            result.x = impulse.x;
        }
        else 
        {
            bool hasCurrentX = Mathf.Abs(current.x) > 0.0001f;
            bool hasImpulseX = Mathf.Abs(impulse.x) > 0.0001f;
            bool opposite = hasCurrentX && hasImpulseX && Mathf.Sign(current.x) != Mathf.Sign(impulse.x);
            if (phase.impulseXMode == CombatImpulseXMode.OverrideOpposite)
            {
                if (opposite)
                    result.x = impulse.x;
            }
            else if (phase.impulseXMode == CombatImpulseXMode.AddMagnitudeOpposite)
            {
                if (opposite)
                    result.x = Mathf.Sign(impulse.x) * (Mathf.Abs(current.x) + Mathf.Abs(impulse.x));
            }
        }

        return result;
    }

    private float ResolveMoveSpeedScale(CombatActionSO action, CombatActionPhase phase)
    {
        if (!ShouldApplyAttackSpeedToMovement(action, phase))
            return 1f;

        CombatContext combatContext = _combat != null ? _combat.Context : null;
        CombatEntryController entries = combatContext != null && combatContext.Player != null
            ? combatContext.Player.CombatEntries
            : null;
        if (entries != null)
        {
            CombatSkillSO activeSkill = combatContext != null ? combatContext.ActiveSkill : null;
            CombatEntryQuery query = entries.BuildQuery(_combat, activeSkill, action, phase);
            return Mathf.Max(0.01f, entries.GetResolvedStatValue(ActorStatId.AttackSpeedRate, query));
        }

        PlayerStatController statController = _ctx != null ? _ctx.StatController : null;
        return Mathf.Max(0.01f, statController != null ? statController.GetValue(ActorStatId.AttackSpeedRate) : 1f);
    }

    private static bool ShouldApplyAttackSpeedToMovement(CombatActionSO action, CombatActionPhase phase)
    {
        if (action == null)
            return false;

        if (action.actionType != CombatActionType.Attack &&
            action.actionType != CombatActionType.Skill)
        {
            return false;
        }

        if (phase == null)
            return true;

        CombatPhaseSustainMode sustainMode = phase.GetResolvedSustainMode();
        return sustainMode != CombatPhaseSustainMode.Hold &&
               sustainMode != CombatPhaseSustainMode.Charge;
    }

    private void ApplyKnockback(bool controlsBase)
    {
        var combatCtx = _combat.Context;
        if (combatCtx == null) return;
        var motor = _ctx.Motor;
        if (motor == null) return;

        Vector2 kb = combatCtx.KnockbackVelocity;
        if (combatCtx.KnockbackApplyMode == KnockbackApplyMode.Override)
        {
            motor.Velocity = kb;
        }
        else
        {
            Vector2 baseVel = motor.Velocity;
            if (!controlsBase)
                baseVel -= combatCtx.LastAppliedKnockback;
            else
                combatCtx.LastAppliedKnockback = Vector2.zero;

            motor.Velocity = baseVel + kb;
        }

        combatCtx.LastAppliedKnockback = kb;

        if (kb.sqrMagnitude <= 0f)
        {
            combatCtx.KnockbackApplyMode = KnockbackApplyMode.Additive;
            combatCtx.LastAppliedKnockback = Vector2.zero;
            return;
        }

        float decay = combatCtx.KnockbackDecay;
        if (decay > 0f)
            combatCtx.KnockbackVelocity = Vector2.MoveTowards(kb, Vector2.zero, decay * Time.fixedDeltaTime);
        else
            combatCtx.KnockbackVelocity = Vector2.zero;
    }
}
