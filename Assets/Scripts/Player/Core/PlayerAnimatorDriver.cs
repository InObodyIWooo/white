using UnityEngine;

public sealed class PlayerAnimatorDriver : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private PlayerController controller;
    [SerializeField] private Transform rootTransform;

    private PlayerContext _ctx;
    private float _defaultAnimatorSpeed = 1f;
    private float _speedBeforeFreeze = 1f;
    private bool _isFrozen;
    private bool _hasIsHitstunParam;
    private bool _hasGuardSuccessTrig;
    private bool _hasActionSustainParam;
    private bool _hasActionChargeFullParam;
    private bool _hasChestOpenTrig;

    private static readonly int Grounded = Animator.StringToHash("Grounded");
    private static readonly int SpeedX = Animator.StringToHash("SpeedX");
    private static readonly int VelY = Animator.StringToHash("VelY");
    private static readonly int MoveInput = Animator.StringToHash("MoveInput");
    private static readonly int IsHitstun = Animator.StringToHash("isHitStun");
    private static readonly int Crouch = Animator.StringToHash("Crouch");
    private static readonly int Slide = Animator.StringToHash("Slide");
    private static readonly int Roll = Animator.StringToHash("Roll");
    private static readonly int Dash = Animator.StringToHash("Dash");
    private static readonly int RunIntent = Animator.StringToHash("RunIntent");
    private static readonly int IsExtraJump = Animator.StringToHash("IsExtraJump");
    private static readonly int WallSlide = Animator.StringToHash("WallSlide");
    private static readonly int LedgeGrab = Animator.StringToHash("LedgeGrab");
    private static readonly int AttackId = Animator.StringToHash("AttackId");
    private static readonly int SkillId = Animator.StringToHash("SkillId");
    private static readonly int ActionSustain = Animator.StringToHash("ActionSustain");
    private static readonly int ActionChargeFull = Animator.StringToHash("ActionChargeFull");
    private static readonly int RollBackstep = Animator.StringToHash("RollBackstep");
    private static readonly int JumpTrig = Animator.StringToHash("JumpTrig");
    private static readonly int LandTrig = Animator.StringToHash("LandTrig");
    private static readonly int RollTrig = Animator.StringToHash("RollTrig");
    private static readonly int DashTrig = Animator.StringToHash("DashTrig");
    private static readonly int SlideTrig = Animator.StringToHash("SlideTrig");
    private static readonly int CrouchTrig = Animator.StringToHash("CrouchTrig");
    private static readonly int WallSlideTrig = Animator.StringToHash("WallSlideTrig");
    private static readonly int LedgeGrabTrig = Animator.StringToHash("LedgeGrabTrig");
    private static readonly int LedgeClimbTrig = Animator.StringToHash("LedgeClimbTrig");
    private static readonly int AttackTrig = Animator.StringToHash("AttackTrig");
    private static readonly int SkillTrig = Animator.StringToHash("SkillTrig");
    private static readonly int HitTrig = Animator.StringToHash("HitTrig");
    private static readonly int DeathTrig = Animator.StringToHash("DeathTrig");
    private static readonly int GuardSuccessTrig = Animator.StringToHash("GuardSuccessTrig");
    private static readonly int ChestOpenTrig = Animator.StringToHash("ChestOpenTrig");

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (controller == null) controller = GetComponentInParent<PlayerController>();
        if (rootTransform == null && controller != null) rootTransform = controller.transform;
        if (animator != null)
        {
            _defaultAnimatorSpeed = Mathf.Max(0.01f, animator.speed);
            _speedBeforeFreeze = _defaultAnimatorSpeed;
        }
        _hasIsHitstunParam = HasParameter(animator, IsHitstun, AnimatorControllerParameterType.Bool);
        _hasGuardSuccessTrig = HasParameter(animator, GuardSuccessTrig, AnimatorControllerParameterType.Trigger);
        _hasActionSustainParam = HasParameter(animator, ActionSustain, AnimatorControllerParameterType.Bool);
        _hasActionChargeFullParam = HasParameter(animator, ActionChargeFull, AnimatorControllerParameterType.Bool);
        _hasChestOpenTrig = HasParameter(animator, ChestOpenTrig, AnimatorControllerParameterType.Trigger);
    }

    public void Initialize(PlayerContext ctx, PlayerController ctrl)
    {
        _ctx = ctx;
        if (controller == null) controller = ctrl;
    }

    public void Tick()
    {
        if (animator == null || _ctx == null || _ctx.Motor == null || _ctx.Sensors == null)
        {
            Debug.Log("PlayerAnimatorDriver Tick() return");
            return;
        }

        var v = _ctx.Motor.Velocity;
        animator.SetBool(Grounded, _ctx.Sensors.IsGrounded);
        animator.SetFloat(SpeedX, Mathf.Abs(v.x));
        animator.SetFloat(VelY, v.y);
        animator.SetFloat(MoveInput, Mathf.Abs(_ctx.Input.Move.x));
        animator.SetBool(RunIntent, _ctx.Input.RunIntent);
        animator.SetBool(IsExtraJump, _ctx.IsExtraJump);
        
        var current = controller != null ? controller.CurrentState : null;
        if (_hasIsHitstunParam)
            animator.SetBool(IsHitstun, current is HitstunState);
        animator.SetBool(WallSlide, current is WallSlideState);
        animator.SetBool(LedgeGrab, current is LedgeGrabState);
        animator.SetBool(Crouch, current is CrouchState);
        animator.SetBool(Slide, current is SlideState);
        animator.SetBool(Roll, current is RollState || current is BackstepState);
        animator.SetBool(Dash, current is DashState);
    }
    public void TriggerJump() => animator?.SetTrigger(JumpTrig);
    public void TriggerLand() => animator?.SetTrigger(LandTrig);
    public void TriggerRoll() => animator?.SetTrigger(RollTrig);
    public void TriggerDash() => animator?.SetTrigger(DashTrig);
    public void TriggerSlide() => animator?.SetTrigger(SlideTrig);
    public void TriggerCrouch() => animator?.SetTrigger(CrouchTrig);
    public void TriggerWallSlide() => animator?.SetTrigger(WallSlideTrig);
    public void TriggerLedgeGrab() => animator?.SetTrigger(LedgeGrabTrig);
    public void TriggerLedgeClimb() => animator?.SetTrigger(LedgeClimbTrig);
    public void TriggerAttack(int id)
    {
        animator?.SetInteger(AttackId, id);
        animator?.SetTrigger(AttackTrig);
    }

    public void TriggerSkill(int id)
    {
        animator?.SetInteger(SkillId, id);
        animator?.SetTrigger(SkillTrig);
    }

    public void TriggerHit() => animator?.SetTrigger(HitTrig);
    public void TriggerDeath() => animator?.SetTrigger(DeathTrig);
    public void TriggerChestOpen()
    {
        if (animator == null || !_hasChestOpenTrig)
            return;

        animator.SetTrigger(ChestOpenTrig);
    }

    public void TriggerGuardSuccess()
    {
        if (animator == null || !_hasGuardSuccessTrig)
            return;
        animator.SetTrigger(GuardSuccessTrig);
    }

    public void SetRollBackstep(bool isBackstep)
    {
        if (animator == null) return;
        animator.SetBool(RollBackstep, isBackstep);
    }

    public void SetActionSustain(bool sustain)
    {
        if (animator == null) return;
        if (_hasActionSustainParam)
            animator.SetBool(ActionSustain, sustain);
    }

    public void SetActionChargeFull(bool full)
    {
        if (animator == null) return;
        if (_hasActionChargeFullParam)
            animator.SetBool(ActionChargeFull, full);
    }

    public void SetActionPlaybackSpeed(float speed)
    {
        if (animator == null)
            return;

        float resolvedSpeed = Mathf.Max(0.01f, speed);
        if (_isFrozen)
        {
            _speedBeforeFreeze = resolvedSpeed;
            return;
        }

        animator.speed = resolvedSpeed;
    }

    public void ResetActionPlaybackSpeed()
    {
        if (animator == null)
            return;

        if (_isFrozen)
        {
            _speedBeforeFreeze = Mathf.Max(0.01f, _defaultAnimatorSpeed);
            return;
        }

        animator.speed = Mathf.Max(0.01f, _defaultAnimatorSpeed);
    }

    public void SetFrozen(bool frozen)
    {
        if (animator == null)
            return;

        if (frozen)
        {
            if (!_isFrozen)
                _speedBeforeFreeze = Mathf.Max(0.01f, animator.speed);

            _isFrozen = true;
            animator.speed = 0f;
            return;
        }

        if (!_isFrozen)
            return;

        _isFrozen = false;
        animator.speed = Mathf.Max(0.01f, _speedBeforeFreeze);
    }

    public void OnLedgeClimbFinishEvent()
    {
        if (_ctx == null || rootTransform == null) return;
        Vector2 offset = _ctx.Config.ledgeClimbOffset;
        float x = offset.x * (_ctx.Facing >= 0 ? 1f : -1f);
        rootTransform.position += new Vector3(x, offset.y, 0f);
        _ctx.LedgeClimbFinished = true;
    }

    private static bool HasParameter(Animator target, int nameHash, AnimatorControllerParameterType type)
    {
        if (target == null)
            return false;

        AnimatorControllerParameter[] parameters = target.parameters;
        for (int i = 0; i < parameters.Length; i++)
        {
            AnimatorControllerParameter p = parameters[i];
            if (p.type == type && p.nameHash == nameHash)
                return true;
        }

        return false;
    }

}
