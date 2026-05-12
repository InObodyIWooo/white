using System.Collections;
using UnityEngine;

public sealed class FxAutoPlay : MonoBehaviour
{
    [SerializeField] private Animator animator;
    [SerializeField] private ParticleSystem particles;
    [SerializeField] private string playTriggerName = "FXTrig";
    [SerializeField] private bool autoRelease = true;
    [SerializeField, Min(0f)] private float lifetime = 1f;
    [SerializeField] private bool useParticleDuration = true;
    [SerializeField] private bool useUnscaledTime;

    private FxPooledInstance _pooled;
    private Coroutine _routine;
    private int _playTrigger;
    private float _lifetimeOverride = -1f;
    private bool _useUnscaledTimeOverride;
    private bool _hasUnscaledTimeOverride;

    private void Awake()
    {
        if (animator == null)
            animator = GetComponentInChildren<Animator>();
        if (particles == null)
            particles = GetComponentInChildren<ParticleSystem>();
        _pooled = GetComponentInParent<FxPooledInstance>();
        _playTrigger = string.IsNullOrWhiteSpace(playTriggerName) ? 0 : Animator.StringToHash(playTriggerName);
    }

    public void ApplySpawnRequest(FxSpawnRequest request)
    {
        _lifetimeOverride = request.LifetimeOverride;
        _useUnscaledTimeOverride = request.UseUnscaledTime;
        _hasUnscaledTimeOverride = request.HasUseUnscaledTimeOverride;
    }

    private void OnEnable()
    {
        if (_pooled == null)
            _pooled = GetComponentInParent<FxPooledInstance>();

        PlayFx();
        if (!autoRelease) return;

        float time = ResolveLifetime();
        if (time <= 0f)
            return;

        if (_routine != null)
            StopCoroutine(_routine);
        _routine = StartCoroutine(AutoRelease(time));
    }

    private void OnDisable()
    {
        if (_routine != null)
        {
            StopCoroutine(_routine);
            _routine = null;
        }

        _lifetimeOverride = -1f;
        _hasUnscaledTimeOverride = false;
    }

    private void PlayFx()
    {
        if (animator != null && _playTrigger != 0)
            animator.SetTrigger(_playTrigger);
        if (particles != null)
            particles.Play(true);
    }

    private float ResolveLifetime()
    {
        if (_lifetimeOverride >= 0f)
            return _lifetimeOverride;

        if (useParticleDuration && particles != null)
        {
            var main = particles.main;
            return main.duration + main.startLifetime.constantMax;
        }
        return lifetime;
    }

    private IEnumerator AutoRelease(float time)
    {
        bool unscaled = _hasUnscaledTimeOverride ? _useUnscaledTimeOverride : useUnscaledTime;
        if (unscaled)
            yield return new WaitForSecondsRealtime(time);
        else
            yield return new WaitForSeconds(time);
        
        if (_pooled != null)
        {
            _pooled.Release();
            
            yield break;
        }

        gameObject.SetActive(false);
    }
}
