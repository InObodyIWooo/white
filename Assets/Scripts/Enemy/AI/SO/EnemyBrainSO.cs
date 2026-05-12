using UnityEngine;

[CreateAssetMenu(menuName = "Game/Enemy/Brain")]
public sealed class EnemyBrainSO : ScriptableObject
{
    [Header("Patrol")]
    public bool enablePatrol = true;
    [Min(0f)] public float patrolRadius = 3f;
    [Min(0f)] public float patrolSpeed = 1.5f;
    [Min(0f)] public float patrolAcceleration = 20f;
    [Min(0f)] public float patrolDeceleration = 25f;
    [Min(0f)] public float patrolArriveDistance = 0.2f;
    [Min(0f)] public float patrolPauseMin = 0.35f;
    [Min(0f)] public float patrolPauseMax = 0.85f;

    [Header("Chase")]
    [Min(0f)] public float chaseSpeed = 2.6f;
    [Min(0f)] public float chaseStopDistance = 1.2f;
    [Min(0f)] public float chaseAcceleration = 25f;
    [Min(0f)] public float chaseDeceleration = 30f;
    [Min(0f)] public float attackRangeBuffer = 0.08f;

    [Header("Combat")]
    [Min(0f)] public float combatEnterRange = 1.8f;
    [Min(0f)] public float combatExitRange = 2.4f;
    [Min(0f)] public float combatDecisionInterval = 0.1f;

    [Header("Decision")]
    [Min(0f)] public float thinkTimeMin = 0.08f;
    [Min(0f)] public float thinkTimeMax = 0.18f;

    [Header("Search")]
    [Min(0f)] public float loseSightGraceTime = 0.2f;
    [Min(0f)] public float searchDuration = 1.2f;
    [Min(0f)] public float searchSpeed = 1.8f;
    [Min(0f)] public float searchAcceleration = 22f;
    [Min(0f)] public float searchDeceleration = 28f;
    [Min(0f)] public float searchArriveDistance = 0.2f;

    [Header("Hit Reaction")]
    [Min(0f)] public float hitstunDeceleration = 45f;
    [Min(0f)] public float baseStaggerResistance = 0f;

    [Header("Perception")]
    [Min(0.05f)] public float targetSearchInterval = 0.4f;
    public bool faceTargetWhileIdle = true;
}
