using UnityEngine;
using TMPro;

[DisallowMultipleComponent]
public sealed class AbilityCardIncomingAffixController : MonoBehaviour
{
    [SerializeField] private GameObject root;
    [SerializeField] private TMP_Text textLabel;
    [SerializeField] private CombatEntryTextConfigSO textConfig;
    [SerializeField] private bool hideOnStart = true;

    private AbilityCardAffixRecord _record;
    private string _defaultText = string.Empty;

    public bool IsVisible => root != null && root.activeSelf;

    private void Awake()
    {
        if (textLabel != null)
            _defaultText = textLabel.text;

        if (hideOnStart)
            SetVisible(false);
    }

    public void Show(CombatEntrySO incomingAffix)
    {
        AbilityCardAffixRecord record = incomingAffix != null
            ? AbilityCardEntryCollector.CreateStandaloneRecord(incomingAffix, discovered: true, equipped: false)
            : null;
        Show(record);
    }

    public void Show(AbilityCardAffixRecord record)
    {
        _record = record != null ? record.Clone() : null;

        if (_record == null)
        {
            Hide();
            return;
        }

        SetVisible(true);
        string text = CombatEntryTextResolver.ResolveAffixDescription(_record, textConfig, revealUnknown: true);
        if (textLabel != null)
            textLabel.text = text ?? string.Empty;
    }

    public void Hide()
    {
        _record = null;
        if (textLabel != null)
            textLabel.text = _defaultText;

        SetVisible(false);
    }

    private void SetVisible(bool visible)
    {
        if (root != null)
        {
            root.SetActive(visible);
            return;
        }

        if (Application.isPlaying)
            Debug.LogWarning("[AbilityCards] AbilityCardIncomingAffixController.root is not assigned.", this);
    }
}
