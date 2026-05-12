using UnityEngine;

public sealed class EnemyController : MonoBehaviour, IHitReactionReceiver, IHitStaggerResistanceProvider, IHitstunReceiver, ICombatFacingProvider, IElementalStatusTarget
{
    [Header("Config")]
    [SerializeField] private EnemyBrainSO brain;
    [SerializeField] private EnemyAttackSetSO attackSet;

    [Header("References")]
    [SerializeField] private EnemyPerception perception;
    [SerializeField] private EnemyMotor motor;
    [SerializeField] private EnemyAnimatorDriver animatorDriver;
    [SerializeField] private EnemyAttackExecutor attackExecutor;
    [SerializeField] private DamageReceiver damageReceiver;
    [SerializeField] private HitEffectController hitEffectController;
    [SerializeField] private bool useBuiltInHitReactionFallback = true;

    [Header("Target")]
    [SerializeField] private Transform explicitTarget;
    [SerializeField] private bool autoFindTargetByTag = true;
    [SerializeField] private string targetTag = "Player";

    private readonly StateMachine _sm = new StateMachine();
    private readonly EnemyBlackboard _blackboard = new EnemyBlackboard();

    private EnemyAttackSelector _attackSelector;
    private EnemyAttackSO _pendingAttack;
    private EnemyAttackSO _currentAttack;
    private float _targetSearchTimer;
    private bool _hadTargetLastFrame;
    private float _thinkTimer;
    private float _searchTimer;
    private float _patrolPauseTimer;
    private bool _hasPatrolTarget;
    private float _patrolTargetX;
    private Vector2 _patrolAnchor;
    private float _elementalMoveSpeedMultiplier = 1f;
    private bool _elementalFrozen;

    private EnemyIdleState _idleState;
    private EnemyPatrolState _patrolState;
    private EnemyThinkState _thinkState;
    private EnemySearchState _searchState;
    private EnemyChaseState _chaseState;
    private EnemyCombatState _combatState;
    private EnemyAttackState _attackState;
    private EnemyHitstunState _hitstunState;
    private EnemyDeadState _deadState;

    public EnemyBrainSO Brain => brain;
    public EnemyBlackboard Blackboard => _blackboard;
    public EnemyMotor Motor => motor;
    public EnemyAnimatorDriver AnimDriver => animatorDriver;
    public EnemyAttackExecutor AttackExecutor => attackExecutor;
    public EnemyAttackSO CurrentAttack => _currentAttack;
    public bool HasPendingAttack => _pendingAttack != null;
    public int FacingSign => motor != null ? motor.FacingSign : 1;
    public bool IsDead => _blackboard.IsDead;
    public bool HitstunLocksMovement => _blackboard.HitstunLocksMovement;
    public bool IsPatrolPauseActive => _patrolPauseTimer > 0f;
    public bool IsThinkFinished => _thinkTimer <= 0f;
    public bool IsSearchFinished => _searchTimer <= 0f;
    public bool SupportsPatrol => brain != null && brain.enablePatrol && brain.patrolRadius > 0f;
    public bool IsElementalFrozen => _elementalFrozen;

    public float CurrentStaggerResistance
    {
        get
        {
            float baseValue = brain != null ? Mathf.Max(0f, brain.baseStaggerResistance) : 0f;
            float attackValue = _currentAttack != null ? Mathf.Max(0f, _currentAttack.staggerResistanceBonus) : 0f;
            return baseValue + attackValue;
        }
    }

    private void Awake()
    {
        if (perception == null)
            perception = GetComponentInChildren<EnemyPerception>(true);
        if (motor == null)
            motor = GetComponentInChildren<EnemyMotor>(true);
        if (animatorDriver == null)
            animatorDriver = GetComponentInChildren<EnemyAnimatorDriver>(true);
        if (attackExecutor == null)
            attackExecutor = GetComponentInChildren<EnemyAttackExecutor>(true);
        if (damageReceiver == null)
            damageReceiver = GetComponentInChildren<DamageReceiver>(true);
        if (hitEffectController == null)
            hitEffectController = GetComponentInChildren<HitEffectController>(true);
        if (GetComponentInChildren<EnemyHealthUiBinder>(true) == null)
            gameObject.AddComponent<EnemyHealthUiBinder>();

        _attackSelector = new EnemyAttackSelector(attackSet);
        animatorDriver?.Initialize(this);
        _patrolAnchor = transform.position;

        _idleState = new EnemyIdleState(_sm, this);
        _patrolState = new EnemyPatrolState(_sm, this);
        _thinkState = new EnemyThinkState(_sm, this);
        _searchState = new EnemySearchState(_sm, this);
        _chaseState = new EnemyChaseState(_sm, this);
        _combatState = new EnemyCombatState(_sm, this);
        _attackState = new EnemyAttackState(_sm, this);
        _hitstunState = new EnemyHitstunState(_sm, this);
        _deadState = new EnemyDeadState(_sm, this);

        _sm.Register(_idleState);
        _sm.Register(_patrolState);
        _sm.Register(_thinkState);
        _sm.Register(_searchState);
        _sm.Register(_chaseState);
        _sm.Register(_combatState);
        _sm.Register(_attackState);
        _sm.Register(_hitstunState);
        _sm.Register(_deadState);
    }

    private void OnEnable()
    {
        if (hitEffectController != null)
            hitEffectController.Died += OnDied;
        if (damageReceiver != null)
            damageReceiver.HitResolved += OnHitResolvedFallback;

        ResetRuntimeState();
        _sm.ChangeState(SupportsPatrol ? (IState)_patrolState : _idleState);
    }

    private void OnDisable()
    {
        if (hitEffectController != null)
            hitEffectController.Died -= OnDied;
        if (damageReceiver != null)
            damageReceiver.HitResolved -= OnHitResolvedFallback;
    }

    private void Update()
    {
        if (_elementalFrozen)
            return;

        UpdateForcedTarget();
        perception?.Tick(_blackboard);
        ResolveLostTargetIntoSearch();
        TickAlertTrigger();
        _attackSelector?.Tick(Time.deltaTime);
        TickRuntimeTimers();
        _sm.Tick();
        animatorDriver?.Tick();
    }

    private void FixedUpdate()
    {
        if (_elementalFrozen)
        {
            motor?.SetHorizontal(0f);
            return;
        }

        _sm.FixedTick();
    }

    public bool TrySelectAttack(out EnemyAttackSO attack)
    {
        attack = null;
        if (_blackboard.IsDead || _attackSelector == null)
            return false;

        return _attackSelector.TrySelect(_blackboard, out attack);
    }

    public void MarkAttackUsed(EnemyAttackSO attack)
    {
        _attackSelector?.MarkUsed(attack);
    }

    public void SetPendingAttack(EnemyAttackSO attack)
    {
        _pendingAttack = attack;
    }

    public void ClearPendingAttack()
    {
        _pendingAttack = null;
    }

    public bool CanExecutePendingAttack()
    {
        if (_pendingAttack == null || !_blackboard.HasTarget)
            return false;
        return _pendingAttack.CanUse(_blackboard.DistanceToTarget, _blackboard.HasLineOfSight);
    }

    public bool TryConsumePendingAttack(out EnemyAttackSO attack)
    {
        attack = _pendingAttack;
        _pendingAttack = null;
        return attack != null;
    }

    public void SetCurrentAttack(EnemyAttackSO attack)
    {
        _currentAttack = attack;
    }

    public void ExecuteAttack(EnemyAttackSO attack)
    {
        if (attack == null || attackExecutor == null)
            return;

        attackExecutor.Execute(attack, this, _blackboard);
    }

    public void NotifyAttackExecuteFromAnimation()
    {
        if (_sm.Current is EnemyAttackState attackState)
            attackState.OnAnimationExecuteEvent();
    }

    public void NotifyAttackFinishFromAnimation()
    {
        if (_sm.Current is EnemyAttackState attackState)
            attackState.OnAnimationFinishEvent();
    }

    public void NotifyAttackHitboxOpenFromAnimation()
    {
        if (_sm.Current is EnemyAttackState attackState)
            attackState.OnAnimationOpenHitboxEvent();
    }

    public void NotifyAttackHitboxCloseFromAnimation()
    {
        if (_sm.Current is EnemyAttackState attackState)
            attackState.OnAnimationCloseHitboxEvent();
    }

    public void NotifyAttackHitboxResetFromAnimation()
    {
        attackExecutor?.ResetMeleeHitCache();
    }

    public void NotifyFacingLockFromAnimation(bool locked)
    {
        SetFacingLocked(locked);
    }

    public void ReturnToDecisionState()
    {
        if (_blackboard.IsDead)
        {
            _sm.ChangeState(_deadState);
            return;
        }

        if (_blackboard.HasTarget)
        {
            if (ShouldEnterCombat())
                _sm.ChangeState(_combatState);
            else
                _sm.ChangeState(_chaseState);
        }
        else if (SupportsPatrol)
            _sm.ChangeState(_patrolState);
        else
            _sm.ChangeState(_idleState);
    }

    public void ApplyChaseMovement()
    {
        if (motor == null)
            return;

        if (!_blackboard.HasTarget)
        {
            StopHorizontal();
            return;
        }

        float dx = _blackboard.Target.position.x - transform.position.x;
        motor.Face(dx);

        if (ShouldEnterCombat())
        {
            StopHorizontal();
            return;
        }

        float speed = ApplyElementalMoveSpeed(brain != null ? brain.chaseSpeed : 2f);
        float accel = brain != null ? brain.chaseAcceleration : 20f;
        float decel = brain != null ? brain.chaseDeceleration : 25f;
        float stopDistance = brain != null ? Mathf.Max(0f, brain.chaseStopDistance) : 0.8f;
        float distance = Mathf.Abs(dx);
        if (distance <= stopDistance)
        {
            StopHorizontal();
            return;
        }

        motor.MoveTowardsX(Mathf.Sign(dx) * speed, accel, decel);
    }

    public void StopHorizontal()
    {
        if (motor == null)
            return;

        float decel = brain != null ? brain.chaseDeceleration : 25f;
        motor.StopHorizontal(decel);
    }

    public void StopHorizontalForHitstun()
    {
        if (motor == null)
            return;

        float decel = brain != null ? brain.hitstunDeceleration : 40f;
        motor.StopHorizontal(decel);
    }

    public void FaceTarget()
    {
        if (motor == null || !_blackboard.HasTarget)
            return;

        float dx = _blackboard.Target.position.x - transform.position.x;
        motor.Face(dx);
    }

    public void SetFacingLocked(bool locked)
    {
        motor?.SetFacingLocked(locked);
    }

    public void ApplyCombatMovement()
    {
        if (motor == null)
            return;
        if (!_blackboard.HasTarget)
        {
            StopHorizontal();
            return;
        }

        float dx = _blackboard.Target.position.x - transform.position.x;
        float distance = Mathf.Abs(dx);
        motor.Face(dx);

        if (_attackSelector == null)
        {
            StopHorizontal();
            return;
        }

        float minRange;
        float maxRange;
        bool hasUsableRange = _attackSelector.TryGetNearestUsableRange(_blackboard, out minRange, out maxRange);
        if (!hasUsableRange)
        {
            if (!_attackSelector.TryGetNearestConfiguredRange(distance, _blackboard.HasLineOfSight, out minRange, out maxRange))
            {
                StopHorizontal();
                return;
            }
        }

        float speed = ApplyElementalMoveSpeed(brain != null ? brain.chaseSpeed : 2f);
        float accel = brain != null ? brain.chaseAcceleration : 20f;
        float decel = brain != null ? brain.chaseDeceleration : 25f;
        float desiredMin = Mathf.Max(0f, minRange);
        float desiredMax = Mathf.Max(desiredMin, maxRange);
        float signToTarget = Mathf.Abs(dx) > 0.0001f ? Mathf.Sign(dx) : (FacingSign >= 0 ? 1f : -1f);

        if (distance < desiredMin)
        {
            motor.MoveTowardsX(-signToTarget * speed, accel, decel);
            return;
        }

        if (distance > desiredMax)
        {
            motor.MoveTowardsX(signToTarget * speed, accel, decel);
            return;
        }

        StopHorizontal();
    }

    public float GetCombatDecisionInterval()
    {
        return brain != null ? Mathf.Max(0f, brain.combatDecisionInterval) : 0.1f;
    }

    public bool ShouldEnterCombat()
    {
        if (!_blackboard.HasTarget)
            return false;
        if (!_blackboard.HasLineOfSight)
            return false;

        GetCombatRanges(out float enterRange, out _);
        return _blackboard.DistanceToTarget <= enterRange;
    }

    public bool ShouldStayInCombat()
    {
        if (!_blackboard.HasTarget)
            return false;
        if (!_blackboard.HasLineOfSight)
            return false;

        GetCombatRanges(out _, out float exitRange);
        return _blackboard.DistanceToTarget <= exitRange;
    }

    public void EnterThinkState()
    {
        if (_blackboard.IsDead)
            return;

        _sm.ChangeState(_thinkState);
    }

    public void StartThinkTimer()
    {
        float min = brain != null ? Mathf.Max(0f, brain.thinkTimeMin) : 0f;
        float max = brain != null ? Mathf.Max(min, brain.thinkTimeMax) : min;
        _thinkTimer = max <= min
            ? min
            : RandomManager.RangeFloat(min, max, RandomStream.Default);
    }

    public void TickThinkTimer()
    {
        if (_thinkTimer <= 0f)
            return;

        _thinkTimer = Mathf.Max(0f, _thinkTimer - Time.deltaTime);
    }

    public void EnterSearchState()
    {
        if (_blackboard.IsDead)
            return;
        _sm.ChangeState(_searchState);
    }

    public void StartSearchTimer()
    {
        float configured = brain != null ? Mathf.Max(0f, brain.searchDuration) : 0f;
        _searchTimer = configured;
    }

    public void TickSearchTimer()
    {
        if (_searchTimer <= 0f)
            return;
        _searchTimer = Mathf.Max(0f, _searchTimer - Time.deltaTime);
    }

    public void ApplySearchMovement()
    {
        if (motor == null)
            return;

        if (_blackboard.HasTarget)
        {
            StopHorizontal();
            return;
        }

        float dx = _blackboard.LastKnownTargetPosition.x - transform.position.x;
        float arrive = brain != null ? Mathf.Max(0f, brain.searchArriveDistance) : 0.2f;
        if (Mathf.Abs(dx) <= arrive)
        {
            float decel = brain != null ? Mathf.Max(0f, brain.searchDeceleration) : 28f;
            motor.StopHorizontal(decel);
            return;
        }

        motor.Face(dx);
        float speed = ApplyElementalMoveSpeed(brain != null ? Mathf.Max(0f, brain.searchSpeed) : 1.8f);
        float accel = brain != null ? Mathf.Max(0f, brain.searchAcceleration) : 22f;
        float decelFallback = brain != null ? Mathf.Max(0f, brain.searchDeceleration) : 28f;
        motor.MoveTowardsX(Mathf.Sign(dx) * speed, accel, decelFallback);
    }

    public void EnsurePatrolTarget()
    {
        if (!SupportsPatrol)
            return;
        if (_hasPatrolTarget)
            return;
        SelectNextPatrolTarget();
    }

    public void SelectNextPatrolTarget()
    {
        if (!SupportsPatrol)
            return;

        float radius = Mathf.Max(0f, brain.patrolRadius);
        float min = _patrolAnchor.x - radius;
        float max = _patrolAnchor.x + radius;
        _patrolTargetX = RandomManager.RangeFloat(min, max, RandomStream.Default);
        _hasPatrolTarget = true;

        float pauseMin = Mathf.Max(0f, brain.patrolPauseMin);
        float pauseMax = Mathf.Max(pauseMin, brain.patrolPauseMax);
        _patrolPauseTimer = pauseMax <= pauseMin
            ? pauseMin
            : RandomManager.RangeFloat(pauseMin, pauseMax, RandomStream.Default);
    }

    public bool HasReachedPatrolTarget()
    {
        if (!_hasPatrolTarget)
            return true;

        float arriveDistance = brain != null ? Mathf.Max(0f, brain.patrolArriveDistance) : 0.2f;
        return Mathf.Abs(transform.position.x - _patrolTargetX) <= arriveDistance;
    }

    public void ApplyPatrolMovement()
    {
        if (motor == null || !SupportsPatrol)
        {
            StopHorizontal();
            return;
        }

        if (_blackboard.HasTarget || IsPatrolPauseActive)
        {
            float decel = Mathf.Max(0f, brain.patrolDeceleration);
            motor.StopHorizontal(decel);
            return;
        }

        EnsurePatrolTarget();
        float dx = _patrolTargetX - transform.position.x;
        if (Mathf.Abs(dx) <= Mathf.Max(0f, brain.patrolArriveDistance))
        {
            motor.StopHorizontal(Mathf.Max(0f, brain.patrolDeceleration));
            return;
        }

        motor.Face(dx);
        float speed = ApplyElementalMoveSpeed(Mathf.Max(0f, brain.patrolSpeed)) * Mathf.Sign(dx);
        motor.MoveTowardsX(speed, Mathf.Max(0f, brain.patrolAcceleration), Mathf.Max(0f, brain.patrolDeceleration));
    }

    public float ApplyElementalMoveSpeed(float baseSpeed)
    {
        if (_elementalFrozen)
            return 0f;

        return baseSpeed * Mathf.Clamp01(_elementalMoveSpeedMultiplier);
    }

    public void SetElementalMoveSpeedMultiplier(float multiplier)
    {
        _elementalMoveSpeedMultiplier = Mathf.Clamp01(multiplier);
    }

    public void BeginElementalFreeze()
    {
        if (_blackboard.IsDead)
            return;

        _elementalFrozen = true;
        _elementalMoveSpeedMultiplier = 0f;
        animatorDriver?.SetFrozen(true);
    }

    public void EndElementalFreeze()
    {
        if (!_elementalFrozen)
            return;

        _elementalFrozen = false;
        animatorDriver?.SetFrozen(false);
    }

    public void RequestHitReaction(HitReactionRequest request)
    {
        if (_blackboard.IsDead)
            return;

        RequestHitstun(request.HitstunDuration, KnockbackLevelUtility.LocksMovement(request.Result.KnockbackLevel));
    }

    public void PlayHitstunFx()
    {
        hitEffectController?.PlayHitstunFx();
    }

    public void RequestHitstun(float duration)
    {
        RequestHitstun(duration, lockMovement: true);
    }

    private void RequestHitstun(float duration, bool lockMovement)
    {
        if (_blackboard.IsDead)
            return;
        if (duration <= 0f)
            return;

        bool alreadyInHitstun = _sm.Current is EnemyHitstunState;
        _blackboard.HitstunTimer = Mathf.Max(_blackboard.HitstunTimer, duration);
        _blackboard.HitstunLocksMovement = alreadyInHitstun
            ? (_blackboard.HitstunLocksMovement || lockMovement)
            : lockMovement;

        if (alreadyInHitstun)
        {
            animatorDriver?.TriggerHit();
            return;
        }

        _sm.ChangeState(_hitstunState);
    }

    public void TickHitstunTimer()
    {
        if (_blackboard.HitstunTimer <= 0f)
            return;

        _blackboard.HitstunTimer = Mathf.Max(0f, _blackboard.HitstunTimer - Time.deltaTime);
        if (_blackboard.HitstunTimer <= 0f)
            _blackboard.HitstunLocksMovement = false;
    }

    public void ClearHitstunMovementLock()
    {
        _blackboard.HitstunLocksMovement = false;
    }

    public bool IsCurrentState<TState>() where TState : class, IState
    {
        return _sm.Current is TState;
    }

    public void SetDead()
    {
        OnDied();
    }

    public void Revive(Vector2 worldPosition)
    {
        transform.position = worldPosition;
        _patrolAnchor = worldPosition;

        if (motor != null)
            motor.Velocity = Vector2.zero;

        if (damageReceiver != null)
            damageReceiver.Invincible = false;
        hitEffectController?.ResetHealth();
        EnemyHealthUiBinder healthUiBinder = GetComponentInChildren<EnemyHealthUiBinder>(true);
        if (healthUiBinder != null)
            EnemyHealthBarManager.RequestRegister(healthUiBinder);

        ResetRuntimeState();
        _sm.ChangeState(SupportsPatrol ? (IState)_patrolState : _idleState);
    }

    private void OnDied()
    {
        if (_blackboard.IsDead)
            return;

        EndElementalFreeze();
        _elementalMoveSpeedMultiplier = 1f;
        _blackboard.IsDead = true;
        _blackboard.HitstunTimer = 0f;
        _blackboard.HitstunLocksMovement = false;
        _pendingAttack = null;
        _currentAttack = null;
        _hadTargetLastFrame = false;
        _thinkTimer = 0f;
        _searchTimer = 0f;
        _patrolPauseTimer = 0f;
        _hasPatrolTarget = false;

        if (damageReceiver != null)
            damageReceiver.Invincible = true;

        _sm.ChangeState(_deadState);

        if (hitEffectController != null && hitEffectController.DestroyOnDeath)
            Destroy(gameObject, hitEffectController.DestroyDelay);
    }

    private void ResetRuntimeState()
    {
        EndElementalFreeze();
        _elementalMoveSpeedMultiplier = 1f;
        _blackboard.IsDead = false;
        _blackboard.HitstunTimer = 0f;
        _blackboard.HitstunLocksMovement = false;
        _blackboard.TimeSinceLastSeen = 0f;
        _blackboard.ClearTarget();
        _pendingAttack = null;
        _currentAttack = null;
        _targetSearchTimer = 0f;
        _hadTargetLastFrame = false;
        _thinkTimer = 0f;
        _searchTimer = 0f;
        _patrolPauseTimer = 0f;
        _hasPatrolTarget = false;
        _patrolTargetX = transform.position.x;
        _patrolAnchor = transform.position;

        if (damageReceiver != null)
            damageReceiver.Invincible = false;

        _attackSelector?.ResetCooldowns();
    }

    private void TickRuntimeTimers()
    {
        if (_patrolPauseTimer > 0f)
            _patrolPauseTimer = Mathf.Max(0f, _patrolPauseTimer - Time.deltaTime);
    }

    private void GetCombatRanges(out float enterRange, out float exitRange)
    {
        float configuredEnter = brain != null ? Mathf.Max(0f, brain.combatEnterRange) : 0f;
        float configuredExit = brain != null ? Mathf.Max(0f, brain.combatExitRange) : 0f;
        float buffer = brain != null ? Mathf.Max(0f, brain.attackRangeBuffer) : 0.08f;

        if ((configuredEnter <= 0f || configuredExit <= 0f) &&
            _attackSelector != null &&
            _attackSelector.TryGetConfiguredRangeEnvelope(out _, out float maxRange))
        {
            if (configuredEnter <= 0f)
                configuredEnter = Mathf.Max(0.1f, maxRange + buffer);
            if (configuredExit <= 0f)
                configuredExit = configuredEnter + Mathf.Max(0.2f, buffer + 0.2f);
        }

        if (configuredEnter <= 0f)
            configuredEnter = 1.8f;
        if (configuredExit <= 0f)
            configuredExit = 2.4f;

        if (configuredExit < configuredEnter)
            configuredExit = configuredEnter;

        enterRange = configuredEnter;
        exitRange = configuredExit;
    }

    private void ResolveLostTargetIntoSearch()
    {
        if (_blackboard.IsDead || !_blackboard.HasTarget)
            return;
        if (_sm.Current is EnemyAttackState || _sm.Current is EnemyHitstunState)
            return;
        if (_blackboard.HasLineOfSight)
            return;

        float grace = brain != null ? Mathf.Max(0f, brain.loseSightGraceTime) : 0.2f;
        if (_blackboard.TimeSinceLastSeen < grace)
            return;

        if (_blackboard.Target != null)
            _blackboard.LastKnownTargetPosition = _blackboard.Target.position;

        _blackboard.ClearTarget();
        ClearPendingAttack();
        EnterSearchState();
    }

    private void OnHitResolvedFallback(HitResult result)
    {
        if (!useBuiltInHitReactionFallback)
            return;
        if (_blackboard.IsDead)
            return;
        if (result.Hitstun <= 0f)
            return;
        if (result.Impact <= CurrentStaggerResistance)
            return;

        RequestHitstun(result.Hitstun, KnockbackLevelUtility.LocksMovement(result.KnockbackLevel));
    }

    private void UpdateForcedTarget()
    {
        if (perception == null)
            return;

        if (explicitTarget != null)
        {
            perception.ForcedTarget = explicitTarget;
            return;
        }

        if (!autoFindTargetByTag || string.IsNullOrWhiteSpace(targetTag))
        {
            perception.ForcedTarget = null;
            return;
        }

        _targetSearchTimer -= Time.deltaTime;
        if (_targetSearchTimer > 0f)
            return;

        float searchInterval = brain != null ? Mathf.Max(0.05f, brain.targetSearchInterval) : 0.4f;
        _targetSearchTimer = searchInterval;

        GameObject target = GameObject.FindGameObjectWithTag(targetTag);
        perception.ForcedTarget = target != null ? target.transform : null;
    }

    private void TickAlertTrigger()
    {
        bool hasTarget = _blackboard.HasTarget;
        if (!_hadTargetLastFrame && hasTarget && !_blackboard.IsDead)
        {
            animatorDriver?.TriggerAlert();
            if (_sm.Current is EnemyIdleState || _sm.Current is EnemyPatrolState || _sm.Current is EnemyChaseState)
                EnterThinkState();
        }

        _hadTargetLastFrame = hasTarget;
    }
}
