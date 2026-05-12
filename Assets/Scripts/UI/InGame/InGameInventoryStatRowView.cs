using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class InGameInventoryStatRowView : MonoBehaviour
{
    [SerializeField] private TMP_Text labelText;
    [SerializeField] private TMP_Text valueText;

    private void Awake()
    {
        if (labelText == null || valueText == null)
        {
            TMP_Text[] texts = GetComponentsInChildren<TMP_Text>(true);
            if (labelText == null && texts.Length > 0)
                labelText = texts[0];
            if (valueText == null && texts.Length > 1)
                valueText = texts[1];
        }
    }

    public void SetTexts(string label, string value)
    {
        if (labelText != null)
            labelText.text = label ?? string.Empty;

        if (valueText != null)
            valueText.text = value ?? string.Empty;
    }
}
