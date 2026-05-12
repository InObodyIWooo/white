using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class SimpleProjectile : MonoBehaviour
{
    [SerializeField] private float speed = 8f;
    [SerializeField] private float lifetime = 2f;
    [SerializeField] private bool useRigidbody = true;
    [SerializeField] private bool returnOnAnyHit = true;
    [SerializeField] private bool useHitMask = true;
    [SerializeField] private LayerMask hitMask = ~0;
    [SerializeField] private GameObject impactFxPrefab;
    [SerializeField] private Transform impactFxParent;

    private ProjectilePool _pool;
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
    private float _speed;
    private bool _hasHit;
    private Vector3 _baseScale;

    private void Awake()
    {
        _rb = GetComponent<Rigidbody2D>();
        _collider = GetComponent<Collider2D>();
        _collider.isTrigger = true;
        _baseScale = transform.localScale;
    }

    private void OnEnable()
    {
        _hasHit = false;
    }

    private void OnDisable()
    {
        if (_rb != null)
            _rb.velocity = Vector2.zero;
        _attackerStunReceiver = null;
    }

    public void SetPool(ProjectilePool pool)
    {
        _pool = pool;
    }

    public void Launch(
        ProjectilePool pool,
        Vector2 position,
        Vector2 direction,
        CombatController owner,
        AttackData attack,
        float speedOverride = -1f,
        float lifetimeOverride = -1f,
        IHitstunReceiver attackerStunReceiver = null)
    {
        _pool = pool;
        _owner = owner;
        _attack = attack;
        _attackerStunReceiver = attackerStunReceiver;
        _direction = direction.sqrMagnitude > 0f ? direction.normalized : Vector2.right;
        _sourceSkill = owner != null ? owner.ActiveSkill : null;
        _sourceSkillSlot = owner != null ? owner.ResolveEquippedSkillSlot(_sourceSkill) : CombatSkillSlot.None;
        _sourceAction = owner != null ? owner.CurrentActionData : null;
        _sourcePhaseIndex = owner != null ? owner.CurrentActionPhaseIndex : -1;
        _speed = speedOverride > 0f ? speedOverride : speed;
        _lifeTimer = lifetimeOverride > 0f ? lifetimeOverride : lifetime;
        _hasHit = false;

        transform.position = position;
        ApplyFacing(_direction);

        if (_rb != null && useRigidbody)
            _rb.velocity = _direction * _speed;
    }

    private void ApplyFacing(Vector2 dir)
    {
        float sign = dir.x < 0f ? -1f : 1f;
        transform.localScale = new Vector3(Mathf.Abs(_baseScale.x) * sign, _baseScale.y, _baseScale.z);
    }

    private void Update()
    {
        _lifeTimer -= Time.deltaTime;
        if (_lifeTimer <= 0f)
        {
            ReturnToPool();
            return;
        }

        if (_rb == null || !useRigidbody)
            transform.position += (Vector3)(_direction * (_speed * Time.deltaTime));
    }

    private void OnTriggerEnter2D(Collider2D other)
    {
        if (_hasHit) return;
        if (_collider == null || !_collider.enabled) return;

        if (useHitMask && (hitMask.value & (1 << other.gameObject.layer)) == 0)
            return;

        if (_owner != null && other.transform.IsChildOf(_owner.transform))
            return;

        var hurtbox = other.GetComponentInParent<CombatHurtbox>();
        if (hurtbox == null)
        {
            if (returnOnAnyHit)
                ReturnToPool();
            return;
        }

        var receiver = hurtbox.Receiver;
        if (receiver == null)
        {
            if (returnOnAnyHit)
                ReturnToPool();
            return;
        }

        if (receiver.Invincible)
            return;

        SpawnImpactFx(other.ClosestPoint(transform.position));
        _hasHit = true;
        int facingSign = _direction.x >= 0f ? 1 : -1;
        var hit = new HitEvent(
            _attack,
            _owner,
            receiver.gameObject,
            other.ClosestPoint(transform.position),
            _direction,
            facingSign,
            transform.position,
            _attackerStunReceiver,
            hurtbox,
            other,
            _sourceSkill,
            _sourceSkillSlot,
            _sourceAction,
            _sourcePhaseIndex);
        receiver.ApplyHit(hit);
        _owner?.NotifyHit(hit);
        ReturnToPool();
    }

    private void SpawnImpactFx(Vector2 point)
    {
        if (impactFxPrefab == null) return;
        FxSpawnRequest request = FxSpawnRequest.At(impactFxPrefab, point, Quaternion.identity, impactFxParent);
        FxHandle handle = FxPoolManager.PlayGlobal(request);
        if (handle.IsValid)
            return;

        Instantiate(impactFxPrefab, point, Quaternion.identity, impactFxParent);
    }

    private void ReturnToPool()
    {
        if (_pool != null)
            _pool.Release(this);
        else
            gameObject.SetActive(false);
    }
}
