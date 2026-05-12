using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class EnemyMeleeHitbox : MonoBehaviour
{
    [SerializeField] private string hitboxId = "default";
    [SerializeField] private bool startDisabled = true;

    private readonly HashSet<CombatHurtbox> _hitCache = new();
    private Collider2D _collider;
    private AttackData _attackData;
    private IHitstunReceiver _attackerStunReceiver;
    private Transform _ownerRoot;
    private Vector2 _attackDirection;
    private int _attackFacingSign;
    private float _timer;
    private bool _useTimer;
    private bool _active;

    public string HitboxId => NormalizeId(hitboxId);

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _collider.isTrigger = true;
        if (startDisabled)
            _collider.enabled = false;
    }

    private void Update()
    {
        if (!_active || !_useTimer)
            return;

        _timer -= Time.deltaTime;
        if (_timer <= 0f)
            Deactivate();
    }

    public void Activate(
        AttackData attackData,
        IHitstunReceiver attackerStunReceiver,
        Transform ownerRoot,
        Vector2 attackDirection,
        int attackFacingSign,
        float activeDuration)
    {
        _attackData = attackData;
        _attackerStunReceiver = attackerStunReceiver;
        _ownerRoot = ownerRoot;
        _attackDirection = attackDirection;
        _attackFacingSign = attackFacingSign;
        _useTimer = activeDuration > 0f;
        _timer = _useTimer ? Mathf.Max(0.01f, activeDuration) : 0f;
        _active = true;
        _hitCache.Clear();

        if (_collider != null)
            _collider.enabled = true;
    }

    public void Deactivate()
    {
        _active = false;
        _timer = 0f;
        _useTimer = false;
        _hitCache.Clear();
        if (_collider != null)
            _collider.enabled = false;
    }

    public void ResetHitCache()
    {
        _hitCache.Clear();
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

        if (_ownerRoot != null && other.transform.IsChildOf(_ownerRoot))
            return;

        CombatHurtbox hurtbox = other.GetComponentInParent<CombatHurtbox>();
        if (hurtbox == null || _hitCache.Contains(hurtbox))
            return;

        _hitCache.Add(hurtbox);
        DamageReceiver receiver = hurtbox.Receiver;
        if (receiver == null)
            return;

        Vector2 point = other.ClosestPoint(transform.position);
        HitEvent hit = new HitEvent(
            _attackData,
            attacker: null,
            target: receiver.gameObject,
            point: point,
            attackDirection: _attackDirection,
            attackFacingSign: _attackFacingSign,
            sourcePosition: transform.position,
            attackerStunReceiver: _attackerStunReceiver,
            hurtbox: hurtbox,
            hurtCollider: other);

        receiver.ApplyHit(hit);
    }

    private static string NormalizeId(string id)
    {
        if (!string.IsNullOrWhiteSpace(id))
            return id.Trim();
        return "default";
    }
}
