using UnityEngine;

[CreateAssetMenu(menuName = "Game/Enemy/Attack")]
public sealed class EnemyAttackSO : ScriptableObject
{
    public string attackId = "EnemyAttack";
    public int animationId;
    public EnemyAttackMode mode = EnemyAttackMode.MeleeHitbox;

    [Header("Timing")]
    [Min(0f)] public float cooldown = 0.8f;

    [Header("Selection")]
    [Min(0f)] public float minRange = 0f;
    [Min(0f)] public float maxRange = 1.5f;
    [Min(0f)] public float weight = 1f;
    public bool requireLineOfSight;

    [Header("Movement")]
    public bool lockMovement = true;
    public bool faceTargetDuringAttack = true;
    public float moveSpeedDuringWindup;

    [Header("Stagger")]
    [Min(0f)] public float staggerResistanceBonus;

    [Header("Hit Data")]
    public AttackData attackData;

    [Header("Melee")]
    public string meleeHitboxId = "default";
    [Min(0.01f)] public float meleeActiveTime = 0.08f;
    public bool meleeWindowByAnimationEvents = true;
    public bool meleeUseFacing = true;
    public bool meleeUseDirectionOverride;
    public Vector2 meleeDirection = Vector2.right;

    [Header("Projectile")]
    public string projectileEmitterId = "default";
    public bool projectileAimAtTarget = true;
    public bool projectileUseFacing = true;
    public Vector2 projectileDirection = Vector2.right;
    public float projectileSpeedOverride = -1f;
    public float projectileLifetimeOverride = -1f;

    public bool CanUse(float distanceToTarget, bool hasLineOfSight)
    {
        if (distanceToTarget < minRange)
            return false;
        if (distanceToTarget > Mathf.Max(minRange, maxRange))
            return false;
        if (requireLineOfSight && !hasLineOfSight)
            return false;
        return true;
    }
}

public enum EnemyAttackMode
{
    MeleeHitbox = 0,
    Projectile = 1
}
