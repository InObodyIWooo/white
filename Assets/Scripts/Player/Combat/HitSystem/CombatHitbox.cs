using System.Collections.Generic;
using UnityEngine;

[RequireComponent(typeof(Collider2D))]
public sealed class CombatHitbox : MonoBehaviour
{
    [SerializeField] private bool startDisabled = true;

    private Collider2D _collider;
    private CombatController _owner;
    private AttackData _attack;
    private readonly HashSet<CombatHurtbox> _hit = new();

    private void Awake()
    {
        _collider = GetComponent<Collider2D>();
        _collider.isTrigger = true;
        if (startDisabled) _collider.enabled = false;
    }

    public void SetOwner(CombatController owner)
    {
        _owner = owner;
    }

    public void Activate(AttackData attack, CombatController owner)
    {
        _owner = owner;
        _attack = attack;
        _hit.Clear();
        _collider.enabled = true;
    }

    public void Deactivate()
    {
        _hit.Clear();
        _collider.enabled = false;
    }

    public void ResetHitCache()
    {
        _hit.Clear();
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
        if (!_collider.enabled) return;

        CombatHurtbox hurtbox = other.GetComponentInParent<CombatHurtbox>();
        if (hurtbox == null) return;
        if (_hit.Contains(hurtbox)) return;
        _hit.Add(hurtbox);

        DamageReceiver receiver = hurtbox.Receiver;
        if (receiver == null) return;

        Vector2 direction = ResolveAttackDirection();
        int facingSign = direction.x >= 0f ? 1 : -1;
        Vector2 sourcePosition = transform.position;
        CombatSkillSO sourceSkill = _owner != null ? _owner.ActiveSkill : null;
        CombatSkillSlot sourceSkillSlot = _owner != null ? _owner.ResolveEquippedSkillSlot(sourceSkill) : CombatSkillSlot.None;
        HitEvent hit = new HitEvent(
            _attack,
            _owner,
            receiver.gameObject,
            other.ClosestPoint(transform.position),
            direction,
            facingSign,
            sourcePosition,
            _owner,
            hurtbox,
            other,
            sourceSkill,
            sourceSkillSlot,
            _owner != null ? _owner.CurrentActionData : null,
            _owner != null ? _owner.CurrentActionPhaseIndex : -1);
        receiver.ApplyHit(hit);
        _owner?.NotifyHit(hit);
    }

    private Vector2 ResolveAttackDirection()
    {
        if (_owner != null)
            return new Vector2(_owner.FacingSign >= 0 ? 1f : -1f, 0f);
        return Vector2.zero;
    }
}
