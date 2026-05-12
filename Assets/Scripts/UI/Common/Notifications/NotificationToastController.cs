using System.Collections;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class NotificationToastController : MonoBehaviour
{
    public static NotificationToastController Instance { get; private set; }

    [Header("References")]
    [SerializeField] private NotificationToastView toastView;

    [Header("Queue")]
    [SerializeField, Min(1)] private int maxQueueSize = 16;
    [SerializeField] private NotificationToastQueueOverflowMode overflowMode = NotificationToastQueueOverflowMode.DropNewest;
    [SerializeField] private bool dedupeRequestsByKey = true;
    [SerializeField] private bool replaceActiveWhenHigherPriority;

    private readonly Queue<NotificationToastRequest> _queue = new();
    private Coroutine _playRoutine;
    private NotificationToastRequest _activeRequest;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }

        Instance = this;

        if (toastView == null)
            Debug.LogWarning("[NotificationToastController] Toast view reference is missing.", this);
    }

    private void OnDestroy()
    {
        if (Instance == this)
            Instance = null;
    }

    public bool Enqueue(NotificationToastRequest request)
    {
        if (request == null || !request.HasContent())
            return false;

        string dedupeKey = request.GetNormalizedDedupeKey();
        if (dedupeRequestsByKey && !string.IsNullOrEmpty(dedupeKey) && HasMatchingRequest(dedupeKey))
            return false;

        if (_activeRequest != null &&
            replaceActiveWhenHigherPriority &&
            request.priority > _activeRequest.priority)
        {
            InterruptActiveToast();
        }

        if (_queue.Count >= Mathf.Max(1, maxQueueSize))
        {
            if (overflowMode == NotificationToastQueueOverflowMode.DropNewest)
                return false;

            DropOldestQueuedRequest();
        }

        _queue.Enqueue(request);
        TryPlayNext();
        return true;
    }

    public static bool TryShow(NotificationToastRequest request)
    {
        NotificationToastController controller = ResolveInstance();
        return controller != null && controller.Enqueue(request);
    }

    public static bool TryShow(
        string title,
        string message,
        NotificationToastStyle style = NotificationToastStyle.SlideFromRight,
        float stayDuration = -1f,
        int priority = 0,
        string dedupeKey = "")
    {
        return TryShow(new NotificationToastRequest(title, message, style, stayDuration, priority, dedupeKey));
    }

    public void ClearQueuedRequests()
    {
        _queue.Clear();
    }

    private void TryPlayNext()
    {
        if (_playRoutine != null || toastView == null || _queue.Count == 0)
            return;

        NotificationToastRequest request = _queue.Dequeue();
        _playRoutine = StartCoroutine(PlayToastRoutine(request));
    }

    private IEnumerator PlayToastRoutine(NotificationToastRequest request)
    {
        _activeRequest = request;
        yield return toastView.PlayRoutine(request);
        _activeRequest = null;
        _playRoutine = null;
        TryPlayNext();
    }

    private bool HasMatchingRequest(string dedupeKey)
    {
        if (_activeRequest != null && string.Equals(_activeRequest.GetNormalizedDedupeKey(), dedupeKey, System.StringComparison.Ordinal))
            return true;

        foreach (NotificationToastRequest queued in _queue)
        {
            if (queued != null && string.Equals(queued.GetNormalizedDedupeKey(), dedupeKey, System.StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private void InterruptActiveToast()
    {
        if (_playRoutine != null)
        {
            StopCoroutine(_playRoutine);
            _playRoutine = null;
        }

        _activeRequest = null;
        if (toastView != null)
            toastView.HideImmediate();
    }

    private void DropOldestQueuedRequest()
    {
        if (_queue.Count == 0)
            return;

        var temp = new Queue<NotificationToastRequest>(_queue.Count);
        bool skipped = false;
        while (_queue.Count > 0)
        {
            NotificationToastRequest request = _queue.Dequeue();
            if (!skipped)
            {
                skipped = true;
                continue;
            }

            temp.Enqueue(request);
        }

        while (temp.Count > 0)
            _queue.Enqueue(temp.Dequeue());
    }

    private static NotificationToastController ResolveInstance()
    {
        if (Instance != null)
            return Instance;

        return FindObjectOfType<NotificationToastController>(true);
    }
}
