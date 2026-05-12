using TMPro;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class RuntimeLocalizedText : MonoBehaviour
{
    [SerializeField] private string localizationKey = string.Empty;
    [SerializeField] private string fallbackText = string.Empty;

    private TMP_Text _targetText;

    public static RuntimeLocalizedText AttachOrUpdate(TMP_Text targetText, string key, string fallback)
    {
        if (targetText == null || string.IsNullOrWhiteSpace(key))
            return null;

        RuntimeLocalizedText binding = targetText.GetComponent<RuntimeLocalizedText>();
        if (binding == null)
            binding = targetText.gameObject.AddComponent<RuntimeLocalizedText>();

        binding.Bind(key, fallback);
        return binding;
    }

    public void Bind(string key, string fallback)
    {
        localizationKey = string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();
        fallbackText = fallback ?? string.Empty;
        ResolveTarget();
        UpdateText();
    }

    private void Awake()
    {
        ResolveTarget();
    }

    private void OnEnable()
    {
        ResolveTarget();
        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        UpdateText();
    }

    private void OnDisable()
    {
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
    }

    private void OnDestroy()
    {
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        UpdateText();
    }

    private void ResolveTarget()
    {
        if (_targetText == null)
            _targetText = GetComponent<TMP_Text>();
    }

    private void UpdateText()
    {
        if (_targetText == null || string.IsNullOrWhiteSpace(localizationKey))
            return;

        _targetText.text = GameLocalizationService.Instance.Get(localizationKey, fallbackText);
    }
}
