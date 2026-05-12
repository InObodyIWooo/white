using UnityEngine;

public sealed class EnemyProjectileEmitter : MonoBehaviour
{
    [SerializeField] private string emitterId = "default";
    [SerializeField] private ProjectilePool pool;
    [SerializeField] private Transform firePoint;
    [SerializeField] private Vector2 localDirection = Vector2.right;
    [SerializeField] private bool useFacingByDefault = true;

    public string EmitterId => NormalizeId(emitterId);

    private void Awake()
    {
        if (pool == null)
            pool = GetComponentInChildren<ProjectilePool>(true);
    }

    public bool Fire(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard)
    {
        if (attack == null || pool == null)
            return false;

        SimpleProjectile projectile = pool.Get();
        if (projectile == null)
            return false;

        Vector2 spawnPos = firePoint != null ? (Vector2)firePoint.position : (Vector2)transform.position;
        Vector2 direction = ResolveDirection(attack, owner, blackboard, spawnPos);

        projectile.Launch(
            pool,
            spawnPos,
            direction,
            owner: null,
            attack: attack.attackData,
            speedOverride: attack.projectileSpeedOverride,
            lifetimeOverride: attack.projectileLifetimeOverride,
            attackerStunReceiver: owner);
        return true;
    }

    private Vector2 ResolveDirection(EnemyAttackSO attack, EnemyController owner, EnemyBlackboard blackboard, Vector2 spawnPos)
    {
        if (attack.projectileAimAtTarget && blackboard != null && blackboard.HasTarget)
        {
            Vector2 targetPos = blackboard.Target.position;
            Vector2 aimed = targetPos - spawnPos;
            if (aimed.sqrMagnitude > 0.0001f)
                return aimed.normalized;
        }

        Vector2 dir = attack.projectileDirection.sqrMagnitude > 0.0001f ? attack.projectileDirection : localDirection;
        bool useFacing = attack.projectileUseFacing || useFacingByDefault;
        if (useFacing)
        {
            int sign = owner != null ? owner.FacingSign : (transform.localScale.x >= 0f ? 1 : -1);
            dir.x = Mathf.Abs(dir.x) * sign;
        }

        if (dir.sqrMagnitude <= 0.0001f)
            dir = Vector2.right;

        return dir.normalized;
    }

    private static string NormalizeId(string id)
    {
        if (!string.IsNullOrWhiteSpace(id))
            return id.Trim();
        return "default";
    }
}
