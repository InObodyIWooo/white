using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Serialization;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class AbilityCardAffixPanelController : MonoBehaviour
{
    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardRuntimeAffixManager runtimeAffixManager;
    [SerializeField] private bool autoResolveCollectionManager = true;
    [SerializeField] private bool autoResolveRuntimeAffixManager = true;
    [SerializeField] private CombatEntryTextConfigSO textConfig;

    [Header("Panel")]
    [SerializeField] private GameObject panelRoot;
    [SerializeField] private AbilityCardView cardView;
    [FormerlySerializedAs("equippedAffixCountText")]
    [SerializeField] private TMP_Text originalEquippedAffixCountText;
    [SerializeField] private TMP_Text changedEquippedAffixCountText;
    [SerializeField] private bool hideOnStart = true;

    [Header("Original Board")]
    [SerializeField] private ScrollRect originalScrollRect;
    [SerializeField] private RectTransform originalAffixSlotsRoot;

    [Header("Changed Board")]
    [SerializeField] private GameObject changedBoardRoot;
    [SerializeField] private ScrollRect changedScrollRect;
    [SerializeField] private RectTransform changedAffixSlotsRoot;
    [SerializeField, Min(0f)] private float changedBoardFadeDuration = 0.2f;
    [SerializeField] private Button confirmButton;
    [SerializeField] private bool autoHideConfirmButtonWhenUnavailable = true;

    [Header("Slot Prefab")]
    [SerializeField] private GameObject affixSlotPrefabObject;
    [SerializeField] private bool autoArrangeSlotsWithoutLayoutGroup = true;
    [SerializeField, Min(0f)] private float slotVerticalSpacing = 0f;

    [Header("Input")]
    [SerializeField] private PlayerInput playerInput;
    [SerializeField] private bool autoResolvePlayerInput = true;
    [SerializeField] private InputActionReference mouseWheelAction;
    [SerializeField] private string mouseWheelActionName = "MouseWheel";
    [SerializeField, Min(0f)] private float wheelVerticalScrollScale = 0.0025f;

    private readonly List<AbilityCardAffixSlotView> _originalSlotViews = new();
    private readonly List<AbilityCardAffixSlotView> _changedSlotViews = new();
    private readonly List<AbilityCardAffixRecord> _catalogAffixes = new();
    private readonly List<AbilityCardAffixRecord> _currentAffixes = new();
    private readonly List<AbilityCardAffixRecord> _previewAffixes = new();

    private AbilityCardDefinitionSO _card;
    private AbilityCardAffixRecord _incomingAffixRecord;
    private AbilityCardAffixPanelMode _mode = AbilityCardAffixPanelMode.Browse;
    private AbilityCardAffixBrowseMode _browseMode = AbilityCardAffixBrowseMode.Collection;
    private int _hoveredReplaceIndex = -1;
    private int _selectedReplaceIndex = -1;
    private bool _mouseWheelEnabledByPanel;
    private int _lastAppliedWheelFrame = -1;
    private InputAction _boundMouseWheelAction;
    private CanvasGroup _changedBoardCanvasGroup;
    private Coroutine _changedBoardFadeRoutine;
    private bool _originalLayoutCaptured;
    private bool _incomingLayoutCaptured;
    private bool _changedLayoutCaptured;
    private Vector2 _originalSlotBaseAnchoredPosition;
    private Vector2 _changedSlotBaseAnchoredPosition;
    private float _originalSlotHeight;
    private float _changedSlotHeight;

    public bool IsVisible => panelRoot != null && panelRoot.activeSelf;
    public event Action<AbilityCardDefinitionSO, CombatEntrySO> AddConfirmed;
    public event Action<AbilityCardDefinitionSO, CombatEntrySO, CombatEntrySO, int> ReplaceConfirmed;
    public event Action Closed;

    private void Awake()
    {
        EnsureChangedBoardCanvasGroup();
        WireConfirmButton();
        if (hideOnStart)
        {
            SetPanelVisible(false);
            SetChangedBoardVisible(false, immediate: true);
            RefreshConfirmButton();
        }
    }

    private void Start()
    {
        ResolveCollectionManager();
        ResolveRuntimeAffixManager();
        ResolvePlayerInput();
    }

    private void OnEnable()
    {
        ResolveCollectionManager();
        ResolveRuntimeAffixManager();
        ResolvePlayerInput();
        BindMouseWheelAction();
        WireConfirmButton();
    }

    private void OnDisable()
    {
        UnbindMouseWheelAction();
        StopChangedBoardFade();
    }

    private void Update()
    {
        if (!IsVisible || Mouse.current == null)
            return;

        if (_lastAppliedWheelFrame == Time.frameCount)
            return;

        Vector2 directScroll = Mouse.current.scroll.ReadValue();
        float delta = Mathf.Abs(directScroll.y) > Mathf.Abs(directScroll.x) ? directScroll.y : directScroll.x;
        if (Mathf.Approximately(delta, 0f))
            return;

        ScrollRect target = ResolveScrollTarget();
        if (target == null)
            return;

        ApplyWheelDelta(target, delta);
    }

    public void SetCollectionManager(AbilityCardCollectionManager value)
    {
        collectionManager = value;
        if (IsVisible)
            RefreshAll();
    }

    public void SetRuntimeAffixManager(AbilityCardRuntimeAffixManager value)
    {
        runtimeAffixManager = value;
        if (IsVisible)
            RefreshAll();
    }

    public void OpenBrowse(AbilityCardDefinitionSO card)
    {
        OpenBrowseCollection(card);
    }

    public void OpenBrowseCollection(AbilityCardDefinitionSO card)
    {
        OpenInternal(card, null, null, AbilityCardAffixPanelMode.Browse, AbilityCardAffixBrowseMode.Collection);
    }

    public void OpenBrowseEquipped(AbilityCardDefinitionSO card, IReadOnlyCollection<string> equippedAffixIds = null)
    {
        OpenInternal(card, null, equippedAffixIds, AbilityCardAffixPanelMode.Browse, AbilityCardAffixBrowseMode.Equipped);
    }

    public void OpenForIncomingAffix(
        AbilityCardDefinitionSO card,
        CombatEntrySO incomingAffix,
        IReadOnlyCollection<string> equippedAffixIds = null)
    {
        ResolveCollectionManager();
        AbilityCardAffixRecord incomingRecord = incomingAffix != null
            ? AbilityCardEntryCollector.CreateContextualRecord(card, collectionManager, incomingAffix, equippedAffixIds, discovered: true, equipped: false)
            : null;

        AbilityCardAffixPanelMode mode = ResolveIncomingMode(card, incomingRecord, equippedAffixIds);
        OpenInternal(card, incomingRecord, equippedAffixIds, mode, AbilityCardAffixBrowseMode.Equipped);
    }

    public void Close()
    {
        _incomingAffixRecord = null;
        _previewAffixes.Clear();
        _hoveredReplaceIndex = -1;
        _selectedReplaceIndex = -1;
        StopChangedBoardFade();
        SetChangedBoardVisible(false, immediate: true);
        SetPanelVisible(false);
        RefreshConfirmButton();
        Closed?.Invoke();
    }

    private void OpenInternal(
        AbilityCardDefinitionSO card,
        AbilityCardAffixRecord incomingRecord,
        IReadOnlyCollection<string> equippedAffixIds,
        AbilityCardAffixPanelMode requestedMode,
        AbilityCardAffixBrowseMode browseMode)
    {
        ResolveCollectionManager();
        ResolveRuntimeAffixManager();
        ResolvePlayerInput();

        _card = card;
        _incomingAffixRecord = incomingRecord;
        _browseMode = browseMode;
        _hoveredReplaceIndex = -1;
        _selectedReplaceIndex = -1;

        AbilityCardEntryCollector.CollectRecords(card, collectionManager, _catalogAffixes, equippedAffixIds);
        RebuildCurrentAffixes();

        if (_incomingAffixRecord != null && !ContainsAffix(_catalogAffixes, _incomingAffixRecord.AffixId))
            _catalogAffixes.Add(_incomingAffixRecord.Clone());

        _mode = NormalizeMode(requestedMode);

        SetPanelVisible(true);
        RefreshAll();
        RefreshPendingPreviewState();
    }

    private void RefreshAll()
    {
        RefreshCard();
        RefreshAffixCounts();
        RefreshOriginalBoard();
        RefreshChangedBoard();
        RefreshConfirmButton();
    }

    private void RefreshAffixCounts()
    {
        if (IsCollectionBrowseMode())
        {
            if (originalEquippedAffixCountText != null)
                originalEquippedAffixCountText.text = BuildCollectionAffixCountText(_catalogAffixes);

            if (changedEquippedAffixCountText != null)
                changedEquippedAffixCountText.text = string.Empty;

            return;
        }

        int equippedCount = CountEquippedAffixes(_currentAffixes, includeBase: true);
        int maxCount = ResolveMaxAffixSlotCount(_card);
        string equippedText = BuildEquippedAffixCountText(equippedCount, maxCount);
        if (originalEquippedAffixCountText != null)
            originalEquippedAffixCountText.text = equippedText;

        if (changedEquippedAffixCountText != null)
        {
            changedEquippedAffixCountText.text = _previewAffixes.Count > 0
                ? BuildEquippedAffixCountText(CountEquippedAffixes(_previewAffixes, includeBase: true), maxCount)
                : string.Empty;
        }
    }

    private bool IsCollectionBrowseMode()
    {
        return _mode == AbilityCardAffixPanelMode.Browse &&
               _browseMode == AbilityCardAffixBrowseMode.Collection;
    }

    private static string BuildCollectionAffixCountText(IReadOnlyList<AbilityCardAffixRecord> records)
    {
        int discoveredCount = CountDiscoveredAffixes(records);
        int totalCount = records != null ? records.Count : 0;
        return discoveredCount + "/" + totalCount;
    }

    private static string BuildEquippedAffixCountText(int equippedCount, int maxCount)
    {
        return equippedCount + "/" + maxCount;
    }

    private static int CountDiscoveredAffixes(IReadOnlyList<AbilityCardAffixRecord> records)
    {
        if (records == null)
            return 0;

        int count = 0;
        for (int i = 0; i < records.Count; i++)
        {
            AbilityCardAffixRecord record = records[i];
            if (record == null)
                continue;

            if (record.isDiscovered || record.isEquipped)
                count++;
        }

        return count;
    }

    private void RefreshCard()
    {
        if (cardView == null)
            return;

        AbilityCardCollectionState state = _card != null && collectionManager != null
            ? collectionManager.GetCardState(_card)
            : AbilityCardCollectionState.Locked;

        cardView.SetCard(
            _card,
            state,
            interactable: _card != null,
            revealMode: AbilityCardRevealMode.None,
            initializationMode: AbilityCardViewInitializationMode.FrontOnly);
    }

    private void RefreshOriginalBoard()
    {
        RectTransform root = originalAffixSlotsRoot;
        if (root == null || affixSlotPrefabObject == null)
            return;

        IReadOnlyList<AbilityCardAffixRecord> source = ResolveOriginalBoardSource();
        EnsureSlotCount(_originalSlotViews, source.Count, root, OnOriginalSlotClicked, OnOriginalSlotHovered, OnOriginalSlotHoverExited, null);
        RefreshSlotLayout(_originalSlotViews, source.Count, root, ref _originalLayoutCaptured, ref _originalSlotBaseAnchoredPosition, ref _originalSlotHeight);

        for (int i = 0; i < _originalSlotViews.Count; i++)
        {
            AbilityCardAffixSlotView slotView = _originalSlotViews[i];
            bool active = i < source.Count;
            slotView.gameObject.SetActive(active);
            if (!active)
            {
                slotView.Clear();
                continue;
            }

            AbilityCardAffixRecord record = source[i];
            bool reveal = ShouldRevealOriginalAffix(record);
            bool interactable = CanReplaceAffix(record);
            string text = CombatEntryTextResolver.ResolveAffixDescription(record, textConfig, reveal);

            slotView.SetSlot(i, record, text, interactable);
        }
    }

    private void RefreshChangedBoard()
    {
        RectTransform root = changedAffixSlotsRoot;
        if (root == null || affixSlotPrefabObject == null)
            return;

        EnsureSlotCount(_changedSlotViews, _previewAffixes.Count, root, null, null, null, null);
        RefreshSlotLayout(_changedSlotViews, _previewAffixes.Count, root, ref _changedLayoutCaptured, ref _changedSlotBaseAnchoredPosition, ref _changedSlotHeight);

        for (int i = 0; i < _changedSlotViews.Count; i++)
        {
            AbilityCardAffixSlotView slotView = _changedSlotViews[i];
            bool active = i < _previewAffixes.Count;
            slotView.gameObject.SetActive(active);
            if (!active)
            {
                slotView.Clear();
                continue;
            }

            AbilityCardAffixRecord record = _previewAffixes[i];
            string text = CombatEntryTextResolver.ResolveAffixDescription(record, textConfig, revealUnknown: true);
            slotView.SetSlot(i, record, text, interactable: false);
        }
    }

    private void EnsureSlotCount(
        List<AbilityCardAffixSlotView> pool,
        int count,
        RectTransform root,
        Action<AbilityCardAffixSlotView> onClicked,
        Action<AbilityCardAffixSlotView> onHovered,
        Action<AbilityCardAffixSlotView> onHoverExited,
        Action<AbilityCardAffixSlotView> onDoubleClicked)
    {
        if (!CanInstantiateIntoRoot(root, nameof(AbilityCardAffixPanelController)))
            return;

        while (pool.Count < count)
        {
            GameObject slotObject = Instantiate(affixSlotPrefabObject, root, false);
            AbilityCardAffixSlotView slotView = slotObject.GetComponent<AbilityCardAffixSlotView>();
            if (slotView == null)
                slotView = slotObject.GetComponentInChildren<AbilityCardAffixSlotView>(true);
            if (slotView == null)
                slotView = slotObject.AddComponent<AbilityCardAffixSlotView>();

            if (onClicked != null)
                slotView.Clicked += onClicked;
            if (onHovered != null)
                slotView.Hovered += onHovered;
            if (onHoverExited != null)
                slotView.HoverExited += onHoverExited;
            if (onDoubleClicked != null)
                slotView.DoubleClicked += onDoubleClicked;

            pool.Add(slotView);
        }
    }

    private static bool CanInstantiateIntoRoot(RectTransform root, string ownerName)
    {
        if (root == null)
            return false;

        if (root.gameObject.scene.IsValid())
            return true;

        Debug.LogWarning(
            $"[AbilityCards] {ownerName} slot root '{root.name}' is not a scene instance. " +
            "Please assign the runtime panel child from Hierarchy, not a prefab asset child from Project.");
        return false;
    }

    private void OnOriginalSlotHovered(AbilityCardAffixSlotView slotView)
    {
        if (_mode != AbilityCardAffixPanelMode.Replace ||
            slotView == null ||
            slotView.Index < 0 ||
            slotView.Index >= _currentAffixes.Count ||
            !CanReplaceAffix(slotView.Affix) ||
            _selectedReplaceIndex >= 0)
        {
            return;
        }

        _hoveredReplaceIndex = slotView.Index;
        BuildPreviewForReplace(_hoveredReplaceIndex);
        RefreshChangedBoard();
        SetChangedBoardVisible(_previewAffixes.Count > 0, immediate: false);
        RefreshConfirmButton();
    }

    private void OnOriginalSlotHoverExited(AbilityCardAffixSlotView slotView)
    {
        if (_mode != AbilityCardAffixPanelMode.Replace ||
            slotView == null ||
            _selectedReplaceIndex >= 0 ||
            slotView.Index != _hoveredReplaceIndex)
        {
            return;
        }

        _hoveredReplaceIndex = -1;
        _previewAffixes.Clear();
        RefreshChangedBoard();
        SetChangedBoardVisible(false, immediate: false);
        RefreshConfirmButton();
    }

    private void OnOriginalSlotClicked(AbilityCardAffixSlotView slotView)
    {
        if (_mode != AbilityCardAffixPanelMode.Replace ||
            slotView == null ||
            slotView.Index < 0 ||
            slotView.Index >= _currentAffixes.Count ||
            !CanReplaceAffix(slotView.Affix))
        {
            return;
        }

        _hoveredReplaceIndex = -1;
        _selectedReplaceIndex = slotView.Index;
        BuildPreviewForReplace(_selectedReplaceIndex);
        RefreshChangedBoard();
        SetChangedBoardVisible(_previewAffixes.Count > 0, immediate: false);
        RefreshConfirmButton();
    }

    private IReadOnlyList<AbilityCardAffixRecord> ResolveOriginalBoardSource()
    {
        if (_mode != AbilityCardAffixPanelMode.Browse)
            return _currentAffixes;

        return _browseMode == AbilityCardAffixBrowseMode.Equipped ? _currentAffixes : _catalogAffixes;
    }

    private void RebuildCurrentAffixes()
    {
        _currentAffixes.Clear();
        for (int i = 0; i < _catalogAffixes.Count; i++)
        {
            AbilityCardAffixRecord record = _catalogAffixes[i];
            if (record != null && record.isEquipped)
                _currentAffixes.Add(record.Clone());
        }
    }

    private bool ShouldRevealOriginalAffix(AbilityCardAffixRecord record)
    {
        if (record == null)
            return false;

        if (_mode != AbilityCardAffixPanelMode.Browse)
            return true;

        return _browseMode == AbilityCardAffixBrowseMode.Equipped ||
               record.isDiscovered ||
               record.isEquipped;
    }

    private void BuildPreviewForReplace(int replaceIndex)
    {
        _previewAffixes.Clear();
        AbilityCardAffixPreviewBuilder.BuildPreview(_currentAffixes, _incomingAffixRecord, replaceIndex, _previewAffixes);
    }

    private AbilityCardAffixPanelMode NormalizeMode(AbilityCardAffixPanelMode requestedMode)
    {
        if (_incomingAffixRecord == null)
            return AbilityCardAffixPanelMode.Browse;

        if (ResolveDuplicateEquippedAffixIndex() >= 0)
            return AbilityCardAffixPanelMode.Replace;

        int slotCount = ResolveMaxAffixSlotCount(_card);
        if (CountEquippedAffixes(_currentAffixes, includeBase: true) < slotCount)
            return AbilityCardAffixPanelMode.Add;
        if (CountReplaceableEquippedAffixes(_currentAffixes) > 0)
            return AbilityCardAffixPanelMode.Replace;
        return AbilityCardAffixPanelMode.Browse;
    }

    private AbilityCardAffixPanelMode ResolveIncomingMode(
        AbilityCardDefinitionSO card,
        AbilityCardAffixRecord incomingRecord,
        IReadOnlyCollection<string> equippedAffixIds)
    {
        ResolveCollectionManager();
        AbilityCardEntryCollector.CollectRecords(card, collectionManager, _previewAffixes, equippedAffixIds);
        int equippedCount = CountEquippedAffixes(_previewAffixes, includeBase: true);
        int replaceableCount = CountReplaceableEquippedAffixes(_previewAffixes);
        int duplicateIndex = ResolveDuplicateEquippedAffixIndex(_previewAffixes, incomingRecord);

        _previewAffixes.Clear();
        if (duplicateIndex >= 0)
            return AbilityCardAffixPanelMode.Replace;

        int slotCount = ResolveMaxAffixSlotCount(card);
        if (equippedCount < slotCount)
            return AbilityCardAffixPanelMode.Add;

        return replaceableCount > 0
            ? AbilityCardAffixPanelMode.Replace
            : AbilityCardAffixPanelMode.Browse;
    }

    private void RefreshPendingPreviewState()
    {
        _previewAffixes.Clear();
        _hoveredReplaceIndex = -1;

        if (_incomingAffixRecord == null)
        {
            _selectedReplaceIndex = -1;
            RefreshChangedBoard();
            SetChangedBoardVisible(false, immediate: true);
            RefreshConfirmButton();
            return;
        }

        int duplicateIndex = ResolveDuplicateEquippedAffixIndex();
        if (duplicateIndex >= 0)
        {
            _selectedReplaceIndex = duplicateIndex;
            BuildPreviewForReplace(_selectedReplaceIndex);
            RefreshChangedBoard();
            SetChangedBoardVisible(_previewAffixes.Count > 0, immediate: false);
            RefreshConfirmButton();
            return;
        }

        if (_mode == AbilityCardAffixPanelMode.Add)
        {
            _selectedReplaceIndex = -1;
            BuildPreviewForAdd();
            RefreshChangedBoard();
            SetChangedBoardVisible(_previewAffixes.Count > 0, immediate: false);
            RefreshConfirmButton();
            return;
        }

        _selectedReplaceIndex = -1;
        RefreshChangedBoard();
        SetChangedBoardVisible(false, immediate: true);
        RefreshConfirmButton();
    }

    private void BuildPreviewForAdd()
    {
        _previewAffixes.Clear();
        AbilityCardAffixPreviewBuilder.BuildPreview(_currentAffixes, _incomingAffixRecord, -1, _previewAffixes);
    }

    private int ResolveDuplicateEquippedAffixIndex()
    {
        return ResolveDuplicateEquippedAffixIndex(_currentAffixes, _incomingAffixRecord);
    }

    private static int ResolveDuplicateEquippedAffixIndex(
        IReadOnlyList<AbilityCardAffixRecord> records,
        AbilityCardAffixRecord incomingRecord)
    {
        if (incomingRecord == null || records == null)
            return -1;

        string incomingAffixId = incomingRecord.AffixId;
        if (string.IsNullOrEmpty(incomingAffixId))
            return -1;

        for (int i = 0; i < records.Count; i++)
        {
            AbilityCardAffixRecord record = records[i];
            if (record == null || !record.isEquipped || record.isBase)
                continue;

            if (string.Equals(record.AffixId, incomingAffixId, StringComparison.Ordinal))
                return i;
        }

        return -1;
    }

    private bool HasPendingConfirmation()
    {
        if (_incomingAffixRecord == null)
            return false;

        if (HasPendingReplaceConfirmation())
            return true;

        return _mode switch
        {
            AbilityCardAffixPanelMode.Add => HasPendingAddConfirmation(),
            AbilityCardAffixPanelMode.Replace => false,
            _ => false
        };
    }

    private bool HasPendingAddConfirmation()
    {
        return _selectedReplaceIndex < 0 && _previewAffixes.Count > 0;
    }

    private bool HasPendingReplaceConfirmation()
    {
        return _selectedReplaceIndex >= 0 &&
               _selectedReplaceIndex < _currentAffixes.Count &&
               _previewAffixes.Count > 0;
    }

    private void WireConfirmButton()
    {
        if (confirmButton == null)
            return;

        confirmButton.onClick.RemoveListener(OnConfirmButtonClicked);
        confirmButton.onClick.AddListener(OnConfirmButtonClicked);
    }

    private void RefreshConfirmButton()
    {
        if (confirmButton == null)
            return;

        bool visible = HasPendingConfirmation();
        if (autoHideConfirmButtonWhenUnavailable)
            confirmButton.gameObject.SetActive(visible);
        else if (!confirmButton.gameObject.activeSelf)
            confirmButton.gameObject.SetActive(true);

        confirmButton.interactable = visible;
    }

    private void OnConfirmButtonClicked()
    {
        if (!HasPendingConfirmation() || _incomingAffixRecord == null)
            return;

        if (HasPendingReplaceConfirmation())
        {
            AbilityCardAffixRecord replacedAffix = _currentAffixes[_selectedReplaceIndex];
            ReplaceConfirmed?.Invoke(_card, replacedAffix.Entry, _incomingAffixRecord.Entry, _selectedReplaceIndex);
            return;
        }

        if (_mode == AbilityCardAffixPanelMode.Add && HasPendingAddConfirmation())
        {
            AddConfirmed?.Invoke(_card, _incomingAffixRecord.Entry);
            return;
        }
    }

    private void ResolveCollectionManager()
    {
        if (collectionManager != null || !autoResolveCollectionManager)
            return;

        collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);
    }

    private void ResolveRuntimeAffixManager()
    {
        if (runtimeAffixManager != null || !autoResolveRuntimeAffixManager)
            return;

        runtimeAffixManager = GetComponentInParent<AbilityCardRuntimeAffixManager>();
        if (runtimeAffixManager == null)
            runtimeAffixManager = FindObjectOfType<AbilityCardRuntimeAffixManager>(true);
    }

    private void ResolvePlayerInput()
    {
        if (playerInput != null || !autoResolvePlayerInput)
            return;

        playerInput = FindObjectOfType<PlayerInput>(true);
    }

    private void BindMouseWheelAction()
    {
        UnbindMouseWheelAction();

        InputAction action = ResolveMouseWheelAction();
        _mouseWheelEnabledByPanel = false;
        if (action == null)
            return;

        action.performed -= OnMouseWheelPerformed;
        action.performed += OnMouseWheelPerformed;
        _boundMouseWheelAction = action;
        if (!action.enabled)
        {
            action.Enable();
            _mouseWheelEnabledByPanel = true;
        }
    }

    private void UnbindMouseWheelAction()
    {
        InputAction action = _boundMouseWheelAction;
        if (action == null)
            return;

        action.performed -= OnMouseWheelPerformed;
        if (_mouseWheelEnabledByPanel && action.enabled)
            action.Disable();

        _mouseWheelEnabledByPanel = false;
        _boundMouseWheelAction = null;
    }

    private void OnMouseWheelPerformed(InputAction.CallbackContext context)
    {
        if (!IsVisible)
            return;

        ScrollRect target = ResolveScrollTarget();
        if (target == null)
            return;

        Vector2 scrollValue = context.ReadValue<Vector2>();
        float delta = Mathf.Abs(scrollValue.y) > Mathf.Abs(scrollValue.x) ? scrollValue.y : scrollValue.x;
        if (Mathf.Approximately(delta, 0f))
            return;

        ApplyWheelDelta(target, delta);
    }

    private ScrollRect ResolveScrollTarget()
    {
        Vector2 mousePosition = Mouse.current != null ? Mouse.current.position.ReadValue() : Vector2.zero;

        if (IsScrollRectUnderPointer(changedScrollRect, mousePosition))
            return changedScrollRect;
        if (IsScrollRectUnderPointer(originalScrollRect, mousePosition))
            return originalScrollRect;

        if (changedBoardRoot != null && changedBoardRoot.activeInHierarchy && changedScrollRect != null)
            return changedScrollRect;
        return originalScrollRect;
    }

    private void ApplyWheelDelta(ScrollRect target, float delta)
    {
        if (target == null)
            return;

        float next = target.verticalNormalizedPosition + delta * wheelVerticalScrollScale;
        target.verticalNormalizedPosition = Mathf.Clamp01(next);
        _lastAppliedWheelFrame = Time.frameCount;
    }

    private InputAction ResolveMouseWheelAction()
    {
        if (mouseWheelAction != null && mouseWheelAction.action != null)
            return mouseWheelAction.action;

        if (playerInput == null || playerInput.actions == null)
            return null;

        InputActionMap currentMap = playerInput.currentActionMap;
        if (currentMap != null)
        {
            InputAction currentMapAction = currentMap.FindAction(mouseWheelActionName, throwIfNotFound: false);
            if (currentMapAction != null)
                return currentMapAction;
        }

        InputAction namedAction = playerInput.actions.FindAction(mouseWheelActionName, throwIfNotFound: false);
        if (namedAction != null)
            return namedAction;

        return playerInput.actions.FindAction("UI/" + mouseWheelActionName, throwIfNotFound: false);
    }

    private bool CanReplaceAffix(AbilityCardAffixRecord record)
    {
        return _mode == AbilityCardAffixPanelMode.Replace &&
               record != null &&
               !record.isBase;
    }

    private int ResolveMaxAffixSlotCount(AbilityCardDefinitionSO card)
    {
        if (runtimeAffixManager != null)
            return runtimeAffixManager.GetMaxAffixSlotCount(card);

        return card != null ? Mathf.Max(0, card.affixSlotCount) : 0;
    }

    private static int CountEquippedAffixes(IReadOnlyList<AbilityCardAffixRecord> records, bool includeBase)
    {
        if (records == null)
            return 0;

        int count = 0;
        for (int i = 0; i < records.Count; i++)
        {
            AbilityCardAffixRecord record = records[i];
            if (record == null || !record.isEquipped)
                continue;
            if (!includeBase && record.isBase)
                continue;

            count++;
        }

        return count;
    }

    private static int CountReplaceableEquippedAffixes(IReadOnlyList<AbilityCardAffixRecord> records)
    {
        if (records == null)
            return 0;

        int count = 0;
        for (int i = 0; i < records.Count; i++)
        {
            AbilityCardAffixRecord record = records[i];
            if (record != null && record.isEquipped && !record.isBase)
                count++;
        }

        return count;
    }

    private void RefreshSlotLayout(
        List<AbilityCardAffixSlotView> pool,
        int visibleCount,
        RectTransform root,
        ref bool captured,
        ref Vector2 baseAnchoredPosition,
        ref float slotHeight)
    {
        if (!autoArrangeSlotsWithoutLayoutGroup || root == null || pool == null || pool.Count == 0)
            return;

        if (root.GetComponent<UnityEngine.UI.LayoutGroup>() != null)
            return;

        AbilityCardAffixSlotView firstSlot = pool[0];
        RectTransform firstRect = firstSlot != null ? firstSlot.RectTransform : null;
        if (firstRect == null)
            return;

        if (!captured)
        {
            captured = true;
            baseAnchoredPosition = firstRect.anchoredPosition;
            slotHeight = ResolveSlotHeight(firstRect);
        }

        float step = Mathf.Max(0f, slotHeight) + slotVerticalSpacing;
        for (int i = 0; i < pool.Count; i++)
        {
            RectTransform slotRect = pool[i] != null ? pool[i].RectTransform : null;
            if (slotRect == null)
                continue;

            slotRect.anchoredPosition = baseAnchoredPosition + new Vector2(0f, -step * i);
        }

        float totalHeight = visibleCount > 0 ? slotHeight + Mathf.Max(0, visibleCount - 1) * step : 0f;
        Vector2 rootSize = root.sizeDelta;
        root.sizeDelta = new Vector2(rootSize.x, Mathf.Max(0f, totalHeight));
    }

    private static float ResolveSlotHeight(RectTransform slotRect)
    {
        if (slotRect == null)
            return 0f;

        float rectHeight = slotRect.rect.height;
        if (rectHeight > 0f)
            return rectHeight;

        float sizeDeltaHeight = slotRect.sizeDelta.y;
        if (sizeDeltaHeight > 0f)
            return sizeDeltaHeight;

        return LayoutUtility.GetPreferredHeight(slotRect);
    }

    private void EnsureChangedBoardCanvasGroup()
    {
        if (changedBoardRoot == null || _changedBoardCanvasGroup != null)
            return;

        _changedBoardCanvasGroup = changedBoardRoot.GetComponent<CanvasGroup>();
        if (_changedBoardCanvasGroup == null)
            _changedBoardCanvasGroup = changedBoardRoot.AddComponent<CanvasGroup>();
    }

    private void SetChangedBoardVisible(bool visible, bool immediate)
    {
        EnsureChangedBoardCanvasGroup();
        if (changedBoardRoot == null || _changedBoardCanvasGroup == null)
            return;

        StopChangedBoardFade();

        if (immediate || changedBoardFadeDuration <= 0f)
        {
            ApplyChangedBoardVisibility(visible, visible ? 1f : 0f);
            return;
        }

        _changedBoardFadeRoutine = StartCoroutine(FadeChangedBoard(visible));
    }

    private IEnumerator FadeChangedBoard(bool visible)
    {
        float start = _changedBoardCanvasGroup.alpha;
        float end = visible ? 1f : 0f;

        if (visible && !changedBoardRoot.activeSelf)
            changedBoardRoot.SetActive(true);

        float elapsed = 0f;
        while (elapsed < changedBoardFadeDuration)
        {
            elapsed += Time.unscaledDeltaTime;
            float t = Mathf.Clamp01(elapsed / changedBoardFadeDuration);
            ApplyChangedBoardAlpha(Mathf.Lerp(start, end, t), visible);
            yield return null;
        }

        ApplyChangedBoardVisibility(visible, end);
        _changedBoardFadeRoutine = null;
    }

    private void StopChangedBoardFade()
    {
        if (_changedBoardFadeRoutine == null)
            return;

        StopCoroutine(_changedBoardFadeRoutine);
        _changedBoardFadeRoutine = null;
    }

    private void ApplyChangedBoardVisibility(bool visible, float alpha)
    {
        if (changedBoardRoot == null || _changedBoardCanvasGroup == null)
            return;

        changedBoardRoot.SetActive(visible || alpha > 0f);
        ApplyChangedBoardAlpha(alpha, visible);
        if (!visible && alpha <= 0f)
            changedBoardRoot.SetActive(false);
    }

    private void ApplyChangedBoardAlpha(float alpha, bool visible)
    {
        if (_changedBoardCanvasGroup == null)
            return;

        _changedBoardCanvasGroup.alpha = alpha;
        _changedBoardCanvasGroup.interactable = visible && alpha > 0.999f;
        _changedBoardCanvasGroup.blocksRaycasts = visible && alpha > 0.001f;
    }

    private void SetPanelVisible(bool visible)
    {
        if (panelRoot != null)
        {
            panelRoot.SetActive(visible);
            return;
        }

        if (Application.isPlaying)
            Debug.LogWarning("[AbilityCards] AbilityCardAffixPanelController.panelRoot is not assigned.", this);
    }

    private static bool ContainsAffix(List<AbilityCardAffixRecord> records, string affixId)
    {
        if (records == null || string.IsNullOrEmpty(affixId))
            return false;

        for (int i = 0; i < records.Count; i++)
        {
            AbilityCardAffixRecord record = records[i];
            if (record != null && string.Equals(record.AffixId, affixId, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private static bool IsScrollRectUnderPointer(ScrollRect scrollRect, Vector2 screenPosition)
    {
        if (scrollRect == null || !scrollRect.gameObject.activeInHierarchy)
            return false;

        RectTransform rect = scrollRect.viewport != null ? scrollRect.viewport : scrollRect.transform as RectTransform;
        return rect != null && RectTransformUtility.RectangleContainsScreenPoint(rect, screenPosition, null);
    }
}
