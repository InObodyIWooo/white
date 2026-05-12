using UnityEngine;

public abstract class HitProcessorBase : MonoBehaviour, IHitProcessor
{
    [SerializeField] private int order = 0;
    public int Order => order;

    public abstract bool Process(HitContext ctx);
}
