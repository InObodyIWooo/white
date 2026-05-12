using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class PickupFeedEntryView : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private GameObject root;
    [SerializeField] private RectTransform animationTarget;
    [SerializeField] private RectTransform contentRoot;
    [SerializeField] private LayoutElement layoutElement;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text quantityText;
    [SerializeField] private TMP_Text labelText;

    [Header("Behavior")]
    [SerializeField] private bool hideOnAwake = true;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private bool hideQuantityWhenOne;
    [SerializeField] private string quantityFormat = "x{0}";
    [SerializeField, Min(1f)] private float fallbackShownHeight = 56f;

    [Header("Animation")]
    [SerializeField, Min(0f)] private float enterDuration = 0.18f;
    [SerializeField, Min(0f)] private float defaultStayDuration = 1.35f;
    [SerializeField, Min(0f)] private float exitDuration = 0.18f;
    [SerializeField] private Vector2 enterOffset = new(120f, 0f);
    [SerializeField] private Vector2 exitOffset = new(60f, 0f);
    [SerializeField, Range(0f, 1f)] private float hiddenAlpha = 0f;
    [SerializeField, Range(0f, 1f)] private float shownAlpha = 1f;

    private bool _resolved;
    private bool _dismissRequested;
    private Coroutine _playRoutine;
    private Color _defaultLabelColor = Color.white;

    private void Awake()
    {
        EnsureResolved();
        if (labelText != null)
            _defaultLabelColor = labelText.color;
        if (hideOnAwake)
            HideImmediate();
    }

    public void BeginDisplay(PickupFeedEntryRequest request, Action<PickupFeedEntryView> onCompleted, float stayDurationOverride = -1f)
    {
        EnsureResolved();

        if (!gameObject.activeSelf)
            gameObject.SetActive(true);

        if (_playRoutine != null)
            StopCoroutine(_playRoutine);

        _dismissRequested = false;
        _playRoutine = StartCoroutine(PlayRoutine(request, onCompleted, stayDurationOverride));
    }

    public void RequestDismiss()
    {
        _dismissRequested = true;
    }

    public void HideImmediate()
    {
        EnsureResolved();

        if (layoutElement != null)
            layoutElement.preferredHeight = 0f;

        if (canvasGroup != null)
        {
            canvasGroup.alpha = hiddenAlpha;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        if (animationTarget != null)
            animationTarget.anchoredPosition = enterOffset;

        GameObject target = root != null ? root : gameObject;
        if (target.activeSelf)
            target.SetActive(false);
    }

    private IEnumerator PlayRoutine(PickupFeedEntryRequest request, Action<PickupFeedEntryView> onCompleted, float stayDurationOverride)
    {
        ApplyContent(request);

        GameObject target = root != null ? root : gameObject;
        if (!target.activeSelf)
            target.SetActive(true);

        target.transform.SetAsFirstSibling();

        float shownHeight = ResolveShownHeight();
        float stayDuration = stayDurationOverride >= 0f ? stayDurationOverride : defaultStayDuration;

        if (layoutElement != null)
            layoutElement.preferredHeight = 0f;
        if (animationTarget != null)
            animationTarget.anchoredPosition = enterOffset;
        if (canvasGroup != null)
        {
            canvasGroup.alpha = hiddenAlpha;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        yield return AnimateState(0f, shownHeight, enterOffset, Vector2.zero, hiddenAlpha, shownAlpha, enterDuration);

        float remaining = stayDuration;
        while (!_dismissRequested && remaining > 0f)
        {
            remaining -= GetDeltaTime();
            yield return null;
        }

        yield return AnimateState(shownHeight, 0f, Vector2.zero, exitOffset, shownAlpha, hiddenAlpha, exitDuration);

        _playRoutine = null;
        HideImmediate();
        onCompleted?.Invoke(this);
    }

    private void EnsureResolved()
    {
        if (_resolved)
            return;

        if (root == null)
            root = gameObject;

        if (animationTarget == null)
            animationTarget = transform as RectTransform;

        if (contentRoot == null)
            contentRoot = animationTarget != null ? animationTarget : transform as RectTransform;

        if (layoutElement == null)
            layoutElement = GetComponent<LayoutElement>();
        if (layoutElement == null)
            layoutElement = gameObject.AddComponent<LayoutElement>();

        if (canvasGroup == null)
            canvasGroup = GetComponent<CanvasGroup>();
        if (canvasGroup == null)
            canvasGroup = gameObject.AddComponent<CanvasGroup>();

        _resolved = true;
    }

    private void ApplyContent(PickupFeedEntryRequest request)
    {
        if (iconImage != null)
        {
            iconImage.sprite = request != null ? request.icon : null;
            iconImage.enabled = iconImage.sprite != null;
        }

        if (quantityText != null)
        {
            int quantity = request != null ? Mathf.Max(1, request.quantity) : 0;
            bool showQuantity = quantity > 0 && (!hideQuantityWhenOne || quantity > 1);
            quantityText.text = showQuantity ? string.Format(quantityFormat, quantity) : string.Empty;
        }

        if (labelText != null)
        {
            labelText.text = request != null ? request.label ?? string.Empty : string.Empty;
            labelText.color = request != null && request.useLabelColor ? request.labelColor : _defaultLabelColor;
        }
    }

    private float ResolveShownHeight()
    {
        RebuildLayout();

        float preferredHeight = 0f;
        if (contentRoot != null)
            preferredHeight = LayoutUtility.GetPreferredHeight(contentRoot);

        if (preferredHeight <= 0f && contentRoot != null)
            preferredHeight = contentRoot.rect.height;

        return Mathf.Max(1f, preferredHeight > 0f ? preferredHeight : fallbackShownHeight);
    }

    private void RebuildLayout()
    {
        if (contentRoot == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(contentRoot);
        Canvas.ForceUpdateCanvases();
    }

    private IEnumerator AnimateState(
        float fromHeight,
        float toHeight,
        Vector2 fromOffset,
        Vector2 toOffset,
        float fromAlpha,
        float toAlpha,
        float duration)
    {
        if (duration <= 0f)
        {
            ApplyAnimatedState(toHeight, toOffset, toAlpha);
            yield break;
        }

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += GetDeltaTime();
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = EaseOutCubic(t);
            ApplyAnimatedState(
                Mathf.LerpUnclamped(fromHeight, toHeight, eased),
                Vector2.LerpUnclamped(fromOffset, toOffset, eased),
                Mathf.LerpUnclamped(fromAlpha, toAlpha, eased));
            yield return null;
        }

        ApplyAnimatedState(toHeight, toOffset, toAlpha);
    }

    private void ApplyAnimatedState(float height, Vector2 offset, float alpha)
    {
        if (layoutElement != null)
            layoutElement.preferredHeight = Mathf.Max(0f, height);

        if (animationTarget != null)
            animationTarget.anchoredPosition = offset;

        if (canvasGroup != null)
            canvasGroup.alpha = Mathf.Clamp01(alpha);
    }

    private float GetDeltaTime()
    {
        return useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
    }

    private static float EaseOutCubic(float t)
    {
        t = Mathf.Clamp01(t);
        return 1f - Mathf.Pow(1f - t, 3f);
    }
}
