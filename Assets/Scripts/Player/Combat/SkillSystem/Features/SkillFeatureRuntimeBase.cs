public abstract class SkillFeatureRuntimeBase : ISkillFeatureRuntime
{
    protected CombatController Owner;
    protected CombatContext Context;
    protected CombatSkillSlot Slot;
    protected SkillFeatureSO SourceFeature;
    protected CombatEntrySO SourceEntry;
    protected CombatActionSO BoundAction;
    protected int BoundPhaseIndex = -1;

    public CombatSkillSO Skill { get; private set; }
    public virtual int Priority => SourceFeature != null ? SourceFeature.Priority : 0;

    public virtual void Initialize(CombatController owner, CombatContext context, CombatSkillSO skill, CombatSkillSlot slot, GrantedSkillFeatureBinding featureBinding)
    {
        Owner = owner;
        Context = context;
        Skill = skill;
        Slot = slot;
        SourceFeature = featureBinding.Feature;
        SourceEntry = featureBinding.SourceEntry;
        BoundAction = featureBinding.BoundAction;
        BoundPhaseIndex = featureBinding.BoundPhaseIndex;
    }

    public virtual void Tick(float deltaTime) { }

    public virtual void OnActionEnter(ActionNodeSO node, CombatActionSO action, bool isOwnerAction) { }

    public virtual void OnActionExit(ActionNodeSO node, CombatActionSO action, bool isOwnerAction) { }

    public virtual void BeforeIncomingHit(HitPipelineContext pipelineContext) { }

    public virtual bool TryResolveIncomingGuard(HitPipelineContext pipelineContext)
    {
        return false;
    }

    public virtual void AfterIncomingHit(HitPipelineResolveOutput output, HitPipelineContext pipelineContext) { }

    public virtual void Dispose() { }

    protected bool MatchesGrantedScope(CombatActionSO action, int phaseIndex)
    {
        if (BoundAction != null && action != BoundAction)
            return false;
        if (BoundPhaseIndex >= 0 && phaseIndex != BoundPhaseIndex)
            return false;
        return true;
    }

    protected bool MatchesGrantedAction(CombatActionSO action)
    {
        return BoundAction == null || action == BoundAction;
    }
}
