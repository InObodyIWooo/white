using UnityEngine;

[CreateAssetMenu(menuName = "Game/Enemy/Attack Set")]
public sealed class EnemyAttackSetSO : ScriptableObject
{
    public EnemyAttackSelectionMode selectionMode = EnemyAttackSelectionMode.WeightedRandom;
    public bool allowImmediateRepeat = true;
    public EnemyAttackSO[] attacks;

    public bool HasAttacks => attacks != null && attacks.Length > 0;
}

public enum EnemyAttackSelectionMode
{
    WeightedRandom = 0,
    RoundRobin = 1
}
