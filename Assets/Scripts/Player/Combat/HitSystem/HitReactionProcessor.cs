using UnityEngine;

public sealed class HitReactionProcessor : HitResultProcessorBase
{
    [SerializeField] private MonoBehaviour reactionReceiver;
    [SerializeField] private MonoBehaviour resistanceProvider;
    [SerializeField, Min(0f)] private float baseStaggerResistance;
    [SerializeField] private bool requirePositiveHitstun = true;
    [SerializeField] private bool interruptOnStagger = true;

    private IHitReactionReceiver _cachedReactionReceiver;
    private IHitStaggerResistanceProvider _cachedResistanceProvider;

    private void Awake()
    {
        CacheInterfaces();
    }

    private void OnEnable()
    {
        if (_cachedReactionReceiver == null || _cachedResistanceProvider == null)
            CacheInterfaces();
    }

    public override void Process(HitResult result, HitContext context)
    {
        if (_cachedReactionReceiver == null) return;

        if (requirePositiveHitstun && result.Hitstun <= 0f) return;

        float resistance = Mathf.Max(0f, baseStaggerResistance);
        if (_cachedResistanceProvider != null)
        {
            float dynamicResistance = Mathf.Max(0f, _cachedResistanceProvider.CurrentStaggerResistance);
            if (ShouldIgnoreBlockResistance(result))
                dynamicResistance = 0f;
            resistance += dynamicResistance;
        }

        if (result.Impact <= resistance) return;

        _cachedReactionReceiver.RequestHitReaction(new HitReactionRequest(result, result.Hitstun, interruptOnStagger));
    }

    private bool ShouldIgnoreBlockResistance(HitResult result)
    {
        if (result.GuardType != GuardResolveType.None) return false;
        if (!(_cachedResistanceProvider is CombatController combat)) return false;

        CombatActionSO action = combat.CurrentActionData;
        return action != null && action.actionType == CombatActionType.Block;
    }

    private void CacheInterfaces()
    {
        _cachedReactionReceiver = reactionReceiver as IHitReactionReceiver;
        _cachedResistanceProvider = resistanceProvider as IHitStaggerResistanceProvider;

        if (_cachedReactionReceiver == null)
            _cachedReactionReceiver = FindInterfaceInParents<IHitReactionReceiver>(transform);
        if (_cachedResistanceProvider == null)
            _cachedResistanceProvider = FindInterfaceInParents<IHitStaggerResistanceProvider>(transform);
    }

    private static TInterface FindInterfaceInParents<TInterface>(Transform root) where TInterface : class
    {
        if (root == null) return null;

        MonoBehaviour[] behaviours = root.GetComponentsInParent<MonoBehaviour>(true);
        for (int i = 0; i < behaviours.Length; i++)
        {
            if (behaviours[i] is TInterface target)
                return target;
        }

        return null;
    }
}
