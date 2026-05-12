using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardAffixSlotView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler, IPointerClickHandler
{
    [SerializeField] private Button button;
    [SerializeField] private TMP_Text textLabel;

    private RectTransform _rectTransform;

    public event Action<AbilityCardAffixSlotView> Hovered;
    public event Action<AbilityCardAffixSlotView> HoverExited;
    public event Action<AbilityCardAffixSlotView> Clicked;
    public event Action<AbilityCardAffixSlotView> DoubleClicked;

    public AbilityCardAffixRecord Affix { get; private set; }
    public int Index { get; private set; } = -1;
    public RectTransform RectTransform => _rectTransform != null ? _rectTransform : (_rectTransform = transform as RectTransform);

    private void Awake()
    {
        ResolveReferences();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ResolveReferences();
    }
#endif

    public void SetSlot(int index, AbilityCardAffixRecord affix, string text, bool interactable)
    {
        ResolveReferences();
        Index = index;
        Affix = affix;

        if (textLabel != null)
            textLabel.text = text ?? string.Empty;

        if (button != null)
            button.interactable = interactable;
    }

    public void Clear()
    {
        ResolveReferences();
        Index = -1;
        Affix = null;
        if (textLabel != null)
            textLabel.text = string.Empty;
        if (button != null)
            button.interactable = false;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        Hovered?.Invoke(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HoverExited?.Invoke(this);
    }

    public void OnPointerClick(PointerEventData eventData)
    {
        if (eventData != null && eventData.button != PointerEventData.InputButton.Left)
            return;

        Clicked?.Invoke(this);
        if (eventData != null && eventData.clickCount >= 2)
            DoubleClicked?.Invoke(this);
    }

    private void ResolveReferences()
    {
        if (button == null)
            button = GetComponent<Button>();
        if (textLabel == null)
            textLabel = GetComponentInChildren<TMP_Text>(true);
        if (_rectTransform == null)
            _rectTransform = transform as RectTransform;
    }
}
