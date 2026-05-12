using UnityEngine;
using System.Collections.Generic;

[CreateAssetMenu(menuName = "Game/Combat/Skill Feature/Attack Spawn")]
public sealed class AttackSpawnFeatureSO : SkillFeatureSO
{
    [Header("Trigger")]
    [SerializeField] private CombatSpawnTriggerConfig trigger = new CombatSpawnTriggerConfig
    {
        triggerEvent = CombatSpawnTriggerEvent.ActionHit,
        requiredPhaseIndex = -1
    };
    [SerializeField] private bool allowDerivedHitTrigger;

    [Header("Spawn")]
    [SerializeField] private AttackSpawnDefinitionSO definition;
    [SerializeField] private CombatSpawnTransformConfig spawnTransform = new CombatSpawnTransformConfig();
    [SerializeField] private CombatSpawnBurstConfig burst = new CombatSpawnBurstConfig();
    [SerializeField, Min(0)] private int poolPrewarmCount = 0;

    public CombatSpawnTriggerConfig Trigger => trigger;
    public bool AllowDerivedHitTrigger => allowDerivedHitTrigger;
    public AttackSpawnDefinitionSO Definition => definition;
    public CombatSpawnTransformConfig SpawnTransform => spawnTransform;
    public CombatSpawnBurstConfig Burst => burst;
    public int PoolPrewarmCount => poolPrewarmCount;

    public override ISkillFeatureRuntime CreateRuntime()
    {
        return new AttackSpawnFeatureRuntime(this);
    }
}

public sealed class AttackSpawnFeatureRuntime : SkillFeatureRuntimeBase
{
    private sealed class PendingSpawnSequence
    {
        public CombatSpawnTriggerRuntimeContext Context;
        public int FacingSign;
        public int TotalCount;
        public int NextIndex;
        public float RemainingDelay;
    }

    private readonly AttackSpawnFeatureSO _feature;
    private CombatEventHub _events;
    private readonly List<PendingSpawnSequence> _pendingSequences = new();

    public AttackSpawnFeatureRuntime(AttackSpawnFeatureSO feature)
    {
        _feature = feature;
    }

    public override void Initialize(CombatController owner, CombatContext context, CombatSkillSO skill, CombatSkillSlot slot, GrantedSkillFeatureBinding featureBinding)
    {
        base.Initialize(owner, context, skill, slot, featureBinding);
        _events = Owner != null ? Owner.Events : null;
        if (_events != null)
        {
            _events.ActionStarted += OnActionStarted;
            _events.ActionPhaseStarted += OnActionPhaseStarted;
            _events.ActionPhaseEnded += OnActionPhaseEnded;
            _events.ActionEnded += OnActionEnded;
            _events.ActionHit += OnActionHit;
        }

        GameObject prefab = ResolvePrototypePrefab();
        if (prefab != null && _feature != null && _feature.PoolPrewarmCount > 0)
            CombatSpawnPoolManager.PrewarmGlobal(prefab, _feature.PoolPrewarmCount);
    }

    public override void Dispose()
    {
        if (_events != null)
        {
            _events.ActionStarted -= OnActionStarted;
            _events.ActionPhaseStarted -= OnActionPhaseStarted;
            _events.ActionPhaseEnded -= OnActionPhaseEnded;
            _events.ActionEnded -= OnActionEnded;
            _events.ActionHit -= OnActionHit;
        }

        _events = null;
        _pendingSequences.Clear();
    }

    public override void Tick(float deltaTime)
    {
        ProcessPendingSequences(deltaTime);
    }

    private void OnActionStarted(CombatActionEvent evt)
    {
        if (_feature == null || _feature.Trigger == null || _feature.Trigger.triggerEvent != CombatSpawnTriggerEvent.ActionStarted)
            return;
        if (evt.Context == null || evt.Context.Controller != Owner)
            return;

        CombatActionSO action = evt.Action != null ? evt.Action.Data : null;
        int phaseIndex = evt.Context.ActionPhaseIndex;
        if (!IsRelevantTrigger(action, phaseIndex, ResolveEventSkill(evt.Context)))
            return;
        if (!_feature.Trigger.Matches(action, phaseIndex))
            return;

        SpawnAttacks(new CombatSpawnTriggerRuntimeContext(Owner, Skill, Slot, action, phaseIndex, false, default));
    }

    private void OnActionPhaseStarted(CombatActionPhaseEvent evt)
    {
        if (_feature == null || _feature.Trigger == null || _feature.Trigger.triggerEvent != CombatSpawnTriggerEvent.ActionPhaseStarted)
            return;
        if (evt.Context == null || evt.Context.Controller != Owner)
            return;

        CombatActionSO action = evt.Action != null ? evt.Action.Data : null;
        if (!IsRelevantTrigger(action, evt.PhaseIndex, ResolveEventSkill(evt.Context)))
            return;
        if (!_feature.Trigger.Matches(action, evt.PhaseIndex))
            return;

        SpawnAttacks(new CombatSpawnTriggerRuntimeContext(Owner, Skill, Slot, action, evt.PhaseIndex, false, default));
    }

    private void OnActionPhaseEnded(CombatActionPhaseEvent evt)
    {
        if (_feature == null || _feature.Trigger == null || _feature.Trigger.triggerEvent != CombatSpawnTriggerEvent.ActionPhaseEnded)
            return;
        if (evt.Context == null || evt.Context.Controller != Owner)
            return;

        CombatActionSO action = evt.Action != null ? evt.Action.Data : null;
        if (!IsRelevantTrigger(action, evt.PhaseIndex, ResolveEventSkill(evt.Context)))
            return;
        if (!_feature.Trigger.Matches(action, evt.PhaseIndex))
            return;

        SpawnAttacks(new CombatSpawnTriggerRuntimeContext(Owner, Skill, Slot, action, evt.PhaseIndex, false, default));
    }

    private void OnActionEnded(CombatActionEvent evt)
    {
        if (_feature == null || _feature.Trigger == null || _feature.Trigger.triggerEvent != CombatSpawnTriggerEvent.ActionEnded)
            return;
        if (evt.Context == null || evt.Context.Controller != Owner)
            return;

        CombatActionSO action = evt.Action != null ? evt.Action.Data : null;
        if (!IsRelevantTrigger(action, evt.PhaseIndex, ResolveEventSkill(evt.Context)))
            return;
        if (!_feature.Trigger.Matches(action, evt.PhaseIndex))
            return;

        SpawnAttacks(new CombatSpawnTriggerRuntimeContext(Owner, Skill, Slot, action, evt.PhaseIndex, false, default));
    }

    private void OnActionHit(HitEvent hit)
    {
        if (_feature == null || _feature.Trigger == null || _feature.Trigger.triggerEvent != CombatSpawnTriggerEvent.ActionHit)
            return;
        if (hit.Attacker != Owner)
            return;
        if (hit.IsDerivedAttack && !_feature.AllowDerivedHitTrigger)
            return;
        if (!IsRelevantTrigger(hit.SourceAction, hit.SourcePhaseIndex, hit.SourceSkill))
            return;
        if (!_feature.Trigger.Matches(hit.SourceAction, hit.SourcePhaseIndex))
            return;

        SpawnAttacks(new CombatSpawnTriggerRuntimeContext(
            Owner,
            hit.SourceSkill,
            hit.SourceSkillSlot,
            hit.SourceAction,
            hit.SourcePhaseIndex,
            true,
            hit));
    }

    private void SpawnAttacks(CombatSpawnTriggerRuntimeContext triggerContext)
    {
        if (_feature == null || _feature.Definition == null)
            return;

        GameObject prefab = ResolvePrototypePrefab();
        if (prefab == null)
            return;

        CombatSpawnBurstConfig burst = _feature.Burst;
        int count = CombatSpawnUtility.ResolveSpawnCount(burst);
        if (CombatSpawnUtility.UsesSequentialScheduling(burst))
        {
            _pendingSequences.Add(new PendingSpawnSequence
            {
                Context = triggerContext,
                FacingSign = CombatSpawnUtility.ResolveFacingSign(triggerContext),
                TotalCount = count,
                NextIndex = 0,
                RemainingDelay = 0f
            });

            ProcessPendingSequences(0f);
            return;
        }

        for (int index = 0; index < count; index++)
            SpawnBurstStep(triggerContext, burst, index, prefab);
    }

    private GameObject ResolvePrototypePrefab()
    {
        if (_feature == null || _feature.Definition == null)
            return null;

        return _feature.Definition.PrototypePrefab;
    }

    private CombatSkillSO ResolveEventSkill(CombatContext context)
    {
        if (Skill != null)
            return Skill;

        return context != null ? context.ActiveSkill : null;
    }

    private void ProcessPendingSequences(float deltaTime)
    {
        if (_pendingSequences.Count == 0 || _feature == null)
            return;

        float safeDeltaTime = Mathf.Max(0f, deltaTime);
        float interval = _feature.Burst != null ? Mathf.Max(0f, _feature.Burst.interval) : 0f;
        GameObject prefab = ResolvePrototypePrefab();
        if (prefab == null)
        {
            _pendingSequences.Clear();
            return;
        }

        for (int sequenceIndex = _pendingSequences.Count - 1; sequenceIndex >= 0; sequenceIndex--)
        {
            PendingSpawnSequence sequence = _pendingSequences[sequenceIndex];
            sequence.RemainingDelay -= safeDeltaTime;

            while (sequence.NextIndex < sequence.TotalCount && sequence.RemainingDelay <= 0f)
            {
                SpawnBurstStep(sequence.Context, _feature.Burst, sequence.NextIndex, prefab, sequence.FacingSign);
                sequence.NextIndex++;

                if (sequence.NextIndex >= sequence.TotalCount)
                    break;

                sequence.RemainingDelay += interval;
                if (interval <= 0.0001f)
                    sequence.RemainingDelay = 0f;
            }

            if (sequence.NextIndex >= sequence.TotalCount)
                _pendingSequences.RemoveAt(sequenceIndex);
        }
    }

    private void SpawnBurstStep(
        CombatSpawnTriggerRuntimeContext triggerContext,
        CombatSpawnBurstConfig burst,
        int index,
        GameObject prefab,
        int facingSignOverride = 0)
    {
        int facingSign = CombatSpawnUtility.ResolveFacingSign(triggerContext, facingSignOverride);
        Vector2 burstOffset = CombatSpawnUtility.UsesProgressiveOffsets(burst)
            ? CombatSpawnUtility.ResolveProgressiveOffset(burst, index, facingSign)
            : CombatSpawnUtility.ResolveBurstOffset(burst, index, facingSign);
        Vector2 randomOffset = CombatSpawnUtility.ResolveRandomOffset(_feature.SpawnTransform);
        float randomAngleOffset = CombatSpawnUtility.ResolveRandomAngleOffset(_feature.SpawnTransform);

        bool applySpread = burst != null && !CombatSpawnUtility.UsesProgressiveOffsets(burst) && !burst.mirrorSpawn;
        SpawnSingleAttack(triggerContext, burst, index, prefab, burstOffset, randomOffset, randomAngleOffset, mirrorX: false, applySpread, facingSign);

        if (burst != null && burst.mirrorSpawn)
            SpawnSingleAttack(triggerContext, burst, index, prefab, burstOffset, randomOffset, randomAngleOffset, mirrorX: true, applySpread: false, facingSign);
    }

    private void SpawnSingleAttack(
        CombatSpawnTriggerRuntimeContext triggerContext,
        CombatSpawnBurstConfig burst,
        int index,
        GameObject prefab,
        Vector2 burstOffset,
        Vector2 randomOffset,
        float randomAngleOffset,
        bool mirrorX,
        bool applySpread,
        int facingSignOverride = 0)
    {
        int facingSign = CombatSpawnUtility.ResolveFacingSign(triggerContext, facingSignOverride);
        Vector2 spawnPosition = CombatSpawnUtility.ResolveSpawnPosition(triggerContext, _feature.SpawnTransform, burstOffset, randomOffset, mirrorX, facingSign);
        Vector2 direction = CombatSpawnUtility.ResolveDirection(triggerContext, _feature.SpawnTransform, spawnPosition, facingSign);
        if (applySpread)
            direction = CombatSpawnUtility.ApplySpread(direction, burst, index);
        Quaternion rotation = CombatSpawnUtility.ResolveRotation(direction, _feature.SpawnTransform, randomAngleOffset);
        CombatAttackSpawnController spawnedAttack = CombatSpawnPoolManager.SpawnGlobal<CombatAttackSpawnController>(
            prefab,
            spawnPosition,
            rotation,
            null,
            _feature.PoolPrewarmCount);
        if (spawnedAttack == null)
            return;

        spawnedAttack.ApplyDefinition(_feature.Definition);
        spawnedAttack.Activate(new CombatAttackSpawnLaunchData(
            spawnPosition,
            rotation,
            direction,
            facingSign,
            Owner,
            _feature.Definition.AttackData,
            Owner,
            triggerContext.SourceSkill,
            triggerContext.SourceSkillSlot,
            triggerContext.SourceAction,
            triggerContext.SourcePhaseIndex,
            true));
    }

    private bool IsRelevantTrigger(CombatActionSO action, int phaseIndex, CombatSkillSO sourceSkill)
    {
        if (BoundAction != null || BoundPhaseIndex >= 0)
            return MatchesGrantedScope(action, phaseIndex);

        if (Skill != null)
            return sourceSkill == Skill;

        return true;
    }
}
