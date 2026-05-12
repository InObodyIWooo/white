using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class CombatTraitSystem : MonoBehaviour
{
    [SerializeField] private CombatTraitSO[] traits;
    [SerializeField] private int runtimeTraitCount;

    private readonly Dictionary<string, List<CombatTraitSO>> _runtimeTraitSources = new(StringComparer.Ordinal);
    private CombatEventHub _boundHub;
    private CombatContext _boundContext;

    public void Bind(CombatEventHub hub, CombatContext ctx)
    {
        if (_boundHub == hub && _boundContext == ctx)
            return;

        if (_boundHub != null)
            Unbind(_boundHub, _boundContext);

        _boundHub = hub;
        _boundContext = ctx;
        BindTraitList(traits, hub, ctx);

        foreach (KeyValuePair<string, List<CombatTraitSO>> source in _runtimeTraitSources)
            BindTraitList(source.Value, hub, ctx);
    }

    public void Unbind(CombatEventHub hub, CombatContext ctx)
    {
        UnbindTraitList(traits, hub, ctx);

        foreach (KeyValuePair<string, List<CombatTraitSO>> source in _runtimeTraitSources)
            UnbindTraitList(source.Value, hub, ctx);

        if (_boundHub == hub && _boundContext == ctx)
        {
            _boundHub = null;
            _boundContext = null;
        }
    }

    public void SetRuntimeTraitSource(string sourceId, IReadOnlyList<CombatTraitSO> runtimeTraits)
    {
        string normalizedSourceId = NormalizeSourceId(sourceId);
        if (string.IsNullOrEmpty(normalizedSourceId))
            return;

        if (_runtimeTraitSources.TryGetValue(normalizedSourceId, out List<CombatTraitSO> existing))
        {
            if (_boundHub != null)
                UnbindTraitList(existing, _boundHub, _boundContext);
            _runtimeTraitSources.Remove(normalizedSourceId);
        }

        if (runtimeTraits != null && runtimeTraits.Count > 0)
        {
            var copy = new List<CombatTraitSO>(runtimeTraits.Count);
            for (int i = 0; i < runtimeTraits.Count; i++)
            {
                CombatTraitSO trait = runtimeTraits[i];
                if (trait != null)
                    copy.Add(trait);
            }

            if (copy.Count > 0)
            {
                _runtimeTraitSources[normalizedSourceId] = copy;
                if (_boundHub != null)
                    BindTraitList(copy, _boundHub, _boundContext);
            }
        }

        RebuildRuntimeTraitCount();
    }

    public void RemoveRuntimeTraitSource(string sourceId)
    {
        SetRuntimeTraitSource(sourceId, null);
    }

    private void BindTraitList(IReadOnlyList<CombatTraitSO> source, CombatEventHub hub, CombatContext ctx)
    {
        if (source == null || hub == null)
            return;

        for (int i = 0; i < source.Count; i++)
        {
            CombatTraitSO trait = source[i];
            if (trait != null)
                trait.Bind(hub, ctx);
        }
    }

    private void UnbindTraitList(IReadOnlyList<CombatTraitSO> source, CombatEventHub hub, CombatContext ctx)
    {
        if (source == null || hub == null)
            return;

        for (int i = 0; i < source.Count; i++)
        {
            CombatTraitSO trait = source[i];
            if (trait != null)
                trait.Unbind(hub, ctx);
        }
    }

    private void RebuildRuntimeTraitCount()
    {
        int count = 0;
        foreach (KeyValuePair<string, List<CombatTraitSO>> source in _runtimeTraitSources)
        {
            if (source.Value != null)
                count += source.Value.Count;
        }

        runtimeTraitCount = count;
    }

    private static string NormalizeSourceId(string sourceId)
    {
        return string.IsNullOrWhiteSpace(sourceId) ? string.Empty : sourceId.Trim();
    }
}
