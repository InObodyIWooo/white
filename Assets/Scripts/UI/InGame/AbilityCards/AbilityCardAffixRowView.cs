using System;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardAffixRowView : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
{
    [Header("References")]
    [SerializeField] private Button button;
    [SerializeField] private Image iconImage;
    [SerializeField] private TMP_Text nameLabel;
    [SerializeField] private TMP_Text descriptionLabel;
    [SerializeField] private TMP_Text stateLabel;
    [SerializeField] private GameObject selectedRoot;
    [SerializeField] private GameObject unknownRoot;
    [SerializeField] private GameObject equippedRoot;
    [SerializeField] private GameObject incomingRoot;

    public event Action<AbilityCardAffixRowView> Clicked;
    public event Action<AbilityCardAffixRowView> Hovered;
    public event Action<AbilityCardAffixRowView> HoverExited;

    public AbilityCardAffixRecord Affix { get; private set; }
    public AbilityCardAffixDisplayState DisplayState { get; private set; }
    public int Index { get; private set; } = -1;

    private void Awake()
    {
        if (button == null)
            button = GetComponent<Button>();
        if (button != null)
            button.onClick.AddListener(HandleClicked);
    }

    private void OnDestroy()
    {
        if (button != null)
            button.onClick.RemoveListener(HandleClicked);
    }

    public void SetAffix(
        int index,
        AbilityCardAffixRecord affix,
        AbilityCardAffixDisplayState displayState,
        string title,
        string description,
        bool selected = false,
        bool interactable = true,
        string unknownName = "???",
        string unknownDescription = "Unknown affix.")
    {
        Index = index;
        Affix = affix;
        DisplayState = displayState;

        bool isUnknown = displayState == AbilityCardAffixDisplayState.Unknown || affix == null;
        string nameValue = isUnknown ? unknownName : title;
        string descriptionValue = isUnknown ? unknownDescription : description;

        if (nameLabel != null)
            nameLabel.text = nameValue ?? string.Empty;
        if (descriptionLabel != null)
            descriptionLabel.text = descriptionValue ?? string.Empty;
        if (stateLabel != null)
            stateLabel.text = ResolveStateLabel(displayState);

        if (iconImage != null)
        {
            iconImage.sprite = null;
            iconImage.enabled = false;
        }

        if (selectedRoot != null)
            selectedRoot.SetActive(selected);
        if (unknownRoot != null)
            unknownRoot.SetActive(isUnknown);
        if (equippedRoot != null)
            equippedRoot.SetActive(displayState == AbilityCardAffixDisplayState.Equipped);
        if (incomingRoot != null)
            incomingRoot.SetActive(displayState == AbilityCardAffixDisplayState.Incoming);

        if (button != null)
            button.interactable = interactable;
    }

    public void OnPointerEnter(PointerEventData eventData)
    {
        Hovered?.Invoke(this);
    }

    public void OnPointerExit(PointerEventData eventData)
    {
        HoverExited?.Invoke(this);
    }

    private void HandleClicked()
    {
        Clicked?.Invoke(this);
    }

    private static string ResolveStateLabel(AbilityCardAffixDisplayState state)
    {
        return state switch
        {
            AbilityCardAffixDisplayState.Unknown => "Unknown",
            AbilityCardAffixDisplayState.Known => "Known",
            AbilityCardAffixDisplayState.Equipped => "Equipped",
            AbilityCardAffixDisplayState.Incoming => "Incoming",
            AbilityCardAffixDisplayState.Preview => "Preview",
            _ => string.Empty
        };
    }
}
