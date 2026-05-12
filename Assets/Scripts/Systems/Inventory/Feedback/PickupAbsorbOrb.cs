using System;
using UnityEngine;

[DisallowMultipleComponent]
[RequireComponent(typeof(SpriteRenderer))]
public sealed class PickupAbsorbOrb : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private TrailRenderer trailRenderer;

    [Header("Behavior")]
    [SerializeField] private bool useUnscaledTime;
    [SerializeField, Min(0.001f)] private float arriveDistance = 0.05f;
    [SerializeField, Min(0.01f)] private float pathOffsetFrequency = 5f;

    private Transform _targetTransform;
    private Action<PickupAbsorbOrb> _completed;
    private Vector3 _cachedTargetPosition;
    private Vector3 _simulatedPosition;
    private Vector2 _velocity;
    private float _baseSpeed;
    private float _initialVelocityHoldDuration;
    private float _maxTurnRadiansPerSecond;
    private float _pathOffsetAmount;
    private float _pathOffsetPhase;
    private float _convergeDistance;
    private float _minSpeedNearTarget;
    private float _nearTangentialDamping;
    private float _shrinkStartDistance;
    private float _elapsed;
    private Vector3 _baseScale = Vector3.one;
    private Color _baseSpriteColor = Color.white;
    private GradientColorKey[] _baseTrailColorKeys;
    private GradientAlphaKey[] _baseTrailAlphaKeys;
    private Color _activeSpriteColor = Color.white;
    private GradientColorKey[] _activeTrailColorKeys;
    private GradientAlphaKey[] _activeTrailAlphaKeys;
    private bool _active;

    private void Awake()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();
        if (trailRenderer == null)
            trailRenderer = GetComponent<TrailRenderer>();

        _baseScale = transform.localScale == Vector3.zero ? Vector3.one : transform.localScale;
        if (spriteRenderer != null)
            _baseSpriteColor = spriteRenderer.color;
        CacheTrailBaseGradient();
    }

    private void Update()
    {
        if (!_active)
            return;

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        _elapsed += deltaTime;
        Vector3 targetPosition = ResolveTargetPosition();
        Vector2 toTarget = (Vector2)(targetPosition - _simulatedPosition);
        float distance = toTarget.magnitude;

        if (distance <= arriveDistance)
        {
            Complete();
            return;
        }

        Vector2 desiredDirection = distance > 0.0001f ? toTarget / distance : Vector2.zero;
        Vector2 currentDirection = _velocity.sqrMagnitude > 0.0001f ? _velocity.normalized : desiredDirection;
        float close01 = 1f - Mathf.Clamp01(distance / Mathf.Max(arriveDistance, _convergeDistance));
        float currentSpeed = Mathf.Lerp(_baseSpeed, _minSpeedNearTarget, close01);
        bool shouldHoming = _elapsed >= _initialVelocityHoldDuration;
        if (shouldHoming)
        {
            float currentTurnRate = Mathf.Lerp(_maxTurnRadiansPerSecond, _maxTurnRadiansPerSecond * 1.85f, close01);
            currentDirection = RotateDirectionTowards(currentDirection, desiredDirection, currentTurnRate * deltaTime);

            Vector2 desiredVelocity = currentDirection * currentSpeed;
            float radialComponent = Vector2.Dot(desiredVelocity, desiredDirection);
            float minimumRadialSpeed = currentSpeed * Mathf.Lerp(0.12f, 0.9f, close01);
            Vector2 radialVelocity = desiredDirection * Mathf.Max(minimumRadialSpeed, radialComponent);
            Vector2 tangentialVelocity = desiredVelocity - (desiredDirection * radialComponent);
            float tangentialDecay = Mathf.Clamp01(close01 * _nearTangentialDamping * deltaTime);
            tangentialVelocity = Vector2.Lerp(tangentialVelocity, Vector2.zero, tangentialDecay);

            _velocity = radialVelocity + tangentialVelocity;
            if (_velocity.sqrMagnitude <= 0.0001f)
                _velocity = desiredDirection * currentSpeed;
        }
        else
        {
            _velocity = currentDirection * _baseSpeed;
        }

        _simulatedPosition += (Vector3)(_velocity * deltaTime);

        float offsetFadeDistance = Mathf.Max(_convergeDistance, _shrinkStartDistance);
        float offsetStrength = distance <= offsetFadeDistance
            ? Mathf.Clamp01(distance / Mathf.Max(0.0001f, offsetFadeDistance))
            : 1f;
        Vector2 offsetDirection = _velocity.sqrMagnitude > 0.0001f ? _velocity.normalized : currentDirection;
        Vector2 lateral = new(-offsetDirection.y, offsetDirection.x);
        Vector3 offset = (Vector3)(lateral * (Mathf.Sin(_elapsed * pathOffsetFrequency + _pathOffsetPhase) * _pathOffsetAmount * offsetStrength));
        transform.position = _simulatedPosition + offset;

        ApplyShrink(distance);
    }

    public void Initialize(
        Sprite sprite,
        bool useSpriteColorOverride,
        Color spriteColorOverride,
        bool useTrailColorOverride,
        Color trailColorOverride,
        Vector3 startPosition,
        Transform targetTransform,
        Vector3 fallbackTargetPosition,
        Vector2 initialDirection,
        float speed,
        float initialVelocityHoldDuration,
        float maxTurnDegreesPerSecond,
        float pathOffsetAmount,
        float convergeDistance,
        float minSpeedNearTarget,
        float nearTangentialDamping,
        float shrinkStartDistance,
        Action<PickupAbsorbOrb> onCompleted)
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponent<SpriteRenderer>();

        _targetTransform = targetTransform;
        _cachedTargetPosition = fallbackTargetPosition;
        _simulatedPosition = startPosition;
        _baseSpeed = Mathf.Max(0f, speed);
        _velocity = initialDirection.sqrMagnitude > 0.0001f
            ? initialDirection.normalized * _baseSpeed
            : Vector2.up * _baseSpeed;
        _initialVelocityHoldDuration = Mathf.Max(0f, initialVelocityHoldDuration);
        _maxTurnRadiansPerSecond = Mathf.Max(0f, maxTurnDegreesPerSecond) * Mathf.Deg2Rad;
        _pathOffsetAmount = Mathf.Max(0f, pathOffsetAmount);
        _pathOffsetPhase = RandomManager.RangeFloat(0f, Mathf.PI * 2f, RandomStream.Fx);
        _convergeDistance = Mathf.Max(arriveDistance, convergeDistance);
        _minSpeedNearTarget = Mathf.Clamp(minSpeedNearTarget, 0f, _baseSpeed);
        _nearTangentialDamping = Mathf.Max(0f, nearTangentialDamping);
        _shrinkStartDistance = Mathf.Max(arriveDistance, shrinkStartDistance);
        _completed = onCompleted;
        _elapsed = 0f;
        _active = true;
        _activeSpriteColor = useSpriteColorOverride ? spriteColorOverride : _baseSpriteColor;
        _activeTrailColorKeys = BuildActiveTrailColorKeys(useTrailColorOverride, trailColorOverride);
        _activeTrailAlphaKeys = CloneAlphaKeys(_baseTrailAlphaKeys);

        if (trailRenderer != null)
            trailRenderer.emitting = false;

        transform.position = startPosition;
        transform.localScale = _baseScale;

        if (spriteRenderer != null)
        {
            if (sprite != null)
                spriteRenderer.sprite = sprite;
            spriteRenderer.color = _activeSpriteColor;
            spriteRenderer.enabled = spriteRenderer.sprite != null;
        }
        if (trailRenderer != null)
        {
            ApplyTrailAlphaScale(1f);
            trailRenderer.Clear();
            trailRenderer.emitting = true;
        }
        gameObject.SetActive(true);
    }

    public void HideImmediate()
    {
        _active = false;
        if (spriteRenderer != null)
            spriteRenderer.enabled = false;
        if (trailRenderer != null)
        {
            trailRenderer.emitting = false;
            trailRenderer.Clear();
            ApplyTrailAlphaScale(1f);
        }
        transform.localScale = _baseScale;
        gameObject.SetActive(false);
    }

    private Vector3 ResolveTargetPosition()
    {
        if (_targetTransform != null)
            _cachedTargetPosition = _targetTransform.position;

        return _cachedTargetPosition;
    }

    private void ApplyShrink(float distance)
    {
        float scaleFactor = 1f;
        if (distance <= _shrinkStartDistance)
            scaleFactor = Mathf.Clamp01(distance / Mathf.Max(0.0001f, _shrinkStartDistance));

        transform.localScale = _baseScale * scaleFactor;

        if (spriteRenderer != null)
        {
            Color spriteColor = _activeSpriteColor;
            spriteColor.a *= scaleFactor;
            spriteRenderer.color = spriteColor;
        }

        ApplyTrailAlphaScale(scaleFactor);
    }

    private void Complete()
    {
        _active = false;
        _completed?.Invoke(this);
    }

    private static Vector2 RotateDirectionTowards(Vector2 currentDirection, Vector2 desiredDirection, float maxRadiansDelta)
    {
        if (desiredDirection.sqrMagnitude <= 0.0001f)
            return currentDirection.sqrMagnitude > 0.0001f ? currentDirection.normalized : Vector2.up;

        if (currentDirection.sqrMagnitude <= 0.0001f)
            return desiredDirection.normalized;

        currentDirection.Normalize();
        desiredDirection.Normalize();

        float currentAngle = Mathf.Atan2(currentDirection.y, currentDirection.x);
        float desiredAngle = Mathf.Atan2(desiredDirection.y, desiredDirection.x);
        float delta = Mathf.DeltaAngle(currentAngle * Mathf.Rad2Deg, desiredAngle * Mathf.Rad2Deg) * Mathf.Deg2Rad;
        float clampedDelta = Mathf.Clamp(delta, -Mathf.Abs(maxRadiansDelta), Mathf.Abs(maxRadiansDelta));
        float nextAngle = currentAngle + clampedDelta;
        return new Vector2(Mathf.Cos(nextAngle), Mathf.Sin(nextAngle));
    }

    private void CacheTrailBaseGradient()
    {
        if (trailRenderer == null)
            return;

        Gradient gradient = trailRenderer.colorGradient;
        _baseTrailColorKeys = CloneColorKeys(gradient.colorKeys);
        _baseTrailAlphaKeys = CloneAlphaKeys(gradient.alphaKeys);
    }

    private void ApplyTrailAlphaScale(float alphaScale)
    {
        if (trailRenderer == null || _activeTrailColorKeys == null || _activeTrailColorKeys.Length == 0)
            return;

        GradientAlphaKey[] sourceAlphaKeys = _activeTrailAlphaKeys != null && _activeTrailAlphaKeys.Length > 0
            ? _activeTrailAlphaKeys
            : DefaultAlphaKeys();

        GradientAlphaKey[] scaledAlphaKeys = new GradientAlphaKey[sourceAlphaKeys.Length];
        for (int i = 0; i < sourceAlphaKeys.Length; i++)
        {
            GradientAlphaKey key = sourceAlphaKeys[i];
            scaledAlphaKeys[i] = new GradientAlphaKey(key.alpha * alphaScale, key.time);
        }

        Gradient gradient = new();
        gradient.SetKeys(_activeTrailColorKeys, scaledAlphaKeys);
        trailRenderer.colorGradient = gradient;
    }

    private GradientColorKey[] BuildActiveTrailColorKeys(bool useOverride, Color overrideColor)
    {
        GradientColorKey[] source = CloneColorKeys(_baseTrailColorKeys);
        if (!useOverride)
            return source;

        if (source == null || source.Length == 0)
        {
            return new[]
            {
                new GradientColorKey(overrideColor, 0f),
                new GradientColorKey(overrideColor, 1f),
            };
        }

        for (int i = 0; i < source.Length; i++)
            source[i].color = overrideColor;

        return source;
    }

    private static GradientColorKey[] CloneColorKeys(GradientColorKey[] source)
    {
        if (source == null || source.Length == 0)
            return null;

        GradientColorKey[] copy = new GradientColorKey[source.Length];
        Array.Copy(source, copy, source.Length);
        return copy;
    }

    private static GradientAlphaKey[] CloneAlphaKeys(GradientAlphaKey[] source)
    {
        if (source == null || source.Length == 0)
            return DefaultAlphaKeys();

        GradientAlphaKey[] copy = new GradientAlphaKey[source.Length];
        Array.Copy(source, copy, source.Length);
        return copy;
    }

    private static GradientAlphaKey[] DefaultAlphaKeys()
    {
        return new[]
        {
            new GradientAlphaKey(1f, 0f),
            new GradientAlphaKey(0f, 1f),
        };
    }
}
