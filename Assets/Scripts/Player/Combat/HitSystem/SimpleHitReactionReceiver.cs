using UnityEngine;

public sealed class SimpleHitReactionReceiver : MonoBehaviour, IHitReactionReceiver, IHitStaggerResistanceProvider, ICombatFacingProvider
{
    [SerializeField] private Rigidbody2D body;
    [SerializeField] private Animator animator;
    [SerializeField] private string hitTriggerName = "HitTrig";
    [SerializeField, Min(0f)] private float baseStaggerResistance;
    [SerializeField] private bool lockMovementDuringHitstun;
    [SerializeField] private bool clearVelocityOnHit = true;

    private int _hitTriggerHash;
    private float _hitstunTimer;
    private bool _lockMovementForCurrentHitstun;

    public float CurrentStaggerResistance => Mathf.Max(0f, baseStaggerResistance);
    public int FacingSign => transform.lossyScale.x < 0f ? -1 : 1;
    public bool IsInHitstun => _hitstunTimer > 0f;

    private void Awake()
    {
        if (body == null)
            body = GetComponentInParent<Rigidbody2D>();
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        _hitTriggerHash = string.IsNullOrWhiteSpace(hitTriggerName) ? 0 : Animator.StringToHash(hitTriggerName);
    }

    private void Update()
    {
        if (_hitstunTimer <= 0f) return;
        _hitstunTimer = Mathf.Max(0f, _hitstunTimer - Time.deltaTime);
        if (_hitstunTimer <= 0f)
            _lockMovementForCurrentHitstun = false;
    }

    private void FixedUpdate()
    {
        if (!lockMovementDuringHitstun || !_lockMovementForCurrentHitstun || _hitstunTimer <= 0f || body == null) return;
        body.velocity = Vector2.zero;
    }

    public void RequestHitReaction(HitReactionRequest request)
    {
        _hitstunTimer = Mathf.Max(_hitstunTimer, request.HitstunDuration);
        _lockMovementForCurrentHitstun |= KnockbackLevelUtility.LocksMovement(request.Result.KnockbackLevel);

        if (clearVelocityOnHit && _lockMovementForCurrentHitstun && body != null)
            body.velocity = Vector2.zero;

        if (animator != null && _hitTriggerHash != 0)
            animator.SetTrigger(_hitTriggerHash);
    }
}
