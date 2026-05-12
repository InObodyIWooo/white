using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class CombatDamageNumberPopup : MonoBehaviour
{
    [SerializeField] private TextMeshPro textMesh;

    private Vector3 _velocity;
    private float _gravity;
    private float _lifetime;
    private float _fadeStartNormalized;
    private float _elapsed;
    private float _startScale;
    private float _peakScale;
    private float _endScale;
    private float _peakTimeNormalized;
    private float _horizontalDamping;
    private float _angularVelocity;
    private float _angularDamping;
    private Color _baseColor;

    private void Awake()
    {
        EnsureTextMesh();
    }

    public void Initialize(
        string text,
        Color color,
        TMP_FontAsset fontAsset,
        Material fontMaterial,
        int sortingLayerId,
        int sortingOrder,
        float fontSize,
        float lifetime,
        float fadeStartNormalized,
        float startScale,
        float peakScale,
        float endScale,
        float peakTimeNormalized,
        Vector3 initialVelocity,
        float gravity,
        float horizontalDamping,
        float angularVelocity,
        float angularDamping,
        bool emphasize)
    {
        EnsureTextMesh();

        TMP_FontAsset resolvedFont = fontAsset != null ? fontAsset : TMP_Settings.defaultFontAsset;
        if (resolvedFont != null)
            textMesh.font = resolvedFont;
        if (fontMaterial != null)
            textMesh.fontSharedMaterial = fontMaterial;

        textMesh.text = text;
        textMesh.color = color;
        textMesh.fontSize = Mathf.Max(0.01f, fontSize);
        textMesh.fontStyle = emphasize ? FontStyles.Bold : FontStyles.Normal;
        textMesh.alignment = TextAlignmentOptions.Center;
        textMesh.enableWordWrapping = false;
        textMesh.overflowMode = TextOverflowModes.Overflow;

        Renderer renderer = textMesh.renderer;
        if (renderer != null)
        {
            renderer.sortingLayerID = sortingLayerId;
            renderer.sortingOrder = sortingOrder;
        }

        _baseColor = color;
        _velocity = initialVelocity;
        _gravity = gravity;
        _lifetime = Mathf.Max(0.01f, lifetime);
        _fadeStartNormalized = Mathf.Clamp01(fadeStartNormalized);
        _startScale = Mathf.Max(0.01f, startScale);
        _peakScale = Mathf.Max(_startScale, peakScale);
        _endScale = Mathf.Max(0.01f, endScale);
        _peakTimeNormalized = Mathf.Clamp(peakTimeNormalized, 0.01f, 0.99f);
        _horizontalDamping = Mathf.Max(0f, horizontalDamping);
        _angularVelocity = angularVelocity;
        _angularDamping = Mathf.Max(0f, angularDamping);
        _elapsed = 0f;

        transform.localScale = Vector3.one * _startScale;
    }

    private void Update()
    {
        float deltaTime = Time.deltaTime;
        if (deltaTime <= 0f)
            return;

        _elapsed += deltaTime;
        float normalized = Mathf.Clamp01(_elapsed / _lifetime);

        Vector3 velocity = _velocity;
        velocity.x = Mathf.Lerp(velocity.x, 0f, deltaTime * _horizontalDamping);
        velocity.y += _gravity * deltaTime;
        _velocity = velocity;
        transform.position += velocity * deltaTime;

        if (!Mathf.Approximately(_angularVelocity, 0f))
        {
            transform.Rotate(0f, 0f, _angularVelocity * deltaTime, Space.Self);
            _angularVelocity = Mathf.Lerp(_angularVelocity, 0f, deltaTime * _angularDamping);
        }

        transform.localScale = Vector3.one * EvaluateScale(normalized);

        Color color = _baseColor;
        if (_fadeStartNormalized < 1f && normalized >= _fadeStartNormalized)
        {
            float fadeT = Mathf.InverseLerp(_fadeStartNormalized, 1f, normalized);
            color.a = Mathf.Lerp(_baseColor.a, 0f, fadeT);
        }

        textMesh.color = color;

        if (normalized >= 1f)
            Destroy(gameObject);
    }

    private float EvaluateScale(float normalized)
    {
        if (normalized <= _peakTimeNormalized)
        {
            float t = Mathf.Clamp01(normalized / _peakTimeNormalized);
            return Mathf.LerpUnclamped(_startScale, _peakScale, EaseOutBack(t));
        }

        float settleT = Mathf.InverseLerp(_peakTimeNormalized, 1f, normalized);
        return Mathf.Lerp(_peakScale, _endScale, Mathf.SmoothStep(0f, 1f, settleT));
    }

    private void EnsureTextMesh()
    {
        if (textMesh == null)
            textMesh = GetComponent<TextMeshPro>();
        if (textMesh == null)
            textMesh = gameObject.AddComponent<TextMeshPro>();
    }

    private static float EaseOutBack(float value)
    {
        const float c1 = 1.70158f;
        const float c3 = c1 + 1f;
        float t = Mathf.Clamp01(value) - 1f;
        return 1f + (c3 * t * t * t) + (c1 * t * t);
    }
}
