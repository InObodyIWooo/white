using UnityEngine;

public sealed class FxHitStopManager : MonoBehaviour
{
    public static FxHitStopManager Instance => _instance;

    [SerializeField] private bool setAsGlobalOnAwake = true;
    [SerializeField] private bool keepAcrossScenes;
    [SerializeField] private bool destroyDuplicateInstances = true;
    [SerializeField] private bool scaleFixedDeltaTime = true;
    [SerializeField, Range(0f, 1f)] private float defaultTimeScale = 0f;

    private static FxHitStopManager _instance;
    private float _remainingTime;
    private float _appliedTimeScale = 1f;
    private float _baseFixedDeltaTime;

    private void Awake()
    {
        _baseFixedDeltaTime = Time.fixedDeltaTime;

        if (!setAsGlobalOnAwake)
            return;

        if (_instance != null && _instance != this)
        {
            Debug.LogWarning($"[FX] Duplicate FxHitStopManager found on {name}, keeping {_instance.name}.", this);
            if (destroyDuplicateInstances)
                Destroy(gameObject);
            return;
        }

        _instance = this;
        if (keepAcrossScenes)
            DontDestroyOnLoad(gameObject);
    }

    private void OnDisable()
    {
        if (_instance == this)
            RestoreTimeScale();
    }

    private void Update()
    {
        if (_remainingTime <= 0f)
            return;

        _remainingTime = Mathf.Max(0f, _remainingTime - Time.unscaledDeltaTime);
        if (_remainingTime > 0f)
            return;

        RestoreTimeScale();
    }

    public void RequestHitStop(float duration, float timeScale = -1f)
    {
        if (duration <= 0f)
            return;

        float requestedScale = timeScale < 0f ? defaultTimeScale : Mathf.Clamp01(timeScale);
        bool shouldApplyScale = _remainingTime <= 0f || requestedScale < _appliedTimeScale;

        _remainingTime = Mathf.Max(_remainingTime, duration);
        if (shouldApplyScale)
            ApplyTimeScale(requestedScale);
    }

    public static void Request(float duration, float timeScale = -1f)
    {
        if (_instance == null)
            return;
        _instance.RequestHitStop(duration, timeScale);
    }

    private void ApplyTimeScale(float scale)
    {
        _appliedTimeScale = Mathf.Clamp01(scale);
        Time.timeScale = _appliedTimeScale;
        if (scaleFixedDeltaTime)
            Time.fixedDeltaTime = _baseFixedDeltaTime * _appliedTimeScale;
    }

    private void RestoreTimeScale()
    {
        _remainingTime = 0f;
        _appliedTimeScale = 1f;
        Time.timeScale = 1f;
        if (scaleFixedDeltaTime)
            Time.fixedDeltaTime = _baseFixedDeltaTime;
    }
}
