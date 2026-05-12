using UnityEngine;

public readonly struct FxHandle
{
    private readonly FxPooledInstance _instance;

    public FxHandle(FxPooledInstance instance)
    {
        _instance = instance;
    }

    public bool IsValid => _instance != null && _instance.gameObject.activeInHierarchy;
    public GameObject GameObject => _instance != null ? _instance.gameObject : null;
    public Transform Transform => _instance != null ? _instance.transform : null;

    public void Release()
    {
        if (_instance == null)
            return;
        _instance.Release();
    }
}
