using System;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public sealed class MainMenuSaveSlotPageController : MonoBehaviour
{
    [Serializable]
    private sealed class SaveSlotButtonEntry
    {
        public Button selectButton;

        [NonSerialized] private TMP_Text _resolvedSaveNameText;
        [NonSerialized] private bool _saveNameResolved;
        [NonSerialized] private Toggle _resolvedSelectedToggle;
        [NonSerialized] private bool _toggleResolved;

        public TMP_Text GetSaveNameText()
        {
            if (_saveNameResolved)
                return _resolvedSaveNameText;

            _saveNameResolved = true;
            _resolvedSaveNameText = FindOnButtonOrSlotRoot<TMP_Text>();
            return _resolvedSaveNameText;
        }

        public Toggle GetSelectedToggle()
        {
            if (_toggleResolved)
                return _resolvedSelectedToggle;

            _toggleResolved = true;
            _resolvedSelectedToggle = FindOnButtonOrSlotRoot<Toggle>();
            return _resolvedSelectedToggle;
        }

        private T FindOnButtonOrSlotRoot<T>() where T : Component
        {
            if (selectButton == null)
                return null;

            Transform buttonTransform = selectButton.transform;
            T component = buttonTransform.GetComponent<T>();
            if (component != null)
                return component;

            component = buttonTransform.GetComponentInChildren<T>(true);
            if (component != null)
                return component;

            Transform slotRoot = buttonTransform.parent;
            if (slotRoot == null)
                return null;

            component = slotRoot.GetComponent<T>();
            if (component != null)
                return component;

            return slotRoot.GetComponentInChildren<T>(true);
        }
    }

    [Header("References")]
    [SerializeField] private MainMenuController mainMenuController;
    [SerializeField] private SaveSlotButtonEntry[] slotButtons;

    [Header("Selected Slot Detail")]
    [SerializeField] private GameObject detailPageRoot;
    [SerializeField] private TMP_Text detailSlotLabelText;
    [SerializeField] private TMP_Text detailSaveNameText;
    [SerializeField] private TMP_InputField detailSaveNameInput;
    [SerializeField] private TMP_Text detailSceneNameText;
    [SerializeField] private TMP_Text detailPlayTimeText;
    [SerializeField] private TMP_Text detailStateText;
    [SerializeField] private GameObject detailOccupiedRoot;
    [SerializeField] private GameObject detailEmptyRoot;
    [SerializeField] private Button deleteButton;
    [SerializeField] private bool clickSlotToStartGame;
    [SerializeField] private bool doubleClickToStartGame = true;
    [SerializeField, Min(0.1f)] private float doubleClickThresholdSeconds = 0.3f;
    [SerializeField, Min(1)] private int saveNameMaxLength = 16;
    [SerializeField] private bool autoSelectCurrentSlotOnOpen;

    [Header("Labels")]
    [SerializeField] private string slotNameFormat = "Slot {0}";
    [SerializeField] private string emptySceneLabel = "-";
    [SerializeField] private string emptyPlayTimeLabel = "00:00:00";
    [SerializeField] private string emptyStateLabel = "New Game";
    [SerializeField] private string occupiedStateLabel = "Continue";
    [SerializeField] private string tutorialStateLabel = "Tutorial";

    [Header("Empty Slot Hint")]
    [SerializeField] private TMP_Text emptySlotDoubleClickHintText;
    [SerializeField] private GameObject emptySlotDoubleClickHintRoot;
    [SerializeField] private string emptySlotDoubleClickHintLabel = "Double-click to start a new game.";
    [SerializeField, Min(0.1f)] private float emptySlotHintDurationSeconds = 1.2f;

    private GameSaveService _saveService;
    private int _selectedSlotIndex;
    private int _lastClickedSlotIndex = -1;
    private float _lastClickTime = -999f;
    private int _lastSelectInvokedFrame = -1;
    private int _lastSelectInvokedSlot = -1;
    private bool _suppressNameInputNotify;
    private bool _slotBindingsApplied;
    private bool _deleteBindingApplied;
    private bool _hasSelection;
    private float _emptySlotHintTimer;

    private void Update()
    {
        if (_emptySlotHintTimer <= 0f)
            return;

        _emptySlotHintTimer = Mathf.Max(0f, _emptySlotHintTimer - Time.unscaledDeltaTime);
        if (_emptySlotHintTimer > 0f)
            return;

        SetEmptySlotHintVisible(false);
    }

    private void Awake()
    {
        if (mainMenuController == null)
            mainMenuController = GetComponentInParent<MainMenuController>(true);

        BindSlotButtonClicks();
        BindDetailNameInput();
        BindDeleteButton();
    }

    private void OnEnable()
    {
        _saveService = GameSaveService.Instance;
        if (_saveService != null)
        {
            _saveService.EnsureSlotCapacity(slotButtons != null ? slotButtons.Length : 0);
            _saveService.SaveChanged += RefreshSlots;
        }

        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;

        _lastClickedSlotIndex = -1;
        _lastClickTime = -999f;
        ApplyNameInputConfig();
        if (autoSelectCurrentSlotOnOpen)
        {
            SyncSelectedSlotFromSaveService();
            _hasSelection = true;
        }
        else
        {
            _selectedSlotIndex = -1;
            _hasSelection = false;
        }

        RefreshSlots();
    }

    private void OnDisable()
    {
        if (_saveService != null)
            _saveService.SaveChanged -= RefreshSlots;

        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;

        _emptySlotHintTimer = 0f;
        SetEmptySlotHintVisible(false);
    }

    private void OnDestroy()
    {
        if (detailSaveNameInput != null)
            detailSaveNameInput.onEndEdit.RemoveListener(OnDetailSaveNameEndEdit);
        if (deleteButton != null)
            deleteButton.onClick.RemoveListener(DeleteSelectedSlot);
    }

    public void BackToMainMenu()
    {
        if (mainMenuController != null)
            mainMenuController.CloseSaveSlotPage();
    }

    public void StartSelectedSlot()
    {
        if (mainMenuController == null)
            return;
        if (!_hasSelection)
            return;
        if (_saveService == null)
            _saveService = GameSaveService.Instance;
        int slotCount = _saveService != null ? _saveService.SlotCount : 0;
        if (_selectedSlotIndex < 0 || _selectedSlotIndex >= slotCount)
            return;

        mainMenuController.SelectSaveSlot(_selectedSlotIndex);
    }

    public void DeleteSelectedSlot()
    {
        if (_saveService == null)
            _saveService = GameSaveService.Instance;
        if (_saveService == null)
            return;
        if (!_hasSelection)
            return;

        int slotCount = _saveService.SlotCount;
        if (_selectedSlotIndex < 0 || _selectedSlotIndex >= slotCount)
            return;

        int slotToDelete = _selectedSlotIndex;

        // Close detail selection first so the panel is hidden immediately after deletion.
        _selectedSlotIndex = -1;
        _hasSelection = false;
        _lastClickedSlotIndex = -1;
        _lastClickTime = -999f;

        _saveService.ClearSlot(slotToDelete);
        RefreshSlots();
    }

    public void RefreshSlots()
    {
        if (slotButtons == null)
            return;

        if (_saveService == null)
            _saveService = GameSaveService.Instance;

        int slotCount = _saveService != null ? _saveService.SlotCount : 0;
        if (_selectedSlotIndex < 0 || _selectedSlotIndex >= slotCount)
        {
            _selectedSlotIndex = -1;
            _hasSelection = false;
        }

        for (int i = 0; i < slotButtons.Length; i++)
        {
            SaveSlotButtonEntry entry = slotButtons[i];
            if (entry == null)
                continue;

            bool validSlot = i < slotCount;
            bool hasSave = false;
            string displayName = string.Empty;
            string sceneName = string.Empty;

            if (validSlot && _saveService != null && _saveService.TryGetSlotSummary(i, out GameSaveService.SaveSlotSummary summary))
            {
                hasSave = summary.HasSave;
                displayName = summary.DisplayName;
                sceneName = summary.SceneName;
            }

            if (entry.selectButton != null)
                entry.selectButton.interactable = validSlot;
            TMP_Text saveNameText = entry.GetSaveNameText();
            if (saveNameText != null)
                saveNameText.text = BuildSaveName(i, hasSave, displayName, sceneName);

            Toggle selectedToggle = entry.GetSelectedToggle();
            if (selectedToggle != null)
            {
                selectedToggle.interactable = false;
                selectedToggle.SetIsOnWithoutNotify(validSlot && _hasSelection && i == _selectedSlotIndex);
            }
        }

        ApplyExplicitLocalizationBindings();
        RefreshSelectedDetail(slotCount);
    }

    public void SelectSlot(int slotIndex)
    {
        if (_saveService == null)
            _saveService = GameSaveService.Instance;

        int slotCount = _saveService != null ? _saveService.SlotCount : 0;
        if (slotIndex < 0 || slotIndex >= slotCount)
            return;

        bool hasSave = false;
        if (_saveService != null && _saveService.TryGetSlotSummary(slotIndex, out GameSaveService.SaveSlotSummary selectedSummary))
            hasSave = selectedSummary.HasSave;

        int clamped = slotIndex;
        if (_lastSelectInvokedFrame == Time.frameCount && _lastSelectInvokedSlot == clamped)
            return;

        _lastSelectInvokedFrame = Time.frameCount;
        _lastSelectInvokedSlot = clamped;

        float now = Time.unscaledTime;
        bool isDoubleClick = doubleClickToStartGame &&
                             _hasSelection &&
                             clamped == _lastClickedSlotIndex &&
                             now - _lastClickTime <= doubleClickThresholdSeconds;

        bool showEmptySlotHint = !hasSave && doubleClickToStartGame && !isDoubleClick;
        if (showEmptySlotHint)
            ShowEmptySlotDoubleClickHint();
        else
            SetEmptySlotHintVisible(false);

        _selectedSlotIndex = clamped;
        _hasSelection = true;
        _lastClickedSlotIndex = clamped;
        _lastClickTime = now;
        RefreshSlots();

        if (isDoubleClick)
        {
            StartSelectedSlot();
            return;
        }

        if (!doubleClickToStartGame && clickSlotToStartGame)
            StartSelectedSlot();
    }

    private void SyncSelectedSlotFromSaveService()
    {
        if (_saveService == null)
            _saveService = GameSaveService.Instance;

        int slotCount = _saveService != null ? _saveService.SlotCount : 0;
        int fromSave = _saveService != null ? _saveService.SelectedSlotIndex : 0;
        if (slotCount <= 0)
        {
            _selectedSlotIndex = -1;
            return;
        }

        _selectedSlotIndex = Mathf.Clamp(fromSave, 0, slotCount - 1);
    }

    private void RefreshSelectedDetail(int slotCount)
    {
        bool validSlot = _hasSelection && _selectedSlotIndex >= 0 && _selectedSlotIndex < slotCount;
        if (!validSlot)
        {
            ClearSelectedDetail();
            return;
        }

        bool hasSave = false;
        bool tutorialCompleted = false;
        string displayName = string.Empty;
        string sceneName = GetEmptySceneLabel();
        float playSeconds = 0f;

        if (validSlot && _saveService != null && _saveService.TryGetSlotSummary(_selectedSlotIndex, out GameSaveService.SaveSlotSummary summary))
        {
            hasSave = summary.HasSave;
            tutorialCompleted = summary.TutorialCompleted;
            displayName = summary.DisplayName;
            if (hasSave)
            {
                sceneName = string.IsNullOrWhiteSpace(summary.SceneName)
                    ? GetEmptySceneLabel()
                    : GameLocalizationService.Instance.GetSceneDisplayName(summary.SceneName.Trim());
                playSeconds = summary.PlaySeconds;
            }
        }

        string resolvedSaveName = BuildSaveName(_selectedSlotIndex, hasSave, displayName, sceneName);

        if (detailSlotLabelText != null)
            detailSlotLabelText.text = LocalizeFormat("save.slot_format", slotNameFormat, _selectedSlotIndex + 1);
        if (detailSaveNameText != null)
            detailSaveNameText.text = resolvedSaveName;
        if (detailSaveNameInput != null)
        {
            _suppressNameInputNotify = true;
            detailSaveNameInput.SetTextWithoutNotify(resolvedSaveName);
            detailSaveNameInput.interactable = validSlot;
            _suppressNameInputNotify = false;
        }
        if (detailSceneNameText != null)
            detailSceneNameText.text = hasSave ? sceneName : GetEmptySceneLabel();
        if (detailPlayTimeText != null)
            detailPlayTimeText.text = hasSave ? FormatPlayTime(playSeconds) : emptyPlayTimeLabel;
        if (detailStateText != null)
            detailStateText.text = BuildStateLabel(hasSave, tutorialCompleted);
        ApplyExplicitLocalizationBindings();
        if (detailOccupiedRoot != null)
            detailOccupiedRoot.SetActive(hasSave);
        if (detailEmptyRoot != null)
            detailEmptyRoot.SetActive(!hasSave);
        if (detailPageRoot != null && !detailPageRoot.activeSelf)
            detailPageRoot.SetActive(true);
        if (deleteButton != null)
            deleteButton.interactable = hasSave;
    }

    private void ClearSelectedDetail()
    {
        ApplyExplicitLocalizationBindings();

        if (detailSlotLabelText != null)
            detailSlotLabelText.text = string.Empty;
        if (detailSaveNameText != null)
            detailSaveNameText.text = string.Empty;
        if (detailSaveNameInput != null)
        {
            _suppressNameInputNotify = true;
            detailSaveNameInput.SetTextWithoutNotify(string.Empty);
            detailSaveNameInput.interactable = false;
            _suppressNameInputNotify = false;
        }
        if (detailSceneNameText != null)
            detailSceneNameText.text = string.Empty;
        if (detailPlayTimeText != null)
            detailPlayTimeText.text = string.Empty;
        if (detailStateText != null)
            detailStateText.text = string.Empty;
        if (detailOccupiedRoot != null)
            detailOccupiedRoot.SetActive(false);
        if (detailEmptyRoot != null)
            detailEmptyRoot.SetActive(false);
        if (detailPageRoot != null && detailPageRoot.activeSelf)
            detailPageRoot.SetActive(false);
        if (deleteButton != null)
            deleteButton.interactable = false;
    }

    private void ApplyNameInputConfig()
    {
        if (detailSaveNameInput == null)
            return;

        detailSaveNameInput.characterLimit = Mathf.Max(1, saveNameMaxLength);
    }

    private void BindSlotButtonClicks()
    {
        if (_slotBindingsApplied || slotButtons == null)
            return;

        for (int i = 0; i < slotButtons.Length; i++)
        {
            SaveSlotButtonEntry entry = slotButtons[i];
            if (entry == null || entry.selectButton == null)
                continue;

            int capturedIndex = i;
            entry.selectButton.onClick.AddListener(() => SelectSlot(capturedIndex));
        }

        _slotBindingsApplied = true;
    }

    private void BindDetailNameInput()
    {
        if (detailSaveNameInput == null)
            return;

        detailSaveNameInput.characterLimit = Mathf.Max(1, saveNameMaxLength);
        detailSaveNameInput.onEndEdit.RemoveListener(OnDetailSaveNameEndEdit);
        detailSaveNameInput.onEndEdit.AddListener(OnDetailSaveNameEndEdit);
    }

    private void BindDeleteButton()
    {
        if (_deleteBindingApplied || deleteButton == null)
            return;

        deleteButton.onClick.RemoveListener(DeleteSelectedSlot);
        deleteButton.onClick.AddListener(DeleteSelectedSlot);
        _deleteBindingApplied = true;
    }

    private void ShowEmptySlotDoubleClickHint()
    {
        if (emptySlotDoubleClickHintText != null)
            emptySlotDoubleClickHintText.text = Localize(
                "save.empty_slot_hint",
                string.IsNullOrWhiteSpace(emptySlotDoubleClickHintLabel)
                    ? "Double-click to start a new game."
                    : emptySlotDoubleClickHintLabel.Trim());

        _emptySlotHintTimer = Mathf.Max(0.1f, emptySlotHintDurationSeconds);
        SetEmptySlotHintVisible(true);
    }

    private void SetEmptySlotHintVisible(bool visible)
    {
        if (emptySlotDoubleClickHintRoot != null)
        {
            if (emptySlotDoubleClickHintRoot.activeSelf != visible)
                emptySlotDoubleClickHintRoot.SetActive(visible);
            return;
        }

        if (emptySlotDoubleClickHintText != null && emptySlotDoubleClickHintText.gameObject.activeSelf != visible)
            emptySlotDoubleClickHintText.gameObject.SetActive(visible);
    }

    public void OnDetailSaveNameEndEdit(string inputValue)
    {
        if (_suppressNameInputNotify)
            return;

        if (_saveService == null)
            _saveService = GameSaveService.Instance;
        if (_saveService == null)
            return;
        if (!_hasSelection)
            return;

        int slotCount = _saveService.SlotCount;
        if (_selectedSlotIndex < 0 || _selectedSlotIndex >= slotCount)
            return;

        _saveService.RenameSlot(_selectedSlotIndex, inputValue);
    }

    private string BuildSaveName(int slotIndex, bool hasSave, string displayName, string sceneName)
    {
        if (!string.IsNullOrWhiteSpace(displayName))
            return displayName.Trim();

        if (!hasSave)
            return LocalizeFormat("save.slot_format", slotNameFormat, slotIndex + 1);

        return ResolveLocalizedLabel("New Game", "新游戏");
    }

    private string BuildStateLabel(bool hasSave, bool tutorialCompleted)
    {
        if (!hasSave)
            return Localize("save.state.new_game", emptyStateLabel);
        if (!tutorialCompleted)
            return Localize("save.state.tutorial", tutorialStateLabel);
        return Localize("save.state.continue", occupiedStateLabel);
    }

    private static string FormatPlayTime(float seconds)
    {
        int totalSeconds = Mathf.Max(0, Mathf.FloorToInt(seconds));
        int hour = totalSeconds / 3600;
        int minute = (totalSeconds % 3600) / 60;
        int second = totalSeconds % 60;
        return string.Format("{0:00}:{1:00}:{2:00}", hour, minute, second);
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshSlots();
    }

    private void ApplyExplicitLocalizationBindings()
    {
        if (deleteButton == null)
            return;

        TMP_Text deleteText = deleteButton.GetComponentInChildren<TMP_Text>(true);
        if (deleteText != null)
            deleteText.text = ResolveLocalizedLabel("Delete", "删除");
    }

    private string GetEmptySceneLabel()
    {
        return string.IsNullOrWhiteSpace(emptySceneLabel) ? "-" : emptySceneLabel.Trim();
    }

    private static string Localize(string key, string fallback)
    {
        return GameLocalizationService.Instance.Get(key, fallback);
    }

    private static string LocalizeFormat(string key, string fallback, params object[] args)
    {
        return GameLocalizationService.Instance.Format(key, fallback, args);
    }

    private static string ResolveLocalizedLabel(string english, string chinese)
    {
        return GameLocalizationService.Instance.CurrentLanguage == GameLanguage.SimplifiedChinese
            ? chinese
            : english;
    }
}
