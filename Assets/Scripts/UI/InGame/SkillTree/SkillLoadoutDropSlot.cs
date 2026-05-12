using System;
using UnityEngine;
using UnityEngine.EventSystems;

public sealed class SkillLoadoutDropSlot : MonoBehaviour, IDropHandler
{
    [SerializeField] private SkillLoadoutSlotType slotType;

    public SkillLoadoutSlotType SlotType => slotType;

    public event Action<SkillLoadoutDropSlot, SkillLoadoutDragItem> ItemDropped;

    public void SetSlotType(SkillLoadoutSlotType type)
    {
        slotType = type;
    }

    public void OnDrop(PointerEventData eventData)
    {
        if (eventData == null || eventData.pointerDrag == null)
            return;

        SkillLoadoutDragItem item = eventData.pointerDrag.GetComponent<SkillLoadoutDragItem>();
        if (item == null)
            return;

        ItemDropped?.Invoke(this, item);
    }
}
