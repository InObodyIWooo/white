using UnityEngine;

public sealed class FxAfterimageGhost : MonoBehaviour
{
    [SerializeField] private SpriteRenderer spriteRenderer;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private AnimationCurve alphaCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
    [SerializeField] private AnimationCurve scaleCurve = AnimationCurve.Linear(0f, 0f, 1f, 1f);

    private FxPooledInstance _pooled;
    private float _lifetime = 0.12f;
    private float _timer;
    private Color _baseColor = Color.white;
    private Vector3 _startScale = Vector3.one;
    private Vector3 _endScale = Vector3.one;
    private Transform _followTarget;
    private Vector3 _followLocalOffset;

    private void Awake()
    {
        if (spriteRenderer == null)
            spriteRenderer = GetComponentInChildren<SpriteRenderer>(true);
        _pooled = GetComponentInParent<FxPooledInstance>();
    }

    private void OnEnable()
    {
        if (_pooled == null)
            _pooled = GetComponentInParent<FxPooledInstance>();
        _timer = 0f;
    }

    private void Update()
    {
        if (spriteRenderer == null || _lifetime <= 0f)
            return;

        float dt = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        _timer += dt;
        float t = Mathf.Clamp01(_timer / _lifetime);

        if (_followTarget != null)
            transform.position = _followTarget.TransformPoint(_followLocalOffset);

        float scaleT = scaleCurve.Evaluate(t);
        transform.localScale = Vector3.LerpUnclamped(_startScale, _endScale, scaleT);

        Color c = _baseColor;
        c.a *= alphaCurve.Evaluate(t);
        spriteRenderer.color = c;

        if (t >= 1f)
            Release();
    }

    public void CaptureFrom(SpriteRenderer source, float lifetime)
    {
        CaptureFrom(source, lifetime, false, Color.white, 1f);
    }

    public void CaptureFrom(SpriteRenderer source, float lifetime, bool overrideColor, Color colorOverride, float endScaleMultiplier)
    {
        if (source == null || spriteRenderer == null)
            return;

        SyncScaleFromSource(source.transform);
        _startScale = transform.localScale;
        float scaleMul = endScaleMultiplier > 0f ? endScaleMultiplier : 1f;
        _endScale = _startScale * scaleMul;
        spriteRenderer.sprite = source.sprite;
        // Handle both SpriteRenderer.flipX and negative transform scale facing styles.
        bool mirroredX = source.flipX;
        bool mirroredY = source.flipY;
        Vector3 sourceScale = source.transform.lossyScale;
        if (sourceScale.x < 0f) mirroredX = !mirroredX;
        if (sourceScale.y < 0f) mirroredY = !mirroredY;
        spriteRenderer.flipX = mirroredX;
        spriteRenderer.flipY = mirroredY;

        Color captured = overrideColor ? colorOverride : source.color;
        spriteRenderer.color = captured;
        spriteRenderer.sortingLayerID = source.sortingLayerID;
        spriteRenderer.sortingOrder = source.sortingOrder - 1;

        _baseColor = captured;
        _lifetime = Mathf.Max(0.01f, lifetime);
        _timer = 0f;
    }

    public void SetFollowTarget(Transform target, Vector3 localOffset)
    {
        _followTarget = target;
        _followLocalOffset = localOffset;
    }

    public void ClearFollowTarget()
    {
        _followTarget = null;
        _followLocalOffset = Vector3.zero;
    }

    private void SyncScaleFromSource(Transform sourceTransform)
    {
        if (sourceTransform == null)
            return;

        Vector3 sourceWorldScale = sourceTransform.lossyScale;
        Vector3 desiredWorldScale = new Vector3(
            Mathf.Abs(sourceWorldScale.x),
            Mathf.Abs(sourceWorldScale.y),
            Mathf.Abs(sourceWorldScale.z));

        Transform t = transform;
        Transform parent = t.parent;
        if (parent == null)
        {
            t.localScale = desiredWorldScale;
            return;
        }

        Vector3 parentScale = parent.lossyScale;
        t.localScale = new Vector3(
            DivideByAbs(desiredWorldScale.x, parentScale.x),
            DivideByAbs(desiredWorldScale.y, parentScale.y),
            DivideByAbs(desiredWorldScale.z, parentScale.z));
    }

    private static float DivideByAbs(float value, float denominator)
    {
        float abs = Mathf.Abs(denominator);
        if (abs <= 0.0001f)
            return value;
        return value / abs;
    }

    private void Release()
    {
        ClearFollowTarget();

        if (_pooled == null)
            _pooled = GetComponentInParent<FxPooledInstance>();

        if (_pooled != null)
            _pooled.Release();
        else
            gameObject.SetActive(false);
    }
}
