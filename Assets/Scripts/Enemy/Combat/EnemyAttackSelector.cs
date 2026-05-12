using System.Collections.Generic;
using UnityEngine;

public sealed class EnemyAttackSelector
{
    private readonly EnemyAttackSetSO _set;
    private readonly Dictionary<EnemyAttackSO, float> _cooldowns = new();
    private readonly List<EnemyAttackSO> _candidates = new();
    private int _roundRobinIndex;
    private EnemyAttackSO _lastAttack;

    public EnemyAttackSelector(EnemyAttackSetSO set)
    {
        _set = set;
    }

    public void Tick(float dt)
    {
        if (dt <= 0f || _cooldowns.Count == 0)
            return;

        var keys = ListPool<EnemyAttackSO>.Get();
        try
        {
            keys.AddRange(_cooldowns.Keys);
            for (int i = 0; i < keys.Count; i++)
            {
                EnemyAttackSO attack = keys[i];
                float value = Mathf.Max(0f, _cooldowns[attack] - dt);
                if (value <= 0f)
                    _cooldowns.Remove(attack);
                else
                    _cooldowns[attack] = value;
            }
        }
        finally
        {
            ListPool<EnemyAttackSO>.Release(keys);
        }
    }

    public void MarkUsed(EnemyAttackSO attack)
    {
        if (attack == null)
            return;

        _lastAttack = attack;
        float cd = Mathf.Max(0f, attack.cooldown);
        if (cd <= 0f)
            return;

        _cooldowns[attack] = cd;
    }

    public bool TrySelect(EnemyBlackboard blackboard, out EnemyAttackSO selected)
    {
        selected = null;
        if (_set == null || !_set.HasAttacks || blackboard == null)
            return false;

        BuildCandidates(blackboard);
        if (_candidates.Count == 0)
            return false;

        switch (_set.selectionMode)
        {
            case EnemyAttackSelectionMode.RoundRobin:
                selected = SelectRoundRobin();
                break;
            default:
                selected = SelectWeighted();
                break;
        }

        return selected != null;
    }

    public bool TryGetRangeEnvelope(EnemyBlackboard blackboard, out float minRange, out float maxRange)
    {
        minRange = 0f;
        maxRange = 0f;

        if (_set == null || !_set.HasAttacks || blackboard == null || _set.attacks == null)
            return false;

        bool found = false;
        EnemyAttackSO[] attacks = _set.attacks;
        for (int i = 0; i < attacks.Length; i++)
        {
            EnemyAttackSO attack = attacks[i];
            if (attack == null)
                continue;

            if (attack.requireLineOfSight && !blackboard.HasLineOfSight)
                continue;
            if (IsCoolingDown(attack))
                continue;

            float curMin = Mathf.Max(0f, attack.minRange);
            float curMax = Mathf.Max(curMin, attack.maxRange);
            if (!found)
            {
                minRange = curMin;
                maxRange = curMax;
                found = true;
                continue;
            }

            minRange = Mathf.Min(minRange, curMin);
            maxRange = Mathf.Max(maxRange, curMax);
        }

        return found;
    }

    public bool TryGetConfiguredRangeEnvelope(out float minRange, out float maxRange)
    {
        minRange = 0f;
        maxRange = 0f;

        if (_set == null || !_set.HasAttacks || _set.attacks == null)
            return false;

        bool found = false;
        EnemyAttackSO[] attacks = _set.attacks;
        for (int i = 0; i < attacks.Length; i++)
        {
            EnemyAttackSO attack = attacks[i];
            if (attack == null)
                continue;

            float curMin = Mathf.Max(0f, attack.minRange);
            float curMax = Mathf.Max(curMin, attack.maxRange);
            if (!found)
            {
                minRange = curMin;
                maxRange = curMax;
                found = true;
                continue;
            }

            minRange = Mathf.Min(minRange, curMin);
            maxRange = Mathf.Max(maxRange, curMax);
        }

        return found;
    }

    public bool TryGetNearestUsableRange(EnemyBlackboard blackboard, out float minRange, out float maxRange)
    {
        minRange = 0f;
        maxRange = 0f;

        if (_set == null || !_set.HasAttacks || blackboard == null || _set.attacks == null)
            return false;

        bool found = false;
        float bestDistance = float.PositiveInfinity;
        float distanceToTarget = Mathf.Max(0f, blackboard.DistanceToTarget);
        EnemyAttackSO[] attacks = _set.attacks;

        for (int i = 0; i < attacks.Length; i++)
        {
            EnemyAttackSO attack = attacks[i];
            if (attack == null)
                continue;
            if (attack.requireLineOfSight && !blackboard.HasLineOfSight)
                continue;
            if (IsCoolingDown(attack))
                continue;

            float curMin = Mathf.Max(0f, attack.minRange);
            float curMax = Mathf.Max(curMin, attack.maxRange);
            float distance = DistanceToRange(distanceToTarget, curMin, curMax);

            if (!found || distance < bestDistance)
            {
                found = true;
                bestDistance = distance;
                minRange = curMin;
                maxRange = curMax;
            }
        }

        return found;
    }

    public bool TryGetNearestConfiguredRange(float distanceToTarget, bool hasLineOfSight, out float minRange, out float maxRange)
    {
        minRange = 0f;
        maxRange = 0f;

        if (_set == null || !_set.HasAttacks || _set.attacks == null)
            return false;

        bool found = false;
        float bestDistance = float.PositiveInfinity;
        float clampedDistance = Mathf.Max(0f, distanceToTarget);
        EnemyAttackSO[] attacks = _set.attacks;

        for (int i = 0; i < attacks.Length; i++)
        {
            EnemyAttackSO attack = attacks[i];
            if (attack == null)
                continue;
            if (attack.requireLineOfSight && !hasLineOfSight)
                continue;

            float curMin = Mathf.Max(0f, attack.minRange);
            float curMax = Mathf.Max(curMin, attack.maxRange);
            float distance = DistanceToRange(clampedDistance, curMin, curMax);

            if (!found || distance < bestDistance)
            {
                found = true;
                bestDistance = distance;
                minRange = curMin;
                maxRange = curMax;
            }
        }

        return found;
    }

    public void ResetCooldowns()
    {
        _cooldowns.Clear();
        _lastAttack = null;
        _roundRobinIndex = 0;
        _candidates.Clear();
    }

    private void BuildCandidates(EnemyBlackboard blackboard)
    {
        _candidates.Clear();
        EnemyAttackSO[] attacks = _set.attacks;
        if (attacks == null)
            return;

        for (int i = 0; i < attacks.Length; i++)
        {
            EnemyAttackSO attack = attacks[i];
            if (attack == null)
                continue;
            if (!attack.CanUse(blackboard.DistanceToTarget, blackboard.HasLineOfSight))
                continue;
            if (IsCoolingDown(attack))
                continue;

            _candidates.Add(attack);
        }

        if (_set.allowImmediateRepeat || _lastAttack == null || _candidates.Count <= 1)
            return;

        _candidates.Remove(_lastAttack);
        if (_candidates.Count == 0)
            _candidates.Add(_lastAttack);
    }

    private bool IsCoolingDown(EnemyAttackSO attack)
    {
        return _cooldowns.TryGetValue(attack, out float remain) && remain > 0f;
    }

    private EnemyAttackSO SelectWeighted()
    {
        float total = 0f;
        for (int i = 0; i < _candidates.Count; i++)
            total += Mathf.Max(0f, _candidates[i].weight);

        if (total <= 0f)
            return _candidates[RandomManager.RangeInt(0, _candidates.Count, RandomStream.Combat)];

        float roll = RandomManager.RangeFloat(0f, total, RandomStream.Combat);
        float accum = 0f;
        for (int i = 0; i < _candidates.Count; i++)
        {
            EnemyAttackSO attack = _candidates[i];
            accum += Mathf.Max(0f, attack.weight);
            if (roll <= accum)
                return attack;
        }

        return _candidates[_candidates.Count - 1];
    }

    private EnemyAttackSO SelectRoundRobin()
    {
        if (_candidates.Count == 0)
            return null;

        int start = Mathf.Max(0, _roundRobinIndex) % _candidates.Count;
        EnemyAttackSO selected = _candidates[start];
        _roundRobinIndex = start + 1;
        return selected;
    }

    private static float DistanceToRange(float value, float min, float max)
    {
        if (value < min)
            return min - value;
        if (value > max)
            return value - max;
        return 0f;
    }

    private static class ListPool<T>
    {
        private static readonly Stack<List<T>> Pool = new();

        public static List<T> Get()
        {
            if (Pool.Count > 0)
                return Pool.Pop();
            return new List<T>(8);
        }

        public static void Release(List<T> list)
        {
            if (list == null)
                return;
            list.Clear();
            Pool.Push(list);
        }
    }
}
