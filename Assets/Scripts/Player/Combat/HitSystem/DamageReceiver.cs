using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class DamageReceiver : MonoBehaviour
{
    public event Action<HitEvent> HitReceived;
    public event Action<HitResult> HitResolved;

    [SerializeField] private bool invincible;
    [SerializeField] private HitResolver resolver;
    [SerializeField] private HitPipeline hitPipeline;
    [SerializeField] private bool useHitPipeline = true;
    [SerializeField] private CombatController ownerCombat;
    [SerializeField] private bool autoCollectProcessors = true;
    [SerializeField] private HitProcessorBase[] processors;
    [SerializeField] private bool autoCollectResultProcessors = true;
    [SerializeField] private HitResultProcessorBase[] resultProcessors;
    [SerializeField] private int runtimeProcessorCount;
    [SerializeField] private int runtimeResultProcessorCount;

    private readonly List<IHitProcessor> _processors = new();
    private readonly List<IHitResultProcessor> _resultProcessors = new();
    private HitPipelineResolveOutput _lastPipelineOutput;

    public CombatController OwnerCombat => ownerCombat;
    public HitPipelineResolveOutput LastPipelineOutput => _lastPipelineOutput;

    public bool Invincible
    {
        get => invincible;
        set => invincible = value;
    }

    private void Awake()
    {
        if (resolver == null)
            resolver = GetComponent<HitResolver>();
        if (hitPipeline == null)
            hitPipeline = GetComponent<HitPipeline>();
        if (ownerCombat == null)
            ownerCombat = GetComponentInParent<CombatController>();
        RebuildProcessors();
        RebuildResultProcessors();
    }

    private void OnEnable()
    {
        if (autoCollectProcessors)
            RebuildProcessors();
        if (autoCollectResultProcessors)
            RebuildResultProcessors();
    }

    public void ApplyHit(HitEvent hit)
    {
        if (invincible) return;

        HitReceived?.Invoke(hit);
        ownerCombat?.Events?.RaiseTookHit(hit);

        var context = new HitContext(hit, gameObject, this);
        _lastPipelineOutput = default;

        if (useHitPipeline && hitPipeline != null)
        {
            _lastPipelineOutput = hitPipeline.Resolve(context, this, _processors);
            if (_lastPipelineOutput.Consumed)
                return;

            HitResult pipelineResult = _lastPipelineOutput.Result;
            ProcessResult(pipelineResult, context, _lastPipelineOutput.ReactionApplied);
            HitResolved?.Invoke(pipelineResult);
            return;
        }

        ProcessHit(context);
        if (context.Consumed)
            return;

        HitResult result = resolver != null
            ? resolver.Resolve(context)
            : HitResolver.ResolveDefault(context);

        ProcessResult(result, context, reactionAlreadyApplied: false);
        HitResolved?.Invoke(result);
    }

    public void RebuildProcessors()
    {
        _processors.Clear();

        if (autoCollectProcessors)
        {
            var found = new List<HitProcessorBase>(16);
            CollectUnique(found, GetComponentsInChildren<HitProcessorBase>(true));
            CollectUnique(found, GetComponentsInParent<HitProcessorBase>(true));
            found.Sort((a, b) => a.Order.CompareTo(b.Order));

            for (int i = 0; i < found.Count; i++)
                _processors.Add(found[i]);
        }
        else if (processors != null)
        {
            for (int i = 0; i < processors.Length; i++)
            {
                var processor = processors[i];
                if (processor == null) continue;
                _processors.Add(processor);
            }
            _processors.Sort((a, b) => a.Order.CompareTo(b.Order));
        }

        runtimeProcessorCount = _processors.Count;
    }

    public void RebuildResultProcessors()
    {
        _resultProcessors.Clear();

        if (autoCollectResultProcessors)
        {
            var found = new List<HitResultProcessorBase>(16);
            CollectUnique(found, GetComponentsInChildren<HitResultProcessorBase>(true));
            CollectUnique(found, GetComponentsInParent<HitResultProcessorBase>(true));
            found.Sort((a, b) => a.Order.CompareTo(b.Order));

            for (int i = 0; i < found.Count; i++)
                _resultProcessors.Add(found[i]);
        }
        else if (resultProcessors != null)
        {
            for (int i = 0; i < resultProcessors.Length; i++)
            {
                var processor = resultProcessors[i];
                if (processor == null) continue;
                _resultProcessors.Add(processor);
            }
            _resultProcessors.Sort((a, b) => a.Order.CompareTo(b.Order));
        }

        runtimeResultProcessorCount = _resultProcessors.Count;
    }

    public void RegisterProcessor(IHitProcessor processor)
    {
        if (processor == null) return;
        if (_processors.Contains(processor)) return;
        _processors.Add(processor);
        _processors.Sort((a, b) => a.Order.CompareTo(b.Order));
        runtimeProcessorCount = _processors.Count;
    }

    public void UnregisterProcessor(IHitProcessor processor)
    {
        if (processor == null) return;
        _processors.Remove(processor);
        runtimeProcessorCount = _processors.Count;
    }

    public void RegisterResultProcessor(IHitResultProcessor processor)
    {
        if (processor == null) return;
        if (_resultProcessors.Contains(processor)) return;
        _resultProcessors.Add(processor);
        _resultProcessors.Sort((a, b) => a.Order.CompareTo(b.Order));
        runtimeResultProcessorCount = _resultProcessors.Count;
    }

    public void UnregisterResultProcessor(IHitResultProcessor processor)
    {
        if (processor == null) return;
        _resultProcessors.Remove(processor);
        runtimeResultProcessorCount = _resultProcessors.Count;
    }

    private void ProcessHit(HitContext ctx)
    {
        if (_processors.Count == 0) return;

        for (int i = 0; i < _processors.Count; i++)
        {
            var processor = _processors[i];
            if (processor == null) continue;
            if (processor is Behaviour behaviour && !behaviour.isActiveAndEnabled) continue;
            if (processor.Process(ctx))
            {
                ctx.Consumed = true;
                return;
            }
        }
    }

    private void ProcessResult(HitResult result, HitContext context, bool reactionAlreadyApplied)
    {
        if (_resultProcessors.Count == 0) return;

        for (int i = 0; i < _resultProcessors.Count; i++)
        {
            var processor = _resultProcessors[i];
            if (processor == null) continue;
            if (processor is Behaviour behaviour && !behaviour.isActiveAndEnabled) continue;
            if (reactionAlreadyApplied && processor is HitReactionProcessor) continue;
            processor.Process(result, context);
        }
    }

    private static void CollectUnique<T>(List<T> list, T[] source) where T : class
    {
        if (source == null) return;
        for (int i = 0; i < source.Length; i++)
        {
            T item = source[i];
            if (item == null) continue;
            if (list.Contains(item)) continue;
            list.Add(item);
        }
    }
}
