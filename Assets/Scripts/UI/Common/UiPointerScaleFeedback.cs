using UnityEngine;
using UnityEngine.EventSystems;

[DisallowMultipleComponent]
public sealed class UiPointerScaleFeedback : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerDownHandler, IPointerUpHandler
{
    [Header("References")]
    [SerializeField] private RectTransform scaleTarget;

    [Header("Scale Animation")]
    [SerializeField, Min(1f)] private float hoverScale = 1.08f;
    [SerializeField, Min(0.1f)] private float pressedScale = 0.92f;
    [SerializeField, Min(0.01f)] private float scaleLerpSpeed = 18f;
    [SerializeField] private bool useUnscaledTime = true;

    private Vector3 _baseScale = Vector3.one;
    private bool _hovered;
    private bool _pressed;

    private void Awake()
    {
        if (scaleTarget == null)
            scaleTarget = transform as RectTransform;

        CaptureBaseScaleIfNeeded();
    }

    private void OnEnable()
    {
        CaptureBaseScaleIfNeeded();
    }

    private void OnDisable()
    {
        _hovered = false;
        _pressed = false;

        if (scaleTarget != null)
            scaleTarget.localScale = _baseScale;
    }

    private void Update()
    {
        if (scaleTarget == null)
            return;

        float deltaTime = useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
        float targetMultiplier = ResolveTargetScaleMultiplier();
        Vector3 targetScale = _baseScale * targetMultiplier;
        float t = 1f - Mathf.Exp(-scaleLerpSpeed * deltaTime);
        scaleTarget.localScale = Vector3.Lerp(scaleTarget.localScale, targetScale, t);
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        _hovered = true;
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        _hovered = false;
        _pressed = false;
    }

    public void OnPointerDown(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
            return;

        _pressed = true;
    }

    public void OnPointerUp(PointerEventData eventData)
    {
        if (eventData == null || eventData.button != PointerEventData.InputButton.Left)
            return;

        _pressed = false;
    }

    public void SetScaleTarget(RectTransform target)
    {
        scaleTarget = target;
        CaptureBaseScaleIfNeeded(force: true);
    }

    private void CaptureBaseScaleIfNeeded(bool force = false)
    {
        if (scaleTarget == null)
            return;

        if (!force && _baseScale != Vector3.one)
            return;

        _baseScale = scaleTarget.localScale;
    }

    private float ResolveTargetScaleMultiplier()
    {
        if (_pressed)
            return pressedScale;

        return _hovered ? hoverScale : 1f;
    }
}
