using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class CombatAttackSpawnController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private Animator spawnAnimator;
    [SerializeField] private SpriteRenderer spawnSpriteRenderer;
    [SerializeField] private Transform impactFxParent;

    [Header("Defaults")]
    [SerializeField] private CombatAttackSpawnMotionMode motionMode = CombatAttackSpawnMotionMode.LinearVelocity;
    [SerializeField] private float speed = 8f;
    [SerializeField] private float lifetime = 2f;
    [SerializeField] private bool useRigidbody = true;
    [SerializeField] private bool returnOnAnyHit = true;
    [SerializeField] private bool deactivateOnSuccessfulHit = true;
    [SerializeField] private bool useHitMask = true;
    [SerializeField] private LayerMask hitMask = ~0;
    [SerializeField] private bool faceDirectionByScaleX = true;
    [SerializeField] private GameObject impactFxPrefab;

    private readonly HashSet<CombatHurtbox> _hitCache = new();

    private CombatPooledSpawn _pooledSpawn;
    private Rigidbody2D _rb;
    private Collider2D _collider;
    private CombatController _owner;
    private AttackData _attack;
    private IHitstunReceiver _attackerStunReceiver;
    private Vector2 _direction;
    private CombatSkillSO _sourceSkill;
    private CombatSkillSlot _sourceSkillSlot;
    private CombatActionSO _sourceAction;
    private int _sourcePhaseIndex;
    private float _lifeTimer;
    private bool _isDerivedAttack;
    private bool _active;
    private Vector3 _authoredBaseScale;
    private Vector3 _configuredBaseScale;
    private CombatAttackSpawnMotionMode _defaultMotionMode;
    private float _defaultSpeed;
    private float _defaultLifetime;
    private bool _defaultUseRigidbody;
    private bool _defaultReturnOnAnyHit;
    private bool _defaultDeactivateOnSuccessfulHit;
    private bool _defaultUseHitMask;
    private LayerMask _defaultHitMask;
    private bool _defaultFaceDirectionByScaleX;
    private GameObject _defaultImpactFxPrefab;
    private RuntimeAnimatorController _defaultAnimatorController;
    private float _defaultAnimatorSpeed = 1f;
    private Color _defaultSpriteColor = Color.white;

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _rb = GetComponent<Rigidbody2D>();
        if (_rb == null)
            _rb = gameObject.AddComponent<Rigidbody2D>();
        if (spawnAnimator == null)
            spawnAnimator = GetComponentInChildren<Animator>(true);
        if (spawnSpriteRenderer == null)
            spawnSpriteRenderer = GetComponentInChildren<SpriteRenderer>(true);

        _collider.isTrigger = true;
        ConfigurePhysicsBody();
        _authoredBaseScale = transform.localScale;
        _configuredBaseScale = _authoredBaseScale;
        _defaultMotionMode = motionMode;
        _defaultSpeed = speed;
        _defaultLifetime = lifetime;
        _defaultUseRigidbody = useRigidbody;
        _defaultReturnOnAnyHit = returnOnAnyHit;
        _defaultDeactivateOnSuccessfulHit = deactivateOnSuccessfulHit;
        _defaultUseHitMask = useHitMask;
        _defaultHitMask = hitMask;
        _defaultFaceDirectionByScaleX = faceDirectionByScaleX;
        _defaultImpactFxPrefab = impactFxPrefab;
        _defaultAnimatorController = spawnAnimator != null ? spawnAnimator.runtimeAnimatorController : null;
        _defaultAnimatorSpeed = spawnAnimator != null ? spawnAnimator.speed : 1f;
        _defaultSpriteColor = spawnSpriteRenderer != null ? spawnSpriteRenderer.color : Color.white;
    }

    private void OnDisable()
    {
        if (_rb != null)
            _rb.velocity = Vector2.zero;

        _active = false;
        _hitCache.Clear();
        _owner = null;
        _attackerStunReceiver = null;
        _sourceSkill = null;
        _sourceSkillSlot = CombatSkillSlot.None;
        _sourceAction = null;
        _sourcePhaseIndex = -1;
    }

    public void ApplyDefinition(AttackSpawnDefinitionSO definition)
    {
        if (definition == null)
        {
            RestoreDefaults();
            return;
        }

        motionMode = definition.MotionMode;
        speed = Mathf.Max(0f, definition.Speed);
        lifetime = Mathf.Max(0.01f, definition.Lifetime);
        useRigidbody = definition.UseRigidbody;
        returnOnAnyHit = definition.ReturnOnAnyHit;
        deactivateOnSuccessfulHit = definition.DeactivateOnSuccessfulHit;
        useHitMask = definition.UseHitMask;
        hitMask = definition.HitMask;
        faceDirectionByScaleX = definition.FaceDirectionByScaleX;
        impactFxPrefab = definition.ImpactFxPrefab;

        Vector3 scale = definition.Scale;
        if (Mathf.Approximately(scale.x, 0f))
            scale.x = 1f;
        if (Mathf.Approximately(scale.y, 0f))
            scale.y = 1f;
        if (Mathf.Approximately(scale.z, 0f))
            scale.z = 1f;
        _configuredBaseScale = new Vector3(
            _authoredBaseScale.x * scale.x,
            _authoredBaseScale.y * scale.y,
            _authoredBaseScale.z * scale.z);

        if (spawnAnimator != null)
        {
            spawnAnimator.runtimeAnimatorController = definition.AnimatorController != null
                ? definition.AnimatorController
                : _defaultAnimatorController;
            spawnAnimator.speed = definition.AnimatorSpeed > 0f
                ? definition.AnimatorSpeed
                : _defaultAnimatorSpeed;
            spawnAnimator.Rebind();
            spawnAnimator.Update(0f);
        }

        if (spawnSpriteRenderer != null)
        {
            spawnSpriteRenderer.color = definition.OverrideTint
                ? definition.Tint
                : _defaultSpriteColor;
        }
    }

    public void Activate(CombatAttackSpawnLaunchData launch)
    {
        _owner = launch.Owner;
        _attack = launch.Attack;
        _attackerStunReceiver = launch.AttackerStunReceiver;
        _sourceSkill = launch.SourceSkill;
        _sourceSkillSlot = launch.SourceSkillSlot;
        _sourceAction = launch.SourceAction;
        _sourcePhaseIndex = launch.SourcePhaseIndex;
        _direction = launch.Direction.sqrMagnitude > 0.0001f ? launch.Direction.normalized : Vector2.right;
        _lifeTimer = Mathf.Max(0.01f, lifetime);
        _isDerivedAttack = launch.IsDerivedAttack;
        _active = true;
        _hitCache.Clear();

        if (_rb != null)
        {
            _rb.position = launch.Position;
            _rb.rotation = launch.Rotation.eulerAngles.z;
            _rb.velocity = Vector2.zero;
            _rb.angularVelocity = 0f;
        }

        transform.SetPositionAndRotation(launch.Position, launch.Rotation);
        ApplyFacing(launch.FacingSign);

        if (_collider != null)
            _collider.enabled = true;

        if (_rb != null)
        {
            if (useRigidbody && motionMode == CombatAttackSpawnMotionMode.LinearVelocity)
                _rb.velocity = _direction * speed;
            else
                _rb.velocity = Vector2.zero;
        }
    }

    private void FixedUpdate()
    {
        if (!_active || _rb == null)
            return;

        if (!useRigidbody && motionMode == CombatAttackSpawnMotionMode.LinearVelocity)
            _rb.MovePosition(_rb.position + (_direction * (speed * Time.fixedDeltaTime)));
    }

    private void Update()
    {
        if (!_active)
            return;

        _lifeTimer -= Time.deltaTime;
        if (_lifeTimer <= 0f)
        {
            ReturnToPool();
            return;
        }

        if (_rb == null && motionMode == CombatAttackSpawnMotionMode.LinearVelocity)
            transform.position += (Vector3)(_direction * (speed * Time.deltaTime));
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        TryApplyHit(other);
    }

    private void OnTriggerStay2D(Collider2D other)
    {
        TryApplyHit(other);
    }

    private void TryApplyHit(Collider2D other)
    {
        if (!_active || other == null || _collider == null || !_collider.enabled)
            return;

        if (useHitMask && (hitMask.value & (1 << other.gameObject.layer)) == 0)
            return;

        if (_owner != null && other.transform.IsChildOf(_owner.transform))
            return;

        CombatHurtbox hurtbox = other.GetComponentInParent<CombatHurtbox>();
        if (hurtbox == null)
        {
            if (returnOnAnyHit)
                ReturnToPool();
            return;
        }

        if (_hitCache.Contains(hurtbox))
            return;

        DamageReceiver receiver = hurtbox.Receiver;
        if (receiver == null || receiver.Invincible)
            return;

        _hitCache.Add(hurtbox);
        Vector2 point = other.ClosestPoint(transform.position);
        SpawnImpactFx(point);
        int facingSign = ResolveFacingSign();
        HitEvent hit = new HitEvent(
            _attack,
            _owner,
            receiver.gameObject,
            point,
            _direction,
            facingSign,
            transform.position,
            _attackerStunReceiver,
            hurtbox,
            other,
            _sourceSkill,
            _sourceSkillSlot,
            _sourceAction,
            _sourcePhaseIndex,
            _isDerivedAttack);
        receiver.ApplyHit(hit);
        _owner?.NotifyHit(hit);

        if (deactivateOnSuccessfulHit)
            ReturnToPool();
    }

    private void ApplyFacing(int facingSign)
    {
        if (!faceDirectionByScaleX)
        {
            transform.localScale = _configuredBaseScale;
            return;
        }

        int resolvedFacingSign = facingSign == 0 ? ResolveFacingSign() : facingSign;
        float sign = resolvedFacingSign >= 0 ? 1f : -1f;
        transform.localScale = new Vector3(
            Mathf.Abs(_configuredBaseScale.x) * sign,
            _configuredBaseScale.y,
            _configuredBaseScale.z);
    }

    private int ResolveFacingSign()
    {
        if (_direction.x > 0.0001f)
            return 1;
        if (_direction.x < -0.0001f)
            return -1;
        if (_owner != null && _owner.FacingSign != 0)
            return _owner.FacingSign > 0 ? 1 : -1;
        return 1;
    }

    private void SpawnImpactFx(Vector2 point)
    {
        if (impactFxPrefab == null)
            return;

        FxSpawnRequest request = FxSpawnRequest.At(impactFxPrefab, point, Quaternion.identity, impactFxParent);
        FxHandle handle = FxPoolManager.PlayGlobal(request);
        if (handle.IsValid)
            return;

        Instantiate(impactFxPrefab, point, Quaternion.identity, impactFxParent);
    }

    private void ReturnToPool()
    {
        _active = false;
        if (_collider != null)
            _collider.enabled = false;

        EnsurePooledSpawn();
        if (_pooledSpawn != null)
            _pooledSpawn.ReleaseSelf();
        else
            gameObject.SetActive(false);
    }

    private void EnsurePooledSpawn()
    {
        if (_pooledSpawn == null)
            _pooledSpawn = GetComponent<CombatPooledSpawn>();
    }

    private void RestoreDefaults()
    {
        motionMode = _defaultMotionMode;
        speed = _defaultSpeed;
        lifetime = _defaultLifetime;
        useRigidbody = _defaultUseRigidbody;
        returnOnAnyHit = _defaultReturnOnAnyHit;
        deactivateOnSuccessfulHit = _defaultDeactivateOnSuccessfulHit;
        useHitMask = _defaultUseHitMask;
        hitMask = _defaultHitMask;
        faceDirectionByScaleX = _defaultFaceDirectionByScaleX;
        impactFxPrefab = _defaultImpactFxPrefab;
        _configuredBaseScale = _authoredBaseScale;

        if (spawnAnimator != null)
        {
            spawnAnimator.runtimeAnimatorController = _defaultAnimatorController;
            spawnAnimator.speed = _defaultAnimatorSpeed;
            spawnAnimator.Rebind();
            spawnAnimator.Update(0f);
        }

        if (spawnSpriteRenderer != null)
            spawnSpriteRenderer.color = _defaultSpriteColor;
    }

    private void ConfigurePhysicsBody()
    {
        if (_rb == null)
            return;

        _rb.bodyType = RigidbodyType2D.Kinematic;
        _rb.useFullKinematicContacts = true;
        _rb.gravityScale = 0f;
        _rb.freezeRotation = true;
        _rb.interpolation = RigidbodyInterpolation2D.Interpolate;
        _rb.collisionDetectionMode = CollisionDetectionMode2D.Continuous;
        _rb.simulated = true;
    }
}
