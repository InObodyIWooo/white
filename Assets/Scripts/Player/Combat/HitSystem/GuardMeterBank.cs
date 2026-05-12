using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class GuardMeterBank : MonoBehaviour
{
    [Header("Default")]
    [SerializeField] private GuardMeterProfileSO defaultProfile;

    [Header("Debug")]
    [SerializeField] private int runtimeMeterCount;

    public event Action<string, float, float> MeterChanged;

    private readonly Dictionary<string, MeterState> _meters = new();
    private readonly List<MeterState> _meterList = new();

    private void Update()
    {
        float dt = Time.deltaTime;
        for (int i = 0; i < _meterList.Count; i++)
        {
            MeterState meter = _meterList[i];
            float prevCurrent = meter.Current;
            float prevMax = meter.Max;
            meter.Tick(dt);
            RaiseChangedIfNeeded(meter, prevCurrent, prevMax);
        }
    }

    public void EnsureMeter(string meterKey, GuardMeterProfileSO profile, bool resetToFull)
    {
        MeterState meter = GetOrCreateMeter(meterKey, profile);
        float prevCurrent = meter.Current;
        float prevMax = meter.Max;
        if (resetToFull)
            meter.ResetToFull();
        RaiseChangedIfNeeded(meter, prevCurrent, prevMax);
    }

    public bool Consume(string meterKey, GuardMeterProfileSO profile, float amount, out float current)
    {
        MeterState meter = GetOrCreateMeter(meterKey, profile);
        float prevCurrent = meter.Current;
        float prevMax = meter.Max;
        bool broken = meter.Consume(amount);
        //Debug.Log(meterKey + " " + meter.Current);
        current = meter.Current;
        RaiseChangedIfNeeded(meter, prevCurrent, prevMax);
        return broken;
    }

    public float GetCurrent(string meterKey, GuardMeterProfileSO profile)
    {
        return GetOrCreateMeter(meterKey, profile).Current;
    }

    public bool TryGetCurrentAndMax(string meterKey, GuardMeterProfileSO profile, out float current, out float max)
    {
        MeterState meter = GetOrCreateMeter(meterKey, profile);
        current = meter.Current;
        max = meter.Max;
        return true;
    }

    private MeterState GetOrCreateMeter(string meterKey, GuardMeterProfileSO profile)
    {
        string key = NormalizeKey(meterKey);
        GuardMeterProfileSO resolvedProfile = profile != null ? profile : defaultProfile;

        if (_meters.TryGetValue(key, out MeterState state))
        {
            state.SetProfile(resolvedProfile);
            return state;
        }

        state = new MeterState(key, resolvedProfile);
        _meters.Add(key, state);
        _meterList.Add(state);
        runtimeMeterCount = _meters.Count;
        MeterChanged?.Invoke(state.Key, state.Current, state.Max);
        return state;
    }

    private static string NormalizeKey(string meterKey)
    {
        if (!string.IsNullOrWhiteSpace(meterKey))
            return meterKey.Trim();
        return "default";
    }

    private void RaiseChangedIfNeeded(MeterState meter, float prevCurrent, float prevMax)
    {
        if (meter == null)
            return;

        const float eps = 0.0001f;
        if (Mathf.Abs(meter.Current - prevCurrent) <= eps && Mathf.Abs(meter.Max - prevMax) <= eps)
            return;

        MeterChanged?.Invoke(meter.Key, meter.Current, meter.Max);
    }

    private sealed class MeterState
    {
        private const float FallbackMax = 100f;
        private const float FallbackRegenDelay = 0f;
        private const float FallbackRegenRate = 0f;

        private GuardMeterProfileSO _profile;
        private float _current;
        private float _regenTimer;
        private float _max;
        private float _regenDelay;
        private float _regenRate;

        public string Key { get; }
        public float Current => _current;
        public float Max => _max;
        public bool IsBroken => _current <= 0f;

        public MeterState(string key, GuardMeterProfileSO profile)
        {
            Key = key;
            SetProfile(profile, true);
            _current = _max;
            _regenTimer = 0f;
        }

        public void SetProfile(GuardMeterProfileSO profile, bool force = false)
        {
            if (!force && _profile == profile)
                return;

            float oldMax = _max;
            float ratio = oldMax > 0.0001f ? Mathf.Clamp01(_current / oldMax) : 1f;

            _profile = profile;
            _max = _profile != null ? Mathf.Max(1f, _profile.MaxValue) : FallbackMax;
            _regenDelay = _profile != null ? Mathf.Max(0f, _profile.RegenDelay) : FallbackRegenDelay;
            _regenRate = _profile != null ? Mathf.Max(0f, _profile.RegenRate) : FallbackRegenRate;
            _current = Mathf.Clamp(_max * ratio, 0f, _max);
            _regenTimer = Mathf.Min(_regenTimer, _regenDelay);
        }

        public void Tick(float dt)
        {
            if (_current >= _max)
                return;

            if (_regenTimer > 0f)
            {
                _regenTimer = Mathf.Max(0f, _regenTimer - dt);
                return;
            }

            if (_regenRate <= 0f)
                return;

            _current = Mathf.Min(_max, _current + _regenRate * dt);
        }

        public bool Consume(float amount)
        {
            if (amount <= 0f)
                return IsBroken;

            _current = Mathf.Max(0f, _current - amount);
            _regenTimer = _regenDelay;
            return IsBroken;
        }

        public void ResetToFull()
        {
            _current = _max;
            _regenTimer = 0f;
        }
    }
}
