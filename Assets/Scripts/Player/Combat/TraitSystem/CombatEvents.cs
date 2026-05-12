using System;
using UnityEngine;

public readonly struct CombatActionEvent
{
    public readonly ICombatAction Action;
    public readonly CombatContext Context;
    public readonly int PhaseIndex;

    public CombatActionEvent(ICombatAction action, CombatContext context, int phaseIndex = -1)
    {
        Action = action;
        Context = context;
        PhaseIndex = phaseIndex;
    }
}

public readonly struct CombatActionPhaseEvent
{
    public readonly ICombatAction Action;
    public readonly CombatContext Context;
    public readonly int PhaseIndex;

    public CombatActionPhaseEvent(ICombatAction action, CombatContext context, int phaseIndex)
    {
        Action = action;
        Context = context;
        PhaseIndex = Mathf.Max(0, phaseIndex);
    }
}

public readonly struct HitEvent
{
    public readonly AttackData Attack;
    public readonly CombatController Attacker;
    public readonly IHitstunReceiver AttackerStunReceiver;
    public readonly GameObject Target;
    public readonly CombatHurtbox Hurtbox;
    public readonly Collider2D HurtCollider;
    public readonly Vector2 Point;
    public readonly Vector2 AttackDirection;
    public readonly int AttackFacingSign;
    public readonly Vector2 SourcePosition;
    public readonly CombatSkillSO SourceSkill;
    public readonly CombatSkillSlot SourceSkillSlot;
    public readonly CombatActionSO SourceAction;
    public readonly int SourcePhaseIndex;
    public readonly bool IsDerivedAttack;

    public HitEvent(
        AttackData attack,
        CombatController attacker,
        GameObject target,
        Vector2 point,
        Vector2 attackDirection = default,
        int attackFacingSign = 0,
        Vector2 sourcePosition = default,
        IHitstunReceiver attackerStunReceiver = null,
        CombatHurtbox hurtbox = null,
        Collider2D hurtCollider = null,
        CombatSkillSO sourceSkill = null,
        CombatSkillSlot sourceSkillSlot = CombatSkillSlot.None,
        CombatActionSO sourceAction = null,
        int sourcePhaseIndex = -1,
        bool isDerivedAttack = false)
    {
        Attack = attack;
        Attacker = attacker;
        AttackerStunReceiver = attackerStunReceiver;
        Target = target;
        Hurtbox = hurtbox;
        HurtCollider = hurtCollider;
        Point = point;
        AttackDirection = attackDirection;
        AttackFacingSign = attackFacingSign;
        SourcePosition = sourcePosition;
        SourceSkill = sourceSkill;
        SourceSkillSlot = sourceSkillSlot;
        SourceAction = sourceAction;
        SourcePhaseIndex = sourcePhaseIndex;
        IsDerivedAttack = isDerivedAttack;
    }
}

public readonly struct BlockEvent
{
    public readonly HitEvent Hit;

    public BlockEvent(HitEvent hit)
    {
        Hit = hit;
    }
}

public readonly struct ParryEvent
{
    public readonly HitEvent Hit;

    public ParryEvent(HitEvent hit)
    {
        Hit = hit;
    }
}

public sealed class CombatEventHub
{
    public event Action<CombatActionEvent> ActionStarted;
    public event Action<CombatActionPhaseEvent> ActionPhaseStarted;
    public event Action<CombatActionPhaseEvent> ActionPhaseEnded;
    public event Action<CombatActionEvent> ActionEnded;
    public event Action<HitEvent> ActionHit;
    public event Action<HitEvent> TookHit;
    public event Action<BlockEvent> BlockSuccess;
    public event Action<ParryEvent> ParrySuccess;

    public void RaiseActionStart(CombatActionEvent evt) => ActionStarted?.Invoke(evt);
    public void RaiseActionPhaseStart(CombatActionPhaseEvent evt) => ActionPhaseStarted?.Invoke(evt);
    public void RaiseActionPhaseEnd(CombatActionPhaseEvent evt) => ActionPhaseEnded?.Invoke(evt);
    public void RaiseActionEnd(CombatActionEvent evt) => ActionEnded?.Invoke(evt);
    public void RaiseActionHit(HitEvent evt) => ActionHit?.Invoke(evt);
    public void RaiseTookHit(HitEvent evt) => TookHit?.Invoke(evt);
    public void RaiseBlockSuccess(BlockEvent evt) => BlockSuccess?.Invoke(evt);
    public void RaiseParrySuccess(ParryEvent evt) => ParrySuccess?.Invoke(evt);
}
