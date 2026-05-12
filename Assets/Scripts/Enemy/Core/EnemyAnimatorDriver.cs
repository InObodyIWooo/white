using UnityEngine;

public sealed class EnemyAnimatorDriver : MonoBehaviour
{
    [SerializeField] private Animator animator;

    private EnemyController _controller;
    private bool _hasIsHitstunParam;
    private bool _isFrozen;

    private static readonly int SpeedX = Animator.StringToHash("SpeedX");
    private static readonly int VelY = Animator.StringToHash("VelY");
    private static readonly int HasTarget = Animator.StringToHash("HasTarget");
    private static readonly int IsHitstun = Animator.StringToHash("isHitStun");
    private static readonly int AttackId = Animator.StringToHash("AttackId");
    private static readonly int AttackTrig = Animator.StringToHash("AttackTrig");
    private static readonly int AlertTrig = Animator.StringToHash("AlertTrig");
    private static readonly int HitTrig = Animator.StringToHash("HitTrig");
    private static readonly int DeathTrig = Animator.StringToHash("DeathTrig");

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();

        _hasIsHitstunParam = HasParameter(animator, IsHitstun, AnimatorControllerParameterType.Bool);
    }

    public void Initialize(EnemyController controller)
    {
        _controller = controller;
    }

    public void Tick()
    {
        if (animator == null || _controller == null)
            return;

        Vector2 v = _controller.Motor != null ? _controller.Motor.Velocity : Vector2.zero;
        animator.SetFloat(SpeedX, Mathf.Abs(v.x));
        animator.SetFloat(VelY, v.y);
        animator.SetBool(HasTarget, _controller.Blackboard != null && _controller.Blackboard.HasTarget);
        if (_hasIsHitstunParam)
            animator.SetBool(IsHitstun, _controller.IsCurrentState<EnemyHitstunState>());
    }

    public void SetFrozen(bool frozen)
    {
        _isFrozen = frozen;
        if (animator != null)
            animator.speed = frozen ? 0f : 1f;
    }

    public void TriggerAttack(int attackId)
    {
        if (animator == null) return;
        animator.SetInteger(AttackId, attackId);
        animator.SetTrigger(AttackTrig);
    }

    public void TriggerAlert()
    {
        animator?.SetTrigger(AlertTrig);
    }

    public void TriggerHit()
    {
        animator?.SetTrigger(HitTrig);
    }

    public void TriggerDeath()
    {
        animator?.SetTrigger(DeathTrig);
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
