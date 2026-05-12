using System.Collections.Generic;
using UnityEngine;

public sealed class CombatController : MonoBehaviour, ICombatFacingProvider, IHitReactionReceiver, IHitStaggerResistanceProvider, IHitstunReceiver
{
    private const float DirectionInputThreshold = 0.5f;
    private const int SkillStarterPriority = 50;
    private const float InvalidBufferedInputTime = -999f;

    private enum LocomotionPriorityCommand
    {
        None = 0,
        Jump = 1,
        DashOrRoll = 2
    }

    private struct ComboSelection
    {
        public CombatActionSO Action;
        public ActionNodeSO Node;
        public CombatComboSO Combo;
        public int ComboIndex;
        public bool HasCombo;
    }

    private sealed class ComboBinding
    {
        public CombatComboSO Combo;
        public int Index;
        public CombatSkillSO OwnerSkill;
        public CombatSkillSlot OwnerSlot;
    }

    private sealed class ComboOwnerInfo
    {
        public CombatSkillSO OwnerSkill;
        public CombatSkillSlot OwnerSlot;
    }

    [Header("Data")]
    [SerializeField] private CombatComboSO lightCombo;
    [SerializeField] private CombatSkillSO skill1;
    [SerializeField] private CombatSkillSO skill2;
    [SerializeField] private DamageReceiver damageReceiver;
    [SerializeField] private bool useActionGraph = true;
    [SerializeField, Min(0.01f)] private float inputBufferWindow = 0.16f;
    [SerializeField, Min(0.01f)] private float locomotionBufferWindow = 0.3f;
    [SerializeField] private ActionNodeSO defaultAttackStarterNode;
    [SerializeField] private ActionNodeSO[] additionalStarterNodes;

    private PlayerContext _player;
    private StateMachine _sm;
    private CombatContext _ctx;
    private CombatEventHub _events;
    private ComboResolver _activeCombo;
    private CombatComboSO _activeComboData;
    private CombatTraitSystem _traits;
    private PlayerController _owner;

    private ICombatAction _currentAction;
    private CombatActionSO _pendingAction;
    private ActionCommandType _pendingActionCommand;
    private ActionCommandType _currentActionCommand;
    private CombatHitbox[] _hitboxes;
    private float _postChainTimer;
    private bool _currentActionHasHit;
    private readonly CombatCommandBuffer _commandBuffer = new();
    private readonly ActionGraphResolver _graphResolver = new();
    private readonly List<ActionNodeSO> _graphStarters = new();
    private readonly Dictionary<CombatActionSO, ActionNodeSO> _actionNodeLookup = new();
    private readonly List<ActionNodeSO> _runtimeGraphNodes = new();
    private readonly Dictionary<CombatActionSO, List<ComboBinding>> _comboBindings = new();
    private readonly Dictionary<CombatComboSO, ActionNodeSO> _comboEntryNodeLookup = new();
    private readonly Dictionary<CombatComboSO, ComboOwnerInfo> _comboOwnerLookup = new();
    private readonly List<ActionTransitionSO> _comboGraphTransitionBuffer = new(8);
    private readonly List<CombatComboSO> _comboGraphStartComboBuffer = new(4);
    private readonly Dictionary<CombatSkillSO, CombatSkillRuntime> _skillRuntimeLookup = new();
    private readonly List<CombatSkillRuntime> _skillRuntimeList = new();
    private readonly List<GrantedSkillFeatureBinding> _grantedSkillFeatureBuffer = new(8);
    private readonly Dictionary<string, ActionNodeSO> _counterNodeRuntimeLookup = new();
    private ActionNodeSO _currentNode;
    private ActionNodeSO _pendingNode;
    private ActionNodeSO _postActionSourceNode;
    private bool _postActionSourceHadHit;
    private float _postActionSourceTime = -1f;
    private ActionNodeSO _counterShortNode;
    private ActionNodeSO _counterLongNode;
    private float _bufferedJumpPressedTime = InvalidBufferedInputTime;
    private float _bufferedDashPressedTime = InvalidBufferedInputTime;
    private float _combatInputClock;
    private float _nextAttackHoldRepeatTime = InvalidBufferedInputTime;
    private CombatComboSO _attackHoldRepeatCombo;
    private bool _hasPendingComboAdvanceState;
    private CombatComboSO _pendingComboAdvanceCombo;
    private int _pendingComboAdvanceIndex;
    public CombatContext Context => _ctx;
    public CombatEventHub Events => _events;
    public bool HasAction => _currentAction != null;
    public bool HasPendingAction => _pendingAction != null;
    public CombatSkillSO Skill1 => skill1;
    public CombatSkillSO Skill2 => skill2;
    public CombatSkillSO ActiveSkill => _ctx != null ? _ctx.ActiveSkill : null;
    public CombatEntryController EntryController => _ctx != null && _ctx.Player != null ? _ctx.Player.CombatEntries : null;
    public CombatComboSO LightCombo => lightCombo;
    public CombatComboSO CurrentComboData => _activeComboData;
    public CombatActionSO CurrentActionData => _currentAction?.Data;
    public int CurrentActionPhaseIndex => _currentAction is CombatActionRuntime runtime ? runtime.CurrentPhaseIndex : 0;
    public CombatActionPhase CurrentActionPhase => _currentAction is CombatActionRuntime runtime ? runtime.CurrentPhase : null;
    public bool UseActionGraph => useActionGraph;
    public ActionGraphDebugSnapshot LastGraphDebugSnapshot => _graphResolver.LastDebugSnapshot;
    public int FacingSign => _ctx != null && _ctx.Player != null && _ctx.Player.Facing < 0 ? -1 : 1;
    public float CurrentStaggerResistance
    {
        get
        {
            CombatActionSO action = _currentAction?.Data;
            if (action == null)
                return 0f;

            float resistance = Mathf.Max(0f, action.staggerResistance);
            if (resistance <= 0f)
                return 0f;

            if (action.actionType == CombatActionType.Block)
            {
                bool guardWindowActive = _ctx != null && (_ctx.ParryWindowOpen || _ctx.BlockWindowOpen);
                if (!guardWindowActive)
                    return 0f;
            }

            return resistance;
        }
    }

    public void Initialize(PlayerContext player, StateMachine sm, PlayerController owner)
    {
        _player = player;
        _sm = sm;
        _owner = owner;
        _events = new CombatEventHub();
        _ctx = new CombatContext(player, sm, this, _events);
        _ctx.KnockbackDecay = player != null && player.Config != null ? player.Config.deceleration : 30f;
        _activeCombo = null;
        _activeComboData = null;
        _currentActionHasHit = false;
        _pendingActionCommand = ActionCommandType.None;
        _currentActionCommand = ActionCommandType.None;
        _commandBuffer.Clear();
        _bufferedJumpPressedTime = InvalidBufferedInputTime;
        _bufferedDashPressedTime = InvalidBufferedInputTime;
        _combatInputClock = 0f;
        _nextAttackHoldRepeatTime = InvalidBufferedInputTime;
        _attackHoldRepeatCombo = null;
        _hasPendingComboAdvanceState = false;
        _pendingComboAdvanceCombo = null;
        _pendingComboAdvanceIndex = 0;
        _currentNode = null;
        _pendingNode = null;
        ClearPostActionTransitionSource();
        _counterShortNode = null;
        _counterLongNode = null;

        _traits = GetComponent<CombatTraitSystem>();
        _traits?.Bind(_events, _ctx);

        if (damageReceiver == null)
            damageReceiver = GetComponentInChildren<DamageReceiver>(true);

        _hitboxes = GetComponentsInChildren<CombatHitbox>(true);
        foreach (var hb in _hitboxes)
            hb.SetOwner(this);

        _sm.Register(new CombatState(sm, player, this));
        _sm.Register(new HitstunState(sm, player, this));
        RebuildSkillRuntimes();
        RebuildActionGraph();
        RefreshSkillCooldownDefinitions();
    }

    private void OnDisable()
    {
        _traits?.Unbind(_events, _ctx);
        DisposeSkillRuntimes();
        ReleaseRuntimeGraphNodes();
        SetInvincible(false);
    }

    public void Tick()
    {
        if (_player == null || _sm == null)
            return;

        UpdateCommandBuffer();
        bool injectedAttackPress = TryInjectAttackHoldRepeat();
        TickSkillRuntimes();

        if (useActionGraph)
        {
            TickActionGraphMode();
            return;
        }

        bool attackPressed = _player.Input.AttackPressed || injectedAttackPress;
        IState currentState = _sm.Current;
        if (!ShouldPauseCombatTimers(currentState))
        {
            TickComboTimers();
            TickCounterWindow();
        }

        if (currentState is HitstunState || currentState is LedgeGrabState || currentState is RollState || currentState is BackstepState || currentState is DashState || currentState is DeadState)
            return;

        if (TryApplyLocomotionPriority(inCombatState: _sm.Current is CombatState))
            return;

        if (attackPressed && TryStartCounterAction())
            return;

        if (_ctx != null && (_ctx.ActionLocked || _ctx.ActionEndRequested))
            return;

        bool inCombat = _sm.Current is CombatState;
        bool canCancel = !inCombat || _ctx.CancelWindowOpen;

        if (_player.Input.Skill1Pressed && canCancel && TryStartSkill(skill1, inCombat, 0))
            return;

        if (_player.Input.Skill2Pressed && canCancel && TryStartSkill(skill2, inCombat, 1))
            return;

        if (attackPressed)
            HandleAttack();
    }

    public void FixedTick()
    {
        if (_ctx == null || _ctx.Player == null || _ctx.Player.Motor == null || _sm == null)
            return;

        if (_sm.Current is CombatState)
            return;

        ApplyExternalKnockback();
    }

    private void UpdateCommandBuffer()
    {
        if (_player == null || _player.Input == null)
            return;

        float rawNow = Time.unscaledTime;
        TickLocomotionPriorityBuffer(rawNow);

        bool pauseCommandAging = _sm != null && ShouldPauseCombatTimers(_sm.Current);
        if (!pauseCommandAging)
            _combatInputClock += Mathf.Max(0f, Time.unscaledDeltaTime);

        _commandBuffer.Tick(
            _combatInputClock,
            _player.Input.AttackPressed,
            _player.Input.AttackHeld,
            _player.Input.Skill1Pressed,
            _player.Input.Skill1Held,
            _player.Input.Skill2Pressed,
            _player.Input.Skill2Held);
    }

    private void TickSkillRuntimes()
    {
        if (_skillRuntimeList.Count == 0)
            return;

        float dt = Time.deltaTime;
        for (int i = 0; i < _skillRuntimeList.Count; i++)
            _skillRuntimeList[i].Tick(dt);
    }

    private void TickActionGraphMode()
    {
        IState currentState = _sm.Current;
        if (!ShouldPauseCombatTimers(currentState))
        {
            TickComboTimers();
            TickCounterWindow();
        }

        if (currentState is HitstunState || currentState is LedgeGrabState || currentState is RollState || currentState is BackstepState || currentState is DashState || currentState is DeadState)
            return;

        if (TryApplyLocomotionPriority(inCombatState: _sm.Current is CombatState))
            return;

        if (_ctx == null || _ctx.ActionLocked || _ctx.ActionEndRequested)
            return;

        if (TryStartCounterAction())
            return;

        bool inCombat = _sm.Current is CombatState;
        bool sourceActionEnded = false;
        float sourceActionEndElapsed = 0f;
        ActionNodeSO transitionSource = _currentNode;
        if (transitionSource == null && TryGetPostActionTransitionSource(out ActionNodeSO postSource, out float elapsed))
        {
            transitionSource = postSource;
            sourceActionEnded = true;
            sourceActionEndElapsed = elapsed;
        }

        bool lastActionHit = sourceActionEnded ? _postActionSourceHadHit : _currentActionHasHit;
        ActionGraphQueryContext query = BuildGraphQuery(inCombat, sourceActionEnded, sourceActionEndElapsed, lastActionHit);
        bool hasDecision = _graphResolver.TryResolve(transitionSource, _graphStarters, in query, out ActionGraphDecision decision);
        if (hasDecision &&
            TryResolveComboGraphStartTransition(decision.TargetNode, in query, out ActionGraphDecision comboStartDecision))
        {
            ActionCommandType consume = comboStartDecision.ConsumeCommand != ActionCommandType.None
                ? comboStartDecision.ConsumeCommand
                : decision.ConsumeCommand;
            decision = new ActionGraphDecision(comboStartDecision.TargetNode, comboStartDecision.Transition, consume);
        }

        if ((!hasDecision || decision.Transition == null) &&
            TryResolveComboGraphTransition(in query, out ActionGraphDecision comboDecision))
        {
            decision = comboDecision;
            hasDecision = true;
        }

        if (!hasDecision)
        {
            TryStartGraphComboContinuation(inCombat);
            return;
        }

        if (decision.TargetNode == null)
            return;

        // If no explicit transition matched, prefer combo continuation on Attack before using starter fallback.
        if (decision.Transition == null && TryStartGraphComboContinuation(inCombat))
            return;

        CombatActionSO previewAction = ResolvePreviewAction(decision.TargetNode, query.InputDirection);
        if (!CanStartAction(previewAction))
            return;
        if (IsSkillCommandOnCooldown(decision.ConsumeCommand))
            return;

        if (!TryConsumeBufferedCommand(decision.ConsumeCommand))
            return;

        QueueNode(decision.TargetNode, inCombat, decision.ConsumeCommand);
    }

    private bool TryResolveComboGraphStartTransition(
        ActionNodeSO starterNode,
        in ActionGraphQueryContext query,
        out ActionGraphDecision decision)
    {
        decision = default;
        if (!TryCollectStarterEntryCombos(starterNode, query.InputDirection, _comboGraphStartComboBuffer))
            return false;

        bool found = false;
        int bestPriority = int.MinValue;
        ActionGraphDecision best = default;
        for (int i = 0; i < _comboGraphStartComboBuffer.Count; i++)
        {
            CombatComboSO combo = _comboGraphStartComboBuffer[i];
            if (!IsComboValid(combo))
                continue;
            if (!combo.TryCollectGraphTransitions(-1, _comboGraphTransitionBuffer))
                continue;

            string sourceId = BuildComboTransitionSourceId(combo, -1);
            if (!_graphResolver.TryResolveExternalTransitions(sourceId, _comboGraphTransitionBuffer, in query, out ActionGraphDecision candidate))
                continue;
            if (candidate.Transition == null)
                continue;

            int priority = candidate.Transition.priority;
            if (!found || priority > bestPriority)
            {
                found = true;
                bestPriority = priority;
                best = candidate;
            }
        }

        if (!found)
            return false;

        decision = best;
        return true;
    }

    private bool TryCollectStarterEntryCombos(ActionNodeSO starterNode, CombatInputDirection inputDirection, List<CombatComboSO> output)
    {
        if (output == null)
            return false;

        output.Clear();
        if (starterNode == null)
            return false;

        if (IsComboValid(starterNode.combo))
        {
            if (TryResolveComboEntry(starterNode.combo, starterNode.comboEntryIndex, inputDirection, out CombatComboSO resolvedCombo, out _, out _))
            {
                AddUniqueCombo(output, resolvedCombo);
                return output.Count > 0;
            }

            AddUniqueCombo(output, starterNode.combo);
            return output.Count > 0;
        }

        if (starterNode.action == null)
            return false;

        if (!_comboBindings.TryGetValue(starterNode.action, out List<ComboBinding> bindings) || bindings == null || bindings.Count == 0)
            return false;

        CombatSkillSO ownerSkill = starterNode.ownerSkill;
        if (ownerSkill != null)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                ComboBinding binding = bindings[i];
                if (binding.OwnerSkill != ownerSkill)
                    continue;
                AddUniqueCombo(output, binding.Combo);
            }
        }

        for (int i = 0; i < bindings.Count; i++)
        {
            ComboBinding binding = bindings[i];
            if (ownerSkill != null && binding.OwnerSkill != null && binding.OwnerSkill != ownerSkill)
                continue;
            AddUniqueCombo(output, binding.Combo);
        }

        return output.Count > 0;
    }

    private static void AddUniqueCombo(List<CombatComboSO> output, CombatComboSO combo)
    {
        if (output == null || combo == null)
            return;
        if (!output.Contains(combo))
            output.Add(combo);
    }

    private bool TryResolveComboGraphTransition(in ActionGraphQueryContext query, out ActionGraphDecision decision)
    {
        decision = default;
        if (_activeCombo == null || !_activeCombo.HasCombo)
            return false;

        CombatComboSO combo = _activeCombo.CurrentCombo;
        if (combo == null)
            return false;

        int comboIndex = _activeCombo.CurrentIndex;
        if (!combo.TryCollectGraphTransitions(comboIndex, _comboGraphTransitionBuffer))
            return false;

        string sourceId = BuildComboTransitionSourceId(combo, comboIndex);
        return _graphResolver.TryResolveExternalTransitions(sourceId, _comboGraphTransitionBuffer, in query, out decision);
    }

    private static string BuildComboTransitionSourceId(CombatComboSO combo, int comboIndex)
    {
        string comboName = combo != null ? combo.name : "None";
        return $"Combo:{comboName}[{comboIndex}]";
    }

    private ActionGraphQueryContext BuildGraphQuery(bool inCombatState, bool sourceActionEnded, float sourceActionEndElapsed, bool lastActionHit)
    {
        float now = _combatInputClock;
        bool attackPressed = IsBufferedCommand(ActionCommandType.Attack);
        bool skill1Pressed = IsBufferedCommand(ActionCommandType.Skill1);
        bool skill2Pressed = IsBufferedCommand(ActionCommandType.Skill2);
        float attackHold = _commandBuffer.GetHoldDuration(ActionCommandType.Attack, now);
        float skill1Hold = _commandBuffer.GetHoldDuration(ActionCommandType.Skill1, now);
        float skill2Hold = _commandBuffer.GetHoldDuration(ActionCommandType.Skill2, now);
        bool allowStarterTransitions = !inCombatState || (_ctx != null && _ctx.CancelWindowOpen);

        return new ActionGraphQueryContext(
            _ctx,
            inCombatState,
            allowStarterTransitions,
            sourceActionEnded,
            sourceActionEndElapsed,
            lastActionHit,
            GetAttackInputDirection(),
            attackPressed,
            skill1Pressed,
            skill2Pressed,
            attackHold,
            skill1Hold,
            skill2Hold);
    }

    private bool TryGetPostActionTransitionSource(out ActionNodeSO node, out float elapsed)
    {
        node = null;
        elapsed = 0f;
        if (_postActionSourceNode == null || _postActionSourceTime < 0f)
            return false;

        float maxBuffer = GetMaxPostActionBuffer(_postActionSourceNode);
        if (maxBuffer <= 0f)
        {
            ClearPostActionTransitionSource();
            return false;
        }

        elapsed = _postActionSourceTime;
        if (elapsed > maxBuffer)
        {
            ClearPostActionTransitionSource();
            return false;
        }

        node = _postActionSourceNode;
        return true;
    }

    private void TryPrimePostActionTransitionSource(ActionNodeSO finishedNode, bool finishedActionHit)
    {
        if (finishedNode == null)
        {
            ClearPostActionTransitionSource();
            return;
        }

        float maxBuffer = GetMaxPostActionBuffer(finishedNode);
        if (maxBuffer <= 0f)
        {
            ClearPostActionTransitionSource();
            return;
        }

        _postActionSourceNode = finishedNode;
        _postActionSourceHadHit = finishedActionHit;
        _postActionSourceTime = 0f;
    }

    private void ClearPostActionTransitionSource()
    {
        _postActionSourceNode = null;
        _postActionSourceHadHit = false;
        _postActionSourceTime = -1f;
    }

    private static float GetMaxPostActionBuffer(ActionNodeSO node)
    {
        if (node == null || node.transitions == null || node.transitions.Length == 0)
            return 0f;

        float maxBuffer = 0f;
        for (int i = 0; i < node.transitions.Length; i++)
        {
            ActionTransitionSO transition = node.transitions[i];
            if (transition == null || !transition.allowAfterSourceActionEnd)
                continue;

            maxBuffer = Mathf.Max(maxBuffer, Mathf.Max(0f, transition.postActionBufferTime));
        }

        return maxBuffer;
    }

    private CombatActionSO ResolvePreviewAction(ActionNodeSO node, CombatInputDirection inputDirection)
    {
        if (node == null)
            return null;

        if (IsComboValid(node.combo) &&
            TryResolveComboEntry(node.combo, node.comboEntryIndex, inputDirection, out _, out _, out CombatActionSO comboAction))
        {
            return comboAction;
        }

        return node.action;
    }

    private bool TryStartGraphComboContinuation(bool inCombatState)
    {
        if (_ctx == null)
            return false;
        if (_pendingAction != null)
            return false;
        if (_activeCombo == null || !_activeCombo.HasCombo)
            return false;
        if (!IsBufferedCommand(ActionCommandType.Attack))
            return false;

        bool allowByChainWindow = inCombatState && _ctx.ChainWindowOpen && CanChainCurrent();
        bool allowByPostBuffer = _postChainTimer > 0f;
        if (!allowByChainWindow && !allowByPostBuffer)
            return false;

        CombatInputDirection inputDirection = GetAttackInputDirection();
        CombatActionSO next = _activeCombo.PeekNext(inputDirection);
        if (!CanStartAction(next))
            return false;
        if (!TryConsumeBufferedCommand(ActionCommandType.Attack))
            return false;

        CombatComboSO comboBeforeAdvance = _activeCombo.CurrentCombo;
        int indexBeforeAdvance = _activeCombo.CurrentIndex;
        next = _activeCombo.AdvanceNext(inputDirection);
        if (next == null)
            return false;
        RecordPendingComboAdvanceState(comboBeforeAdvance, indexBeforeAdvance);

        ClearPostActionTransitionSource();
        CombatComboSO currentCombo = _activeCombo.CurrentCombo;
        CombatSkillSO ownerSkill = ResolveOwnerSkillForCombo(currentCombo);
        ActionNodeSO nextNode = ResolveNodeForAction(next, ownerSkill);
        if (nextNode == null)
            nextNode = ResolveEntryNodeForCombo(currentCombo);
        if (nextNode == null)
            nextNode = _currentNode;

        _pendingNode = nextNode;
        _pendingAction = next;
        _pendingActionCommand = ActionCommandType.Attack;
        _activeComboData = currentCombo;
        _postChainTimer = 0f;

        if (!(_sm.Current is CombatState))
            _sm.ChangeState<CombatState>();
        return true;
    }

    private bool IsBufferedCommand(ActionCommandType command)
    {
        return _commandBuffer.HasBufferedPress(command, _combatInputClock, inputBufferWindow);
    }

    private bool TryConsumeBufferedCommand(ActionCommandType command)
    {
        if (command == ActionCommandType.None)
            return true;
        return _commandBuffer.TryConsumePress(command, _combatInputClock, inputBufferWindow);
    }

    private void TickLocomotionPriorityBuffer(float now)
    {
        if (_player == null || _player.Input == null)
            return;

        if (_player.Input.JumpPressed)
            _bufferedJumpPressedTime = now;
        if (_player.Input.DashOrRollPressed)
            _bufferedDashPressedTime = now;

        float window = Mathf.Max(0.01f, locomotionBufferWindow);
        if (now - _bufferedJumpPressedTime > window)
            _bufferedJumpPressedTime = InvalidBufferedInputTime;
        if (now - _bufferedDashPressedTime > window)
            _bufferedDashPressedTime = InvalidBufferedInputTime;
    }

    private bool TryGetLocomotionPriorityCommand(out LocomotionPriorityCommand command)
    {
        command = LocomotionPriorityCommand.None;
        if (_player == null || _sm == null)
            return false;

        IState currentState = _sm.Current;
        if (currentState is HitstunState || currentState is DeadState || currentState is LedgeGrabState)
            return false;

        float now = Time.unscaledTime;
        float window = Mathf.Max(0.01f, locomotionBufferWindow);
        bool jumpBuffered = now - _bufferedJumpPressedTime <= window;
        bool dashBuffered = now - _bufferedDashPressedTime <= window;

        if (jumpBuffered && !CanExecuteJumpPriorityCommand())
            jumpBuffered = false;
        if (dashBuffered && !CanExecuteDashOrRollPriorityCommand())
            dashBuffered = false;

        if (!jumpBuffered && !dashBuffered)
            return false;

        if (jumpBuffered && dashBuffered)
        {
            command = _bufferedDashPressedTime >= _bufferedJumpPressedTime
                ? LocomotionPriorityCommand.DashOrRoll
                : LocomotionPriorityCommand.Jump;
            return true;
        }

        command = dashBuffered
            ? LocomotionPriorityCommand.DashOrRoll
            : LocomotionPriorityCommand.Jump;
        return true;
    }

    private bool CanExecuteJumpPriorityCommand()
    {
        if (_player == null || _player.Sensors == null)
            return false;

        if (_player.Sensors.IsGrounded)
            return true;
        if (_player.CoyoteTimer > 0f)
            return true;
        if (_player.Sensors.IsTouchingWall || _player.WallCoyoteTimer > 0f)
            return true;
        return _player.ExtraJumpsRemaining > 0;
    }

    private bool CanExecuteDashOrRollPriorityCommand()
    {
        if (_player == null || _player.Sensors == null)
            return false;

        bool grounded = _player.Sensors.IsGrounded;
        return grounded
            ? _player.RollCooldownTimer <= 0f
            : _player.DashCooldownTimer <= 0f;
    }

    private void ConsumeLocomotionPriorityCommand(LocomotionPriorityCommand command)
    {
        switch (command)
        {
            case LocomotionPriorityCommand.Jump:
                _bufferedJumpPressedTime = InvalidBufferedInputTime;
                break;
            case LocomotionPriorityCommand.DashOrRoll:
                _bufferedDashPressedTime = InvalidBufferedInputTime;
                break;
            default:
                _bufferedJumpPressedTime = InvalidBufferedInputTime;
                _bufferedDashPressedTime = InvalidBufferedInputTime;
                break;
        }
    }

    private void ApplyLocomotionPriorityOutsideCombat(LocomotionPriorityCommand command)
    {
        if (_player == null || _player.Sensors == null || _player.Input == null || _sm == null)
            return;

        switch (command)
        {
            case LocomotionPriorityCommand.Jump:
                if (_player.Config != null)
                    _player.JumpBufferTimer = Mathf.Max(_player.JumpBufferTimer, _player.Config.jumpBufferTime);
                break;

            case LocomotionPriorityCommand.DashOrRoll:
                bool grounded = _player.Sensors.IsGrounded;
                if (grounded && _player.RollCooldownTimer <= 0f)
                {
                    if (Mathf.Abs(_player.Input.Move.x) > 0.2f)
                        _sm.ChangeState<RollState>();
                    else
                        _sm.ChangeState<BackstepState>();
                }
                else if (!grounded && _player.DashCooldownTimer <= 0f && _player.CanUseAirDash())
                {
                    _sm.ChangeState<DashState>();
                }
                break;
        }
    }

    private void RecordPendingComboAdvanceState(CombatComboSO combo, int comboIndex)
    {
        if (!IsComboValid(combo))
        {
            ClearPendingComboAdvanceState();
            return;
        }

        _hasPendingComboAdvanceState = true;
        _pendingComboAdvanceCombo = combo;
        _pendingComboAdvanceIndex = Mathf.Max(0, comboIndex);
    }

    private void RestorePendingComboAdvanceState(bool refreshPostChainTimer)
    {
        if (!_hasPendingComboAdvanceState)
            return;

        if (_activeCombo != null && IsComboValid(_pendingComboAdvanceCombo))
        {
            _activeCombo.SetState(_pendingComboAdvanceCombo, _pendingComboAdvanceIndex);
            _activeComboData = _activeCombo.CurrentCombo;
        }

        if (refreshPostChainTimer)
            _postChainTimer = Mathf.Max(_postChainTimer, GetComboBufferTime());

        ClearPendingComboAdvanceState();
    }

    private void ClearPendingComboAdvanceState()
    {
        _hasPendingComboAdvanceState = false;
        _pendingComboAdvanceCombo = null;
        _pendingComboAdvanceIndex = 0;
    }

    public bool HasLocomotionPriorityInput()
    {
        return TryGetLocomotionPriorityCommand(out _);
    }

    public bool ConsumeCombatBufferedInputForLocomotion(out bool jumpRequested, out bool dashOrRollRequested)
    {
        jumpRequested = false;
        dashOrRollRequested = false;
        if (!TryGetLocomotionPriorityCommand(out LocomotionPriorityCommand command))
            return false;

        ConsumeLocomotionPriorityCommand(command);
        jumpRequested = command == LocomotionPriorityCommand.Jump;
        dashOrRollRequested = command == LocomotionPriorityCommand.DashOrRoll;
        _commandBuffer.ClearBufferedPresses();

        bool inCombatState = _sm != null && _sm.Current is CombatState;
        if (!inCombatState || _currentAction == null)
        {
            ClearQueuedCombatTransitions(clearPostChainTimer: false, clearPostActionSource: false);
            return true;
        }

        if (_ctx != null && !_ctx.ActionLocked && _ctx.CancelWindowOpen)
        {
            ClearQueuedCombatTransitions(clearPostChainTimer: false, clearPostActionSource: false);
            RequestEndCurrentAction();
            return true;
        }

        return true;
    }

    private bool TryApplyLocomotionPriority(bool inCombatState)
    {
        if (!TryGetLocomotionPriorityCommand(out LocomotionPriorityCommand command))
            return false;

        if (!inCombatState)
        {
            _commandBuffer.ClearBufferedPresses();
            ClearQueuedCombatTransitions(clearPostChainTimer: false, clearPostActionSource: false);
            ApplyLocomotionPriorityOutsideCombat(command);
            ConsumeLocomotionPriorityCommand(command);
            return true;
        }

        _commandBuffer.ClearBufferedPresses();

        if (_currentAction == null)
        {
            ClearQueuedCombatTransitions(clearPostChainTimer: false, clearPostActionSource: false);
            return true;
        }

        if (_ctx == null || _ctx.ActionLocked || !_ctx.CancelWindowOpen)
            return true;

        ClearQueuedCombatTransitions(clearPostChainTimer: false, clearPostActionSource: false);
        RequestEndCurrentAction();
        return true;
    }

    private void ClearQueuedCombatTransitions(bool clearPostChainTimer = true, bool clearPostActionSource = true)
    {
        bool hadPendingAttack = _pendingAction != null && _pendingActionCommand == ActionCommandType.Attack;
        bool shouldRestoreComboAdvance = hadPendingAttack && _hasPendingComboAdvanceState;

        _pendingAction = null;
        _pendingNode = null;
        _pendingActionCommand = ActionCommandType.None;
        if (clearPostChainTimer)
            _postChainTimer = 0f;
        else if (shouldRestoreComboAdvance)
            RestorePendingComboAdvanceState(refreshPostChainTimer: true);
        else
            ClearPendingComboAdvanceState();

        if (clearPostChainTimer)
            ClearPendingComboAdvanceState();
        if (clearPostActionSource)
            ClearPostActionTransitionSource();
    }

    private void QueueNode(ActionNodeSO node, bool inCombat, ActionCommandType triggerCommand)
    {
        if (node == null)
            return;
        ClearPostActionTransitionSource();

        CombatInputDirection inputDirection = GetAttackInputDirection();
        if (!TryResolveNodeSelection(node, inputDirection, out ComboSelection selection))
            return;

        if (inCombat && _currentAction != null && _ctx != null && _ctx.CancelWindowOpen)
            CancelAction();

        ClearPendingComboAdvanceState();
        _pendingNode = selection.Node;
        _pendingAction = selection.Action;
        _pendingActionCommand = ResolvePendingActionCommand(triggerCommand, selection.Node, selection.Action);
        _postChainTimer = 0f;
        ApplyComboSelection(selection);

        if (!(_sm.Current is CombatState))
            _sm.ChangeState<CombatState>();
    }

    private bool IsSkillCommandOnCooldown(ActionCommandType command)
    {
        if (_player == null || _player.Cooldowns == null)
            return false;

        string cooldownId = command switch
        {
            ActionCommandType.Skill1 => PlayerCooldownIds.Skill1,
            ActionCommandType.Skill2 => PlayerCooldownIds.Skill2,
            _ => null
        };

        if (string.IsNullOrEmpty(cooldownId))
            return false;

        return _player.Cooldowns.IsOnCooldown(cooldownId);
    }

    private void StartSkillCooldownFromCommand(ActionCommandType command, CombatActionSO action)
    {
        if (_player == null || _player.Cooldowns == null || action == null)
            return;

        string cooldownId = command switch
        {
            ActionCommandType.Skill1 => PlayerCooldownIds.Skill1,
            ActionCommandType.Skill2 => PlayerCooldownIds.Skill2,
            _ => null
        };

        if (string.IsNullOrEmpty(cooldownId))
            return;

        _player.Cooldowns.Start(cooldownId, Mathf.Max(0f, action.cooldown));
    }

    private bool TryResolveNodeSelection(ActionNodeSO node, CombatInputDirection inputDirection, out ComboSelection selection)
    {
        selection = default;
        if (node == null)
            return false;

        ActionNodeSO selectedNode = node;
        if (node.combo != null && node.combo.actions != null && node.combo.actions.Length > 0)
        {
            if (!TryResolveComboEntry(node.combo, node.comboEntryIndex, inputDirection, out CombatComboSO combo, out int comboIndex, out CombatActionSO action))
                return false;

            CombatSkillSO ownerSkill = node.ownerSkill != null ? node.ownerSkill : ResolveOwnerSkillForCombo(combo);
            ActionNodeSO actionNode = ResolveNodeForAction(action, ownerSkill);
            selectedNode = actionNode ?? ResolveEntryNodeForCombo(combo) ?? node;

            selection.Action = action;
            selection.Node = selectedNode;
            selection.Combo = combo;
            selection.ComboIndex = comboIndex;
            selection.HasCombo = true;
            return true;
        }

        if (node.action == null)
            return false;

        ActionNodeSO resolved = ResolveNodeForAction(node.action, node.ownerSkill);
        selection.Action = node.action;
        selection.Node = resolved ?? node;
        return true;
    }

    private static bool TryResolveComboEntry(
        CombatComboSO combo,
        int entryIndex,
        CombatInputDirection inputDirection,
        out CombatComboSO resolvedCombo,
        out int resolvedIndex,
        out CombatActionSO action)
    {
        resolvedCombo = null;
        resolvedIndex = 0;
        action = null;
        if (combo == null || combo.actions == null || combo.actions.Length == 0)
            return false;

        ComboResolver resolver = new ComboResolver(combo);
        if (entryIndex >= 0)
        {
            if (!resolver.SetState(combo, entryIndex))
                return false;
            action = resolver.CurrentAction;
        }
        else
        {
            action = resolver.GetFirst(inputDirection);
        }

        resolvedCombo = resolver.CurrentCombo;
        resolvedIndex = resolver.CurrentIndex;
        return resolvedCombo != null && action != null;
    }

    private void ApplyComboSelection(ComboSelection selection)
    {
        if (selection.HasCombo)
        {
            BeginCombo(selection.Combo, selection.ComboIndex);
            return;
        }

        CombatSkillSO ownerSkill = selection.Node != null ? selection.Node.ownerSkill : null;
        if (TryResolveComboBinding(selection.Action, ownerSkill, out ComboBinding binding))
        {
            BeginCombo(binding.Combo, binding.Index);
            return;
        }

        _activeCombo = null;
        _activeComboData = null;
    }

    public void SetSkills(CombatSkillSO skill1, CombatSkillSO skill2)
    {
        this.skill1 = skill1;
        this.skill2 = skill2;
        ClearPendingComboAdvanceState();
        RebuildSkillRuntimes();
        RebuildActionGraph();
        RefreshSkillCooldownDefinitions();
    }

    public void RefreshEntryRuntimeBindings()
    {
        if (_ctx == null)
            return;

        RebuildSkillRuntimes();
    }

    public void SetCombo(CombatComboSO combo)
    {
        lightCombo = combo;
        _activeCombo = null;
        _activeComboData = null;
        _postChainTimer = 0f;
        ResetAttackHoldRepeatState();
        ClearPendingComboAdvanceState();
        RebuildActionGraph();
    }

    private void HandleAttack()
    {
        bool inCombat = _sm.Current is CombatState;
        CombatInputDirection attackDirection = GetAttackInputDirection();
        if (inCombat && _ctx.ChainWindowOpen && CanChainCurrent() && _activeCombo != null && _activeCombo.HasCombo)
        {
            if (_pendingAction != null)
                return;

            CombatActionSO next = _activeCombo.PeekNext(attackDirection);
            if (next != null && CanStartAction(next))
            {
                ClearPostActionTransitionSource();
                CombatComboSO comboBeforeAdvance = _activeCombo.CurrentCombo;
                int indexBeforeAdvance = _activeCombo.CurrentIndex;
                _pendingAction = _activeCombo.AdvanceNext(attackDirection);
                if (_pendingAction != null)
                    RecordPendingComboAdvanceState(comboBeforeAdvance, indexBeforeAdvance);
                _pendingActionCommand = ActionCommandType.Attack;
                CombatComboSO currentCombo = _activeCombo.CurrentCombo;
                _activeComboData = currentCombo;
                CombatSkillSO ownerSkill = ResolveOwnerSkillForCombo(currentCombo);
                _pendingNode = ResolveNodeForAction(_pendingAction, ownerSkill) ?? ResolveEntryNodeForCombo(currentCombo);
                _postChainTimer = 0f;
            }

            return;
        }

        if (inCombat)
            return;

        if (TryStartBufferedNext(attackDirection))
            return;

        if (!(_sm.Current is CombatState))
            TryStartLightCombo();
    }

    private void QueueAction(CombatActionSO action)
    {
        if (action == null) return;

        ClearPostActionTransitionSource();
        ClearPendingComboAdvanceState();
        _pendingAction = action;
        _pendingActionCommand = ResolvePendingActionCommand(ActionCommandType.None, null, action);
        if (!(_sm.Current is CombatState))
            _sm.ChangeState<CombatState>();
    }

    public bool TryStartPending()
    {
        if (_pendingAction == null) return false;

        var runtime = new CombatActionRuntime(_pendingAction);
        if (!runtime.CanStart(_ctx))
        {
            bool pendingAttack = _pendingActionCommand == ActionCommandType.Attack;
            _pendingAction = null;
            _pendingNode = null;
            _pendingActionCommand = ActionCommandType.None;
            if (pendingAttack && _hasPendingComboAdvanceState)
                RestorePendingComboAdvanceState(refreshPostChainTimer: true);
            else
                ClearPendingComboAdvanceState();
            return false;
        }

        _currentAction = runtime;
        _pendingAction = null;
        _currentActionCommand = _pendingActionCommand;
        _pendingActionCommand = ActionCommandType.None;
        ClearPendingComboAdvanceState();
        _currentActionHasHit = false;
        _currentNode = _pendingNode;
        ClearPostActionTransitionSource();
        _pendingNode = null;
        if (_ctx != null)
        {
            _ctx.CurrentNode = _currentNode;
            if (useActionGraph)
            {
                CombatSkillSO resolvedActiveSkill = _currentNode != null ? _currentNode.ownerSkill : null;
                if (_currentActionCommand == ActionCommandType.Skill1)
                    resolvedActiveSkill = skill1;
                else if (_currentActionCommand == ActionCommandType.Skill2)
                    resolvedActiveSkill = skill2;

                _ctx.ActiveSkill = resolvedActiveSkill;
                if (runtime.Data != null && runtime.Data.actionType == CombatActionType.Block)
                {
                    _ctx.ActiveGuardSkill = _ctx.ActiveSkill;
                    _ctx.ActiveGuardFeature = ResolveGuardFeatureForSkill(_ctx.ActiveSkill);
                }
                else if (_ctx.ActiveGuardSkill != null && _ctx.ActiveGuardSkill != _ctx.ActiveSkill)
                {
                    _ctx.ActiveGuardSkill = null;
                    _ctx.ActiveGuardFeature = null;
                }
            }
        }

        NotifyFeatureActionEnter(_currentNode, runtime.Data);
        runtime.Start(_ctx);
        if (runtime.IsFinished)
        {
            ActionNodeSO exitedNode = _currentNode;
            CombatActionSO exitedAction = runtime.Data;
            _currentAction = null;
            _currentActionCommand = ActionCommandType.None;
            _currentActionHasHit = false;
            _currentNode = null;
            if (_ctx != null)
            {
                _ctx.CurrentNode = null;
                _ctx.ActiveSkill = null;
                if (exitedAction != null && exitedAction.actionType == CombatActionType.Block)
                {
                    _ctx.ActiveGuardSkill = null;
                    _ctx.ActiveGuardFeature = null;
                }
            }

            NotifyFeatureActionExit(exitedNode, exitedAction);
            return false;
        }

        StartSkillCooldownFromCommand(_currentActionCommand, runtime.Data);
        return true;
    }

    public void TickAction()
    {
        if (_currentAction == null) return;

        _currentAction.Tick(_ctx);
        if (_currentAction.IsFinished)
        {
            ClearCurrentAction();
            return;
        }
    }

    public void CancelAction()
    {
        if (_currentAction == null) return;
        ActionNodeSO exitedNode = _currentNode;
        CombatActionSO exitedAction = _currentAction.Data;
        if (_currentAction.Data != null && _currentAction.Data.actionType == CombatActionType.Block)
        {
            _ctx.ActiveGuardSkill = null;
            _ctx.ActiveGuardFeature = null;
        }
        _ctx.ActiveSkill = null;
        _currentAction.Cancel(_ctx);
        _currentAction = null;
        _currentActionCommand = ActionCommandType.None;
        _currentActionHasHit = false;
        _currentNode = null;
        ClearPostActionTransitionSource();
        if (_ctx != null)
            _ctx.CurrentNode = null;
        NotifyFeatureActionExit(exitedNode, exitedAction);
    }

    private void RequestEndCurrentAction()
    {
        if (_currentAction == null || _ctx == null) return;
        if (_ctx.ActionEndRequested) return;

        _ctx.ActionEndRequested = true;
        _ctx.ChainWindowOpen = false;
        _ctx.CancelWindowOpen = false;
        _ctx.HitboxOpen = false;
        SetHitboxActive(false);
        _ctx.Player?.AnimDriver?.SetActionSustain(false);
    }

    public void PlayActionAnimation(CombatActionSO action)
    {
        if (_player?.AnimDriver == null || action == null) return;

        switch (action.actionType)
        {
            case CombatActionType.Attack:
                _player.AnimDriver.TriggerAttack(action.animationId);
                break;
            case CombatActionType.Skill:
            case CombatActionType.Block:
                _player.AnimDriver.TriggerSkill(action.animationId);
                break;
        }
    }

    public void SetHitboxActive(bool active)
    {
        if (_currentAction == null) return;

        CombatActionPhase phase = CurrentActionPhase;
        if (phase == null) return;

        SetHitboxActive(active, phase.attackData);
    }

    public void SetHitboxActive(bool active, AttackData data)
    {
        if (_hitboxes == null || _hitboxes.Length == 0) return;

        foreach (var hb in _hitboxes)
        {
            if (active) hb.Activate(data, this);
            else hb.Deactivate();
        }
    }

    public void ResetHitboxHitCache()
    {
        if (_hitboxes == null || _hitboxes.Length == 0)
            return;

        for (int i = 0; i < _hitboxes.Length; i++)
            _hitboxes[i]?.ResetHitCache();
    }

    public void SetChainWindowOpen(bool open)
    {
        if (_ctx == null) return;
        if (_currentAction != null && _currentAction.Data != null && !_currentAction.Data.allowChain) return;
        _ctx.ChainWindowOpen = open;
    }

    public void SetCancelWindowOpen(bool open)
    {
        if (_ctx == null) return;
        _ctx.CancelWindowOpen = open;
    }

    public void SetMoveWindowOpen(bool open)
    {
        if (_ctx == null) return;
        _ctx.MoveWindowOpen = open;
    }

    public void SetBlockWindowOpen(bool open)
    {
        if (_ctx == null) return;
        _ctx.BlockWindowOpen = open;
    }

    public void SetParryWindowOpen(bool open)
    {
        if (_ctx == null) return;
        _ctx.ParryWindowOpen = open;
    }

    public void SetActionLocked(bool locked)
    {
        if (_ctx == null) return;
        _ctx.ActionLocked = locked;
    }

    public void SetInvincible(bool value)
    {
        if (damageReceiver == null)
            return;
        damageReceiver.Invincible = value;
    }

    public void SetActionPhase(int phaseIndex)
    {
        if (_currentAction is CombatActionRuntime runtime)
            runtime.SetPhase(_ctx, phaseIndex);
    }

    public void NextActionPhase()
    {
        if (_currentAction is CombatActionRuntime runtime)
            runtime.NextPhase(_ctx);
    }

    public void OpenCounterWindow(CombatActionSO action, float duration)
    {
        OpenCounterWindow(action, null, duration, 0f);
    }

    public void OpenCounterWindow(CombatActionSO shortPressAction, CombatActionSO longPressAction, float duration, float longPressThreshold)
    {
        OpenCounterWindow(shortPressAction, longPressAction, null, duration, longPressThreshold);
    }

    public void OpenCounterWindow(
        CombatActionSO shortPressAction,
        CombatActionSO longPressAction,
        ActionTransitionSO transition,
        float duration,
        float longPressThreshold)
    {
        if (_ctx == null || duration <= 0f)
            return;

        bool hasShortTarget = shortPressAction != null || (transition != null && transition.targetNode != null);
        bool hasLongTarget = longPressAction != null;
        if (!hasShortTarget && !hasLongTarget)
            return;

        CombatSkillSO ownerSkill = _ctx.ActiveGuardSkill;
        _ctx.CounterShortAction = shortPressAction;
        _ctx.CounterLongAction = longPressAction;
        _ctx.CounterAction = shortPressAction != null ? shortPressAction : longPressAction;
        _ctx.CounterTransition = transition;
        _ctx.CounterLongHoldThreshold = Mathf.Max(0f, longPressThreshold);
        _ctx.CounterWindowTimer = duration;
        _ctx.CounterWindowOpen = true;
        _counterShortNode = ResolveCounterTargetNode(transition, shortPressAction, ownerSkill);
        _counterLongNode = ResolveCounterTargetNode(null, longPressAction, ownerSkill);
    }

    public void MarkActionFinishedFromEvent()
    {
        if (_currentAction is CombatActionRuntime runtime)
            runtime.MarkFinished(_ctx);
    }

    public void RequestActionEnd()
    {
        RequestEndCurrentAction();
    }

    public void SetFacingLocked(bool locked)
    {
        if (_player?.FacingComponent == null) return;
        _player.FacingComponent.LockFacing = locked;
    }

    public void NotifyHit(HitEvent hit)
    {
        if (_currentAction != null)
            _currentActionHasHit = true;
        _events?.RaiseActionHit(hit);
    }

    public void RequestHitstun(float duration)
    {
        if (_ctx == null) return;
        if (_sm != null && _sm.Current is DeadState) return;
        if (duration <= 0f) return;

        bool alreadyInHitstun = _sm != null && _sm.Current is HitstunState;
        _ctx.HitstunTimer = Mathf.Max(_ctx.HitstunTimer, duration);

        if (alreadyInHitstun)
        {
            _ctx.Player?.AnimDriver?.TriggerHit();
            return;
        }

        _sm.ChangeState<HitstunState>();
    }

    public void RequestHitReaction(HitReactionRequest request)
    {
        if (_sm != null && _sm.Current is DeadState)
            return;

        if (request.InterruptCurrentAction && _currentAction != null)
            CancelAction();

        if (request.HitstunDuration > 0f)
            RequestHitstun(request.HitstunDuration);
    }

    public bool IsCurrentActionInputHeld()
    {
        if (_player?.Input == null)
            return false;

        switch (_currentActionCommand)
        {
            case ActionCommandType.Attack:
                return _player.Input.AttackHeld;
            case ActionCommandType.Skill1:
                return _player.Input.Skill1Held;
            case ActionCommandType.Skill2:
                return _player.Input.Skill2Held;
        }

        if (_ctx != null)
        {
            if (_ctx.ActiveSkill == skill1) return _player.Input.Skill1Held;
            if (_ctx.ActiveSkill == skill2) return _player.Input.Skill2Held;
        }

        CombatActionSO action = _currentAction?.Data;
        if (action == null)
            return false;

        if (action != null && action.actionType == CombatActionType.Attack)
            return _player.Input.AttackHeld;
        if (action != null && (action.actionType == CombatActionType.Skill || action.actionType == CombatActionType.Block))
            return _player.Input.Skill1Held || _player.Input.Skill2Held;

        return false;
    }

    private bool CanChainCurrent()
    {
        return _currentAction != null && _currentAction.Data != null && _currentAction.Data.allowChain;
    }

    private bool TryInjectAttackHoldRepeat()
    {
        if (_player == null || _player.Input == null)
        {
            ResetAttackHoldRepeatState();
            return false;
        }

        if (!_player.Input.AttackHeld || !_commandBuffer.IsHeld(ActionCommandType.Attack))
        {
            ResetAttackHoldRepeatState();
            return false;
        }

        CombatComboSO combo = ResolveAttackHoldRepeatCombo();
        if (combo == null || !combo.allowHoldRepeat)
        {
            ResetAttackHoldRepeatState();
            return false;
        }

        float now = _combatInputClock;
        if (_player.Input.AttackPressed || _attackHoldRepeatCombo != combo || _nextAttackHoldRepeatTime < 0f)
        {
            ArmAttackHoldRepeat(combo, now);
            return false;
        }

        if (now < _nextAttackHoldRepeatTime)
            return false;

        if (IsBufferedCommand(ActionCommandType.Attack))
            return false;

        _commandBuffer.InjectPress(ActionCommandType.Attack, now);
        _nextAttackHoldRepeatTime = now + Mathf.Max(0.01f, combo.holdRepeatInterval);
        return true;
    }

    private CombatComboSO ResolveAttackHoldRepeatCombo()
    {
        if (_activeComboData == null)
            return null;

        if (_currentActionCommand == ActionCommandType.Attack)
            return _activeComboData;
        if (_pendingActionCommand == ActionCommandType.Attack)
            return _activeComboData;
        if (_pendingAction != null && _pendingAction.actionType == CombatActionType.Attack)
            return _activeComboData;
        if (_currentAction != null && _currentAction.Data != null && _currentAction.Data.actionType == CombatActionType.Attack)
            return _activeComboData;
        if (_postChainTimer > 0f)
            return _activeComboData;

        return null;
    }

    private void ArmAttackHoldRepeat(CombatComboSO combo, float now)
    {
        _attackHoldRepeatCombo = combo;
        float heldDuration = _commandBuffer.GetHoldDuration(ActionCommandType.Attack, now);
        float delay = Mathf.Max(0f, combo != null ? combo.holdRepeatInitialDelay : 0f);
        _nextAttackHoldRepeatTime = now + Mathf.Max(0f, delay - heldDuration);
    }

    private void ResetAttackHoldRepeatState()
    {
        _nextAttackHoldRepeatTime = InvalidBufferedInputTime;
        _attackHoldRepeatCombo = null;
    }

    /// <summary>
    ///  根据action的条件以及人物状态来确定是否可执行
    /// </summary>
    private bool CanStartAction(CombatActionSO action)
    {
        if (action == null || _player == null) return false;
        IState currentState = _sm.Current;
        if (currentState is LedgeGrabState || currentState is RollState || currentState is BackstepState || currentState is DashState || currentState is DeadState) return false;
        if (!MatchesInputDirection(action.inputDirection)) return false;

        switch (action.condition)
        {
            case CombatActionCondition.GroundOnly:
                if (!_player.Sensors.IsGrounded)
                    return false;
                break;
            case CombatActionCondition.AirOnly:
                if (_player.Sensors.IsGrounded)
                    return false;
                break;
        }

        if (_ctx == null)
            return true;

        var runtime = new CombatActionRuntime(action);
        return runtime.CanStart(_ctx);
    }

    private bool MatchesInputDirection(CombatInputDirection direction)
    {
        if (_player == null || _player.Input == null) return false;

        float y = ResolveVerticalInputIntent();
        switch (direction)
        {
            case CombatInputDirection.Up:
                return y >= DirectionInputThreshold;
            case CombatInputDirection.Down:
                return y <= -DirectionInputThreshold;
            case CombatInputDirection.Neutral:
                return Mathf.Abs(y) < DirectionInputThreshold;
            default:
                return true;
        }
    }

    private CombatInputDirection GetAttackInputDirection()
    {
        if (_player == null || _player.Input == null) return CombatInputDirection.Any;

        float y = ResolveVerticalInputIntent();
        if (y >= DirectionInputThreshold) return CombatInputDirection.Up;
        if (y <= -DirectionInputThreshold) return CombatInputDirection.Down;
        return CombatInputDirection.Neutral;
    }

    private float ResolveVerticalInputIntent()
    {
        if (_player == null || _player.Input == null)
            return 0f;

        bool upHeld = _player.Input.UpHeld;
        bool downHeld = _player.Input.DownHeld;
        if (upHeld && !downHeld)
            return 1f;
        if (downHeld && !upHeld)
            return -1f;

        return _player.Input.Move.y;
    }

    private void ClearCurrentAction()
    {
        CombatActionSO finishedData = _currentAction?.Data;
        ActionNodeSO finishedNode = _currentNode;
        bool finishedActionHit = _currentActionHasHit;
        _currentAction = null;
        _currentActionCommand = ActionCommandType.None;
        _currentActionHasHit = false;
        _currentNode = null;
        if (_ctx != null)
        {
            _ctx.CurrentNode = null;
            _ctx.ActionEndRequested = false;
        }

        NotifyFeatureActionExit(finishedNode, finishedData);

        if (useActionGraph)
        {
            TryPrimePostActionTransitionSource(finishedNode, finishedActionHit);
            if (_ctx != null)
            {
                if (finishedData != null && finishedData.actionType == CombatActionType.Block)
                {
                    _ctx.ActiveGuardSkill = null;
                    _ctx.ActiveGuardFeature = null;
                }

                if (_pendingAction == null)
                    _ctx.ActiveSkill = null;
            }

            if (!ShouldKeepComboChain(finishedData))
            {
                _activeCombo = null;
                _activeComboData = null;
                _postChainTimer = 0f;
                return;
            }

            if (_pendingAction != null)
            {
                _postChainTimer = 0f;
                return;
            }

            _postChainTimer = GetComboBufferTime();
            return;
        }

        if (!ShouldKeepComboChain(finishedData))
        {
            _ctx.ActiveSkill = null;
            if (finishedData != null && finishedData.actionType == CombatActionType.Block)
            {
                _ctx.ActiveGuardSkill = null;
                _ctx.ActiveGuardFeature = null;
            }
            _activeCombo = null;
            _activeComboData = null;
            _postChainTimer = 0f;
            return;
        }

        if (_pendingAction != null)
        {
            _postChainTimer = 0f;
            return;
        }
        _postChainTimer = GetComboBufferTime();
    }

    private bool TryStartBufferedNext(CombatInputDirection inputDirection)
    {
        if (_postChainTimer <= 0f || _activeCombo == null || !_activeCombo.HasCombo)
            return false;

        CombatActionSO next = _activeCombo.PeekNext(inputDirection);
        if (next == null)
        {
            _postChainTimer = 0f;
            return false;
        }

        if (!CanStartAction(next))
            return false;

        CombatComboSO comboBeforeAdvance = _activeCombo.CurrentCombo;
        int indexBeforeAdvance = _activeCombo.CurrentIndex;
        _pendingAction = _activeCombo.AdvanceNext(inputDirection);
        if (_pendingAction != null)
            RecordPendingComboAdvanceState(comboBeforeAdvance, indexBeforeAdvance);
        _pendingActionCommand = ActionCommandType.Attack;
        CombatComboSO currentCombo = _activeCombo.CurrentCombo;
        _activeComboData = currentCombo;
        CombatSkillSO ownerSkill = ResolveOwnerSkillForCombo(currentCombo);
        _pendingNode = ResolveNodeForAction(_pendingAction, ownerSkill) ?? ResolveEntryNodeForCombo(currentCombo);
        _postChainTimer = 0f;
        _sm.ChangeState<CombatState>();
        return true;
    }

    private bool ShouldKeepComboChain(CombatActionSO action)
    {
        if (action == null) return false;
        if (!action.allowChain) return false;
        return _activeCombo != null && _activeCombo.HasCombo;
    }


    private void TickComboTimers()
    {
        if (_postChainTimer > 0f)
            _postChainTimer = Mathf.Max(0f, _postChainTimer - Time.deltaTime);

        if (_postActionSourceNode != null && _postActionSourceTime >= 0f)
            _postActionSourceTime += Time.deltaTime;
    }

    /// <summary>
    /// 获取combo缓冲窗口时间
    /// </summary>
    private float GetComboBufferTime()
    {
        if (_activeComboData == null) return 0f;
        return Mathf.Max(0f, _activeComboData.chainBufferTime);
    }

    private bool TryStartSkill(CombatSkillSO skill, bool inCombat, int slotIndex)
    {
        if (skill == null) return false;

        string cooldownId = PlayerCooldownIds.SkillSlot(slotIndex);
        if (!string.IsNullOrEmpty(cooldownId) && _player != null && _player.Cooldowns.IsOnCooldown(cooldownId))
            return false;

        CombatActionSO start = skill.action;
        CombatComboSO combo = skill.combo;
        CombatInputDirection inputDirection = GetAttackInputDirection();
        ComboResolver startResolver = null;
        if (combo != null && combo.actions != null && combo.actions.Length > 0)
        {
            startResolver = new ComboResolver(combo);
            if (start == null)
                start = startResolver.PeekFirst(inputDirection);
        }

        if (start == null || !CanStartAction(start)) return false;
        if (inCombat && _ctx.CancelWindowOpen)
            CancelAction();

        ClearPendingComboAdvanceState();
        if (combo != null && combo.actions != null && combo.actions.Length > 0 && startResolver != null)
        {
            BeginCombo(combo);
            CombatActionSO comboStart = _activeCombo.PeekFirst(inputDirection);
            if (comboStart == start)
            {
                _pendingAction = _activeCombo.GetFirst(inputDirection);
                CombatComboSO currentCombo = _activeCombo.CurrentCombo;
                _activeComboData = currentCombo;
                _pendingNode = ResolveNodeForAction(_pendingAction, skill) ?? ResolveEntryNodeForCombo(currentCombo);
            }
            else
            {
                _activeCombo = null;
                _activeComboData = null;
                _pendingAction = start;
                _pendingNode = ResolveNodeForAction(start, skill);
            }
        }
        else
        {
            _activeCombo = null;
            _activeComboData = null;
            _pendingAction = start;
            _pendingNode = ResolveNodeForAction(start, skill);
        }
        _pendingActionCommand = slotIndex == 0 ? ActionCommandType.Skill1 : ActionCommandType.Skill2;

        _ctx.ActiveSkill = skill;
        if (start.actionType == CombatActionType.Block)
        {
            _ctx.ActiveGuardSkill = skill;
            _ctx.ActiveGuardFeature = ResolveGuardFeatureForSkill(skill);
        }

        _postChainTimer = 0f;
        if (!(_sm.Current is CombatState))
            _sm.ChangeState<CombatState>();
        return true;
    }

    private void RefreshSkillCooldownDefinitions()
    {
        if (_player == null)
            return;

        _player.Cooldowns.Configure(PlayerCooldownIds.Skill1, ResolveSkillCooldownDefinition(skill1));
        _player.Cooldowns.Configure(PlayerCooldownIds.Skill2, ResolveSkillCooldownDefinition(skill2));
    }

    private static float ResolveSkillCooldownDefinition(CombatSkillSO skill)
    {
        if (skill == null)
            return 0f;

        CombatActionSO start = skill.action;
        if (start == null && skill.combo != null && skill.combo.actions != null && skill.combo.actions.Length > 0)
            start = skill.combo.actions[0];
        if (start == null && skill.starterNode != null)
        {
            start = skill.starterNode.action;
            if (start == null && skill.starterNode.combo != null && skill.starterNode.combo.actions != null && skill.starterNode.combo.actions.Length > 0)
                start = skill.starterNode.combo.actions[0];
        }
        if (start == null)
        {
            ActionNodeSO overrideStarter = skill.groundAttackStarterNode != null ? skill.groundAttackStarterNode : skill.airAttackStarterNode;
            if (overrideStarter != null)
            {
                start = overrideStarter.action;
                if (start == null && overrideStarter.combo != null && overrideStarter.combo.actions != null && overrideStarter.combo.actions.Length > 0)
                    start = overrideStarter.combo.actions[0];
            }
        }

        return start != null ? Mathf.Max(0f, start.cooldown) : 0f;
    }

    private void TryStartLightCombo()
    {
        CombatComboSO combo = SelectAttackCombo();
        if (combo == null)
            return;

        BeginCombo(combo);
        CombatInputDirection inputDirection = GetAttackInputDirection();

        CombatActionSO first = _activeCombo.PeekFirst(inputDirection);
        if (first == null || !CanStartAction(first))
        {
            _activeCombo = null;
            _activeComboData = null;
            return;
        }

        _ctx.ActiveSkill = null;
        ClearPendingComboAdvanceState();
        _pendingAction = _activeCombo.GetFirst(inputDirection);
        _pendingActionCommand = ActionCommandType.Attack;
        CombatComboSO currentCombo = _activeCombo.CurrentCombo;
        _activeComboData = currentCombo;
        _pendingNode = ResolveNodeForAction(_pendingAction, ownerSkill: null) ?? ResolveEntryNodeForCombo(currentCombo);
        _postChainTimer = 0f;
        _sm.ChangeState<CombatState>();
    }

    private void BeginCombo(CombatComboSO combo)
    {
        BeginCombo(combo, 0);
    }

    private void BeginCombo(CombatComboSO combo, int startIndex)
    {
        if (!IsComboValid(combo))
        {
            _activeCombo = null;
            _activeComboData = null;
            return;
        }

        ComboResolver resolver = new ComboResolver(combo);
        if (!resolver.SetState(combo, startIndex))
        {
            _activeCombo = null;
            _activeComboData = null;
            return;
        }

        _activeCombo = resolver;
        _activeComboData = resolver.CurrentCombo;
    }

    private CombatComboSO SelectAttackCombo()
    {
        CombatComboSO best = null;
        int bestPriority = int.MinValue;
        bool inAir = _player != null && !_player.Sensors.IsGrounded;

        TrySelectSkillCombo(skill1, inAir, ref best, ref bestPriority);
        TrySelectSkillCombo(skill2, inAir, ref best, ref bestPriority);

        if (best != null) return best;
        return lightCombo;
    }

    private void TrySelectSkillCombo(CombatSkillSO skill, bool inAir, ref CombatComboSO best, ref int bestPriority)
    {
        if (skill == null) return;
        CombatComboSO candidate = inAir ? skill.airAttackCombo : skill.groundAttackCombo;
        if (candidate == null) return;
        if (skill.attackOverridePriority < bestPriority) return;

        best = candidate;
        bestPriority = skill.attackOverridePriority;
    }

    private void TickCounterWindow()
    {
        if (_ctx == null || !_ctx.CounterWindowOpen) return;
        _ctx.CounterWindowTimer = Mathf.Max(0f, _ctx.CounterWindowTimer - Time.deltaTime);
        if (_ctx.CounterWindowTimer <= 0f)
            CloseCounterWindow();
    }

    private static bool ShouldPauseCombatTimers(IState state)
    {
        return state is RollState || state is BackstepState || state is DashState;
    }

    private void CloseCounterWindow()
    {
        if (_ctx == null) return;
        _ctx.CounterWindowOpen = false;
        _ctx.CounterWindowTimer = 0f;
        _ctx.CounterAction = null;
        _ctx.CounterShortAction = null;
        _ctx.CounterLongAction = null;
        _ctx.CounterTransition = null;
        _ctx.CounterLongHoldThreshold = 0f;
        _counterShortNode = null;
        _counterLongNode = null;
    }

    private bool TryStartCounterAction()
    {
        if (_ctx == null || !_ctx.CounterWindowOpen)
            return false;

        if (!IsBufferedCommand(ActionCommandType.Attack))
            return false;

        float holdDuration = _commandBuffer.GetHoldDuration(ActionCommandType.Attack, _combatInputClock);
        CombatActionSO selectedAction = _ctx.CounterShortAction != null ? _ctx.CounterShortAction : _ctx.CounterAction;
        ActionNodeSO selectedNode = _counterShortNode;
        bool hasLongCounterTarget = _ctx.CounterLongAction != null || _counterLongNode != null;

        if (hasLongCounterTarget && holdDuration >= _ctx.CounterLongHoldThreshold)
        {
            if (_ctx.CounterLongAction != null)
                selectedAction = _ctx.CounterLongAction;
            if (_counterLongNode != null)
                selectedNode = _counterLongNode;
        }

        if (_ctx.CounterTransition != null)
        {
            bool inCombatState = _sm.Current is CombatState;
            ActionGraphQueryContext query = BuildGraphQuery(inCombatState, sourceActionEnded: false, sourceActionEndElapsed: 0f, lastActionHit: _currentActionHasHit);
            if (!ActionGraphResolver.EvaluateTransitionConditions(
                    _ctx.CounterTransition,
                    in query,
                    out _,
                    out _))
            {
                return false;
            }
        }

        if (selectedNode != null)
        {
            CombatInputDirection inputDirection = GetAttackInputDirection();
            if (!TryResolveNodeSelection(selectedNode, inputDirection, out ComboSelection selection))
                return false;
            if (selection.Action == null || !CanStartAction(selection.Action))
                return false;
            if (!TryConsumeBufferedCommand(ActionCommandType.Attack))
                return false;

            bool inCombatFromNode = _sm.Current is CombatState;
            if (inCombatFromNode && _currentAction != null)
                CancelAction();

            ClearPostActionTransitionSource();
            _activeCombo = null;
            _activeComboData = null;
            ClearPendingComboAdvanceState();
            _pendingNode = selection.Node;
            _pendingAction = selection.Action;
            _pendingActionCommand = ActionCommandType.Attack;
            _postChainTimer = 0f;
            ApplyComboSelection(selection);
            CloseCounterWindow();
            if (!(_sm.Current is CombatState))
                _sm.ChangeState<CombatState>();
            return true;
        }

        if (selectedAction == null || !CanStartAction(selectedAction))
            return false;
        if (!TryConsumeBufferedCommand(ActionCommandType.Attack))
            return false;

        bool inCombat = _sm.Current is CombatState;
        if (inCombat && _currentAction != null)
            CancelAction();

        _activeCombo = null;
        _activeComboData = null;
        ClearPendingComboAdvanceState();
        _pendingAction = selectedAction;
        _pendingActionCommand = ActionCommandType.Attack;
        _pendingNode = selectedNode;
        CloseCounterWindow();
        if (!(_sm.Current is CombatState))
            _sm.ChangeState<CombatState>();
        return true;
    }

    private void RebuildSkillRuntimes()
    {
        DisposeSkillRuntimes();
        if (_ctx == null)
            return;

        HashSet<int> registeredBindingKeys = new HashSet<int>();
        RegisterSkillRuntime(skill1, CombatSkillSlot.Slot1, registeredBindingKeys);
        RegisterSkillRuntime(skill2, CombatSkillSlot.Slot2, registeredBindingKeys);
        RegisterLightComboRuntime(lightCombo, registeredBindingKeys);
        RegisterUnownedActionGraphRuntime(registeredBindingKeys);
    }

    private void RegisterSkillRuntime(
        CombatSkillSO skill,
        CombatSkillSlot slot,
        HashSet<int> registeredBindingKeys)
    {
        if (skill == null)
            return;
        if (_skillRuntimeLookup.ContainsKey(skill))
            return;

        _grantedSkillFeatureBuffer.Clear();
        EntryController?.CollectGrantedSkillFeatureBindings(skill, slot, _grantedSkillFeatureBuffer);
        FilterGrantedFeatureBindings(skill, slot, _grantedSkillFeatureBuffer, registeredBindingKeys);

        CombatSkillRuntime runtime = new CombatSkillRuntime(skill, slot);
        runtime.Initialize(this, _ctx, _grantedSkillFeatureBuffer);
        _skillRuntimeLookup.Add(skill, runtime);
        _skillRuntimeList.Add(runtime);
    }

    private void RegisterLightComboRuntime(
        CombatComboSO combo,
        HashSet<int> registeredBindingKeys)
    {
        if (combo == null)
            return;

        _grantedSkillFeatureBuffer.Clear();
        EntryController?.CollectGrantedComboFeatureBindings(combo, _grantedSkillFeatureBuffer);
        FilterGrantedFeatureBindings(null, CombatSkillSlot.None, _grantedSkillFeatureBuffer, registeredBindingKeys);
        if (_grantedSkillFeatureBuffer.Count == 0)
            return;

        CombatSkillRuntime runtime = new CombatSkillRuntime(skill: null, slot: CombatSkillSlot.None);
        runtime.Initialize(this, _ctx, _grantedSkillFeatureBuffer);
        _skillRuntimeList.Add(runtime);
    }

    private void RegisterUnownedActionGraphRuntime(HashSet<int> registeredBindingKeys)
    {
        if (EntryController == null)
            return;

        _grantedSkillFeatureBuffer.Clear();
        EntryController.AppendIntrinsicGrantedActionGraphFeatureBindings(defaultAttackStarterNode, _grantedSkillFeatureBuffer);

        if (additionalStarterNodes != null)
        {
            for (int i = 0; i < additionalStarterNodes.Length; i++)
                EntryController.AppendIntrinsicGrantedActionGraphFeatureBindings(additionalStarterNodes[i], _grantedSkillFeatureBuffer);
        }

        EntryController.AppendActiveBoundGrantedFeatureBindings(_grantedSkillFeatureBuffer);

        FilterGrantedFeatureBindings(null, CombatSkillSlot.None, _grantedSkillFeatureBuffer, registeredBindingKeys);
        if (_grantedSkillFeatureBuffer.Count == 0)
            return;

        CombatSkillRuntime runtime = new CombatSkillRuntime(skill: null, slot: CombatSkillSlot.None);
        runtime.Initialize(this, _ctx, _grantedSkillFeatureBuffer);
        _skillRuntimeList.Add(runtime);
    }

    private static void FilterGrantedFeatureBindings(
        CombatSkillSO skill,
        CombatSkillSlot slot,
        List<GrantedSkillFeatureBinding> bindings,
        HashSet<int> registeredBindingKeys)
    {
        if (bindings == null || bindings.Count == 0)
            return;

        int writeIndex = 0;
        for (int i = 0; i < bindings.Count; i++)
        {
            GrantedSkillFeatureBinding binding = bindings[i];
            if (!binding.IsValid)
                continue;

            int key = ComputeGrantedFeatureBindingRegistrationKey(skill, slot, binding);
            if (registeredBindingKeys != null && !registeredBindingKeys.Add(key))
                continue;

            bindings[writeIndex++] = binding;
        }

        if (writeIndex < bindings.Count)
            bindings.RemoveRange(writeIndex, bindings.Count - writeIndex);
    }

    private static int ComputeGrantedFeatureBindingRegistrationKey(
        CombatSkillSO skill,
        CombatSkillSlot slot,
        in GrantedSkillFeatureBinding binding)
    {
        bool scopeBound = binding.BoundAction != null || binding.BoundPhaseIndex >= 0;
        int skillId = scopeBound || skill == null ? 0 : skill.GetInstanceID();
        int slotValue = scopeBound ? 0 : (int)slot;

        unchecked
        {
            int hash = 17;
            hash = (hash * 31) + (binding.Feature != null ? binding.Feature.GetInstanceID() : 0);
            hash = (hash * 31) + (binding.SourceEntry != null ? binding.SourceEntry.GetInstanceID() : 0);
            hash = (hash * 31) + (binding.BoundAction != null ? binding.BoundAction.GetInstanceID() : 0);
            hash = (hash * 31) + binding.BoundPhaseIndex;
            hash = (hash * 31) + skillId;
            hash = (hash * 31) + slotValue;
            return hash;
        }
    }

    private void DisposeSkillRuntimes()
    {
        for (int i = 0; i < _skillRuntimeList.Count; i++)
            _skillRuntimeList[i].Dispose();

        _skillRuntimeList.Clear();
        _skillRuntimeLookup.Clear();
    }

    private void RebuildActionGraph()
    {
        ClearPostActionTransitionSource();
        ReleaseRuntimeGraphNodes();
        _graphStarters.Clear();
        _actionNodeLookup.Clear();
        _comboBindings.Clear();
        _comboEntryNodeLookup.Clear();
        _comboOwnerLookup.Clear();

        bool hasDefaultAttackStarterNode = IsStarterNodeSourceValid(defaultAttackStarterNode);
        if (hasDefaultAttackStarterNode)
            RegisterConfiguredStarter(defaultAttackStarterNode, ActionCommandType.Attack, CombatSkillSlot.None, 0, false);

        if (additionalStarterNodes != null)
        {
            for (int i = 0; i < additionalStarterNodes.Length; i++)
            {
                if (IsStarterNodeSourceValid(additionalStarterNodes[i]))
                    RegisterConfiguredStarter(additionalStarterNodes[i], ActionCommandType.Attack, CombatSkillSlot.None, 0, false);
            }
        }

        RegisterComboGraphData(lightCombo, ownerSkill: null, ownerSlot: CombatSkillSlot.None);
        if (!hasDefaultAttackStarterNode && lightCombo != null)
        {
            RegisterComboStarter(
                lightCombo,
                "runtime_light_combo_starter",
                ownerSkill: null,
                ownerSlot: CombatSkillSlot.None,
                command: ActionCommandType.Attack,
                priority: 0,
                allowInCombat: false);
        }

        BuildSkillGraphs(skill1, CombatSkillSlot.Slot1, ActionCommandType.Skill1);
        BuildSkillGraphs(skill2, CombatSkillSlot.Slot2, ActionCommandType.Skill2);
        IndexGraphNodes();
    }

    private void BuildSkillGraphs(CombatSkillSO skill, CombatSkillSlot slot, ActionCommandType skillCommand)
    {
        if (skill == null)
            return;

        RegisterComboGraphData(skill.combo, skill, slot);
        RegisterComboGraphData(skill.groundAttackCombo, skill, slot);
        RegisterComboGraphData(skill.airAttackCombo, skill, slot);

        bool hasSkillStarterNode = IsStarterNodeSourceValid(skill.starterNode);
        if (hasSkillStarterNode)
        {
            RegisterConfiguredStarter(skill.starterNode, skillCommand, slot, SkillStarterPriority, true);
            if (skill.starterNode.combo != null)
                RegisterComboGraphData(skill.starterNode.combo, skill, slot);
        }
        else if (IsComboValid(skill.combo))
        {
            RegisterComboStarter(
                skill.combo,
                $"runtime_skill_{slot}_combo_starter",
                skill,
                slot,
                skillCommand,
                SkillStarterPriority,
                allowInCombat: true);
        }
        else if (skill.action != null)
        {
            RegisterSingleActionStarter(
                skill.action,
                $"runtime_skill_{slot}_action_starter",
                skill,
                slot,
                skillCommand,
                SkillStarterPriority,
                allowInCombat: true);
        }

        bool hasGroundStarterNode = IsStarterNodeSourceValid(skill.groundAttackStarterNode);
        if (hasGroundStarterNode)
        {
            RegisterConfiguredStarter(
                skill.groundAttackStarterNode,
                ActionCommandType.Attack,
                slot,
                skill.attackOverridePriority,
                false,
                CombatActionCondition.GroundOnly,
                useStarterConditionOverride: true);
        }
        else if (IsComboValid(skill.groundAttackCombo))
        {
            RegisterComboStarter(
                skill.groundAttackCombo,
                $"runtime_skill_{slot}_ground_combo_starter",
                skill,
                slot,
                ActionCommandType.Attack,
                skill.attackOverridePriority,
                allowInCombat: false,
                starterConditionOverride: CombatActionCondition.GroundOnly,
                useStarterConditionOverride: true);
        }

        bool hasAirStarterNode = IsStarterNodeSourceValid(skill.airAttackStarterNode);
        if (hasAirStarterNode)
        {
            RegisterConfiguredStarter(
                skill.airAttackStarterNode,
                ActionCommandType.Attack,
                slot,
                skill.attackOverridePriority,
                false,
                CombatActionCondition.AirOnly,
                useStarterConditionOverride: true);
        }
        else if (IsComboValid(skill.airAttackCombo))
        {
            RegisterComboStarter(
                skill.airAttackCombo,
                $"runtime_skill_{slot}_air_combo_starter",
                skill,
                slot,
                ActionCommandType.Attack,
                skill.attackOverridePriority,
                allowInCombat: false,
                starterConditionOverride: CombatActionCondition.AirOnly,
                useStarterConditionOverride: true);
        }
    }

    private void RegisterSingleActionStarter(
        CombatActionSO action,
        string nodeId,
        CombatSkillSO ownerSkill,
        CombatSkillSlot ownerSlot,
        ActionCommandType command,
        int priority,
        bool allowInCombat)
    {
        if (action == null)
            return;

        ActionNodeSO node = CreateRuntimeNode(nodeId);
        node.action = action;
        node.combo = null;
        node.comboEntryIndex = -1;
        node.ownerSkill = ownerSkill;
        RegisterConfiguredStarter(node, command, ownerSlot, priority, allowInCombat);
    }

    private void RegisterComboStarter(
        CombatComboSO combo,
        string nodeId,
        CombatSkillSO ownerSkill,
        CombatSkillSlot ownerSlot,
        ActionCommandType command,
        int priority,
        bool allowInCombat,
        CombatActionCondition starterConditionOverride = CombatActionCondition.Any,
        bool useStarterConditionOverride = false)
    {
        if (combo == null || combo.actions == null || combo.actions.Length == 0)
            return;

        ActionNodeSO node = CreateRuntimeNode(nodeId);
        node.action = combo.actions[0];
        node.combo = combo;
        node.comboEntryIndex = -1;
        node.ownerSkill = ownerSkill;
        RegisterConfiguredStarter(
            node,
            command,
            ownerSlot,
            priority,
            allowInCombat,
            starterConditionOverride,
            useStarterConditionOverride);
    }

    private ActionNodeSO CreateRuntimeNode(string nodeId)
    {
        ActionNodeSO node = ScriptableObject.CreateInstance<ActionNodeSO>();
        node.hideFlags = HideFlags.DontSave;
        node.nodeId = nodeId;
        node.transitions = null;
        _runtimeGraphNodes.Add(node);
        return node;
    }

    private ActionNodeSO ResolveRuntimeStarterNode(ActionNodeSO source)
    {
        if (source == null)
            return null;

        for (int i = 0; i < _runtimeGraphNodes.Count; i++)
        {
            if (_runtimeGraphNodes[i] == source)
                return source;
        }

        ActionNodeSO runtimeNode = Instantiate(source);
        runtimeNode.hideFlags = HideFlags.DontSave;
        runtimeNode.name = $"{source.name}_Runtime";
        _runtimeGraphNodes.Add(runtimeNode);
        return runtimeNode;
    }

    private void RegisterConfiguredStarter(
        ActionNodeSO node,
        ActionCommandType command,
        CombatSkillSlot slot,
        int priority,
        bool allowInCombat,
        CombatActionCondition starterConditionOverride = CombatActionCondition.Any,
        bool useStarterConditionOverride = false)
    {
        ActionNodeSO runtimeNode = ResolveRuntimeStarterNode(node);
        if (runtimeNode == null)
            return;

        bool hasAction = runtimeNode.action != null;
        bool hasCombo = runtimeNode.combo != null && runtimeNode.combo.actions != null && runtimeNode.combo.actions.Length > 0;
        if (!hasAction && !hasCombo)
            return;

        runtimeNode.isStarter = true;
        runtimeNode.starterCommand = command;
        runtimeNode.starterSlot = slot;
        runtimeNode.starterPriority = priority;
        runtimeNode.allowStarterInCombat = allowInCombat;
        runtimeNode.useStarterConditionOverride = useStarterConditionOverride;
        runtimeNode.starterCondition = starterConditionOverride;
        if (slot == CombatSkillSlot.Slot1 && skill1 != null)
            runtimeNode.ownerSkill = skill1;
        else if (slot == CombatSkillSlot.Slot2 && skill2 != null)
            runtimeNode.ownerSkill = skill2;

        if (hasCombo)
        {
            RegisterComboGraphData(runtimeNode.combo, runtimeNode.ownerSkill, slot);
            if (!_comboEntryNodeLookup.ContainsKey(runtimeNode.combo))
                _comboEntryNodeLookup.Add(runtimeNode.combo, runtimeNode);
        }

        RegisterNodeLookup(runtimeNode);

        if (!_graphStarters.Contains(runtimeNode))
            _graphStarters.Add(runtimeNode);
    }

    private void IndexGraphNodes()
    {
        if (_graphStarters.Count == 0)
            return;

        HashSet<ActionNodeSO> visited = new HashSet<ActionNodeSO>();
        for (int i = 0; i < _graphStarters.Count; i++)
            RegisterNodeLookupRecursive(_graphStarters[i], visited);
    }

    private void ReleaseRuntimeGraphNodes()
    {
        for (int i = 0; i < _runtimeGraphNodes.Count; i++)
        {
            if (_runtimeGraphNodes[i] != null)
                Destroy(_runtimeGraphNodes[i]);
        }

        _runtimeGraphNodes.Clear();
        _counterNodeRuntimeLookup.Clear();
    }

    private void RegisterComboGraphData(CombatComboSO combo, CombatSkillSO ownerSkill, CombatSkillSlot ownerSlot)
    {
        if (!IsComboValid(combo))
            return;

        HashSet<CombatComboSO> visited = new HashSet<CombatComboSO>();
        RegisterComboGraphDataRecursive(combo, ownerSkill, ownerSlot, visited);
    }

    private void RegisterComboGraphDataRecursive(
        CombatComboSO combo,
        CombatSkillSO ownerSkill,
        CombatSkillSlot ownerSlot,
        HashSet<CombatComboSO> visited)
    {
        if (!IsComboValid(combo) || visited == null || !visited.Add(combo))
            return;

        RegisterComboOwner(combo, ownerSkill, ownerSlot);
        for (int i = 0; i < combo.actions.Length; i++)
            RegisterComboBinding(combo.actions[i], combo, i, ownerSkill, ownerSlot);
    }

    private void RegisterComboOwner(CombatComboSO combo, CombatSkillSO ownerSkill, CombatSkillSlot ownerSlot)
    {
        if (combo == null)
            return;

        if (_comboOwnerLookup.TryGetValue(combo, out ComboOwnerInfo existing))
        {
            if (existing.OwnerSkill == null && ownerSkill != null)
            {
                existing.OwnerSkill = ownerSkill;
                existing.OwnerSlot = ownerSlot;
            }

            return;
        }

        _comboOwnerLookup.Add(combo, new ComboOwnerInfo
        {
            OwnerSkill = ownerSkill,
            OwnerSlot = ownerSlot
        });
    }

    private void RegisterComboBinding(CombatActionSO action, CombatComboSO combo, int index, CombatSkillSO ownerSkill, CombatSkillSlot ownerSlot)
    {
        if (action == null || !IsComboValid(combo))
            return;

        if (!_comboBindings.TryGetValue(action, out List<ComboBinding> bindings))
        {
            bindings = new List<ComboBinding>(2);
            _comboBindings.Add(action, bindings);
        }

        for (int i = 0; i < bindings.Count; i++)
        {
            ComboBinding existing = bindings[i];
            if (existing.Combo == combo && existing.Index == index && existing.OwnerSkill == ownerSkill)
                return;
        }

        bindings.Add(new ComboBinding
        {
            Combo = combo,
            Index = index,
            OwnerSkill = ownerSkill,
            OwnerSlot = ownerSlot
        });
    }

    private bool TryResolveComboBinding(CombatActionSO action, CombatSkillSO ownerSkill, out ComboBinding binding)
    {
        binding = null;
        if (action == null)
            return false;
        if (!_comboBindings.TryGetValue(action, out List<ComboBinding> bindings) || bindings == null || bindings.Count == 0)
            return false;

        if (ownerSkill != null)
        {
            for (int i = 0; i < bindings.Count; i++)
            {
                if (bindings[i].OwnerSkill == ownerSkill)
                {
                    binding = bindings[i];
                    return true;
                }
            }
        }

        for (int i = 0; i < bindings.Count; i++)
        {
            if (bindings[i].OwnerSkill == null)
            {
                binding = bindings[i];
                return true;
            }
        }

        binding = bindings[0];
        return true;
    }

    private CombatSkillSO ResolveOwnerSkillForCombo(CombatComboSO combo)
    {
        if (combo == null)
            return null;
        if (_comboOwnerLookup.TryGetValue(combo, out ComboOwnerInfo owner))
            return owner.OwnerSkill;
        return null;
    }

    private ActionNodeSO ResolveEntryNodeForCombo(CombatComboSO combo)
    {
        if (combo == null)
            return null;
        if (_comboEntryNodeLookup.TryGetValue(combo, out ActionNodeSO node))
            return node;
        return null;
    }

    private static bool IsStarterNodeSourceValid(ActionNodeSO node)
    {
        return node != null && (node.action != null || IsComboValid(node.combo));
    }

    private static bool IsComboValid(CombatComboSO combo)
    {
        return combo != null && combo.actions != null && combo.actions.Length > 0;
    }

    private void RegisterNodeLookup(ActionNodeSO node)
    {
        if (node == null || node.action == null)
            return;
        if (_actionNodeLookup.ContainsKey(node.action))
            return;
        _actionNodeLookup.Add(node.action, node);
    }

    private void RegisterNodeLookupRecursive(ActionNodeSO node, HashSet<ActionNodeSO> visited)
    {
        if (node == null || visited == null)
            return;
        if (!visited.Add(node))
            return;

        if (IsComboValid(node.combo))
        {
            CombatSkillSlot ownerSlot = node.starterSlot != CombatSkillSlot.None ? node.starterSlot : ResolveSkillSlot(node.ownerSkill);
            RegisterComboGraphData(node.combo, node.ownerSkill, ownerSlot);
            if (!_comboEntryNodeLookup.ContainsKey(node.combo))
                _comboEntryNodeLookup.Add(node.combo, node);
        }

        RegisterNodeLookup(node);

        ActionTransitionSO[] transitions = node.transitions;
        if (transitions == null || transitions.Length == 0)
            return;

        for (int i = 0; i < transitions.Length; i++)
        {
            ActionNodeSO target = transitions[i] != null ? transitions[i].targetNode : null;
            RegisterNodeLookupRecursive(target, visited);
        }
    }

    private ActionNodeSO ResolveNodeForAction(CombatActionSO action, CombatSkillSO ownerSkill)
    {
        if (action == null)
            return null;

        if (ownerSkill != null)
        {
            ActionNodeSO ownerNode = FindNodeForSkillAction(ownerSkill, action);
            if (ownerNode != null)
                return ownerNode;
        }

        if (_actionNodeLookup.TryGetValue(action, out ActionNodeSO known))
            return known;

        if (TryResolveComboBinding(action, ownerSkill, out ComboBinding binding))
            return ResolveEntryNodeForCombo(binding.Combo);

        return null;
    }

    private ActionNodeSO ResolveCounterTargetNode(ActionTransitionSO transition, CombatActionSO action, CombatSkillSO ownerSkill)
    {
        ActionNodeSO targetNode = transition != null ? transition.targetNode : null;
        if (targetNode != null)
            return ResolveCounterRuntimeNode(targetNode, ownerSkill);

        ActionNodeSO resolvedActionNode = ResolveNodeForAction(action, ownerSkill);
        if (resolvedActionNode != null)
            return ResolveCounterRuntimeNode(resolvedActionNode, ownerSkill);

        return null;
    }

    private ActionNodeSO ResolveCounterRuntimeNode(ActionNodeSO sourceNode, CombatSkillSO ownerSkill)
    {
        if (sourceNode == null || ownerSkill == null)
            return sourceNode;
        if (sourceNode.ownerSkill == ownerSkill)
            return sourceNode;

        string cacheKey = $"{sourceNode.GetInstanceID()}_{ownerSkill.GetInstanceID()}";
        if (_counterNodeRuntimeLookup.TryGetValue(cacheKey, out ActionNodeSO cachedNode) && cachedNode != null)
            return cachedNode;

        ActionNodeSO runtimeNode = Instantiate(sourceNode);
        runtimeNode.hideFlags = HideFlags.DontSave;
        runtimeNode.name = $"{sourceNode.name}_CounterRuntime";
        runtimeNode.ownerSkill = ownerSkill;
        runtimeNode.starterSlot = ResolveSkillSlot(ownerSkill);
        _runtimeGraphNodes.Add(runtimeNode);
        _counterNodeRuntimeLookup[cacheKey] = runtimeNode;
        return runtimeNode;
    }

    private ActionNodeSO FindNodeForSkillAction(CombatSkillSO ownerSkill, CombatActionSO action)
    {
        if (ownerSkill == null || action == null)
            return null;

        HashSet<ActionNodeSO> visited = new HashSet<ActionNodeSO>();
        for (int i = 0; i < _graphStarters.Count; i++)
        {
            ActionNodeSO starter = _graphStarters[i];
            if (starter == null || starter.ownerSkill != ownerSkill)
                continue;

            ActionNodeSO found = FindNodeRecursive(starter, action, visited);
            if (found != null)
                return found;
        }

        return null;
    }

    private static ActionNodeSO FindNodeRecursive(ActionNodeSO node, CombatActionSO action, HashSet<ActionNodeSO> visited)
    {
        if (node == null || action == null || visited == null)
            return null;
        if (!visited.Add(node))
            return null;
        if (node.action == action)
            return node;

        if (node.combo != null && node.combo.actions != null)
        {
            for (int i = 0; i < node.combo.actions.Length; i++)
            {
                if (node.combo.actions[i] == action)
                    return node;
            }
        }

        ActionTransitionSO[] transitions = node.transitions;
        if (transitions == null || transitions.Length == 0)
            return null;

        for (int i = 0; i < transitions.Length; i++)
        {
            ActionNodeSO target = transitions[i] != null ? transitions[i].targetNode : null;
            ActionNodeSO found = FindNodeRecursive(target, action, visited);
            if (found != null)
                return found;
        }

        return null;
    }

    public CombatSkillSlot ResolveEquippedSkillSlot(CombatSkillSO skill)
    {
        return ResolveSkillSlot(skill);
    }

    private CombatSkillSlot ResolveSkillSlot(CombatSkillSO skill)
    {
        if (skill == null)
            return CombatSkillSlot.None;
        if (skill == skill1)
            return CombatSkillSlot.Slot1;
        if (skill == skill2)
            return CombatSkillSlot.Slot2;
        return CombatSkillSlot.None;
    }

    private GuardFeatureSO ResolveGuardFeatureForSkill(CombatSkillSO skill)
    {
        GuardFeatureSO baseFeature = GuardFeatureSO.FindOnSkill(skill);
        if (baseFeature != null)
            return baseFeature;

        CombatEntryController entries = EntryController;
        if (entries == null || skill == null)
            return null;

        entries.TryFindGrantedFeature(skill, ResolveSkillSlot(skill), out GuardFeatureSO grantedFeature);
        return grantedFeature;
    }

    private ActionCommandType ResolvePendingActionCommand(ActionCommandType triggerCommand, ActionNodeSO node, CombatActionSO action)
    {
        if (triggerCommand != ActionCommandType.None)
            return triggerCommand;

        if (node != null && node.isStarter && node.starterCommand != ActionCommandType.None)
            return node.starterCommand;

        if (action != null && action.actionType == CombatActionType.Attack)
            return ActionCommandType.Attack;

        if (node != null && action != null && (action.actionType == CombatActionType.Skill || action.actionType == CombatActionType.Block))
        {
            if (node.ownerSkill == skill1)
                return ActionCommandType.Skill1;
            if (node.ownerSkill == skill2)
                return ActionCommandType.Skill2;
        }

        return ActionCommandType.None;
    }

    private void NotifyFeatureActionEnter(ActionNodeSO node, CombatActionSO action)
    {
        for (int i = 0; i < _skillRuntimeList.Count; i++)
            _skillRuntimeList[i].OnActionEnter(node, action);
    }

    private void NotifyFeatureActionExit(ActionNodeSO node, CombatActionSO action)
    {
        for (int i = 0; i < _skillRuntimeList.Count; i++)
            _skillRuntimeList[i].OnActionExit(node, action);
    }

    public void NotifyBeforeIncomingHitPipeline(HitPipelineContext pipelineContext)
    {
        for (int i = 0; i < _skillRuntimeList.Count; i++)
            _skillRuntimeList[i].BeforeIncomingHit(pipelineContext);
    }

    public bool TryResolveIncomingGuard(HitPipelineContext pipelineContext)
    {
        bool resolved = false;
        for (int i = 0; i < _skillRuntimeList.Count; i++)
        {
            if (_skillRuntimeList[i].TryResolveIncomingGuard(pipelineContext))
                resolved = true;
        }

        return resolved;
    }

    public void NotifyAfterIncomingGuardStage(HitPipelineContext pipelineContext, bool resolved)
    {
    }

    public void NotifyAfterIncomingHitPipeline(HitPipelineResolveOutput output, HitPipelineContext pipelineContext)
    {
        for (int i = 0; i < _skillRuntimeList.Count; i++)
            _skillRuntimeList[i].AfterIncomingHit(output, pipelineContext);
    }

    public bool HasRuntimeTag(string tag)
    {
        return _ctx != null && _ctx.HasRuntimeTag(tag);
    }

    public bool AddRuntimeTag(string tag)
    {
        return _ctx != null && _ctx.AddRuntimeTag(tag);
    }

    public bool RemoveRuntimeTag(string tag)
    {
        return _ctx != null && _ctx.RemoveRuntimeTag(tag);
    }

    private void ApplyExternalKnockback()
    {
        Vector2 kb = _ctx.KnockbackVelocity;
        if (_ctx.KnockbackApplyMode == KnockbackApplyMode.Override)
        {
            _ctx.Player.Motor.Velocity = kb;
        }
        else
        {
            Vector2 baseVel = _ctx.Player.Motor.Velocity - _ctx.LastAppliedKnockback;
            _ctx.Player.Motor.Velocity = baseVel + kb;
        }

        _ctx.LastAppliedKnockback = kb;

        if (kb.sqrMagnitude <= 0f)
        {
            _ctx.KnockbackApplyMode = KnockbackApplyMode.Additive;
            _ctx.LastAppliedKnockback = Vector2.zero;
            return;
        }

        float decay = _ctx.KnockbackDecay;
        if (decay > 0f)
            _ctx.KnockbackVelocity = Vector2.MoveTowards(kb, Vector2.zero, decay * Time.fixedDeltaTime);
        else
            _ctx.KnockbackVelocity = Vector2.zero;
    }

}
