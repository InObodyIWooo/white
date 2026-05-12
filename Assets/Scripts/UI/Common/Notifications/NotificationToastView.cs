using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class NotificationToastView : MonoBehaviour
{
    [Serializable]
    private sealed class StyleProfile
    {
        public NotificationToastStyle style = NotificationToastStyle.SlideFromRight;
        public bool useCustomShownPosition;
        public Vector2 shownAnchoredPosition;
        public Vector2 enterOffset = new Vector2(280f, 0f);
        public Vector2 exitOffset = new Vector2(-280f, 0f);
        [Min(0f)] public float enterDuration = 0.2f;
        [Min(0f)] public float defaultStayDuration = 1.5f;
        [Min(0f)] public float exitDuration = 0.2f;
        [Range(0f, 1f)] public float hiddenAlpha = 0f;
        [Range(0f, 1f)] public float shownAlpha = 1f;
        public NotificationToastEase enterEase = NotificationToastEase.EaseOutCubic;
        public NotificationToastEase exitEase = NotificationToastEase.EaseInCubic;
    }

    [Header("References")]
    [SerializeField] private GameObject root;
    [SerializeField] private RectTransform animationTarget;
    [SerializeField] private RectTransform layoutRoot;
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private TMP_Text titleText;
    [SerializeField] private TMP_Text messageText;

    [Header("Behavior")]
    [SerializeField] private bool hideOnAwake = true;
    [SerializeField] private bool useUnscaledTime = true;
    [SerializeField] private bool ignoreRaycasts = true;
    [SerializeField] private StyleProfile[] styleProfiles;

    private bool _resolved;
    private bool _shownPositionCaptured;
    private Vector2 _defaultShownAnchoredPosition;

    private void Awake()
    {
        EnsureResolved();
        CaptureShownPositionIfNeeded();

        if (hideOnAwake)
            HideImmediate();
    }

    public void HideImmediate()
    {
        EnsureResolved();

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }

        if (root != null)
            root.SetActive(false);
        else
            gameObject.SetActive(false);
    }

    public IEnumerator PlayRoutine(NotificationToastRequest request)
    {
        EnsureResolved();
        CaptureShownPositionIfNeeded();

        if (request == null || !request.HasContent())
        {
            HideImmediate();
            yield break;
        }

        StyleProfile profile = ResolveProfile(request.style);
        Vector2 shownPosition = ResolveShownPosition(profile);
        float stayDuration = request.stayDuration >= 0f ? request.stayDuration : profile.defaultStayDuration;

        ApplyContent(request);
        SetVisible(true);
        RebuildLayout();

        yield return AnimateState(
            shownPosition + profile.enterOffset,
            shownPosition,
            profile.hiddenAlpha,
            profile.shownAlpha,
            profile.enterDuration,
            profile.enterEase);

        if (stayDuration > 0f)
            yield return WaitRoutine(stayDuration);

        yield return AnimateState(
            shownPosition,
            shownPosition + profile.exitOffset,
            profile.shownAlpha,
            profile.hiddenAlpha,
            profile.exitDuration,
            profile.exitEase);

        HideImmediate();
    }

    private void EnsureResolved()
    {
        if (_resolved)
            return;

        if (root == null)
            root = gameObject;

        if (animationTarget == null)
            animationTarget = root.transform as RectTransform;

        if (layoutRoot == null)
            layoutRoot = root.transform as RectTransform;

        if (canvasGroup == null)
            canvasGroup = root.GetComponent<CanvasGroup>();

        if (canvasGroup == null)
            canvasGroup = root.AddComponent<CanvasGroup>();

        if (ignoreRaycasts)
        {
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;

            Graphic[] graphics = root.GetComponentsInChildren<Graphic>(true);
            for (int i = 0; i < graphics.Length; i++)
            {
                if (graphics[i] != null)
                    graphics[i].raycastTarget = false;
            }
        }

        _resolved = true;
    }

    private void CaptureShownPositionIfNeeded()
    {
        if (_shownPositionCaptured || animationTarget == null)
            return;

        _defaultShownAnchoredPosition = animationTarget.anchoredPosition;
        _shownPositionCaptured = true;
    }

    private void ApplyContent(NotificationToastRequest request)
    {
        if (titleText != null)
            titleText.text = request.title ?? string.Empty;

        if (messageText != null)
            messageText.text = request.message ?? string.Empty;
    }

    private void SetVisible(bool visible)
    {
        GameObject target = root != null ? root : gameObject;
        if (target.activeSelf != visible)
            target.SetActive(visible);

        if (visible)
            target.transform.SetAsLastSibling();

        if (canvasGroup != null && !visible)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.interactable = false;
            canvasGroup.blocksRaycasts = false;
        }
    }

    private void RebuildLayout()
    {
        if (layoutRoot == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(layoutRoot);
        Canvas.ForceUpdateCanvases();
    }

    private IEnumerator AnimateState(
        Vector2 fromPosition,
        Vector2 toPosition,
        float fromAlpha,
        float toAlpha,
        float duration,
        NotificationToastEase ease)
    {
        if (animationTarget == null || canvasGroup == null || duration <= 0f)
        {
            if (animationTarget != null)
                animationTarget.anchoredPosition = toPosition;
            if (canvasGroup != null)
                canvasGroup.alpha = toAlpha;
            yield break;
        }

        animationTarget.anchoredPosition = fromPosition;
        canvasGroup.alpha = fromAlpha;

        float elapsed = 0f;
        while (elapsed < duration)
        {
            elapsed += GetDeltaTime();
            float t = Mathf.Clamp01(elapsed / duration);
            float eased = EvaluateEase(ease, t);
            animationTarget.anchoredPosition = Vector2.LerpUnclamped(fromPosition, toPosition, eased);
            canvasGroup.alpha = Mathf.LerpUnclamped(fromAlpha, toAlpha, eased);
            yield return null;
        }

        animationTarget.anchoredPosition = toPosition;
        canvasGroup.alpha = toAlpha;
    }

    private IEnumerator WaitRoutine(float seconds)
    {
        if (seconds <= 0f)
            yield break;

        if (useUnscaledTime)
        {
            yield return new WaitForSecondsRealtime(seconds);
            yield break;
        }

        yield return new WaitForSeconds(seconds);
    }

    private float GetDeltaTime()
    {
        return useUnscaledTime ? Time.unscaledDeltaTime : Time.deltaTime;
    }

    private Vector2 ResolveShownPosition(StyleProfile profile)
    {
        if (profile != null && profile.useCustomShownPosition)
            return profile.shownAnchoredPosition;

        return _defaultShownAnchoredPosition;
    }

    private StyleProfile ResolveProfile(NotificationToastStyle style)
    {
        if (styleProfiles != null)
        {
            for (int i = 0; i < styleProfiles.Length; i++)
            {
                StyleProfile profile = styleProfiles[i];
                if (profile != null && profile.style == style)
                    return profile;
            }
        }

        return new StyleProfile { style = style };
    }

    private static float EvaluateEase(NotificationToastEase ease, float t)
    {
        t = Mathf.Clamp01(t);
        switch (ease)
        {
            case NotificationToastEase.EaseOutCubic:
                return 1f - Mathf.Pow(1f - t, 3f);
            case NotificationToastEase.EaseInCubic:
                return t * t * t;
            case NotificationToastEase.EaseInOutCubic:
                return t < 0.5f
                    ? 4f * t * t * t
                    : 1f - Mathf.Pow(-2f * t + 2f, 3f) * 0.5f;
            default:
                return t;
        }
    }
}
