public interface ISkillFeatureRuntime
{
    int Priority { get; }
    CombatSkillSO Skill { get; }

    void Initialize(CombatController owner, CombatContext context, CombatSkillSO skill, CombatSkillSlot slot, GrantedSkillFeatureBinding featureBinding);
    void Tick(float deltaTime);
    void OnActionEnter(ActionNodeSO node, CombatActionSO action, bool isOwnerAction);
    void OnActionExit(ActionNodeSO node, CombatActionSO action, bool isOwnerAction);
    void BeforeIncomingHit(HitPipelineContext pipelineContext);
    bool TryResolveIncomingGuard(HitPipelineContext pipelineContext);
    void AfterIncomingHit(HitPipelineResolveOutput output, HitPipelineContext pipelineContext);
    void Dispose();
}
