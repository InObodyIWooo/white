using TMPro;
using UnityEngine;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardSlotView : MonoBehaviour
{
    [SerializeField] private GameObject backgroundRoot;
    [SerializeField] private AbilityCardView cardView;
    [SerializeField] private TMP_Text slotNameText;
    [SerializeField] private Button selectButton;

    private string _defaultSlotNameText = string.Empty;
    private bool _capturedDefaultSlotNameText;

    public GameObject BackgroundRoot
    {
        get
        {
            ResolveReferences();
            return backgroundRoot != null ? backgroundRoot : gameObject;
        }
    }

    public AbilityCardView CardView
    {
        get
        {
            ResolveReferences();
            return cardView;
        }
    }

    public Button SelectButton
    {
        get
        {
            ResolveReferences();
            return selectButton;
        }
    }

    private void Awake()
    {
        ResolveReferences();
        CaptureDefaultSlotNameIfNeeded();
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        ResolveReferences();
        if (!Application.isPlaying)
        {
            _capturedDefaultSlotNameText = false;
            CaptureDefaultSlotNameIfNeeded();
        }
    }
#endif

    public void SetCard(
        AbilityCardDefinitionSO card,
        AbilityCardCollectionState state,
        bool visible,
        bool selected = false,
        bool interactable = true,
        string slotName = null,
        string placeholderText = "",
        AbilityCardRevealMode revealMode = AbilityCardRevealMode.None,
        AbilityCardViewInitializationMode initializationMode = AbilityCardViewInitializationMode.Default)
    {
        ResolveReferences();
        CaptureDefaultSlotNameIfNeeded();
        if (cardView == null)
            return;

        if (!visible)
        {
            ApplySlotNameOrDefault(slotName);
            cardView.gameObject.SetActive(false);
            return;
        }

        if (!cardView.gameObject.activeSelf)
            cardView.gameObject.SetActive(true);

        ApplySlotNameOrDefault(slotName);

        cardView.SetCard(
            card,
            state,
            selected,
            interactable,
            placeholderText,
            revealMode,
            initializationMode);
    }

    public void Clear()
    {
        ResolveReferences();
        CaptureDefaultSlotNameIfNeeded();
        RestoreDefaultSlotName();
        if (cardView != null)
            cardView.gameObject.SetActive(false);
    }

    private void ResolveReferences()
    {
        if (backgroundRoot == null)
            backgroundRoot = gameObject;

        Transform rootTransform = transform;
        for (int i = 0; i < rootTransform.childCount; i++)
        {
            Transform child = rootTransform.GetChild(i);

            if (slotNameText == null)
                slotNameText = child.GetComponent<TMP_Text>();

            if (selectButton == null)
                selectButton = child.GetComponent<Button>();

            if (cardView == null)
                cardView = child.GetComponent<AbilityCardView>();
        }

        if (cardView == null)
            cardView = GetComponentInChildren<AbilityCardView>(true);
    }

    private void SetSlotName(string value)
    {
        if (slotNameText != null)
            slotNameText.text = value ?? string.Empty;
    }

    private void CaptureDefaultSlotNameIfNeeded()
    {
        if (_capturedDefaultSlotNameText || slotNameText == null)
            return;

        _defaultSlotNameText = slotNameText.text;
        _capturedDefaultSlotNameText = true;
    }

    private void RestoreDefaultSlotName()
    {
        if (slotNameText != null)
            slotNameText.text = _defaultSlotNameText;
    }

    private void ApplySlotNameOrDefault(string slotName)
    {
        if (slotNameText == null)
            return;

        if (slotName == null)
        {
            RestoreDefaultSlotName();
            return;
        }

        SetSlotName(slotName);
    }
}
