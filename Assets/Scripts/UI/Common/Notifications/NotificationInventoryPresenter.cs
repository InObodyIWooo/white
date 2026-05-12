using UnityEngine;

[DisallowMultipleComponent]
public sealed class NotificationInventoryPresenter : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private NotificationToastController toastController;
    [SerializeField] private InventoryService inventoryService;

    [Header("Behavior")]
    [SerializeField] private bool autoResolveInventoryService = true;
    [SerializeField] private bool showSkillBookReadNotifications = true;

    [Header("Defaults")]
    [SerializeField] private string defaultSkillBookReadTitle = "解锁";
    [SerializeField, Min(0f)] private float defaultSkillBookReadDuration = 1.8f;
    [SerializeField] private int defaultSkillBookReadPriority = 10;

    private InventoryService _boundInventory;

    private void OnEnable()
    {
        BindInventoryService(ResolveInventoryService());
    }

    private void OnDisable()
    {
        BindInventoryService(null);
    }

    private void BindInventoryService(InventoryService service)
    {
        if (_boundInventory == service)
            return;

        if (_boundInventory != null)
            _boundInventory.SkillBookRead -= OnSkillBookRead;

        _boundInventory = service;
        inventoryService = service;

        if (_boundInventory != null)
            _boundInventory.SkillBookRead += OnSkillBookRead;
    }

    private InventoryService ResolveInventoryService()
    {
        if (!autoResolveInventoryService && inventoryService != null)
            return inventoryService;

        InventoryService resolved = inventoryService;
        if (resolved == null)
            resolved = AppManager.ResolveInventoryService();
        if (resolved == null)
            resolved = FindObjectOfType<InventoryService>(true);
        return resolved;
    }

    private NotificationToastController ResolveController()
    {
        if (toastController != null)
            return toastController;

        toastController = NotificationToastController.Instance;
        if (toastController == null)
            toastController = FindObjectOfType<NotificationToastController>(true);
        return toastController;
    }

    private void OnSkillBookRead(SkillBookItemSO book)
    {
        if (!showSkillBookReadNotifications || book == null)
            return;

        if (!book.showReadNotification)
            return;

        string localizedDefaultTitle = GameLocalizationService.Instance.Get(
            "notifications.skillbook.default_title",
            defaultSkillBookReadTitle);
        string title = !string.IsNullOrWhiteSpace(book.GetReadNotificationTitle())
            ? book.GetReadNotificationTitle()
            : localizedDefaultTitle;

        string message = ResolveSkillBookReadMessage(book);

        if (string.IsNullOrWhiteSpace(title) && string.IsNullOrWhiteSpace(message))
            return;

        NotificationToastController controller = ResolveController();
        if (controller == null)
            return;

        controller.Enqueue(new NotificationToastRequest(
            title,
            message,
            book.readNotificationStyle,
            book.readNotificationDuration > 0f ? book.readNotificationDuration : defaultSkillBookReadDuration,
            defaultSkillBookReadPriority,
            "skillbook:" + InventoryService.NormalizeId(book.itemId)));
    }

    private static string ResolveSkillBookReadMessage(SkillBookItemSO book)
    {
        if (book == null)
            return string.Empty;

        return book.GetReadNotificationMessage();
    }
}
