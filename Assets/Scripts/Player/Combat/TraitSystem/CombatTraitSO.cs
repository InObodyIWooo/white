using UnityEngine;

public abstract class CombatTraitSO : ScriptableObject
{
    public virtual void Bind(CombatEventHub hub, CombatContext ctx)
    {
        if (hub == null) return;
        hub.ActionStarted += OnActionStarted;
        hub.ActionEnded += OnActionEnded;
        hub.ActionHit += OnActionHit;
        hub.TookHit += OnTookHit;
        hub.BlockSuccess += OnBlockSuccess;
        hub.ParrySuccess += OnParrySuccess;
    }

    public virtual void Unbind(CombatEventHub hub, CombatContext ctx)
    {
        if (hub == null) return;
        hub.ActionStarted -= OnActionStarted;
        hub.ActionEnded -= OnActionEnded;
        hub.ActionHit -= OnActionHit;
        hub.TookHit -= OnTookHit;
        hub.BlockSuccess -= OnBlockSuccess;
        hub.ParrySuccess -= OnParrySuccess;
    }

    protected virtual void OnActionStarted(CombatActionEvent evt) { }
    protected virtual void OnActionEnded(CombatActionEvent evt) { }
    protected virtual void OnActionHit(HitEvent evt) { }
    protected virtual void OnTookHit(HitEvent evt) { }
    protected virtual void OnBlockSuccess(BlockEvent evt) { }
    protected virtual void OnParrySuccess(ParryEvent evt) { }
}
