using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class GameLocalizationService : MonoBehaviour
{
    [Serializable]
    private sealed class LocalizationDatabase
    {
        public LocalizationEntry[] entries;
        public StaticTextBinding[] staticBindings;
    }

    [Serializable]
    private sealed class LocalizationEntry
    {
        public string key = string.Empty;
        public string english = string.Empty;
        public string simplifiedChinese = string.Empty;

        public string Resolve(GameLanguage language)
        {
            return language switch
            {
                GameLanguage.SimplifiedChinese => !string.IsNullOrWhiteSpace(simplifiedChinese)
                    ? simplifiedChinese
                    : english,
                _ => !string.IsNullOrWhiteSpace(english)
                    ? english
                    : simplifiedChinese
            };
        }
    }

    [Serializable]
    private sealed class StaticTextBinding
    {
        public string scope = GlobalScope;
        public string source = string.Empty;
        public string key = string.Empty;
    }

    private const string ResourcePath = "Localization/GameLocalization";
    private const string GlobalScope = "global";

    public static GameLocalizationService Instance
    {
        get
        {
            if (_instance != null)
                return _instance;

            _instance = FindObjectOfType<GameLocalizationService>(true);
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject(nameof(GameLocalizationService));
            _instance = go.AddComponent<GameLocalizationService>();
            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    public event Action<GameLanguage> LanguageChanged;

    public GameLanguage CurrentLanguage => ResolveCurrentLanguage();

    private static GameLocalizationService _instance;

    private readonly Dictionary<string, LocalizationEntry> _entriesByKey = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<StaticTextBinding>> _bindingsByScope = new(StringComparer.OrdinalIgnoreCase);

    private GameSettingsService _settings;
    private bool _databaseLoaded;
    private bool _loggedMissingDatabase;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);

        LoadDatabaseIfNeeded();
        BindSettings(GameSettingsService.Instance);

        SceneManager.sceneLoaded += OnSceneLoaded;
        ApplySceneBindings(SceneManager.GetActiveScene());
    }

    private void OnDestroy()
    {
        if (_instance != this)
            return;

        SceneManager.sceneLoaded -= OnSceneLoaded;
        BindSettings(null);
        _instance = null;
    }

    public string Get(string key, string fallback = null)
    {
        LoadDatabaseIfNeeded();

        string normalizedKey = NormalizeKey(key);
        if (!string.IsNullOrEmpty(normalizedKey) && _entriesByKey.TryGetValue(normalizedKey, out LocalizationEntry entry))
        {
            string resolved = entry.Resolve(CurrentLanguage);
            if (!string.IsNullOrWhiteSpace(resolved))
                return resolved.Trim();
        }

        if (!string.IsNullOrWhiteSpace(fallback))
            return fallback.Trim();

        return string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();
    }

    public string Format(string key, string fallbackFormat, params object[] args)
    {
        string format = Get(key, fallbackFormat);
        if (string.IsNullOrEmpty(format))
            return string.Empty;

        try
        {
            return string.Format(format, args ?? Array.Empty<object>());
        }
        catch (FormatException)
        {
            return format;
        }
    }

    public string GetLanguageDisplayName(GameLanguage language)
    {
        return language switch
        {
            GameLanguage.SimplifiedChinese => Get("settings.language.simplified_chinese", "Simplified Chinese"),
            _ => Get("settings.language.english", "English")
        };
    }

    public string GetSceneDisplayName(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
            return string.Empty;

        string trimmed = sceneName.Trim();
        return Get($"scene.{trimmed}.name", trimmed);
    }

    public void ApplyStaticBindings(GameObject root, string scope)
    {
        if (root == null)
            return;

        LoadDatabaseIfNeeded();

        string normalizedScope = NormalizeScope(scope);
        if (!_bindingsByScope.TryGetValue(normalizedScope, out List<StaticTextBinding> bindings) || bindings == null || bindings.Count == 0)
            return;

        TMP_Text[] texts = root.GetComponentsInChildren<TMP_Text>(true);
        for (int i = 0; i < texts.Length; i++)
        {
            TMP_Text text = texts[i];
            if (text == null)
                continue;

            string source = NormalizeText(text.text);
            if (string.IsNullOrEmpty(source))
                continue;

            for (int bindingIndex = 0; bindingIndex < bindings.Count; bindingIndex++)
            {
                StaticTextBinding binding = bindings[bindingIndex];
                if (binding == null)
                    continue;

                if (!string.Equals(source, NormalizeText(binding.source), StringComparison.Ordinal))
                    continue;

                RuntimeLocalizedText.AttachOrUpdate(text, binding.key, ResolveFallback(binding.key, source));
                break;
            }
        }
    }

    public void ApplySceneBindings(Scene scene)
    {
        if (!scene.IsValid() || !scene.isLoaded)
            return;

        GameObject[] roots = scene.GetRootGameObjects();
        if (roots == null || roots.Length == 0)
            return;

        string sceneScope = BuildSceneScope(scene.name);
        for (int i = 0; i < roots.Length; i++)
        {
            GameObject root = roots[i];
            ApplyStaticBindings(root, GlobalScope);
            ApplyStaticBindings(root, sceneScope);
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode _)
    {
        ApplySceneBindings(scene);
    }

    private void BindSettings(GameSettingsService settings)
    {
        if (_settings == settings)
            return;

        if (_settings != null)
            _settings.LanguageChanged -= OnSettingsLanguageChanged;

        _settings = settings;

        if (_settings != null)
            _settings.LanguageChanged += OnSettingsLanguageChanged;
    }

    private void OnSettingsLanguageChanged(GameLanguage language)
    {
        LanguageChanged?.Invoke(language);
    }

    private GameLanguage ResolveCurrentLanguage()
    {
        GameSettingsService settings = _settings != null ? _settings : GameSettingsService.Instance;
        BindSettings(settings);
        return settings != null ? settings.Language : GameLanguageUtility.GetDefaultLanguage();
    }

    private void LoadDatabaseIfNeeded()
    {
        if (_databaseLoaded)
            return;

        _databaseLoaded = true;
        _entriesByKey.Clear();
        _bindingsByScope.Clear();

        TextAsset asset = Resources.Load<TextAsset>(ResourcePath);
        if (asset == null)
        {
            if (!_loggedMissingDatabase)
            {
                Debug.LogWarning($"[Localization] Missing resource '{ResourcePath}'.");
                _loggedMissingDatabase = true;
            }

            return;
        }

        LocalizationDatabase database = null;
        try
        {
            database = JsonUtility.FromJson<LocalizationDatabase>(asset.text);
        }
        catch (Exception ex)
        {
            Debug.LogWarning($"[Localization] Failed to parse '{ResourcePath}': {ex.Message}");
        }

        if (database == null)
            return;

        if (database.entries != null)
        {
            for (int i = 0; i < database.entries.Length; i++)
            {
                LocalizationEntry entry = database.entries[i];
                if (entry == null)
                    continue;

                string key = NormalizeKey(entry.key);
                if (string.IsNullOrEmpty(key))
                    continue;

                _entriesByKey[key] = entry;
            }
        }

        if (database.staticBindings == null)
            return;

        for (int i = 0; i < database.staticBindings.Length; i++)
        {
            StaticTextBinding binding = database.staticBindings[i];
            if (binding == null)
                continue;

            string scope = NormalizeScope(binding.scope);
            string source = NormalizeText(binding.source);
            string key = NormalizeKey(binding.key);
            if (string.IsNullOrEmpty(scope) || string.IsNullOrEmpty(source) || string.IsNullOrEmpty(key))
                continue;

            if (!_bindingsByScope.TryGetValue(scope, out List<StaticTextBinding> bindings))
            {
                bindings = new List<StaticTextBinding>();
                _bindingsByScope[scope] = bindings;
            }

            bindings.Add(binding);
        }
    }

    private string ResolveFallback(string key, string fallback)
    {
        string normalizedKey = NormalizeKey(key);
        if (!string.IsNullOrEmpty(normalizedKey) && _entriesByKey.TryGetValue(normalizedKey, out LocalizationEntry entry))
        {
            string english = entry.Resolve(GameLanguage.English);
            if (!string.IsNullOrWhiteSpace(english))
                return english.Trim();
        }

        return string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();
    }

    private static string BuildSceneScope(string sceneName)
    {
        return $"scene:{(string.IsNullOrWhiteSpace(sceneName) ? string.Empty : sceneName.Trim())}";
    }

    private static string NormalizeKey(string key)
    {
        return string.IsNullOrWhiteSpace(key) ? string.Empty : key.Trim();
    }

    private static string NormalizeScope(string scope)
    {
        return string.IsNullOrWhiteSpace(scope) ? GlobalScope : scope.Trim();
    }

    private static string NormalizeText(string value)
    {
        return string.IsNullOrWhiteSpace(value) ? string.Empty : value.Trim();
    }
}

public static class CombatLocalizationFallbacks
{
    private readonly struct LocalizedText
    {
        public readonly string English;
        public readonly string SimplifiedChinese;

        public LocalizedText(string english, string simplifiedChinese)
        {
            English = english ?? string.Empty;
            SimplifiedChinese = simplifiedChinese ?? string.Empty;
        }

        public string Resolve(GameLanguage language, string fallback)
        {
            string candidate = language switch
            {
                GameLanguage.SimplifiedChinese => !string.IsNullOrWhiteSpace(SimplifiedChinese)
                    ? SimplifiedChinese
                    : English,
                _ => !string.IsNullOrWhiteSpace(English)
                    ? English
                    : SimplifiedChinese
            };

            if (!string.IsNullOrWhiteSpace(candidate))
                return candidate.Trim();

            return string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();
        }
    }

    private static readonly Dictionary<string, LocalizedText> SkillNames = new(StringComparer.Ordinal)
    {
        ["BlockShield_Skill"] = new LocalizedText("Shield Guard", "\u76fe\u683c\u6321"),
        ["BlockSword_Skill"] = new LocalizedText("Sword Guard", "\u5251\u683c\u6321"),
        ["ChargeHeavyAirAttack"] = new LocalizedText("Diving Thrust", "\u817e\u7a7a\u4e0b\u523a"),
        ["ChargeLightAttack"] = new LocalizedText("Cyclone Slash", "\u65cb\u98ce\u65a9"),
        ["ChargeUpLightAttack"] = new LocalizedText("Aerial Cyclone Slash", "\u817e\u7a7a\u65cb\u98ce\u65a9"),
        ["UpAttack"] = new LocalizedText("Rising Slash", "\u4e0a\u6311")
    };

    private static readonly Dictionary<string, LocalizedText> SkillDescriptions = new(StringComparer.Ordinal)
    {
        ["BlockShield_Skill"] = new LocalizedText(
            "Unlock shield guard and its counter window. Hold the skill button to guard, then press attack during the window after a successful block.",
            "\u89e3\u9501\u76fe\u683c\u6321\u4e0e\u9632\u53cd\u7a97\u53e3\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u88c5\u5907\u5230\u6280\u80fd\u69fd\u540e\u957f\u6309\u6280\u80fd\u952e\u683c\u6321\uff0c\u62db\u67b6\u6210\u529f\u540e\u5728\u7a97\u53e3\u5185\u6309\u653b\u51fb\u952e\u53cd\u51fb\u3002"),
        ["BlockSword_Skill"] = new LocalizedText(
            "Unlock sword guard and its counter window. Hold the skill button to guard, then press attack during the window after a successful block.",
            "\u89e3\u9501\u5251\u683c\u6321\u4e0e\u53cd\u51fb\u7a97\u53e3\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u88c5\u5907\u5230\u6280\u80fd\u69fd\u540e\u957f\u6309\u6280\u80fd\u952e\u683c\u6321\uff0c\u62db\u67b6\u6210\u529f\u540e\u5728\u7a97\u53e3\u5185\u6309\u653b\u51fb\u952e\u53cd\u51fb\u3002"),
        ["ChargeHeavyAirAttack"] = new LocalizedText(
            "Perform a charged diving thrust. Start with the skill button, then press attack in midair to charge the plunge and release when ready.",
            "\u91ca\u653e\u817e\u7a7a\u84c4\u529b\u4e0b\u523a\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u6309\u6280\u80fd\u952e\u8d77\u624b\u540e\u5728\u7a7a\u4e2d\u6309\u653b\u51fb\u952e\u8fdb\u5165\u4e0b\u523a\u84c4\u529b\uff0c\u677e\u5f00\u6216\u84c4\u6ee1\u540e\u91ca\u653e\u3002"),
        ["ChargeLightAttack"] = new LocalizedText(
            "Perform a charged cyclone slash and optionally chain into Backstep Slash. Hold the skill button to charge, then press attack for the unlocked follow-up.",
            "\u91ca\u653e\u84c4\u529b\u65cb\u98ce\u65a9\u5e76\u53ef\u6d3e\u751f\u540e\u8df3\u65a9\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u6309\u4f4f\u6280\u80fd\u952e\u84c4\u529b\uff0c\u91ca\u653e\u671f\u95f4\u53ef\u6309\u4f4f\u6280\u80fd\u952e\u53ef\u6301\u7eed\uff1b\u6d3e\u751f\u5f00\u542f\u540e\u63a5\u6309\u653b\u51fb\u952e\u89e6\u53d1\u540e\u8df3\u65a9\u3002"),
        ["ChargeUpLightAttack"] = new LocalizedText(
            "Perform an aerial cyclone slash and optionally chain into Sword Dash or Shield Dash. Hold the skill button to charge, release to cast, then press attack for the unlocked follow-up.",
            "\u91ca\u653e\u817e\u7a7a\u65cb\u98ce\u65a9\u5e76\u53ef\u6d3e\u751f\u51b2\u523a\u653b\u51fb\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u6309\u4f4f\u6280\u80fd\u952e\u84c4\u529b\uff0c\u677e\u5f00\u91ca\u653e\uff1b\u6d3e\u751f\u5f00\u542f\u540e\u63a5\u6309\u653b\u51fb\u952e\u89e6\u53d1\u5251\u51b2\u6216\u76fe\u51b2\u3002"),
        ["UpAttack"] = new LocalizedText(
            "Launch an upward strike. During the combo, press Up plus Attack to trigger the rising slash.",
            "\u89e3\u9501\u4e0a\u6311\u5206\u652f\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u8fde\u6bb5\u4e2d\u6309\u4e0a\u65b9\u5411\u52a0\u653b\u51fb\u952e\u89e6\u53d1\u4e0a\u6311\u3002")
    };

    private static readonly Dictionary<string, LocalizedText> BranchNames = new(StringComparer.Ordinal)
    {
        ["skill.branch.airspin.dash.shield"] = new LocalizedText("Shield Dash", "\u76fe\u51b2\u523a\u6d3e\u751f"),
        ["skill.branch.airspin.dash.sword"] = new LocalizedText("Sword Dash", "\u5251\u51b2\u523a\u6d3e\u751f"),
        ["combo.branch.charge_thrust"] = new LocalizedText("Charged Thrust", "\u84c4\u529b\u524d\u523a\u6d3e\u751f"),
        ["combo.branch.up_air"] = new LocalizedText("Rising Slash Branch", "\u4e0a\u6311\u6d3e\u751f"),
        ["combo.branch.up_air_comboFinish"] = new LocalizedText("Landing Slash Branch", "\u843d\u5730\u65a9\u6d3e\u751f"),
        ["combo.branch.up_air_comboMain"] = new LocalizedText("Air Combo Branch", "\u7a7a\u4e2d\u8fde\u6bb5\u6d3e\u751f"),
        ["skill.branch.spin.backstep"] = new LocalizedText("Backstep Slash", "\u540e\u8df3\u65a9\u6d3e\u751f")
    };

    private static readonly Dictionary<string, LocalizedText> BranchDescriptions = new(StringComparer.Ordinal)
    {
        ["skill.branch.airspin.dash.shield"] = new LocalizedText(
            "Unlock the Shield Dash follow-up after Aerial Cyclone Slash. Press attack during the move to trigger the dash.",
            "\u89e3\u9501\u817e\u7a7a\u65cb\u98ce\u65a9\u540e\u7684\u76fe\u51b2\u523a\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u817e\u7a7a\u65cb\u98ce\u65a9\u9636\u6bb5\u6309\u653b\u51fb\u952e\u89e6\u53d1\u76fe\u51b2\u523a\u3002"),
        ["skill.branch.airspin.dash.sword"] = new LocalizedText(
            "Unlock the Sword Dash follow-up after Aerial Cyclone Slash. Press attack during the move to trigger the dash.",
            "\u89e3\u9501\u817e\u7a7a\u65cb\u98ce\u65a9\u540e\u7684\u5251\u51b2\u523a\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u817e\u7a7a\u65cb\u98ce\u65a9\u9636\u6bb5\u6309\u653b\u51fb\u952e\u89e6\u53d1\u5251\u51b2\u523a\u3002"),
        ["combo.branch.charge_thrust"] = new LocalizedText(
            "Unlock the charged thrust branch for the light combo. During the chain, hold Down plus Attack to charge the thrust and release it.",
            "\u89e3\u9501\u666e\u653b\u8fde\u6bb5\u84c4\u529b\u524d\u523a\u5206\u652f\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u8fde\u6bb5\u4e2d\u6309\u4e0b\u65b9\u5411\u52a0\u653b\u51fb\u952e\u8fdb\u5165\u524d\u523a\u84c4\u529b\uff0c\u677e\u5f00\u6216\u84c4\u6ee1\u540e\u91ca\u653e\u3002"),
        ["combo.branch.up_air"] = new LocalizedText(
            "Unlock the rising slash branch for the light combo. During the chain, press Up plus Attack to launch upward.",
            "\u89e3\u9501\u666e\u653b\u8fde\u6bb5\u4e0a\u6311\u5206\u652f\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u8fde\u6bb5\u4e2d\u6309\u4e0a\u65b9\u5411\u52a0\u653b\u51fb\u952e\u89e6\u53d1\u4e0a\u6311\u3002"),
        ["combo.branch.up_air_comboFinish"] = new LocalizedText(
            "Unlock the landing finisher for the aerial combo. During the air chain, press Down plus Attack to slam down and finish.",
            "\u89e3\u9501\u7a7a\u4e2d\u8fde\u6bb5\u843d\u5730\u7ec8\u7ed3\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u7a7a\u4e2d\u8fde\u6bb5\u4e2d\u6309\u4e0b\u65b9\u5411\u52a0\u653b\u51fb\u952e\u89e6\u53d1\u4e0b\u5760\u7ec8\u7ed3\u3002"),
        ["combo.branch.up_air_comboMain"] = new LocalizedText(
            "Unlock the aerial combo follow-up after Rising Slash. Press attack in midair to continue the chain.",
            "\u89e3\u9501\u4e0a\u6311\u540e\u7684\u7a7a\u4e2d\u8fde\u6bb5\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u4e0a\u6311\u540e\u5904\u4e8e\u7a7a\u4e2d\u65f6\u6309\u653b\u51fb\u952e\u8854\u63a5\u7a7a\u8fde\u3002"),
        ["skill.branch.spin.backstep"] = new LocalizedText(
            "Unlock the Backstep Slash follow-up after Cyclone Slash. Press attack during the spin to trigger it.",
            "\u89e3\u9501\u65cb\u98ce\u65a9\u540e\u7684\u540e\u8df3\u65a9\u3002\u91ca\u653e\u64cd\u4f5c\uff1a\u65cb\u98ce\u65a9\u9636\u6bb5\u6309\u653b\u51fb\u952e\u89e6\u53d1\u540e\u8df3\u65a9\u3002")
    };

    private static readonly Dictionary<string, LocalizedText> ComboNames = new(StringComparer.Ordinal)
    {
        ["Triple1Combo"] = new LocalizedText("Basic Triple Combo", "\u57fa\u7840\u4e09\u8fde"),
        ["Triple2Combo"] = new LocalizedText("Advanced Triple Combo", "\u8fdb\u9636\u4e09\u8fde"),
        ["AirCombo_Main"] = new LocalizedText("Air Combo", "\u7a7a\u4e2d\u8fde\u6bb5"),
        ["AirCombo_Finish"] = new LocalizedText("Landing Finisher", "\u843d\u5730\u65a9")
    };

    public static string ResolveSkillName(string skillId, string fallback)
    {
        return ResolveLocalizedValue(SkillNames, skillId, fallback);
    }

    public static string ResolveSkillDescription(string skillId, string fallback)
    {
        return ResolveLocalizedValue(SkillDescriptions, skillId, fallback);
    }

    public static string ResolveBranchName(string optionId, string fallback)
    {
        return ResolveLocalizedValue(BranchNames, optionId, fallback);
    }

    public static string ResolveBranchDescription(string optionId, string fallback)
    {
        return ResolveLocalizedValue(BranchDescriptions, optionId, fallback);
    }

    public static string ResolveComboName(string comboName, string fallback)
    {
        return ResolveLocalizedValue(ComboNames, comboName, fallback);
    }

    private static string ResolveLocalizedValue(
        IReadOnlyDictionary<string, LocalizedText> map,
        string id,
        string fallback)
    {
        string normalizedId = string.IsNullOrWhiteSpace(id) ? string.Empty : id.Trim();
        string normalizedFallback = string.IsNullOrWhiteSpace(fallback) ? string.Empty : fallback.Trim();

        if (!Application.isPlaying || string.IsNullOrEmpty(normalizedId) || map == null)
            return normalizedFallback;

        if (!map.TryGetValue(normalizedId, out LocalizedText localized))
            return normalizedFallback;

        return localized.Resolve(GameLocalizationService.Instance.CurrentLanguage, normalizedFallback);
    }
}
