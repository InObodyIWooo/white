using UnityEngine;

public abstract class HitResultProcessorBase : MonoBehaviour, IHitResultProcessor
{
    [SerializeField] private int order = 0;
    public int Order => order;

    public abstract void Process(HitResult result, HitContext context);
}
