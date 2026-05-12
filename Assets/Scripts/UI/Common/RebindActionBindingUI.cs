using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class RebindActionBindingUI : MonoBehaviour
{
    [Header("Binding Target")]
    [SerializeField] private InputActionReference actionReference;
    [SerializeField, Min(0)] private int bindingIndex;

    [Header("UI")]
    [SerializeField] private TMP_Text actionNameText;
    [SerializeField] private TMP_Text bindingDisplayText;
    [SerializeField] private Button rebindButton;
    [SerializeField] private Button clearOverrideButton;
    [SerializeField] private string waitingText = "Press a key...";
    [SerializeField] private string unboundText = "Unbound";

    [Header("Behavior")]
    [SerializeField] private bool cancelWithEscape = true;
    [SerializeField] private bool excludeMouse = true;

    [Header("Conflict Handling")]
    [SerializeField] private bool clearConflictingBindings = true;
    [SerializeField] private bool checkConflictsInSameActionMapOnly = true;

    private InputActionRebindingExtensions.RebindingOperation _rebindOperation;
    private GameSettingsService _settings;
    private InputAction _action;
    private bool _wasActionEnabledBeforeRebind;

    private void Awake()
    {
        _settings = GameSettingsService.Instance;
        _action = actionReference != null ? actionReference.action : null;

        if (rebindButton != null)
            rebindButton.onClick.AddListener(StartRebind);
        if (clearOverrideButton != null)
            clearOverrideButton.onClick.AddListener(ClearBindingOverride);
    }

    private void OnEnable()
    {
        _settings = GameSettingsService.Instance;
        if (_settings != null)
            _settings.SettingsChanged += RefreshView;

        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        RefreshView();
    }

    private void OnDisable()
    {
        if (_settings != null)
            _settings.SettingsChanged -= RefreshView;
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
        DisposeRebindOperation();
    }

    private void OnDestroy()
    {
        if (rebindButton != null)
            rebindButton.onClick.RemoveListener(StartRebind);
        if (clearOverrideButton != null)
            clearOverrideButton.onClick.RemoveListener(ClearBindingOverride);
        DisposeRebindOperation();
    }

    public void StartRebind()
    {
        if (!TryResolveAction(out InputAction action))
            return;
        if (!TryValidateBindingIndex(action))
            return;

        InputBinding binding = action.bindings[bindingIndex];
        if (binding.isComposite)
        {
            Debug.LogWarning($"Cannot rebind composite root. Use a composite part binding index on {name}.", this);
            return;
        }

        DisposeRebindOperation();

        _wasActionEnabledBeforeRebind = action.enabled;
        if (_wasActionEnabledBeforeRebind)
            action.Disable();

        if (bindingDisplayText != null)
            bindingDisplayText.text = GetWaitingText();
        SetButtonsInteractable(false);

        _rebindOperation = action.PerformInteractiveRebinding(bindingIndex);
        if (cancelWithEscape)
            _rebindOperation.WithCancelingThrough("<Keyboard>/escape");
        if (excludeMouse)
        {
            _rebindOperation.WithControlsExcluding("<Mouse>/position");
            _rebindOperation.WithControlsExcluding("<Mouse>/delta");
            _rebindOperation.WithControlsExcluding("<Mouse>/scroll");
        }

        _rebindOperation
            .OnCancel(_ => CompleteRebind(action, canceled: true))
            .OnComplete(_ => CompleteRebind(action, canceled: false))
            .Start();
    }

    public void ClearBindingOverride()
    {
        if (!TryResolveAction(out InputAction action))
            return;
        if (!TryValidateBindingIndex(action))
            return;

        action.RemoveBindingOverride(bindingIndex);
        RefreshView();
        SyncBindingOverrides(action);
    }

    public void RefreshView()
    {
        if (!TryResolveAction(out InputAction action))
        {
            if (bindingDisplayText != null)
                bindingDisplayText.text = GetUnboundText();
            return;
        }

        if (!TryValidateBindingIndex(action))
            return;

        InputBinding binding = action.bindings[bindingIndex];
        if (actionNameText != null)
            actionNameText.text = BuildActionName(action, binding);

        string display = action.GetBindingDisplayString(bindingIndex);
        if (string.IsNullOrWhiteSpace(display))
            display = GetUnboundText();
        if (bindingDisplayText != null)
            bindingDisplayText.text = display;
    }

    private void CompleteRebind(InputAction action, bool canceled)
    {
        DisposeRebindOperation();

        if (_wasActionEnabledBeforeRebind)
            action.Enable();
        _wasActionEnabledBeforeRebind = false;

        SetButtonsInteractable(true);
        if (!canceled)
        {
            ResolveConflicts(action);
            SyncBindingOverrides(action);
        }
        RefreshView();
    }

    private void ResolveConflicts(InputAction sourceAction)
    {
        if (!clearConflictingBindings || sourceAction == null)
            return;

        if (!TryValidateBindingIndex(sourceAction))
            return;

        InputActionMap sourceMap = sourceAction.actionMap;
        InputActionAsset asset = sourceMap != null ? sourceMap.asset : null;
        if (asset == null)
            return;

        string newPath = sourceAction.bindings[bindingIndex].effectivePath;
        if (string.IsNullOrWhiteSpace(newPath))
            return;

        for (int mapIndex = 0; mapIndex < asset.actionMaps.Count; mapIndex++)
        {
            InputActionMap map = asset.actionMaps[mapIndex];
            if (checkConflictsInSameActionMapOnly && map != sourceMap)
                continue;

            for (int actionIndex = 0; actionIndex < map.actions.Count; actionIndex++)
            {
                InputAction action = map.actions[actionIndex];
                for (int i = 0; i < action.bindings.Count; i++)
                {
                    if (action == sourceAction && i == bindingIndex)
                        continue;

                    InputBinding binding = action.bindings[i];
                    if (binding.isComposite)
                        continue;

                    string otherPath = binding.effectivePath;
                    if (string.IsNullOrWhiteSpace(otherPath))
                        continue;
                    if (!string.Equals(otherPath, newPath, System.StringComparison.Ordinal))
                        continue;

                    action.ApplyBindingOverride(i, new InputBinding { overridePath = string.Empty });
                }
            }
        }
    }

    private void SyncBindingOverrides(InputAction action)
    {
        if (_settings == null || action == null)
            return;

        InputActionAsset asset = action.actionMap != null ? action.actionMap.asset : null;
        _settings.CaptureCurrentInputBindingOverrides(asset, saveImmediately: false);
    }

    private bool TryResolveAction(out InputAction action)
    {
        action = actionReference != null ? actionReference.action : null;
        _action = action;
        if (action == null)
        {
            Debug.LogWarning($"Missing InputActionReference on {name}.", this);
            return false;
        }

        return true;
    }

    private bool TryValidateBindingIndex(InputAction action)
    {
        if (bindingIndex >= 0 && bindingIndex < action.bindings.Count)
            return true;

        Debug.LogWarning($"Binding index {bindingIndex} is out of range for action '{action.name}' on {name}.", this);
        return false;
    }

    private string BuildActionName(InputAction action, InputBinding binding)
    {
        string localizedActionName = LocalizeActionName(action != null ? action.name : string.Empty);
        if (binding.isPartOfComposite && !string.IsNullOrWhiteSpace(binding.name))
        {
            string localizedPartName = LocalizeBindingPartName(binding.name);
            return GameLocalizationService.Instance.Format(
                "input.action.composite_part_format",
                "{0} ({1})",
                localizedActionName,
                localizedPartName);
        }

        return localizedActionName;
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshView();
    }

    private string GetWaitingText()
    {
        return GameLocalizationService.Instance.Get("input.waiting", ResolveLocalizedFallback(waitingText, "请按下一个按键..."));
    }

    private string GetUnboundText()
    {
        return GameLocalizationService.Instance.Get("input.unbound", ResolveLocalizedFallback(unboundText, "未绑定"));
    }

    private string LocalizeActionName(string actionName)
    {
        if (string.IsNullOrWhiteSpace(actionName))
            return string.Empty;

        string key = $"input.action.{NormalizeLocalizationId(actionName)}";
        return GameLocalizationService.Instance.Get(key, ResolveActionFallback(actionName));
    }

    private string LocalizeBindingPartName(string partName)
    {
        if (string.IsNullOrWhiteSpace(partName))
            return string.Empty;

        string key = $"input.part.{NormalizeLocalizationId(partName)}";
        return GameLocalizationService.Instance.Get(key, ResolveBindingPartFallback(partName));
    }

    private static string NormalizeLocalizationId(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        System.Text.StringBuilder builder = new(value.Length + 8);
        for (int i = 0; i < value.Length; i++)
        {
            char current = value[i];
            if (char.IsLetterOrDigit(current))
            {
                if (char.IsUpper(current) && i > 0 && builder.Length > 0 && builder[builder.Length - 1] != '_')
                    builder.Append('_');

                builder.Append(char.ToLowerInvariant(current));
                continue;
            }

            if (builder.Length > 0 && builder[builder.Length - 1] != '_')
                builder.Append('_');
        }

        return builder.ToString().Trim('_');
    }

    private static string ResolveActionFallback(string actionName)
    {
        return actionName switch
        {
            "Move" => ResolveLocalizedFallback("Move", "移动"),
            "Jump" => ResolveLocalizedFallback("Jump", "跳跃"),
            "DashRoll" => ResolveLocalizedFallback("DashRoll", "闪避/翻滚"),
            "Down" => ResolveLocalizedFallback("Down", "下"),
            "Slide" => ResolveLocalizedFallback("Slide", "滑铲"),
            "Sprint" => ResolveLocalizedFallback("Sprint", "冲刺"),
            "Up" => ResolveLocalizedFallback("Up", "上"),
            "Interact" => ResolveLocalizedFallback("Interact", "交互"),
            "WalkToggle" => ResolveLocalizedFallback("WalkToggle", "步行切换"),
            "Attack" => ResolveLocalizedFallback("Attack", "攻击"),
            "Skill1" => ResolveLocalizedFallback("Skill1", "技能1"),
            "Skill2" => ResolveLocalizedFallback("Skill2", "技能2"),
            _ => actionName
        };
    }

    private static string ResolveBindingPartFallback(string partName)
    {
        return partName switch
        {
            "left" => ResolveLocalizedFallback("left", "左"),
            "right" => ResolveLocalizedFallback("right", "右"),
            "up" => ResolveLocalizedFallback("up", "上"),
            "down" => ResolveLocalizedFallback("down", "下"),
            _ => partName
        };
    }

    private static string ResolveLocalizedFallback(string english, string chinese)
    {
        return GameLocalizationService.Instance.CurrentLanguage == GameLanguage.SimplifiedChinese
            ? chinese
            : english;
    }

    private void SetButtonsInteractable(bool interactable)
    {
        if (rebindButton != null)
            rebindButton.interactable = interactable;
        if (clearOverrideButton != null)
            clearOverrideButton.interactable = interactable;
    }

    private void DisposeRebindOperation()
    {
        if (_rebindOperation == null)
            return;

        _rebindOperation.Dispose();
        _rebindOperation = null;
        SetButtonsInteractable(true);

        if (_action != null && _wasActionEnabledBeforeRebind)
            _action.Enable();
        _wasActionEnabledBeforeRebind = false;
    }
}
