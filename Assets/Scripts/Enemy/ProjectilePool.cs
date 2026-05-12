using System.Collections.Generic;
using UnityEngine;

public sealed class ProjectilePool : MonoBehaviour
{
    [SerializeField] private SimpleProjectile prefab;
    [SerializeField, Min(0)] private int prewarmCount = 8;
    [SerializeField] private Transform container;

    private readonly Queue<SimpleProjectile> _pool = new();

    private void Awake()
    {
        Prewarm();
    }

    public SimpleProjectile Get()
    {
        if (prefab == null) return null;

        if (_pool.Count == 0)
            CreateInstance();

        var projectile = _pool.Dequeue();
        projectile.gameObject.SetActive(true);
        return projectile;
    }

    public void Release(SimpleProjectile projectile)
    {
        if (projectile == null) return;
        projectile.gameObject.SetActive(false);
        _pool.Enqueue(projectile);
    }

    private void Prewarm()
    {
        if (prefab == null) return;

        for (int i = 0; i < prewarmCount; i++)
            CreateInstance();
    }

    private void CreateInstance()
    {
        var parent = container != null ? container : transform;
        var instance = Instantiate(prefab, parent);
        instance.SetPool(this);
        instance.gameObject.SetActive(false);
        _pool.Enqueue(instance);
    }
}
