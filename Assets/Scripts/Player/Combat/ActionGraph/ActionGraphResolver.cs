using System.Collections.Generic;
using UnityEngine;

public readonly struct ActionGraphDecision
{
    public readonly ActionNodeSO TargetNode;
    public readonly ActionTransitionSO Transition;
    public readonly ActionCommandType ConsumeCommand;

    public ActionGraphDecision(ActionNodeSO targetNode, ActionTransitionSO transition, ActionCommandType consumeCommand)
    {
        TargetNode = targetNode;
        Transition = transition;
        ConsumeCommand = consumeCommand;
    }
}

public sealed class ActionGraphDebugCandidate
{
    public string Source;
    public string FromNodeId;
    public string TargetNodeId;
    public string TransitionId;
    public int Priority;
    public bool Passed;
    public string Reason;
}

public sealed class ActionGraphDebugSnapshot
{
    public int Frame;
    public float Time;
    public string CurrentNodeId;
    public string SelectedTargetNodeId;
    public string SelectedTransitionId;
    public readonly List<ActionGraphDebugCandidate> Candidates = new();
}

public sealed class ActionGraphResolver
{
    private readonly List<ActionGraphDebugCandidate> _debugCandidates = new(32);
    public ActionGraphDebugSnapshot LastDebugSnapshot { get; private set; }

    public bool TryResolve(
        ActionNodeSO currentNode,
        IReadOnlyList<ActionNodeSO> starters,
        in ActionGraphQueryContext query,
        out ActionGraphDecision decision)
    {
        _debugCandidates.Clear();
        if (TryResolveCurrentTransitions(currentNode, in query, out decision))
        {
            CaptureSnapshot(currentNode, decision);
            return true;
        }

        if (query.AllowStarterTransitions && TryResolveStarter(starters, in query, out decision))
        {
            CaptureSnapshot(currentNode, decision);
            return true;
        }

        decision = default;
        CaptureSnapshot(currentNode, default);
        return false;
    }

    public bool TryResolveExternalTransitions(
        string sourceId,
        IReadOnlyList<ActionTransitionSO> transitions,
        in ActionGraphQueryContext query,
        out ActionGraphDecision decision)
    {
        _debugCandidates.Clear();
        if (!TryResolveTransitionList(
                sourceId,
                transitions,
                (id, transition) => BuildExternalTransitionCandidate(id, transition),
                in query,
                out decision))
        {
            decision = default;
            return false;
        }

        CaptureSnapshot(null, decision);
        return true;
    }

    public static bool EvaluateTransitionConditions(
        ActionTransitionSO transition,
        in ActionGraphQueryContext query,
        out ActionCommandType consumeCommand,
        out string failReason)
    {
        return EvaluateTransitionInternal(
            transition,
            in query,
            requireTargetNode: false,
            out consumeCommand,
            out failReason);
    }

    private bool TryResolveCurrentTransitions(ActionNodeSO currentNode, in ActionGraphQueryContext query, out ActionGraphDecision decision)
    {
        decision = default;
        if (currentNode == null || currentNode.transitions == null || currentNode.transitions.Length == 0)
            return false;

        return TryResolveTransitionList(
            currentNode != null ? currentNode.nodeId : "None",
            currentNode.transitions,
            (id, transition) => BuildTransitionCandidate(currentNode, transition),
            in query,
            out decision);
    }

    private bool TryResolveTransitionList(
        string sourceId,
        IReadOnlyList<ActionTransitionSO> transitions,
        System.Func<string, ActionTransitionSO, ActionGraphDebugCandidate> candidateBuilder,
        in ActionGraphQueryContext query,
        out ActionGraphDecision decision)
    {
        decision = default;
        if (transitions == null || transitions.Count == 0 || candidateBuilder == null)
            return false;

        int bestPriority = int.MinValue;
        bool found = false;
        ActionGraphDecision bestDecision = default;

        for (int i = 0; i < transitions.Count; i++)
        {
            ActionTransitionSO transition = transitions[i];
            ActionGraphDebugCandidate candidate = candidateBuilder(sourceId, transition);
            if (!EvaluateTransition(transition, in query, out ActionCommandType consumeCommand, out string failReason))
            {
                candidate.Passed = false;
                candidate.Reason = failReason;
                _debugCandidates.Add(candidate);
                continue;
            }

            candidate.Passed = true;
            candidate.Reason = "Passed";
            _debugCandidates.Add(candidate);

            int priority = transition != null ? transition.priority : int.MinValue;
            if (!found || priority > bestPriority)
            {
                bestPriority = priority;
                bestDecision = new ActionGraphDecision(transition.targetNode, transition, consumeCommand);
                found = true;
            }
        }

        if (!found)
            return false;

        decision = bestDecision;
        return true;
    }

    private bool TryResolveStarter(IReadOnlyList<ActionNodeSO> starters, in ActionGraphQueryContext query, out ActionGraphDecision decision)
    {
        decision = default;
        if (starters == null || starters.Count == 0)
            return false;

        int bestPriority = int.MinValue;
        bool found = false;
        ActionGraphDecision bestDecision = default;

        for (int i = 0; i < starters.Count; i++)
        {
            ActionNodeSO node = starters[i];
            ActionGraphDebugCandidate candidate = BuildStarterCandidate(node);
            if (!EvaluateStarter(node, in query, out string failReason))
            {
                candidate.Passed = false;
                candidate.Reason = failReason;
                _debugCandidates.Add(candidate);
                continue;
            }

            candidate.Passed = true;
            candidate.Reason = "Passed";
            _debugCandidates.Add(candidate);

            int priority = node != null ? node.starterPriority : int.MinValue;
            if (!found || priority > bestPriority)
            {
                bestPriority = priority;
                ActionCommandType consumeCommand = node.consumeStarterCommand ? node.starterCommand : ActionCommandType.None;
                bestDecision = new ActionGraphDecision(node, null, consumeCommand);
                found = true;
            }
        }

        if (!found)
            return false;

        decision = bestDecision;
        return true;
    }

    private static bool EvaluateTransition(
        ActionTransitionSO transition,
        in ActionGraphQueryContext query,
        out ActionCommandType consumeCommand,
        out string failReason)
    {
        return EvaluateTransitionInternal(
            transition,
            in query,
            requireTargetNode: true,
            out consumeCommand,
            out failReason);
    }

    private static bool EvaluateTransitionInternal(
        ActionTransitionSO transition,
        in ActionGraphQueryContext query,
        bool requireTargetNode,
        out ActionCommandType consumeCommand,
        out string failReason)
    {
        consumeCommand = ActionCommandType.None;
        failReason = string.Empty;
        if (transition == null)
        {
            failReason = "Transition is null";
            return false;
        }

        if (requireTargetNode && transition.targetNode == null)
        {
            failReason = "Target node is null";
            return false;
        }

        if (query.SourceActionEnded)
        {
            if (!transition.allowAfterSourceActionEnd)
            {
                failReason = "Transition not allowed after source action end";
                return false;
            }

            float buffer = Mathf.Max(0f, transition.postActionBufferTime);
            if (buffer <= 0f)
            {
                failReason = "Post-action buffer is zero";
                return false;
            }

            if (query.SourceActionEndElapsed > buffer)
            {
                failReason = "Post-action buffer expired";
                return false;
            }
        }

        bool hasConditions = transition.conditions != null && transition.conditions.Length > 0;
        if (!hasConditions)
        {
            consumeCommand = ActionCommandType.None;
            return true;
        }

        bool anyPass = false;
        for (int i = 0; i < transition.conditions.Length; i++)
        {
            ActionTransitionCondition condition = transition.conditions[i];
            if (!EvaluateCondition(condition, in query, out string conditionReason))
            {
                if (transition.conditionMode == ActionTransitionConditionMode.All)
                {
                    failReason = conditionReason;
                    return false;
                }

                continue;
            }

            anyPass = true;
            if (transition.consumeInputCommand &&
                (condition.type == ActionTransitionConditionType.InputCommandPressed ||
                 condition.type == ActionTransitionConditionType.HoldDurationAtLeast))
            {
                consumeCommand = condition.command;
            }
        }

        if (transition.conditionMode == ActionTransitionConditionMode.All)
            return true;

        if (!anyPass)
        {
            failReason = "No condition matched";
            return false;
        }

        return true;
    }

    private static bool EvaluateStarter(ActionNodeSO node, in ActionGraphQueryContext query, out string failReason)
    {
        failReason = string.Empty;
        if (node == null)
        {
            failReason = "Starter node is null";
            return false;
        }

        if (!node.isStarter)
        {
            failReason = "Node is not starter";
            return false;
        }

        if (query.InCombatState && !node.allowStarterInCombat)
        {
            failReason = "Starter not allowed in combat";
            return false;
        }

        if (!query.IsCommandPressed(node.starterCommand))
        {
            failReason = "Starter command not pressed";
            return false;
        }

        if (!MatchDirection(node.starterDirection, query.InputDirection))
        {
            failReason = "Starter direction mismatch";
            return false;
        }

        if (!MatchCondition(node.ResolveStarterCondition(), query.Combat))
        {
            failReason = "Starter condition mismatch";
            return false;
        }

        bool hasAction = node.action != null;
        bool hasCombo = node.combo != null && node.combo.actions != null && node.combo.actions.Length > 0;
        if (!hasAction && !hasCombo)
        {
            failReason = "Starter action/combo is null";
            return false;
        }

        return true;
    }

    private static bool EvaluateCondition(ActionTransitionCondition condition, in ActionGraphQueryContext query, out string failReason)
    {
        failReason = string.Empty;
        CombatContext combat = query.Combat;
        switch (condition.type)
        {
            case ActionTransitionConditionType.Always:
                return true;

            case ActionTransitionConditionType.InputCommandPressed:
                if (query.IsCommandPressed(condition.command))
                    return true;
                failReason = "Command not pressed";
                return false;

            case ActionTransitionConditionType.InputDirection:
                if (MatchDirection(condition.direction, query.InputDirection))
                    return true;
                failReason = "Input direction mismatch";
                return false;

            case ActionTransitionConditionType.HoldDurationAtLeast:
                if (query.GetHoldDuration(condition.command) >= Mathf.Max(0f, condition.threshold))
                    return true;
                failReason = "Hold duration insufficient";
                return false;

            case ActionTransitionConditionType.ChainWindowOpen:
                if (combat != null && combat.ChainWindowOpen)
                    return true;
                failReason = "Chain window closed";
                return false;

            case ActionTransitionConditionType.CancelWindowOpen:
                if (combat != null && combat.CancelWindowOpen)
                    return true;
                failReason = "Cancel window closed";
                return false;

            case ActionTransitionConditionType.BlockWindowOpen:
                if (combat != null && combat.BlockWindowOpen)
                    return true;
                failReason = "Block window closed";
                return false;

            case ActionTransitionConditionType.ParryWindowOpen:
                if (combat != null && combat.ParryWindowOpen)
                    return true;
                failReason = "Parry window closed";
                return false;

            case ActionTransitionConditionType.CounterWindowOpen:
                if (combat != null && combat.CounterWindowOpen)
                    return true;
                failReason = "Counter window closed";
                return false;

            case ActionTransitionConditionType.LastActionHit:
                if (query.LastActionHit)
                    return true;
                failReason = "Last action not hit";
                return false;

            case ActionTransitionConditionType.LastActionMiss:
                if (!query.LastActionHit)
                    return true;
                failReason = "Last action hit";
                return false;

            case ActionTransitionConditionType.Grounded:
                if (combat != null && combat.Player != null && combat.Player.Sensors.IsGrounded)
                    return true;
                failReason = "Not grounded";
                return false;

            case ActionTransitionConditionType.Airborne:
                if (combat != null && combat.Player != null && !combat.Player.Sensors.IsGrounded)
                    return true;
                failReason = "Not airborne";
                return false;

            case ActionTransitionConditionType.HasTag:
                if (combat != null && combat.HasRuntimeTag(condition.tag))
                    return true;
                failReason = "Missing runtime tag";
                return false;

            case ActionTransitionConditionType.MissingTag:
                if (combat != null && !combat.HasRuntimeTag(condition.tag))
                    return true;
                failReason = "Runtime tag present";
                return false;

            case ActionTransitionConditionType.ResourceAtLeast:
                if (combat != null && combat.Player != null && combat.Player.Resources != null &&
                    combat.Player.Resources.HasAmount(condition.resourceId, Mathf.Max(0f, condition.threshold)))
                {
                    return true;
                }
                failReason = "Resource requirement not met";
                return false;

            default:
                failReason = "Unknown condition";
                return false;
        }
    }

    private static bool MatchDirection(CombatInputDirection expected, CombatInputDirection actual)
    {
        if (expected == CombatInputDirection.Any)
            return true;
        return expected == actual;
    }

    private static bool MatchCondition(CombatActionCondition condition, CombatContext combat)
    {
        if (condition == CombatActionCondition.Any)
            return true;
        if (combat == null || combat.Player == null)
            return false;
        bool grounded = combat.Player.Sensors.IsGrounded;
        return condition switch
        {
            CombatActionCondition.GroundOnly => grounded,
            CombatActionCondition.AirOnly => !grounded,
            _ => true
        };
    }

    private static ActionGraphDebugCandidate BuildTransitionCandidate(ActionNodeSO fromNode, ActionTransitionSO transition)
    {
        return new ActionGraphDebugCandidate
        {
            Source = "Transition",
            FromNodeId = fromNode != null ? fromNode.nodeId : "None",
            TargetNodeId = transition != null && transition.targetNode != null ? transition.targetNode.nodeId : "None",
            TransitionId = transition != null ? transition.transitionId : "None",
            Priority = transition != null ? transition.priority : int.MinValue
        };
    }

    private static ActionGraphDebugCandidate BuildExternalTransitionCandidate(string sourceId, ActionTransitionSO transition)
    {
        return new ActionGraphDebugCandidate
        {
            Source = "ExternalTransition",
            FromNodeId = string.IsNullOrWhiteSpace(sourceId) ? "External" : sourceId,
            TargetNodeId = transition != null && transition.targetNode != null ? transition.targetNode.nodeId : "None",
            TransitionId = transition != null ? transition.transitionId : "None",
            Priority = transition != null ? transition.priority : int.MinValue
        };
    }

    private static ActionGraphDebugCandidate BuildStarterCandidate(ActionNodeSO node)
    {
        return new ActionGraphDebugCandidate
        {
            Source = "Starter",
            FromNodeId = "StarterPool",
            TargetNodeId = node != null ? node.nodeId : "None",
            TransitionId = "Starter",
            Priority = node != null ? node.starterPriority : int.MinValue
        };
    }

    private void CaptureSnapshot(ActionNodeSO currentNode, ActionGraphDecision decision)
    {
        ActionGraphDebugSnapshot snapshot = new ActionGraphDebugSnapshot
        {
            Frame = Time.frameCount,
            Time = Time.time,
            CurrentNodeId = currentNode != null ? currentNode.nodeId : "None",
            SelectedTargetNodeId = decision.TargetNode != null ? decision.TargetNode.nodeId : "None",
            SelectedTransitionId = decision.Transition != null ? decision.Transition.transitionId : "Starter/None"
        };

        for (int i = 0; i < _debugCandidates.Count; i++)
            snapshot.Candidates.Add(_debugCandidates[i]);

        LastDebugSnapshot = snapshot;
    }
}
