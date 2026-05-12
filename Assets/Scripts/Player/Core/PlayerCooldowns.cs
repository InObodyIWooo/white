using System;
using System.Collections.Generic;
using UnityEngine;

public static class PlayerCooldownIds
{
    public const string Dash = "locomotion.dash";
    public const string Roll = "locomotion.roll";
    public const string Slide = "locomotion.slide";
    public const string Skill1 = "combat.skill1";
    public const string Skill2 = "combat.skill2";

    public static string SkillSlot(int slotIndex)
    {
        return slotIndex switch
        {
            0 => Skill1,
            1 => Skill2,
            _ => string.Empty
        };
    }
}

public readonly struct CooldownSnapshot
{
    public readonly string Id;
    public readonly float Remaining;
    public readonly float Duration;

    public CooldownSnapshot(string id, float remaining, float duration)
    {
        Id = id ?? string.Empty;
        Remaining = Mathf.Max(0f, remaining);
        Duration = Mathf.Max(0f, duration);
    }

    public bool IsReady => Remaining <= 0.0001f;
    public float NormalizedRemaining => Duration <= 0f ? 0f : Mathf.Clamp01(Remaining / Duration);
    public float NormalizedElapsed => Duration <= 0f ? 1f : Mathf.Clamp01((Duration - Remaining) / Duration);
}

public interface IPlayerCooldownReadOnly
{
    event Action<CooldownSnapshot> CooldownChanged;
    bool IsReady(string cooldownId);
    bool IsOnCooldown(string cooldownId);
    CooldownSnapshot GetSnapshot(string cooldownId);
    void FillSnapshots(List<CooldownSnapshot> buffer);
}

public sealed class PlayerCooldowns : IPlayerCooldownReadOnly
{
    private sealed class Entry
    {
        public float Remaining;
        public float Duration;
    }

    private readonly Dictionary<string, Entry> _entries = new(StringComparer.Ordinal);

    public event Action<CooldownSnapshot> CooldownChanged;

    public void Tick(float deltaTime)
    {
        if (deltaTime <= 0f || _entries.Count == 0)
            return;

        foreach (var pair in _entries)
        {
            Entry entry = pair.Value;
            if (entry.Remaining <= 0f)
                continue;

            float next = Mathf.Max(0f, entry.Remaining - deltaTime);
            if (Mathf.Approximately(next, entry.Remaining))
                continue;

            entry.Remaining = next;
            RaiseChanged(pair.Key, entry);
        }
    }

    public void Configure(string cooldownId, float duration)
    {
        if (!TryGetOrCreate(cooldownId, out Entry entry))
            return;

        float clampedDuration = Mathf.Max(0f, duration);
        bool durationChanged = !Mathf.Approximately(entry.Duration, clampedDuration);
        bool remainingChanged = entry.Remaining > clampedDuration;

        entry.Duration = clampedDuration;
        if (remainingChanged)
            entry.Remaining = clampedDuration;

        if (durationChanged || remainingChanged)
            RaiseChanged(cooldownId, entry);
    }

    public void Start(string cooldownId, float duration)
    {
        if (!TryGetOrCreate(cooldownId, out Entry entry))
            return;

        float clampedDuration = Mathf.Max(0f, duration);
        entry.Duration = clampedDuration;
        entry.Remaining = clampedDuration;
        RaiseChanged(cooldownId, entry);
    }

    public void Clear(string cooldownId)
    {
        if (!TryGetEntry(cooldownId, out Entry entry))
            return;

        if (entry.Remaining <= 0f)
            return;

        entry.Remaining = 0f;
        RaiseChanged(cooldownId, entry);
    }

    public bool IsReady(string cooldownId)
    {
        return GetRemaining(cooldownId) <= 0.0001f;
    }

    public bool IsOnCooldown(string cooldownId)
    {
        return GetRemaining(cooldownId) > 0.0001f;
    }

    public float GetRemaining(string cooldownId)
    {
        if (!TryGetEntry(cooldownId, out Entry entry))
            return 0f;
        return entry.Remaining;
    }

    public CooldownSnapshot GetSnapshot(string cooldownId)
    {
        if (!TryGetEntry(cooldownId, out Entry entry))
            return new CooldownSnapshot(cooldownId, 0f, 0f);

        return new CooldownSnapshot(cooldownId, entry.Remaining, entry.Duration);
    }

    public void FillSnapshots(List<CooldownSnapshot> buffer)
    {
        if (buffer == null)
            return;

        buffer.Clear();
        foreach (var pair in _entries)
            buffer.Add(new CooldownSnapshot(pair.Key, pair.Value.Remaining, pair.Value.Duration));
    }

    private bool TryGetOrCreate(string cooldownId, out Entry entry)
    {
        if (string.IsNullOrWhiteSpace(cooldownId))
        {
            entry = null;
            return false;
        }

        if (_entries.TryGetValue(cooldownId, out entry))
            return true;

        entry = new Entry();
        _entries.Add(cooldownId, entry);
        return true;
    }

    private bool TryGetEntry(string cooldownId, out Entry entry)
    {
        if (string.IsNullOrWhiteSpace(cooldownId))
        {
            entry = null;
            return false;
        }

        return _entries.TryGetValue(cooldownId, out entry);
    }

    private void RaiseChanged(string cooldownId, Entry entry)
    {
        CooldownChanged?.Invoke(new CooldownSnapshot(cooldownId, entry.Remaining, entry.Duration));
    }
}
