using System.Collections.Generic;
using UnityEngine;

public sealed class CombatSkillRuntime
{
    private readonly List<ISkillFeatureRuntime> _featureRuntimes = new();

    public CombatSkillSO Skill { get; }
    public CombatSkillSlot Slot { get; }
    public IReadOnlyList<ISkillFeatureRuntime> Features => _featureRuntimes;

    public CombatSkillRuntime(CombatSkillSO skill, CombatSkillSlot slot)
    {
        Skill = skill;
        Slot = slot;
    }

    public void Initialize(CombatController owner, CombatContext context, IReadOnlyList<GrantedSkillFeatureBinding> grantedFeatures = null)
    {
        _featureRuntimes.Clear();
        if (Skill != null && Skill.features != null && Skill.features.Length > 0)
            CreateFeatureRuntimes(owner, context, Skill.features);

        if (grantedFeatures != null && grantedFeatures.Count > 0)
            CreateFeatureRuntimes(owner, context, grantedFeatures);

        if (_featureRuntimes.Count == 0)
            return;

        _featureRuntimes.Sort((a, b) =>
        {
            int order = b.Priority.CompareTo(a.Priority);
            if (order != 0)
                return order;
            return 0;
        });
    }

    private void CreateFeatureRuntimes(CombatController owner, CombatContext context, IReadOnlyList<SkillFeatureSO> features)
    {
        if (features == null)
            return;

        for (int i = 0; i < features.Count; i++)
        {
            SkillFeatureSO feature = features[i];
            if (feature == null)
                continue;

            ISkillFeatureRuntime runtime = feature.CreateRuntime();
            if (runtime == null)
                continue;

            runtime.Initialize(owner, context, Skill, Slot, new GrantedSkillFeatureBinding(feature));
            _featureRuntimes.Add(runtime);
        }
    }

    private void CreateFeatureRuntimes(CombatController owner, CombatContext context, IReadOnlyList<GrantedSkillFeatureBinding> features)
    {
        if (features == null)
            return;

        for (int i = 0; i < features.Count; i++)
        {
            GrantedSkillFeatureBinding binding = features[i];
            if (!binding.IsValid)
                continue;

            ISkillFeatureRuntime runtime = binding.Feature.CreateRuntime();
            if (runtime == null)
                continue;

            runtime.Initialize(owner, context, Skill, Slot, binding);
            _featureRuntimes.Add(runtime);
        }
    }

    public void Tick(float deltaTime)
    {
        for (int i = 0; i < _featureRuntimes.Count; i++)
            _featureRuntimes[i].Tick(deltaTime);
    }

    public void OnActionEnter(ActionNodeSO node, CombatActionSO action)
    {
        bool isOwnerAction = node != null && node.ownerSkill == Skill;
        for (int i = 0; i < _featureRuntimes.Count; i++)
            _featureRuntimes[i].OnActionEnter(node, action, isOwnerAction);
    }

    public void OnActionExit(ActionNodeSO node, CombatActionSO action)
    {
        bool isOwnerAction = node != null && node.ownerSkill == Skill;
        for (int i = 0; i < _featureRuntimes.Count; i++)
            _featureRuntimes[i].OnActionExit(node, action, isOwnerAction);
    }

    public void BeforeIncomingHit(HitPipelineContext pipelineContext)
    {
        for (int i = 0; i < _featureRuntimes.Count; i++)
            _featureRuntimes[i].BeforeIncomingHit(pipelineContext);
    }

    public bool TryResolveIncomingGuard(HitPipelineContext pipelineContext)
    {
        for (int i = 0; i < _featureRuntimes.Count; i++)
        {
            if (_featureRuntimes[i].TryResolveIncomingGuard(pipelineContext))
                return true;
        }

        return false;
    }

    public void AfterIncomingHit(HitPipelineResolveOutput output, HitPipelineContext pipelineContext)
    {
        for (int i = 0; i < _featureRuntimes.Count; i++)
            _featureRuntimes[i].AfterIncomingHit(output, pipelineContext);
    }

    public void Dispose()
    {
        for (int i = 0; i < _featureRuntimes.Count; i++)
            _featureRuntimes[i].Dispose();
        _featureRuntimes.Clear();
    }
}
