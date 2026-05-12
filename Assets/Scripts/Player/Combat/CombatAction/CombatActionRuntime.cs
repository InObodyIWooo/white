using UnityEngine;

// Instance runtime for an action.
public sealed class CombatActionRuntime : ICombatAction
{
    public CombatActionSO Data { get; }
    public int CurrentPhaseIndex => _phaseIndex;
    public CombatActionPhase CurrentPhase => Data != null ? Data.GetPhase(_phaseIndex) : null;

    private float _phaseElapsed;
    private float _endRequestElapsed;
    private int _phaseIndex;
    private bool _finished;
    private bool _chargeReachedFull;
    private bool _fullChargeBranchActive;

    public CombatActionRuntime(CombatActionSO data)
    {
        Data = data;
    }

    public bool CanStart(CombatContext ctx)
    {
        if (Data == null)
            return false;

        CombatActionPhase phase = Data.GetPhase(0);
        return MeetsRequirements(ctx, Data.startRequirements) &&
               CanAffordTransactions(ctx, Data.startTransactions, 1f, continuous: false) &&
               MeetsRequirements(ctx, phase != null ? phase.enterRequirements : null) &&
               CanAffordTransactions(ctx, phase != null ? phase.enterTransactions : null, 1f, continuous: false);
    }

    public void Start(CombatContext ctx)
    {
        _phaseElapsed = 0f;
        _endRequestElapsed = 0f;
        _phaseIndex = 0;
        _finished = false;
        _chargeReachedFull = false;
        _fullChargeBranchActive = false;
        CombatActionPhase phase = CurrentPhase;

        ctx.ActionTime = 0f;
        ctx.ActionPhaseIndex = _phaseIndex;
        ctx.ChainWindowOpen = false;
        ctx.CancelWindowOpen = false;
        ctx.HitboxOpen = false;
        ctx.MoveWindowOpen = phase != null && !phase.moveUseWindowEvents;
        ctx.BlockWindowOpen = false;
        ctx.ParryWindowOpen = false;
        ctx.ActionLocked = false;
        ctx.ActionEndRequested = false;
        ctx.CurrentAction = this;
        ctx.Controller.SetInvincible(false);
        if (!ApplyTransactions(ctx, Data.startTransactions, 1f, continuous: false, fallbackSourcePhase: phase, allowFailureFallback: false) ||
            !ApplyTransactions(ctx, phase != null ? phase.enterTransactions : null, 1f, continuous: false, fallbackSourcePhase: phase, allowFailureFallback: false))
        {
            _finished = true;
            return;
        }
        ApplyAnimatorPlaybackSpeed(ctx, Data, phase);
        ctx.Events.RaiseActionStart(new CombatActionEvent(this, ctx, _phaseIndex));
        ctx.Events.RaiseActionPhaseStart(new CombatActionPhaseEvent(this, ctx, _phaseIndex));
        ctx.Controller.PlayActionAnimation(Data);
        ctx.Player?.AnimDriver?.SetActionChargeFull(false);
        ApplyAnimatorFlagsForPhase(ctx, phase);
    }

    public void Tick(CombatContext ctx)
    {
        if (_finished || Data == null) return;

        CombatActionPhase phase = CurrentPhase;
        float deltaTime = Time.deltaTime;
        float phaseDeltaTime = ResolvePhaseDeltaTime(ctx, Data, phase, deltaTime);
        ApplyAnimatorPlaybackSpeed(ctx, Data, phase);

        _phaseElapsed += phaseDeltaTime;
        ctx.ActionTime = _phaseElapsed;
        TickEndRequestFallback(ctx, phase, phaseDeltaTime);
        if (_finished)
            return;
        TickPhaseSustain(ctx, phase, deltaTime);
    }

    public bool SetPhase(CombatContext ctx, int phaseIndex)
    {
        return TryTransitionToPhase(ctx, phaseIndex, CurrentPhase);
    }

    private bool TrySetPhaseDirect(CombatContext ctx, int phaseIndex)
    {
        return TrySetPhaseDirect(ctx, phaseIndex, activateFullChargeBranch: false);
    }

    private bool TrySetPhaseDirect(CombatContext ctx, int phaseIndex, bool activateFullChargeBranch)
    {
        if (_finished || Data == null) return false;
        if (!Data.IsValidPhaseIndex(phaseIndex)) return false;
        if (phaseIndex == _phaseIndex) return true;

        CombatActionPhase targetPhase = Data.GetPhase(phaseIndex);
        if (!MeetsRequirements(ctx, targetPhase != null ? targetPhase.enterRequirements : null))
            return false;
        if (!CanAffordTransactions(ctx, targetPhase != null ? targetPhase.enterTransactions : null, 1f, continuous: false))
            return false;
        if (!ApplyTransactions(ctx, targetPhase != null ? targetPhase.enterTransactions : null, 1f, continuous: false, fallbackSourcePhase: CurrentPhase, allowFailureFallback: false))
            return false;

        int previousPhaseIndex = _phaseIndex;
        ctx.Events.RaiseActionPhaseEnd(new CombatActionPhaseEvent(this, ctx, previousPhaseIndex));

        _phaseIndex = phaseIndex;
        _phaseElapsed = 0f;
        _endRequestElapsed = 0f;
        _chargeReachedFull = false;
        _fullChargeBranchActive |= activateFullChargeBranch;
        CombatActionPhase phase = CurrentPhase;

        ctx.ActionPhaseIndex = _phaseIndex;
        ctx.ActionTime = 0f;
        ctx.ChainWindowOpen = false;
        ctx.CancelWindowOpen = false;
        ctx.HitboxOpen = false;
        ctx.MoveWindowOpen = phase != null && !phase.moveUseWindowEvents;
        ctx.BlockWindowOpen = false;
        ctx.ParryWindowOpen = false;
        ctx.Controller.SetHitboxActive(false);
        ApplyAnimatorPlaybackSpeed(ctx, Data, phase);
        ApplyAnimatorFlagsForPhase(ctx, phase);
        ctx.Events.RaiseActionPhaseStart(new CombatActionPhaseEvent(this, ctx, _phaseIndex));
        return true;
    }

    public bool NextPhase(CombatContext ctx)
    {
        return SetPhase(ctx, _phaseIndex + 1);
    }

    public void Cancel(CombatContext ctx)
    {
        if (_finished) return;
        int endingPhaseIndex = _phaseIndex;
        _finished = true;
        _phaseIndex = 0;
        _phaseElapsed = 0f;
        _endRequestElapsed = 0f;
        _fullChargeBranchActive = false;
        ctx.HitboxOpen = false;
        ctx.MoveWindowOpen = false;
        ctx.BlockWindowOpen = false;
        ctx.ParryWindowOpen = false;
        ctx.ActionLocked = false;
        ctx.ActionEndRequested = false;
        ctx.ActionPhaseIndex = 0;
        ctx.Controller.SetHitboxActive(false);
        ctx.Controller.SetFacingLocked(false);
        ctx.Controller.SetInvincible(false);
        ctx.Player?.AnimDriver?.SetActionSustain(false);
        ctx.Player?.AnimDriver?.SetActionChargeFull(false);
        ctx.Player?.AnimDriver?.ResetActionPlaybackSpeed();
        ctx.Events.RaiseActionPhaseEnd(new CombatActionPhaseEvent(this, ctx, endingPhaseIndex));
        ctx.Events.RaiseActionEnd(new CombatActionEvent(this, ctx, endingPhaseIndex));
    }

    public bool IsFinished => _finished;

    public void MarkFinished(CombatContext ctx)
    {
        if (_finished) return;
        int endingPhaseIndex = _phaseIndex;
        _finished = true;
        _phaseIndex = 0;
        _phaseElapsed = 0f;
        _endRequestElapsed = 0f;
        _fullChargeBranchActive = false;
        ctx.HitboxOpen = false;
        ctx.ChainWindowOpen = false;
        ctx.CancelWindowOpen = false;
        ctx.MoveWindowOpen = false;
        ctx.BlockWindowOpen = false;
        ctx.ParryWindowOpen = false;
        ctx.ActionLocked = false;
        ctx.ActionEndRequested = false;
        ctx.ActionPhaseIndex = 0;
        ctx.Controller.SetHitboxActive(false);
        ctx.Controller.SetFacingLocked(false);
        ctx.Controller.SetInvincible(false);
        ctx.Player?.AnimDriver?.SetActionSustain(false);
        ctx.Player?.AnimDriver?.SetActionChargeFull(false);
        ctx.Player?.AnimDriver?.ResetActionPlaybackSpeed();
        ctx.Events.RaiseActionPhaseEnd(new CombatActionPhaseEvent(this, ctx, endingPhaseIndex));
        ctx.Events.RaiseActionEnd(new CombatActionEvent(this, ctx, endingPhaseIndex));
    }

    private void TickPhaseSustain(CombatContext ctx, CombatActionPhase phase, float deltaTime)
    {
        if (ctx == null || phase == null || ctx.ActionEndRequested)
            return;
        CombatController controller = ctx.Controller;
        if (controller == null)
            return;

        if (!ApplyTransactions(ctx, phase.sustainTransactions, deltaTime, continuous: true, fallbackSourcePhase: phase, allowFailureFallback: true))
            return;

        switch (phase.GetResolvedSustainMode())
        {
            case CombatPhaseSustainMode.None:
                return;

            case CombatPhaseSustainMode.Hold:
                if (!controller.IsCurrentActionInputHeld())
                    HandleSustainExit(ctx, phase, phase.onReleasePhase);
                return;

            case CombatPhaseSustainMode.Timed:
                if (_phaseElapsed >= Mathf.Max(0f, phase.sustainDuration))
                    HandleSustainExit(ctx, phase, phase.onTimeoutPhase);
                return;

            case CombatPhaseSustainMode.Charge:
                float chargeLimit = GetChargeLimit(ctx, phase);
                if (_phaseElapsed >= chargeLimit)
                {
                    if (!_chargeReachedFull)
                        _chargeReachedFull = true;

                    SyncChargeFullAnimatorFlag(ctx, phase);
                    HandleSustainExit(ctx, phase, phase.onFullChargePhase, activateFullChargeBranch: true);
                    return;
                }

                SyncChargeFullAnimatorFlag(ctx, phase);

                if (!controller.IsCurrentActionInputHeld())
                    HandleSustainExit(ctx, phase, phase.onReleasePhase);
                return;
        }
    }

    private void TickEndRequestFallback(CombatContext ctx, CombatActionPhase phase, float deltaTime)
    {
        if (ctx == null || !ctx.ActionEndRequested)
        {
            _endRequestElapsed = 0f;
            return;
        }

        float fallbackTime = phase != null ? Mathf.Max(0f, phase.endEventFallbackTime) : 0f;
        if (fallbackTime <= 0f)
            return;

        _endRequestElapsed += Mathf.Max(0f, deltaTime);
        if (_endRequestElapsed >= fallbackTime)
            MarkFinished(ctx);
    }

    private void HandleSustainExit(CombatContext ctx, CombatActionPhase phase, int nextPhaseIndex)
    {
        HandleSustainExit(ctx, phase, nextPhaseIndex, activateFullChargeBranch: false);
    }

    private void HandleSustainExit(CombatContext ctx, CombatActionPhase phase, int nextPhaseIndex, bool activateFullChargeBranch)
    {
        if (TryTransitionToPhase(ctx, nextPhaseIndex, phase, activateFullChargeBranch))
            return;
        if (ctx != null && ctx.ActionEndRequested)
            return;

        SyncChargeFullAnimatorFlag(ctx, CurrentPhase);

        if (!phase.requestEndIfNoTarget)
        {
            ctx.Player?.AnimDriver?.SetActionSustain(false);
            return;
        }

        if (!ctx.ActionEndRequested)
            ctx.Controller?.RequestActionEnd();
    }

    private bool TryTransitionToPhase(CombatContext ctx, int phaseIndex)
    {
        return TryTransitionToPhase(ctx, phaseIndex, CurrentPhase);
    }

    private bool TryTransitionToPhase(CombatContext ctx, int phaseIndex, CombatActionPhase fallbackSourcePhase)
    {
        return TryTransitionToPhase(ctx, phaseIndex, fallbackSourcePhase, activateFullChargeBranch: false);
    }

    private bool TryTransitionToPhase(
        CombatContext ctx,
        int phaseIndex,
        CombatActionPhase fallbackSourcePhase,
        bool activateFullChargeBranch)
    {
        if (_finished || Data == null)
            return false;

        if (TrySetPhaseDirect(ctx, phaseIndex, activateFullChargeBranch))
            return true;

        return TryTransitionToFallbackPhase(ctx, fallbackSourcePhase);
    }

    private bool TryTransitionToFallbackPhase(CombatContext ctx, CombatActionPhase fallbackSourcePhase)
    {
        if (_finished || Data == null || fallbackSourcePhase == null)
            return false;

        int fallbackPhaseIndex = fallbackSourcePhase.defaultPhase;
        if (fallbackPhaseIndex < 0)
        {
            RequestActionEndIfNeeded(ctx);
            return false;
        }

        if (fallbackPhaseIndex == _phaseIndex || !Data.IsValidPhaseIndex(fallbackPhaseIndex))
        {
            RequestActionEndIfNeeded(ctx);
            return false;
        }

        if (TrySetPhaseDirect(ctx, fallbackPhaseIndex))
            return true;

        RequestActionEndIfNeeded(ctx);
        return false;
    }

    private bool CanEnterPhase(CombatContext ctx, int phaseIndex)
    {
        if (_finished || Data == null)
            return false;
        if (phaseIndex < 0 || !Data.IsValidPhaseIndex(phaseIndex))
            return false;
        if (phaseIndex == _phaseIndex)
            return true;

        CombatActionPhase targetPhase = Data.GetPhase(phaseIndex);
        return MeetsRequirements(ctx, targetPhase != null ? targetPhase.enterRequirements : null) &&
               CanAffordTransactions(ctx, targetPhase != null ? targetPhase.enterTransactions : null, 1f, continuous: false);
    }

    private bool IsFullChargePhaseAvailable(CombatContext ctx, CombatActionPhase phase)
    {
        if (!_chargeReachedFull || phase == null)
            return false;

        return CanEnterPhase(ctx, phase.onFullChargePhase);
    }

    private bool ResolveChargeFullAnimatorFlag(CombatContext ctx, CombatActionPhase phase)
    {
        if (_fullChargeBranchActive)
            return true;

        return phase != null &&
               phase.GetResolvedSustainMode() == CombatPhaseSustainMode.Charge &&
               IsFullChargePhaseAvailable(ctx, phase);
    }

    private void SyncChargeFullAnimatorFlag(CombatContext ctx, CombatActionPhase phase)
    {
        ctx.Player?.AnimDriver?.SetActionChargeFull(ResolveChargeFullAnimatorFlag(ctx, phase));
    }

    private static bool MeetsRequirements(CombatContext ctx, CombatResourceRequirement[] requirements)
    {
        if (requirements == null || requirements.Length == 0)
            return true;

        CombatResourceBank resources = ctx != null && ctx.Player != null ? ctx.Player.Resources : null;
        if (resources == null)
            return false;

        for (int i = 0; i < requirements.Length; i++)
        {
            CombatResourceRequirement requirement = requirements[i];
            float current = resources.GetCurrent(requirement.resourceId);
            float threshold = Mathf.Max(0f, requirement.value);
            bool passed = requirement.comparison switch
            {
                CombatResourceComparisonOperator.GreaterOrEqual => current >= threshold,
                CombatResourceComparisonOperator.GreaterThan => current > threshold,
                CombatResourceComparisonOperator.LessOrEqual => current <= threshold,
                CombatResourceComparisonOperator.LessThan => current < threshold,
                _ => current >= threshold
            };

            if (!passed)
                return false;
        }

        return true;
    }

    private static bool CanAffordTransactions(
        CombatContext ctx,
        CombatResourceTransaction[] transactions,
        float deltaTime,
        bool continuous)
    {
        if (transactions == null || transactions.Length == 0)
            return true;

        CombatResourceBank resources = ctx != null && ctx.Player != null ? ctx.Player.Resources : null;
        if (resources == null)
            return false;

        for (int i = 0; i < transactions.Length; i++)
        {
            CombatResourceTransaction transaction = transactions[i];
            if (!RequiresUpfrontAffordability(transaction.operation))
                continue;

            float amount = ResolveTransactionAmount(transaction, deltaTime, continuous);
            if (amount <= 0f)
                continue;
            if (!resources.HasAmount(transaction.resourceId, amount))
                return false;
        }

        return true;
    }

    private bool ApplyTransactions(
        CombatContext ctx,
        CombatResourceTransaction[] transactions,
        float deltaTime,
        bool continuous,
        CombatActionPhase fallbackSourcePhase,
        bool allowFailureFallback)
    {
        if (transactions == null || transactions.Length == 0)
            return true;

        CombatResourceBank resources = ctx != null && ctx.Player != null ? ctx.Player.Resources : null;
        if (resources == null)
            return false;

        for (int i = 0; i < transactions.Length; i++)
        {
            CombatResourceTransaction transaction = transactions[i];
            float amount = ResolveTransactionAmount(transaction, deltaTime, continuous);
            if (amount <= 0f)
                continue;

            bool succeeded = transaction.operation switch
            {
                CombatResourceTransactionOperation.Gain => resources.Gain(transaction.resourceId, amount) > 0f,
                CombatResourceTransactionOperation.Consume => resources.TryConsume(transaction.resourceId, amount),
                CombatResourceTransactionOperation.DrainPerSecond => resources.TryConsume(transaction.resourceId, amount),
                _ => true
            };

            if (succeeded || transaction.operation == CombatResourceTransactionOperation.Gain)
                continue;

            if (allowFailureFallback && HandleTransactionFailure(ctx, transaction, fallbackSourcePhase))
                continue;

            return false;
        }

        return true;
    }

    private bool HandleTransactionFailure(CombatContext ctx, CombatResourceTransaction transaction, CombatActionPhase fallbackSourcePhase)
    {
        switch (transaction.insufficientPolicy)
        {
            case CombatResourceInsufficientPolicy.Ignore:
                return true;

            case CombatResourceInsufficientPolicy.ForceRelease:
                if (TryTransitionToFallbackPhase(ctx, fallbackSourcePhase))
                    return false;
                RequestActionEndIfNeeded(ctx);
                return false;

            case CombatResourceInsufficientPolicy.RequestActionEnd:
            case CombatResourceInsufficientPolicy.BlockEnter:
                if (TryTransitionToFallbackPhase(ctx, fallbackSourcePhase))
                    return false;
                RequestActionEndIfNeeded(ctx);
                return false;

            default:
                return false;
        }
    }

    private static void RequestActionEndIfNeeded(CombatContext ctx)
    {
        if (ctx != null && ctx.Controller != null && !ctx.ActionEndRequested)
            ctx.Controller.RequestActionEnd();
    }

    private static bool RequiresUpfrontAffordability(CombatResourceTransactionOperation operation)
    {
        return operation == CombatResourceTransactionOperation.Consume ||
               operation == CombatResourceTransactionOperation.DrainPerSecond;
    }

    private static float ResolveTransactionAmount(
        CombatResourceTransaction transaction,
        float deltaTime,
        bool continuous)
    {
        float value = Mathf.Max(0f, transaction.value);
        if (!continuous)
            return value;

        return value * Mathf.Max(0f, deltaTime);
    }

    private static float GetChargeLimit(CombatContext ctx, CombatActionPhase phase)
    {
        float duration = Mathf.Max(0f, phase != null ? phase.sustainDuration : 0f);
        if (duration <= 0f)
            return 0f;

        float chargeRate = 1f;
        CombatEntryController entries = ctx != null && ctx.Player != null ? ctx.Player.CombatEntries : null;
        if (entries != null)
        {
            CombatSkillSO activeSkill = ctx != null ? ctx.ActiveSkill : null;
            CombatActionSO currentAction = ctx != null && ctx.CurrentAction != null ? ctx.CurrentAction.Data : null;
            CombatEntryQuery query = entries.BuildQuery(ctx != null ? ctx.Controller : null, activeSkill, currentAction, phase);
            chargeRate = entries.GetResolvedStatValue(ActorStatId.ChargeTimeRate, query);
        }
        else
        {
            PlayerStatController statController = ctx != null && ctx.Player != null ? ctx.Player.StatController : null;
            chargeRate = statController != null ? statController.GetValue(ActorStatId.ChargeTimeRate) : 1f;
        }

        chargeRate = Mathf.Max(0.01f, chargeRate);
        return duration / chargeRate;
    }

    private static float ResolvePhaseDeltaTime(
        CombatContext ctx,
        CombatActionSO action,
        CombatActionPhase phase,
        float baseDeltaTime)
    {
        float deltaTime = Mathf.Max(0f, baseDeltaTime);
        if (!ShouldApplyAttackSpeed(action, phase))
            return deltaTime;

        return deltaTime * ResolveAttackSpeedRate(ctx, action, phase);
    }

    private static void ApplyAnimatorPlaybackSpeed(
        CombatContext ctx,
        CombatActionSO action,
        CombatActionPhase phase)
    {
        PlayerAnimatorDriver animatorDriver = ctx != null && ctx.Player != null ? ctx.Player.AnimDriver : null;
        if (animatorDriver == null)
            return;

        if (!ShouldApplyAttackSpeed(action, phase))
        {
            animatorDriver.SetActionPlaybackSpeed(1f);
            return;
        }

        animatorDriver.SetActionPlaybackSpeed(ResolveAttackSpeedRate(ctx, action, phase));
    }

    private static float ResolveAttackSpeedRate(
        CombatContext ctx,
        CombatActionSO action,
        CombatActionPhase phase)
    {
        CombatEntryController entries = ctx != null && ctx.Player != null ? ctx.Player.CombatEntries : null;
        if (entries != null)
        {
            CombatSkillSO activeSkill = ctx != null ? ctx.ActiveSkill : null;
            CombatEntryQuery query = entries.BuildQuery(ctx != null ? ctx.Controller : null, activeSkill, action, phase);
            return Mathf.Max(0.01f, entries.GetResolvedStatValue(ActorStatId.AttackSpeedRate, query));
        }

        PlayerStatController statController = ctx != null && ctx.Player != null ? ctx.Player.StatController : null;
        return Mathf.Max(0.01f, statController != null ? statController.GetValue(ActorStatId.AttackSpeedRate) : 1f);
    }

    private static bool ShouldApplyAttackSpeed(CombatActionSO action, CombatActionPhase phase)
    {
        if (action == null)
            return false;

        if (action.actionType != CombatActionType.Attack &&
            action.actionType != CombatActionType.Skill)
        {
            return false;
        }

        if (phase == null)
            return true;

        CombatPhaseSustainMode sustainMode = phase.GetResolvedSustainMode();
        return sustainMode != CombatPhaseSustainMode.Hold &&
               sustainMode != CombatPhaseSustainMode.Charge;
    }

    private void ApplyAnimatorFlagsForPhase(CombatContext ctx, CombatActionPhase phase)
    {
        bool sustainActive = phase != null && phase.GetResolvedSustainMode() != CombatPhaseSustainMode.None;
        ctx.Player?.AnimDriver?.SetActionSustain(sustainActive);
        ctx.Player?.AnimDriver?.SetActionChargeFull(ResolveChargeFullAnimatorFlag(ctx, phase));
    }
}
