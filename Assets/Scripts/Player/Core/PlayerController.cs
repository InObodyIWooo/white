using UnityEngine;
using System;

public sealed class PlayerController : MonoBehaviour, IElementalStatusTarget
{
    [SerializeField] private PlayerConfigSO config;
    [SerializeField] private PlayerMutableStatConfigSO statConfig;
    [SerializeField] private PlayerStatController statController;
    [SerializeField] private PlayerEquipmentController equipmentController;
    [SerializeField] private PlayerMotor motor;
    [SerializeField] private PlayerSensors sensors;
    [SerializeField] private MonoBehaviour inputSourceBehaviour; 
    [SerializeField] private PlayerFacing facing;
    [SerializeField] private PlayerAnimatorDriver animatorDriver;
    [SerializeField] private PlayerColliderController colliderController;
    [SerializeField] private PlayerInteractor interactor;
    [SerializeField] private CombatController combat;
    [SerializeField] private CombatEntryController combatEntryController;
    [SerializeField] private CombatResourceBank combatResourceBank;
    [SerializeField] private HitEffectController hitEffectController;
    [SerializeField] private FxAfterimageEmitter afterimageEmitter;
    [SerializeField] private LocomotionFxEmitter locomotionFxEmitter;
    [SerializeField] private LocomotionAudioEmitter locomotionAudioEmitter;
    
    private IPlayerInputSource _input;
    private PlayerContext _ctx;
    private readonly StateMachine _sm = new StateMachine();
    private float _elementalMoveSpeedMultiplier = 1f;
    private float _frozenRestoreGravityScale = 1f;
    private bool _elementalFrozen;
    private bool _hasFrozenRestoreGravityScale;

    // States
    private GroundState _ground;
    private AirState _air;
    private RollState _roll;
    private BackstepState _backstep;
    private DashState _dash;
    private CrouchState _crouch;
    private SlideState _slide;
    private WallSlideState _wallSlide;
    private LedgeGrabState _ledgeGrab;
    private DeadState _dead;
    public static event Action<PlayerController> Spawned;
    public static event Action<PlayerController> Despawned;

    private void Awake()
    {
        _input = (IPlayerInputSource)inputSourceBehaviour;
        if (colliderController == null)
            colliderController = GetComponentInChildren<PlayerColliderController>(true);
        if (combatEntryController == null)
            combatEntryController = GetComponentInChildren<CombatEntryController>(true);
        if (combatEntryController == null)
            combatEntryController = gameObject.AddComponent<CombatEntryController>();
        if (combatResourceBank == null)
            combatResourceBank = GetComponentInChildren<CombatResourceBank>(true);
        if (combatResourceBank == null)
            combatResourceBank = gameObject.AddComponent<CombatResourceBank>();
        if (hitEffectController == null)
            hitEffectController = GetComponentInChildren<HitEffectController>(true);
        if (afterimageEmitter == null)
            afterimageEmitter = GetComponentInChildren<FxAfterimageEmitter>(true);
        if (locomotionFxEmitter == null)
            locomotionFxEmitter = GetComponentInChildren<LocomotionFxEmitter>(true);
        if (locomotionAudioEmitter == null)
            locomotionAudioEmitter = GetComponentInChildren<LocomotionAudioEmitter>(true);
        if (interactor == null)
            interactor = GetComponentInChildren<PlayerInteractor>(true);
        if (interactor == null)
            interactor = gameObject.AddComponent<PlayerInteractor>();

        _ctx = new PlayerContext(_input, motor, sensors, facing, animatorDriver, colliderController, config, statConfig);
        _ctx.StatController = statController;
        _ctx.Combat = combat;
        _ctx.CombatEntries = combatEntryController;
        _ctx.Resources = combatResourceBank;
        _ctx.HitEffects = hitEffectController;
        _ctx.AfterimageEmitter = afterimageEmitter;
        _ctx.LocomotionFx = locomotionFxEmitter;
        _ctx.LocomotionAudio = locomotionAudioEmitter;
        _ctx.Interactor = interactor;

        statController?.Initialize(this);

        animatorDriver.Initialize(_ctx, this);
        combat.Initialize(_ctx, _sm, this);
        combatEntryController?.Initialize(this, statController, combat);
        equipmentController?.Initialize(this, statController, combatEntryController);
        combatResourceBank?.Initialize(this, statController, combat, hitEffectController, combatEntryController);
        _ground = new GroundState(_sm, _ctx);
        _air = new AirState(_sm, _ctx);
        _roll = new RollState(_sm, _ctx);
        _backstep = new BackstepState(_sm, _ctx);
        _dash = new DashState(_sm, _ctx);
        _crouch = new CrouchState(_sm, _ctx);
        _slide = new SlideState(_sm, _ctx);
        _wallSlide = new WallSlideState(_sm, _ctx);
        _ledgeGrab = new LedgeGrabState(_sm, _ctx);
        _dead = new DeadState(_sm, _ctx, combat);

        _sm.Register(_ground);
        _sm.Register(_air);
        _sm.Register(_roll);
        _sm.Register(_backstep);
        _sm.Register(_dash);
        _sm.Register(_crouch);
        _sm.Register(_slide);
        _sm.Register(_wallSlide);
        _sm.Register(_ledgeGrab);
        _sm.Register(_dead);
    }

    private void OnEnable()
    {
        if (hitEffectController != null)
            hitEffectController.Died += OnPlayerDied;

        _ctx.ExtraJumpsRemaining = Mathf.Max(0, _ctx.Stats.MaxJumpCount - 1);
        _sm.ChangeState(_ground);
        Spawned?.Invoke(this);
    }

    private void OnDisable()
    {
        if (hitEffectController != null)
            hitEffectController.Died -= OnPlayerDied;
        EndElementalFreeze();
        SetElementalMoveSpeedMultiplier(1f);
        Despawned?.Invoke(this);
    }

    private void Update()
    {
        if (_elementalFrozen)
            return;

        _ctx.GroundedLockTimer = Mathf.Max(0, _ctx.GroundedLockTimer - Time.deltaTime);
        sensors.GroundLockTimer = _ctx.GroundedLockTimer;
        sensors.Tick();

        // Timer Update
        _ctx.CoyoteTimer = sensors.IsGrounded ? config.coyoteTime : Mathf.Max(0, _ctx.CoyoteTimer - Time.deltaTime);
        _ctx.JumpBufferTimer = Mathf.Max(0, _ctx.JumpBufferTimer - Time.deltaTime);
        _ctx.Cooldowns.Tick(Time.deltaTime);
        _ctx.WallCoyoteTimer = Mathf.Max(0, _ctx.WallCoyoteTimer - Time.deltaTime);
        _ctx.WallDetachTimer = Mathf.Max(0, _ctx.WallDetachTimer - Time.deltaTime);
        _ctx.WallStickTimer = Mathf.Max(0, _ctx.WallStickTimer - Time.deltaTime);

        // Jump buffer
        if (_input.JumpPressed) _ctx.JumpBufferTimer = config.jumpBufferTime;

        // Facing
        if (!facing.LockFacing && Mathf.Abs(_input.Move.x) > 0.2f)
        {
            facing.SetFacing(_input.DesiredFacing);
            _ctx.Facing = facing.Facing;
        }


        combat.Tick();
        _sm.Tick();

        TryRecoverStandCollider();
        
        animatorDriver.Tick();
    }

    private void FixedUpdate()
    {
        if (_elementalFrozen)
        {
            motor?.SetX(0f);
            return;
        }

        _sm.FixedTick();
        combat.FixedTick();
    }
    // private Vector3 _lastPos;

    // private void LateUpdate()
    // {
    //     Vector3 pos = transform.position;
    //     float dx = pos.x - _lastPos.x;
    //     _lastPos = pos;

    //     if (Mathf.Abs(_ctx.Motor.Velocity.x) > 0.1f && Mathf.Abs(dx) < 0.0001f)
    //     {
    //         Debug.LogWarning($"[STUCK] velX={_ctx.Motor.Velocity.x:F2}, dx={dx:E2}, grounded={_ctx.Sensors.IsGrounded}");
    //     }
    // }
    // 给状态访问（可选）
    public GroundState Ground => _ground;
    public AirState Air => _air;
    public RollState Roll => _roll;
    public BackstepState Backstep => _backstep;
    public DashState Dash => _dash;
    public CrouchState Crouch => _crouch;
    public SlideState Slide => _slide;
    public WallSlideState WallSlide => _wallSlide;
    public LedgeGrabState LedgeGrab => _ledgeGrab;
    public DeadState Dead => _dead;
    public IState CurrentState => _sm.Current;
    public IPlayerInputSource InputSource => _input;
    public IPlayerCooldownReadOnly CooldownReadOnly => _ctx?.Cooldowns;
    public HitEffectController HitEffects => hitEffectController;
    public PlayerConfigSO ConfigAsset => config;
    public PlayerMutableStatConfigSO StatConfigAsset => statConfig;
    public PlayerStatController StatController => statController;
    public PlayerEquipmentController EquipmentController => equipmentController;
    public PlayerContext Context => _ctx;
    public CombatResourceBank ResourceBank => combatResourceBank;
    public bool IsElementalFrozen => _elementalFrozen;

    public void SavePersistentState(GameSaveService saveService)
    {
        if (saveService == null || equipmentController == null)
            return;

        saveService.SavePlayerEquipmentState(equipmentController.ExportStateJson(false));
    }

    public void LoadPersistentState(GameSaveService saveService)
    {
        if (equipmentController == null)
            return;

        string stateJson = string.Empty;
        if (saveService != null)
            saveService.TryGetPlayerEquipmentState(out stateJson);
        equipmentController.ImportStateJson(stateJson, notifyStateChanged: true);
    }

    private void TryRecoverStandCollider()
    {
        if (_ctx?.ColliderController == null) return;
        if (!_ctx.ColliderController.IsLowProfile) return;
        if (!_ctx.Sensors.IsGrounded) return;

        IState current = _sm.Current;
        if (current is RollState || current is CrouchState) return;
        if (!_ctx.Sensors.CanStand()) return;

        _ctx.ColliderController.SetStandProfile();
    }

    public void Revive(Vector2 worldPosition)
    {
        if (_ctx?.Motor == null || sensors == null)
            return;

        transform.position = worldPosition;
        _ctx.Motor.Velocity = Vector2.zero;
        _ctx.FacingComponent.LockFacing = false;
        combat?.SetInvincible(false);
        hitEffectController?.ResetHealth();
        sensors.Tick();
        _sm.ChangeState(sensors.IsGrounded ? _ground : _air);
    }

    private void OnPlayerDied()
    {
        EndElementalFreeze();
        SetElementalMoveSpeedMultiplier(1f);

        if (_sm.Current is DeadState)
            return;

        _sm.ChangeState(_dead);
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
        if (_ctx != null)
            _ctx.ElementalMoveSpeedMultiplier = _elementalMoveSpeedMultiplier;
    }

    public void BeginElementalFreeze()
    {
        if (hitEffectController != null && hitEffectController.IsDead)
            return;

        if (_elementalFrozen)
            return;

        _elementalFrozen = true;
        _elementalMoveSpeedMultiplier = 0f;
        if (_ctx != null)
        {
            _ctx.ElementalFrozen = true;
            _ctx.ElementalMoveSpeedMultiplier = 0f;
        }

        CacheAndEnableFreezeGravity();
        motor?.SetX(0f);
        animatorDriver?.SetFrozen(true);
    }

    public void EndElementalFreeze()
    {
        if (!_elementalFrozen)
            return;

        _elementalFrozen = false;
        _elementalMoveSpeedMultiplier = 1f;
        if (_ctx != null)
        {
            _ctx.ElementalFrozen = false;
            _ctx.ElementalMoveSpeedMultiplier = 1f;
        }

        RestoreFreezeGravity();
        animatorDriver?.SetFrozen(false);
    }

    private void CacheAndEnableFreezeGravity()
    {
        if (motor == null || motor.Rigidbody == null)
            return;

        _frozenRestoreGravityScale = motor.Rigidbody.gravityScale;
        _hasFrozenRestoreGravityScale = true;

        float freezeGravity = _ctx != null ? _ctx.Stats.FallGravityScale : _frozenRestoreGravityScale;
        if (freezeGravity > 0f)
            motor.SetGravityScale(freezeGravity);
    }

    private void RestoreFreezeGravity()
    {
        if (!_hasFrozenRestoreGravityScale || motor == null || motor.Rigidbody == null)
            return;

        motor.SetGravityScale(_frozenRestoreGravityScale);
        _hasFrozenRestoreGravityScale = false;
    }
}







