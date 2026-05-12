using UnityEngine;

public sealed class DummyProjectileShooter : MonoBehaviour
{
    [SerializeField] private ProjectilePool pool;
    [SerializeField] private Transform firePoint;
    [SerializeField, Min(0.05f)] private float interval = 1f;
    [SerializeField] private Vector2 localDirection = Vector2.right;
    [SerializeField] private bool useFacing = true;
    [SerializeField] private float speedOverride = -1f;
    [SerializeField] private float lifetimeOverride = -1f;
    [SerializeField] private AttackData attackData;
    [SerializeField] private bool autoFire = true;

    private float _timer;
    private CombatController _owner;

    private void Awake()
    {
        if (pool == null)
            pool = GetComponentInChildren<ProjectilePool>(true);
        _owner = GetComponent<CombatController>();
        _timer = interval;
    }

    private void Update()
    {
        if (!autoFire || pool == null) return;

        _timer -= Time.deltaTime;
        if (_timer > 0f) return;

        _timer = interval;
        Fire();
    }

    public void Fire()
    {
        var projectile = pool.Get();
        if (projectile == null) return;

        Vector2 dir = localDirection;
        if (useFacing)
        {
            float sign = transform.localScale.x >= 0f ? 1f : -1f;
            dir.x = Mathf.Abs(dir.x) * sign;
        }

        Vector2 pos = firePoint != null ? (Vector2)firePoint.position : (Vector2)transform.position;
        projectile.Launch(pool, pos, dir, _owner, attackData, speedOverride, lifetimeOverride, _owner);
    }
}
