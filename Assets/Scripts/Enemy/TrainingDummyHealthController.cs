using UnityEngine;

[DisallowMultipleComponent]
public sealed class TrainingDummyHealthController : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private HitEffectController healthSource;

    [Header("Refill")]
    [SerializeField, Range(0f, 1f)] private float refillThresholdNormalized = 0.1f;
    [SerializeField] private bool refillWhenHealthDepleted = true;
    [SerializeField, Min(0f)] private float refillDelay;

    private bool _refillPending;
    private float _refillTimer;

    private void Reset()
    {
        ResolveReferences();
    }

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnValidate()
    {
        if (!Application.isPlaying)
            ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
        _refillPending = false;
        _refillTimer = 0f;
    }

    private void Update()
    {
        if (!_refillPending || healthSource == null)
            return;

        _refillTimer = Mathf.Max(0f, _refillTimer - Time.deltaTime);
        if (_refillTimer > 0f)
            return;

        _refillPending = false;
        healthSource.ResetHealth();
    }

    private void OnHealthChanged(float current, float max)
    {
        if (healthSource == null)
            return;

        float safeMax = Mathf.Max(1f, max);
        float threshold = safeMax * Mathf.Clamp01(refillThresholdNormalized);
        if (current > 0f && current <= threshold)
            ScheduleRefill();
    }

    private void OnDied()
    {
        if (refillWhenHealthDepleted)
            ScheduleRefill();
    }

    private void ScheduleRefill()
    {
        if (_refillPending)
            return;

        _refillPending = true;
        _refillTimer = Mathf.Max(0f, refillDelay);
    }

    private void Subscribe()
    {
        if (healthSource == null)
            return;

        healthSource.HealthChanged -= OnHealthChanged;
        healthSource.Died -= OnDied;
        healthSource.HealthChanged += OnHealthChanged;
        healthSource.Died += OnDied;
    }

    private void Unsubscribe()
    {
        if (healthSource == null)
            return;

        healthSource.HealthChanged -= OnHealthChanged;
        healthSource.Died -= OnDied;
    }

    private void ResolveReferences()
    {
        if (healthSource == null)
            healthSource = GetComponentInChildren<HitEffectController>(true);
    }
}
