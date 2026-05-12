using UnityEngine;

[DisallowMultipleComponent]
public sealed class NotificationToastTestTrigger : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private NotificationToastController toastController;

    [Header("Behavior")]
    [SerializeField] private bool autoResolveController = true;

    [Header("Default Request")]
    [SerializeField] private string title = "测试"; 
    [SerializeField, TextArea(2, 4)] private string message = "这是一条通知测试消息。";
    [SerializeField] private NotificationToastStyle style = NotificationToastStyle.SlideFromRight;
    [SerializeField] private float stayDuration = 1.5f;
    [SerializeField] private int priority;
    [SerializeField] private string dedupeKey = string.Empty;

    public void ShowConfiguredToast()
    {
        NotificationToastController controller = ResolveController();
        if (controller == null)
        {
            Debug.LogWarning("[NotificationToastTestTrigger] Toast controller reference is missing.", this);
            return;
        }

        controller.Enqueue(new NotificationToastRequest(
            title,
            message,
            style,
            stayDuration,
            priority,
            dedupeKey));
    }

    public void ShowSlideFromRightSample()
    {
        NotificationToastController controller = ResolveController();
        if (controller == null)
        {
            Debug.LogWarning("[NotificationToastTestTrigger] Toast controller reference is missing.", this);
            return;
        }

        controller.Enqueue(new NotificationToastRequest(
            "解锁",
            "解锁了空中冲刺",
            NotificationToastStyle.SlideFromRight,
            1.8f,
            10,
            "test:unlock"));
    }

    public void ShowFadeInCenterSample()
    {
        NotificationToastController controller = ResolveController();
        if (controller == null)
        {
            Debug.LogWarning("[NotificationToastTestTrigger] Toast controller reference is missing.", this);
            return;
        }

        controller.Enqueue(new NotificationToastRequest(
            "地图",
            "教学关卡",
            NotificationToastStyle.FadeInCenter,
            2f,
            5,
            "test:scene"));
    }

    private NotificationToastController ResolveController()
    {
        if (toastController != null)
            return toastController;

        if (!autoResolveController)
            return null;

        toastController = NotificationToastController.Instance;
        if (toastController == null)
            toastController = FindObjectOfType<NotificationToastController>(true);

        return toastController;
    }
}
