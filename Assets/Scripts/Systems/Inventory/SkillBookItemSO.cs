using UnityEngine;

[CreateAssetMenu(menuName = "Game/Items/Skill Book")]
public sealed class SkillBookItemSO : ItemDefinitionSO
{
    [Header("Skill Permit")]
    [Tooltip("Granted on first read. Skill tree nodes can require this permit id.")]
    public string grantPermitId = "Permit";

    [Header("Book Content")]
    [TextArea(8, 24)] public string bookContent;

    [Header("Read Notification")]
    public bool showReadNotification = true;
    public string readNotificationTitle = "解锁";
    [TextArea(2, 4)] public string readNotificationMessage;
    public NotificationToastStyle readNotificationStyle = NotificationToastStyle.SlideFromRight;
    [Min(0f)] public float readNotificationDuration = 1.8f;

    public override bool CanUse(InventoryService inventory, out string reason)
    {
        if (!base.CanUse(inventory, out reason))
            return false;

        string normalizedItemId = InventoryService.NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalizedItemId) || !inventory.ContainsItem(normalizedItemId))
        {
            reason = Localize("inventory.skillbook_not_in_inventory", "Skill book is not in the inventory.");
            return false;
        }

        if (inventory.IsItemRead(normalizedItemId))
        {
            reason = Localize("inventory.skillbook_already_read", "Skill book has already been read.");
            return false;
        }

        reason = string.Empty;
        return true;
    }

    public override bool TryUse(InventoryService inventory, out string reason)
    {
        if (inventory == null)
        {
            reason = Localize("inventory.service_unavailable", "Inventory service is unavailable.");
            return false;
        }

        return inventory.TryReadSkillBook(this, out reason);
    }

    public string GetBookContent()
    {
        string fallback = string.IsNullOrWhiteSpace(bookContent) ? string.Empty : bookContent.Trim();
        if (!Application.isPlaying)
            return fallback;

        string normalizedItemId = InventoryService.NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalizedItemId))
            return fallback;

        return GameLocalizationService.Instance.Get($"item.{normalizedItemId}.book_content", fallback);
    }

    public string GetReadNotificationTitle()
    {
        string fallback = string.IsNullOrWhiteSpace(readNotificationTitle)
            ? Localize("notifications.skillbook.default_title", "Unlocked")
            : readNotificationTitle.Trim();

        if (!Application.isPlaying)
            return fallback;

        string normalizedItemId = InventoryService.NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalizedItemId))
            return fallback;

        return GameLocalizationService.Instance.Get($"item.{normalizedItemId}.read_title", fallback);
    }

    public string GetReadNotificationMessage()
    {
        string fallback = string.IsNullOrWhiteSpace(readNotificationMessage) ? string.Empty : readNotificationMessage.Trim();
        if (!Application.isPlaying)
            return fallback;

        string normalizedItemId = InventoryService.NormalizeId(itemId);
        if (string.IsNullOrEmpty(normalizedItemId))
            return fallback;

        return GameLocalizationService.Instance.Get($"item.{normalizedItemId}.read_message", fallback);
    }

    private void Reset()
    {
        ApplyDefaults();
    }

    private void OnValidate()
    {
        ApplyDefaults();
    }

    private void ApplyDefaults()
    {
        category = ItemCategory.SkillBook;
        canUseFromInventory = true;
        keepAfterUse = true;
        canDiscard = false;
        maxStackSize = 1;
        isUnique = true;
    }
}
