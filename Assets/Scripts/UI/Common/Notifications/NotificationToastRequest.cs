using System;

[Serializable]
public sealed class NotificationToastRequest
{
    public string title;
    public string message;
    public NotificationToastStyle style = NotificationToastStyle.SlideFromRight;
    public float stayDuration = -1f;
    public int priority;
    public string dedupeKey;

    public NotificationToastRequest()
    {
    }

    public NotificationToastRequest(
        string title,
        string message,
        NotificationToastStyle style = NotificationToastStyle.SlideFromRight,
        float stayDuration = -1f,
        int priority = 0,
        string dedupeKey = "")
    {
        this.title = title;
        this.message = message;
        this.style = style;
        this.stayDuration = stayDuration;
        this.priority = priority;
        this.dedupeKey = dedupeKey;
    }

    public bool HasContent()
    {
        return !string.IsNullOrWhiteSpace(title) || !string.IsNullOrWhiteSpace(message);
    }

    public string GetNormalizedDedupeKey()
    {
        return string.IsNullOrWhiteSpace(dedupeKey) ? string.Empty : dedupeKey.Trim();
    }
}
