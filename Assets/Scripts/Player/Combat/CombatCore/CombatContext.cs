using System.Collections.Generic;
using UnityEngine;

public sealed class CombatContext
{
    public readonly PlayerContext Player;
    public readonly StateMachine StateMachine;
    public readonly CombatEventHub Events;
    public readonly CombatController Controller;

    public ICombatAction CurrentAction;
    public ActionNodeSO CurrentNode;
    public int ComboIndex;

    public bool ChainWindowOpen;
    public bool CancelWindowOpen;
    public bool HitboxOpen;
    public bool MoveWindowOpen;
    public bool BlockWindowOpen;
    public bool ParryWindowOpen;
    public bool ActionLocked;
    public bool ActionEndRequested;
    public bool CounterWindowOpen;
    public float CounterWindowTimer;
    public CombatActionSO CounterAction;
    public CombatActionSO CounterShortAction;
    public CombatActionSO CounterLongAction;
    public ActionTransitionSO CounterTransition;
    public float CounterLongHoldThreshold;
    public CombatSkillSO ActiveGuardSkill;
    public GuardFeatureSO ActiveGuardFeature;
    public CombatSkillSO ActiveSkill;

    public float ActionTime;
    public int ActionPhaseIndex;
    public float HitstunTimer;
    public Vector2 KnockbackVelocity;
    public Vector2 LastAppliedKnockback;
    public KnockbackApplyMode KnockbackApplyMode = KnockbackApplyMode.Additive;
    public float KnockbackDecay;

    private readonly HashSet<string> _runtimeTags = new();

    public CombatContext(PlayerContext player, StateMachine stateMachine, CombatController controller, CombatEventHub events)
    {
        Player = player;
        StateMachine = stateMachine;
        Controller = controller;
        Events = events;
    }

    public bool AddRuntimeTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return false;
        return _runtimeTags.Add(tag.Trim());
    }

    public bool RemoveRuntimeTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return false;
        return _runtimeTags.Remove(tag.Trim());
    }

    public bool HasRuntimeTag(string tag)
    {
        if (string.IsNullOrWhiteSpace(tag))
            return false;
        return _runtimeTags.Contains(tag.Trim());
    }

    public void ClearRuntimeTags()
    {
        _runtimeTags.Clear();
    }
}
