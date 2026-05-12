
using System;
using System.Collections;
using System.Collections.Generic;
using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public sealed class InGameSkillTreePageController : MonoBehaviour
{
    private enum NodeVisualState
    {
        OffDark = 0,
        OnDark = 1,
        OnHigh = 2
    }

    [Serializable]
    private sealed class NodeUiBinding
    {
        public CombatSkillTreeNodeSO node;
        public GameObject nodeRoot;
        public Selectable hoverTarget;

        [NonSerialized] public Button unlockButton;
        [NonSerialized] public Button equipButton;
        [NonSerialized] public GameObject offDarkVisual;
        [NonSerialized] public GameObject onDarkVisual;
        [NonSerialized] public GameObject onHighVisual;
    }

    [Serializable]
    private sealed class LineUiBinding
    {
        public CombatSkillTreeNodeSO sourceNode;
        public CombatSkillTreeNodeSO targetNode;
        public GameObject lineVisualRoot;
        [Min(0)] public int visualCount;

        [NonSerialized] public GameObject[] resolvedOnVisuals;
    }

    [Serializable]
    private sealed class EquipSlotUiBinding
    {
        public Button button;
        public TMP_Text nameLabel;
        public Image slotBackgroundImage;
        public Image slotIconImage;

        [NonSerialized] public bool iconLayoutCaptured;
        [NonSerialized] public Vector2 defaultIconAnchoredPosition;
        [NonSerialized] public Vector3 defaultIconLocalScale;
    }

    private sealed class PointerHoverRelay : MonoBehaviour, IPointerEnterHandler, IPointerExitHandler
    {
        public event Action PointerEntered;
        public event Action PointerExited;

        public void OnPointerEnter(PointerEventData eventData)
        {
            PointerEntered?.Invoke();
        }

        public void OnPointerExit(PointerEventData eventData)
        {
            PointerExited?.Invoke();
        }
    }

    [Header("Managers")]
    [SerializeField] private CombatSkillTreeManager tree;
    [SerializeField] private PlayerSkillManager skills;
    [SerializeField] private bool autoResolveManagers = true;

    [Header("Ability Cards")]
    [SerializeField] private AbilityCardUiController abilityCardUiController;
    [SerializeField] private bool autoResolveAbilityCardUiController = true;

    [Header("Page Visibility")]
    [SerializeField] private TabbedPageController pageController;
    [SerializeField] private string owningPageId = "Skills";

    [Header("Tree UI Bindings")]
    [SerializeField] private NodeUiBinding[] nodeBindings;
    [SerializeField] private LineUiBinding[] lineBindings;

    [Header("Node Auto Bind IDs")]
    [SerializeField] private string unlockButtonObjId = "UnlockButton";
    [SerializeField] private string equipButtonObjId = "EquipButton";
    [SerializeField] private string offDarkVisualObjId = "OffDarkVisual";
    [SerializeField] private string onDarkVisualObjId = "OnDarkVisual";
    [SerializeField] private string onHighVisualObjId = "OnHighVisual";

    [Header("Right Panel")]
    [SerializeField] private GameObject hoverActionsRoot;
    [SerializeField] private GameObject equipPanelRoot;
    [SerializeField] private EquipSlotUiBinding skillSlot1;
    [SerializeField] private EquipSlotUiBinding skillSlot2;
    [SerializeField] private EquipSlotUiBinding comboSlot;
    [SerializeField] private Button equipButton;
    [SerializeField] private Button detailButton;
    [SerializeField] private Button resetButton;

    [Header("Detail Panel")]
    [SerializeField] private GameObject detailPanelRoot;
    [SerializeField] private TMP_Text detailNameText;
    [SerializeField] private TMP_Text detailDescText;
    [SerializeField] private TMP_Text detailPrereqText;

    [Header("Right Panel Placement")]
    [SerializeField] private RectTransform rightPanelRoot;
    [SerializeField] private Vector2 actionPanelOffsetFromNode = new(24f, 12f);
    [SerializeField] private Vector2 equipPanelOffsetFromActionPanel = new(220f, 0f);
    [SerializeField] private Vector2 detailPanelOffsetFromActionPanel = new(220f, 0f);
    [SerializeField, Min(0f)] private float panelEdgePadding = 8f;
    [SerializeField] private bool autoFlipHorizontalOnOverflow = true;
    [SerializeField] private bool autoFlipVerticalOnOverflow = true;
    [SerializeField, Min(0f)] private float hoverExitHideDelay = 0.08f;

    [Header("Detail Panel Placement")]
    [SerializeField] private RectTransform detailPanelRect;
    [SerializeField] private bool usePivotBasedDetailPanelPositioning = true;

    [Header("Line Fill Animation")]
    [SerializeField] private bool animateLineFillOnUnlock = true;
    [SerializeField, Min(0f)] private float lineFillDuration = 0.12f;
    [SerializeField, Min(0f)] private float lineFillStagger = 0.02f;

    [Header("Equip Slot Interaction")]
    [SerializeField, Min(0.1f)] private float slotDoubleClickThreshold = 0.28f;

    private CombatSkillTreeManager _boundTree;
    private PlayerSkillManager _boundSkills;
    private bool _uiWired;
    private bool _suppressUi;

    private NodeUiBinding _hoverNode;
    private NodeUiBinding _pendingEquipNode;
    private NodeUiBinding _detailNode;
    private CombatSkillSO _pendingSkill;
    private CombatComboSO _pendingCombo;
    private CombatBranchOptionSO _pendingBranchOption;
    private bool _showEquipSlots;
    private bool _showDetailPanel;
    private bool _pointerInsideRightPanel;
    private float _hoverHideBlockedUntil;
    private readonly Vector3[] _tempCornersA = new Vector3[4];
    private readonly Vector3[] _tempCornersB = new Vector3[4];
    private readonly float[] _lastSkillSlotClickTimes = { float.NegativeInfinity, float.NegativeInfinity };
    private float _lastComboSlotClickTime = float.NegativeInfinity;
    private readonly Dictionary<LineUiBinding, bool> _lineStateCache = new();
    private readonly Dictionary<LineUiBinding, Coroutine> _lineFillCoroutines = new();
    private readonly List<AbilityCardDefinitionSO> _linkedNodeCards = new();
    private readonly HashSet<string> _preUnlockCardIds = new(StringComparer.Ordinal);
    private bool _loggedMissingManagers;
    private TabbedPageController _subscribedPageController;

    private void Awake()
    {
        WireUiIfNeeded();
    }

    private void OnEnable()
    {
        PlayerController.Spawned += OnPlayerSpawned;
        AppManager.SceneLoaded += OnSceneLoaded;
        GameLocalizationService.Instance.LanguageChanged += OnLanguageChanged;
        ResolvePageController();
        BindPageController();
        EnsureManagersBound();
        ResolveAbilityCardUiController();
        WireUiIfNeeded();
        RefreshAll();
    }

    private void Update()
    {
        if (!EnsurePageVisibleState())
            return;

        UpdateHoverVisibility();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        AppManager.SceneLoaded -= OnSceneLoaded;
        UnbindPageController();
        StopAllLineAnimations();
        HideOverlayPanelsImmediate();

        UnbindManagers();
        ResetTransientPageState();
        _lastSkillSlotClickTimes[0] = float.NegativeInfinity;
        _lastSkillSlotClickTimes[1] = float.NegativeInfinity;
        _lastComboSlotClickTime = float.NegativeInfinity;
        _loggedMissingManagers = false;
        _preUnlockCardIds.Clear();
        if (GameLocalizationService.HasInstance)
            GameLocalizationService.Instance.LanguageChanged -= OnLanguageChanged;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!autoResolveManagers)
            return;

        tree = null;
        skills = null;
        EnsureManagersBound();

        if (autoResolveAbilityCardUiController)
            abilityCardUiController = null;

        ResolveAbilityCardUiController();
    }

    private void ResolvePageController()
    {
        if (pageController != null)
            return;

        pageController = GetComponentInParent<TabbedPageController>(true);
        if (pageController == null)
            pageController = FindObjectOfType<TabbedPageController>(true);
    }

    private void BindPageController()
    {
        if (_subscribedPageController == pageController)
            return;

        if (_subscribedPageController != null)
            _subscribedPageController.PageChanged -= OnTabbedPageChanged;

        _subscribedPageController = pageController;
        if (_subscribedPageController != null)
            _subscribedPageController.PageChanged += OnTabbedPageChanged;
    }

    private void UnbindPageController()
    {
        if (_subscribedPageController != null)
            _subscribedPageController.PageChanged -= OnTabbedPageChanged;

        _subscribedPageController = null;
    }

    private void OnTabbedPageChanged(int previousPageIndex, int currentPageIndex)
    {
        if (!EnsurePageVisibleState())
            return;

        RefreshAll();
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (autoResolveManagers && player != null)
        {
            skills = player.GetComponentInChildren<PlayerSkillManager>(true);
            tree = player.GetComponentInChildren<CombatSkillTreeManager>(true);

            if (tree == null && skills != null)
                tree = skills.GetComponentInParent<CombatSkillTreeManager>();
        }

        EnsureManagersBound();
        ResolveAbilityCardUiController();
        RefreshAll();
    }

    private void ResolveAbilityCardUiController()
    {
        if (abilityCardUiController != null || !autoResolveAbilityCardUiController)
            return;

        abilityCardUiController = GetComponentInParent<AbilityCardUiController>();
        if (abilityCardUiController == null)
            abilityCardUiController = FindObjectOfType<AbilityCardUiController>(true);
    }

    private void HideOverlayPanelsImmediate()
    {
        SetActive(hoverActionsRoot, false);
        SetActive(equipPanelRoot, false);
        SetActive(detailPanelRoot, false);
    }

    private bool EnsurePageVisibleState()
    {
        if (IsOwningPageVisible())
            return true;

        ResetTransientPageState();
        HideOverlayPanelsImmediate();
        return false;
    }

    private bool IsOwningPageVisible()
    {
        if (pageController == null)
            return gameObject.activeInHierarchy;

        if (string.IsNullOrWhiteSpace(owningPageId) ||
            !pageController.TryGetPageIndexById(owningPageId, out int pageIndex))
        {
            return gameObject.activeInHierarchy;
        }

        return pageController.CurrentPageIndex == pageIndex;
    }

    private void ResetTransientPageState()
    {
        _hoverNode = null;
        _pendingEquipNode = null;
        _detailNode = null;
        _pendingSkill = null;
        _pendingCombo = null;
        _pendingBranchOption = null;
        _showEquipSlots = false;
        _showDetailPanel = false;
        _pointerInsideRightPanel = false;
        _hoverHideBlockedUntil = 0f;
    }

    private void EnsureManagersBound()
    {
        bool needsResolve = tree == null || skills == null || _boundTree == null || _boundSkills == null;
        if (autoResolveManagers && needsResolve)
            ResolveManagers();

        BindManagers();
    }

    private void UnbindManagers()
    {
        if (_boundTree != null)
            _boundTree.TreeStateChanged -= OnTreeStateChanged;
        if (_boundSkills != null)
            _boundSkills.SkillsChanged -= OnSkillsChanged;

        _boundTree = null;
        _boundSkills = null;
    }

    private void ResolveManagers()
    {
        if (skills == null)
            skills = FindObjectOfType<PlayerSkillManager>(true);

        if (tree == null)
        {
            if (skills != null)
                tree = skills.GetComponentInParent<CombatSkillTreeManager>();
            if (tree == null)
                tree = FindObjectOfType<CombatSkillTreeManager>(true);
        }
    }

    private void BindManagers()
    {
        if (_boundTree != tree)
        {
            if (_boundTree != null)
                _boundTree.TreeStateChanged -= OnTreeStateChanged;

            _boundTree = tree;
            if (_boundTree != null)
                _boundTree.TreeStateChanged += OnTreeStateChanged;
        }

        if (_boundSkills != skills)
        {
            if (_boundSkills != null)
                _boundSkills.SkillsChanged -= OnSkillsChanged;

            _boundSkills = skills;
            if (_boundSkills != null)
                _boundSkills.SkillsChanged += OnSkillsChanged;
        }
    }

    private void ResolveNodeBindings(bool logErrors)
    {
        if (nodeBindings == null)
            return;

        for (int i = 0; i < nodeBindings.Length; i++)
        {
            NodeUiBinding binding = nodeBindings[i];
            if (binding == null)
                continue;

            ResolveNodeBinding(binding, i, logErrors);
        }
    }

    private void ResolveLineBindings(bool logErrors)
    {
        if (lineBindings == null)
            return;

        for (int i = 0; i < lineBindings.Length; i++)
        {
            LineUiBinding binding = lineBindings[i];
            if (binding == null)
                continue;

            ResolveLineBinding(binding, i, logErrors);
        }
    }

    private void ResolveNodeBinding(NodeUiBinding binding, int index, bool logErrors)
    {
        binding.unlockButton = null;
        binding.equipButton = null;
        binding.offDarkVisual = null;
        binding.onDarkVisual = null;
        binding.onHighVisual = null;

        if (binding.nodeRoot == null)
        {
            if (logErrors)
                Debug.LogError($"[SkillTreeUI] Node binding index {index} is missing nodeRoot.", this);
            return;
        }

        Transform root = binding.nodeRoot.transform;

        binding.unlockButton = ResolveButtonByObjId(root, unlockButtonObjId);
        binding.equipButton = ResolveButtonByObjId(root, equipButtonObjId);
        binding.offDarkVisual = ResolveObjectByObjId(root, offDarkVisualObjId);
        binding.onDarkVisual = ResolveObjectByObjId(root, onDarkVisualObjId);
        binding.onHighVisual = ResolveObjectByObjId(root, onHighVisualObjId);

        if (!logErrors)
            return;

        if (binding.hoverTarget == null)
            Debug.LogError($"[SkillTreeUI] Node '{GetNodeBindingName(binding)}' missing hoverTarget (manual bind required).", this);
        if (binding.unlockButton == null)
            Debug.LogError($"[SkillTreeUI] Node '{GetNodeBindingName(binding)}' missing unlock button (id: {unlockButtonObjId}).", this);
        if (binding.offDarkVisual == null)
            Debug.LogError($"[SkillTreeUI] Node '{GetNodeBindingName(binding)}' missing off-dark visual (id: {offDarkVisualObjId}).", this);
        if (binding.onDarkVisual == null)
            Debug.LogError($"[SkillTreeUI] Node '{GetNodeBindingName(binding)}' missing on-dark visual (id: {onDarkVisualObjId}).", this);
        if (binding.onHighVisual == null)
            Debug.LogError($"[SkillTreeUI] Node '{GetNodeBindingName(binding)}' missing on-high visual (id: {onHighVisualObjId}).", this);
    }

    private void ResolveLineBinding(LineUiBinding binding, int index, bool logErrors)
    {
        binding.resolvedOnVisuals = Array.Empty<GameObject>();

        if (binding.lineVisualRoot == null)
        {
            if (logErrors)
                Debug.LogError($"[SkillTreeUI] Line binding index {index} is missing lineVisualRoot.", this);
            return;
        }

        int count = Mathf.Max(0, binding.visualCount);
        if (count == 0)
        {
            if (logErrors)
                Debug.LogError($"[SkillTreeUI] Line binding index {index} has visualCount = 0.", this);
            return;
        }

        GameObject[] resolved = new GameObject[count];
        Transform root = binding.lineVisualRoot.transform;
        for (int i = 0; i < count; i++)
        {
            string visualId = i.ToString();
            Transform found = FindChildByObjId(root, visualId);
            if (found == null)
            {
                if (logErrors)
                    Debug.LogError(
                        $"[SkillTreeUI] Line binding index {index} missing child visual id '{visualId}' under '{binding.lineVisualRoot.name}'.",
                        this);
                continue;
            }

            resolved[i] = found.gameObject;
        }

        binding.resolvedOnVisuals = resolved;
    }

    private static Button ResolveButtonByObjId(Transform root, string objId)
    {
        Transform found = FindChildByObjId(root, objId);
        return found != null ? found.GetComponent<Button>() : null;
    }

    private static GameObject ResolveObjectByObjId(Transform root, string objId)
    {
        Transform found = FindChildByObjId(root, objId);
        return found != null ? found.gameObject : null;
    }

    private static Transform FindChildByObjId(Transform root, string objId)
    {
        if (root == null || string.IsNullOrWhiteSpace(objId))
            return null;

        Transform[] transforms = root.GetComponentsInChildren<Transform>(true);
        for (int i = 0; i < transforms.Length; i++)
        {
            Transform candidate = transforms[i];
            if (candidate == null)
                continue;

            if (string.Equals(candidate.name, objId, StringComparison.OrdinalIgnoreCase))
                return candidate;
        }

        return null;
    }

    private static string GetNodeBindingName(NodeUiBinding binding)
    {
        if (binding == null)
            return "Unknown";
        if (binding.node != null && !string.IsNullOrWhiteSpace(binding.node.nodeId))
            return binding.node.nodeId.Trim();
        if (binding.nodeRoot != null)
            return binding.nodeRoot.name;
        return "Unknown";
    }

    private void WireUiIfNeeded()
    {
        ResolveNodeBindings(logErrors: true);
        ResolveLineBindings(logErrors: true);

        if (_uiWired)
            return;

        if (equipButton != null)
        {
            equipButton.onClick.AddListener(OnHoverEquipClicked);
        }

        if (skillSlot1 != null && skillSlot1.button != null)
            skillSlot1.button.onClick.AddListener(() => OnSkillSlotClicked(0));
        if (skillSlot2 != null && skillSlot2.button != null)
            skillSlot2.button.onClick.AddListener(() => OnSkillSlotClicked(1));
        if (comboSlot != null && comboSlot.button != null)
            comboSlot.button.onClick.AddListener(OnComboSlotClicked);

        if (detailButton != null)
            detailButton.onClick.AddListener(OnDetailClicked);
        if (resetButton != null)
            resetButton.onClick.AddListener(OnResetClicked);

        RegisterHoverCallbacks(hoverActionsRoot, OnRightPanelHoverEnter, OnRightPanelHoverExit);
        RegisterHoverCallbacks(equipPanelRoot, OnRightPanelHoverEnter, OnRightPanelHoverExit);
        RegisterHoverCallbacks(detailPanelRoot, OnRightPanelHoverEnter, OnRightPanelHoverExit);

        if (nodeBindings != null)
        {
            for (int i = 0; i < nodeBindings.Length; i++)
            {
                NodeUiBinding binding = nodeBindings[i];
                if (binding == null)
                    continue;

                if (binding.unlockButton != null)
                    binding.unlockButton.onClick.AddListener(() => OnNodeUnlockClicked(binding));
                if (binding.equipButton != null)
                    binding.equipButton.onClick.AddListener(() => OnNodeEquipRequested(binding));

                RegisterHoverCallbacks(binding.hoverTarget, () => OnNodeHoverEnter(binding), () => OnNodeHoverExit(binding));

                RegisterHoverCallbacks(binding.unlockButton, () => OnNodeHoverEnter(binding), () => OnNodeHoverExit(binding));
                RegisterHoverCallbacks(binding.equipButton, () => OnNodeHoverEnter(binding), null);
                RegisterHoverCallbacks(binding.offDarkVisual, () => OnNodeHoverEnter(binding), () => OnNodeHoverExit(binding));
                RegisterHoverCallbacks(binding.onDarkVisual, () => OnNodeHoverEnter(binding), () => OnNodeHoverExit(binding));
                RegisterHoverCallbacks(binding.onHighVisual, () => OnNodeHoverEnter(binding), () => OnNodeHoverExit(binding));
            }
        }

        _uiWired = true;
    }

    private static void RegisterHoverCallbacks(Selectable target, Action onEnter, Action onExit)
    {
        if (target == null)
            return;

        PointerHoverRelay relay = target.GetComponent<PointerHoverRelay>();
        if (relay == null)
            relay = target.gameObject.AddComponent<PointerHoverRelay>();

        if (onEnter != null)
            relay.PointerEntered += onEnter;
        if (onExit != null)
            relay.PointerExited += onExit;
    }

    private static void RegisterHoverCallbacks(GameObject target, Action onEnter, Action onExit)
    {
        if (target == null)
            return;

        PointerHoverRelay relay = target.GetComponent<PointerHoverRelay>();
        if (relay == null)
            relay = target.AddComponent<PointerHoverRelay>();

        if (onEnter != null)
            relay.PointerEntered += onEnter;
        if (onExit != null)
            relay.PointerExited += onExit;
    }

    private void OnTreeStateChanged()
    {
        RefreshAll();
    }

    private void OnSkillsChanged()
    {
        RefreshAll();
    }

    private void RefreshAll()
    {
        if (!EnsurePageVisibleState())
            return;

        EnsureManagersBound();

        _suppressUi = true;
        try
        {
            RefreshNodeVisuals();
            RefreshLineVisuals();
            RefreshHoverActionsVisuals();
            RefreshDetailPanelVisuals();
            RefreshEquipPanelVisuals();
        }
        finally
        {
            _suppressUi = false;
        }

        bool missingManagers = _boundTree == null;
        if (!missingManagers)
        {
            _loggedMissingManagers = false;
            return;
        }

        if (!_loggedMissingManagers)
        {
            SetStatus(Localize("skilltree.missing_managers", "Skill page controller is missing manager references."));
            _loggedMissingManagers = true;
        }
    }

    private void RefreshNodeVisuals()
    {
        if (nodeBindings == null)
            return;

        for (int i = 0; i < nodeBindings.Length; i++)
        {
            NodeUiBinding binding = nodeBindings[i];
            if (binding == null || binding.node == null)
                continue;

            bool unlocked = IsNodeUnlocked(binding.node);
            bool canUnlock = !unlocked && CanUnlockNode(binding.node);

            NodeVisualState state = unlocked ? NodeVisualState.OnDark : NodeVisualState.OffDark;

            SetNodeVisualState(binding, state);

            if (binding.unlockButton != null)
            {
                bool showUnlock = !unlocked;
                if (binding.unlockButton.gameObject.activeSelf != showUnlock)
                    binding.unlockButton.gameObject.SetActive(showUnlock);
                if (showUnlock)
                    binding.unlockButton.interactable = canUnlock;
            }

            // Optional per-node equip button for compatibility with existing prefab.
            bool showNodeEquip = false;

            if (binding.equipButton != null)
            {
                binding.equipButton.gameObject.SetActive(showNodeEquip);
                binding.equipButton.interactable = showNodeEquip;
            }
        }
    }

    private void RefreshHoverActionsVisuals()
    {
        NodeUiBinding activeNode = _hoverNode != null ? _hoverNode : _pendingEquipNode;
        bool hasNode = activeNode != null && activeNode.node != null;

        SetActive(hoverActionsRoot, hasNode);

        if (hasNode)
            PositionHoverPanelsNearNode(activeNode);

        if (equipButton != null)
        {
            equipButton.gameObject.SetActive(false);
            equipButton.interactable = false;
        }
        if (detailButton != null)
            detailButton.interactable = hasNode;
    }

    private static void SetNodeVisualState(NodeUiBinding binding, NodeVisualState state)
    {
        bool unlocked = state != NodeVisualState.OffDark;
        SetActive(binding.offDarkVisual, !unlocked);
        SetActive(binding.onDarkVisual, unlocked);
        SetActive(binding.onHighVisual, unlocked);
    }

    private void RefreshLineVisuals()
    {
        if (lineBindings == null)
            return;

        for (int i = 0; i < lineBindings.Length; i++)
        {
            LineUiBinding line = lineBindings[i];
            if (line == null || line.sourceNode == null || line.targetNode == null)
                continue;

            EnsureLineVisualsResolved(line, i);

            bool on = IsNodeUnlocked(line.sourceNode);
            if (!_lineStateCache.TryGetValue(line, out bool previous))
            {
                _lineStateCache[line] = on;
                ApplyLineVisualStateInstant(line, on);
                continue;
            }

            if (previous == on)
                continue;

            _lineStateCache[line] = on;
            if (on && animateLineFillOnUnlock)
                StartLineFillAnimation(line);
            else
                ApplyLineVisualStateInstant(line, on);
        }
    }

    private void ApplyLineVisualStateInstant(LineUiBinding line, bool on)
    {
        GameObject[] visuals = GetLineVisuals(line);
        if (visuals == null || visuals.Length == 0)
            return;

        StopLineAnimation(line);

        for (int i = 0; i < visuals.Length; i++)
        {
            GameObject onVisual = visuals[i];
            if (onVisual == null)
                continue;

            SetActive(onVisual, on);

            Image onImage = ResolveLineFillImage(onVisual);
            if (onImage != null && onImage.type == Image.Type.Filled)
                onImage.fillAmount = on ? 1f : 0f;
        }
    }

    private void StartLineFillAnimation(LineUiBinding line)
    {
        if (line == null)
            return;

        StopLineAnimation(line);
        Coroutine routine = StartCoroutine(PlayLineFillAnimation(line));
        _lineFillCoroutines[line] = routine;
    }

    private IEnumerator PlayLineFillAnimation(LineUiBinding line)
    {
        GameObject[] visuals = GetLineVisuals(line);
        if (visuals == null || visuals.Length == 0)
            yield break;

        float duration = Mathf.Max(0f, lineFillDuration);
        float stagger = Mathf.Max(0f, lineFillStagger);

        for (int i = 0; i < visuals.Length; i++)
        {
            GameObject onVisual = visuals[i];
            if (onVisual == null)
                continue;

            SetActive(onVisual, true);

            Image onImage = ResolveLineFillImage(onVisual);
            if (onImage == null || onImage.type != Image.Type.Filled || duration <= 0f)
            {
                if (onImage != null && onImage.type == Image.Type.Filled)
                    onImage.fillAmount = 1f;

                if (stagger > 0f)
                    yield return new WaitForSecondsRealtime(stagger);
                continue;
            }

            onImage.fillAmount = 0f;
            float t = 0f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                onImage.fillAmount = Mathf.Clamp01(t / duration);
                yield return null;
            }

            onImage.fillAmount = 1f;
            if (stagger > 0f)
                yield return new WaitForSecondsRealtime(stagger);
        }

        _lineFillCoroutines.Remove(line);
    }

    private void EnsureLineVisualsResolved(LineUiBinding line, int index)
    {
        if (line == null)
            return;

        int expected = Mathf.Max(0, line.visualCount);
        if (line.resolvedOnVisuals != null && line.resolvedOnVisuals.Length == expected)
            return;

        ResolveLineBinding(line, index, logErrors: false);
    }

    private GameObject[] GetLineVisuals(LineUiBinding line)
    {
        if (line == null)
            return null;

        int expected = Mathf.Max(0, line.visualCount);
        if (line.resolvedOnVisuals == null || line.resolvedOnVisuals.Length != expected)
            ResolveLineBinding(line, -1, logErrors: false);

        return line.resolvedOnVisuals;
    }

    private static Image ResolveLineFillImage(GameObject visual)
    {
        if (visual == null)
            return null;

        Image image = visual.GetComponent<Image>();
        if (image != null)
            return image;

        Image[] images = visual.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            Image candidate = images[i];
            if (candidate != null && candidate.type == Image.Type.Filled)
                return candidate;
        }

        return images.Length > 0 ? images[0] : null;
    }

    private void StopLineAnimation(LineUiBinding line)
    {
        if (line == null)
            return;

        if (!_lineFillCoroutines.TryGetValue(line, out Coroutine routine) || routine == null)
            return;

        StopCoroutine(routine);
        _lineFillCoroutines.Remove(line);
    }

    private void StopAllLineAnimations()
    {
        foreach (KeyValuePair<LineUiBinding, Coroutine> pair in _lineFillCoroutines)
        {
            if (pair.Value != null)
                StopCoroutine(pair.Value);
        }

        _lineFillCoroutines.Clear();
        _lineStateCache.Clear();
    }

    private void RefreshEquipPanelVisuals()
    {
        SetActive(equipPanelRoot, false);
    }

    private void OnNodeHoverEnter(NodeUiBinding binding)
    {
        if (_hoverNode != binding)
        {
            _showEquipSlots = false;
        }

        _hoverHideBlockedUntil = 0f;
        _hoverNode = binding;
        RefreshAll();
    }

    private void OnNodeHoverExit(NodeUiBinding binding)
    {
        _hoverHideBlockedUntil = Time.unscaledTime + hoverExitHideDelay;
    }

    private void OnRightPanelHoverEnter()
    {
        _pointerInsideRightPanel = true;
        _hoverHideBlockedUntil = 0f;
    }

    private void OnRightPanelHoverExit()
    {
        _pointerInsideRightPanel = false;
        _hoverHideBlockedUntil = Time.unscaledTime + hoverExitHideDelay;
    }

    private void OnNodeUnlockClicked(NodeUiBinding binding)
    {
        if (_boundTree == null || binding == null || binding.node == null)
            return;

        if (_boundTree.IsNodeUnlocked(binding.node))
        {
            SetStatus(LocalizeFormat("skilltree.node_already_unlocked_format", "Node already unlocked: {0}", GetNodeName(binding.node)));
            return;
        }

        if (!_boundTree.CanUnlockNode(binding.node, out string reason))
        {
            SetStatus(LocalizeFormat("skilltree.cannot_unlock_node_format", "Cannot unlock {0}: {1}", GetNodeName(binding.node), reason));
            return;
        }

        CachePreviouslyUnlockedCardsForNode(binding.node);

        bool unlocked = _boundTree.UnlockNode(binding.node);
        SetStatus(unlocked
            ? LocalizeFormat("skilltree.node_unlocked_format", "Unlocked node: {0}", GetNodeName(binding.node))
            : LocalizeFormat("skilltree.node_unlock_failed_format", "Unlock failed: {0}", GetNodeName(binding.node)));

        if (unlocked)
        {
            if (_hoverNode == binding)
                _hoverNode = null;
            if (_pendingEquipNode == binding)
                _pendingEquipNode = null;
            if (_detailNode == binding)
                _detailNode = null;

            _showEquipSlots = false;
            _showDetailPanel = false;
            _pointerInsideRightPanel = false;
            _hoverHideBlockedUntil = 0f;
            SetNodeVisualState(binding, NodeVisualState.OnDark);
            HideOverlayPanelsImmediate();
            RefreshAll();
            QueueUnlockedAbilityCardsForNode(binding.node);
        }
    }

    private void OnNodeEquipRequested(NodeUiBinding binding)
    {
        SetStatus(Localize("skilltree.only_unlocks_cards", "Skill tree page only unlocks ability cards now."));
    }

    private void OnHoverEquipClicked()
    {
        SetStatus(Localize("skilltree.only_unlocks_cards", "Skill tree page only unlocks ability cards now."));
    }

    private void CachePreviouslyUnlockedCardsForNode(CombatSkillTreeNodeSO node)
    {
        _preUnlockCardIds.Clear();
        ResolveAbilityCardUiController();
        if (abilityCardUiController == null || abilityCardUiController.CollectionManager == null || node == null)
            return;

        abilityCardUiController.GetCardsLinkedToNode(node, _linkedNodeCards);
        for (int i = 0; i < _linkedNodeCards.Count; i++)
        {
            AbilityCardDefinitionSO card = _linkedNodeCards[i];
            if (card != null && abilityCardUiController.IsCardUnlocked(card))
                _preUnlockCardIds.Add(card.CardId);
        }
    }

    private void QueueUnlockedAbilityCardsForNode(CombatSkillTreeNodeSO node)
    {
        ResolveAbilityCardUiController();
        if (abilityCardUiController == null || abilityCardUiController.CollectionManager == null || node == null)
            return;

        abilityCardUiController.GetCardsLinkedToNode(node, _linkedNodeCards);
        for (int i = 0; i < _linkedNodeCards.Count; i++)
        {
            AbilityCardDefinitionSO card = _linkedNodeCards[i];
            if (card == null)
                continue;

            string cardId = card.CardId;
            if (string.IsNullOrEmpty(cardId) ||
                _preUnlockCardIds.Contains(cardId) ||
                !abilityCardUiController.IsCardUnlocked(card))
            {
                continue;
            }

            abilityCardUiController.QueueUnlockCard(card);
        }
    }

    private void PreviewEquipSelectionFromNode(NodeUiBinding binding)
    {
        if (_boundSkills == null || binding == null || binding.node == null)
            return;

        if (!IsNodeUnlocked(binding.node))
        {
            SetStatus(Localize("skilltree.node_locked", "Node is still locked."));
            return;
        }

        CombatSkillSO skillCandidate = ResolveSkillCandidate(binding);
        CombatComboSO comboCandidate = ResolveComboCandidate(binding);
        CombatBranchOptionSO branchCandidate = ResolveBranchCandidate(binding);

        if (skillCandidate == null && comboCandidate == null && branchCandidate == null)
        {
            SetStatus(Localize("skilltree.no_equip_target", "No equip target configured for this node."));
            return;
        }

        _pendingEquipNode = binding;
        _pendingBranchOption = branchCandidate;
        _pendingSkill = skillCandidate;
        _pendingCombo = comboCandidate;
        // Branch-only node: keep slots hidden; click equip to apply branch chain.
        _showEquipSlots = _pendingSkill != null || _pendingCombo != null;

        SetStatus(LocalizeFormat("skilltree.ready_to_equip_format", "Ready to equip from node: {0}", GetNodeName(binding.node)));
        RefreshAll();
    }

    private void OnSkillSlotClicked(int slotIndex)
    {
        if (_suppressUi || _boundSkills == null)
            return;
        if (slotIndex < 0 || slotIndex > 1)
            return;

        if (IsSkillSlotDoubleClick(slotIndex))
        {
            CombatSkillSO equipped = slotIndex == 0 ? _boundSkills.EquippedSkill1 : _boundSkills.EquippedSkill2;
            if (equipped != null)
            {
                _boundSkills.UnequipSkill(slotIndex);
                SetStatus(LocalizeFormat("skilltree.unequipped_skill_slot_format", "Unequipped Skill slot {0}.", slotIndex + 1));
                RefreshAll();
                return;
            }
        }

        if (_pendingSkill == null)
            return;

        if (slotIndex == 0 && _boundSkills.EquippedSkill2 == _pendingSkill)
            _boundSkills.UnequipSkill(1);
        else if (slotIndex == 1 && _boundSkills.EquippedSkill1 == _pendingSkill)
            _boundSkills.UnequipSkill(0);

        _boundSkills.EquipSkill(slotIndex, _pendingSkill);
        SetStatus(LocalizeFormat("skilltree.equipped_skill_slot_format", "Equipped {0} to Skill slot {1}.", GetSkillName(_pendingSkill), slotIndex + 1));
        RefreshAll();
    }

    private void OnComboSlotClicked()
    {
        if (_suppressUi || _boundSkills == null)
            return;

        if (IsComboSlotDoubleClick() && _boundSkills.EquippedLightCombo != null)
        {
            _boundSkills.EquipLightCombo(null);
            SetStatus(Localize("skilltree.unequipped_combo_slot", "Unequipped Combo slot."));
            RefreshAll();
            return;
        }

        if (_pendingCombo == null)
            return;

        _boundSkills.EquipLightCombo(_pendingCombo);
        SetStatus(LocalizeFormat("skilltree.equipped_combo_format", "Equipped combo: {0}", GetComboName(_pendingCombo)));
        RefreshAll();
    }

    private void OnDetailClicked()
    {
        NodeUiBinding source = _hoverNode != null ? _hoverNode : _pendingEquipNode;
        if (source == null || source.node == null)
        {
            SetStatus(Localize("skilltree.no_node_selected", "No node selected."));
            return;
        }

        if (_showDetailPanel && _detailNode == source)
        {
            _detailNode = null;
            _showDetailPanel = false;
            _hoverHideBlockedUntil = 0f;
            SetStatus(Localize("skilltree.detail_closed", "Detail closed."));
            RefreshAll();
            return;
        }

        _detailNode = source;
        _showDetailPanel = true;
        _hoverHideBlockedUntil = Time.unscaledTime + hoverExitHideDelay;
        SetStatus(LocalizeFormat("skilltree.detail_opened_format", "Detail opened: {0}", GetNodeName(source.node)));
        RefreshAll();
    }

    private void OnResetClicked()
    {
        if (_boundTree == null || _boundSkills == null)
        {
            SetStatus(Localize("skilltree.reset_failed_missing_manager", "Reset failed: missing manager reference."));
            return;
        }

        _boundTree.ResetToDefaultState();
        _boundSkills.ResetLoadoutToDefaults(saveAfterReset: true);
        _pendingEquipNode = null;
        _detailNode = null;
        _pendingSkill = null;
        _pendingCombo = null;
        _pendingBranchOption = null;
        _showEquipSlots = false;
        _showDetailPanel = false;
        SetStatus(Localize("skilltree.reset_complete", "Skill tree and loadout reset."));
        RefreshAll();
    }

    private void UpdateHoverVisibility()
    {
        if (!IsHoverContextActive())
            return;
        if (Time.unscaledTime < _hoverHideBlockedUntil)
            return;

        if (_showDetailPanel && !IsPointerInsideDetailTogglePanels())
        {
            _detailNode = null;
            _showDetailPanel = false;
            RefreshAll();
            return;
        }

        if (IsPointerInsideSourceNode() || IsPointerInsideRightPanel())
            return;

        ClearHoverContextAndHidePanel();
    }

    private bool IsHoverContextActive()
    {
        bool actionsVisible = hoverActionsRoot != null && hoverActionsRoot.activeInHierarchy;
        bool equipVisible = equipPanelRoot != null && equipPanelRoot.activeInHierarchy;
        bool detailVisible = detailPanelRoot != null && detailPanelRoot.activeInHierarchy;
        return _hoverNode != null || _pendingEquipNode != null || _detailNode != null ||
               actionsVisible || equipVisible || detailVisible || _showEquipSlots || _showDetailPanel;
    }

    private bool IsPointerInsideSourceNode()
    {
        NodeUiBinding source = _hoverNode != null ? _hoverNode : _pendingEquipNode;
        return IsPointerInsideNode(source);
    }

    private bool IsPointerInsideNode(NodeUiBinding binding)
    {
        if (binding == null)
            return false;

        if (IsPointerInsideRect(GetRectTransform(binding.hoverTarget)))
            return true;
        if (IsPointerInsideRect(GetRectTransform(binding.unlockButton)))
            return true;
        if (IsPointerInsideRect(GetRectTransform(binding.equipButton)))
            return true;
        if (IsPointerInsideRect(GetRectTransform(binding.offDarkVisual)))
            return true;
        if (IsPointerInsideRect(GetRectTransform(binding.onDarkVisual)))
            return true;
        if (IsPointerInsideRect(GetRectTransform(binding.onHighVisual)))
            return true;

        return false;
    }

    private bool IsPointerInsideRightPanel()
    {
        if (_pointerInsideRightPanel)
            return true;

        RectTransform mainPanel = ResolveRightPanelRoot();
        if (IsPointerInsideRect(mainPanel))
            return true;

        RectTransform actionsRect = hoverActionsRoot != null ? hoverActionsRoot.transform as RectTransform : null;
        if (IsPointerInsideRect(actionsRect))
            return true;

        RectTransform equipRect = equipPanelRoot != null ? equipPanelRoot.transform as RectTransform : null;
        if (IsPointerInsideRect(equipRect))
            return true;

        RectTransform detailRect = ResolveDetailPanelRect();
        if (IsPointerInsideRect(detailRect))
            return true;

        return false;
    }

    private bool IsPointerInsideDetailTogglePanels()
    {
        RectTransform actionsRect = hoverActionsRoot != null ? hoverActionsRoot.transform as RectTransform : null;
        if (IsPointerInsideRect(actionsRect))
            return true;

        RectTransform detailRect = ResolveDetailPanelRect();
        if (IsPointerInsideRect(detailRect))
            return true;

        return false;
    }

    private bool IsPointerInsideRect(RectTransform rect)
    {
        if (rect == null || !rect.gameObject.activeInHierarchy)
            return false;

        Vector2 pointer = Input.mousePosition;
        Camera uiCamera = ResolveUiCameraForRect(rect);
        return RectTransformUtility.RectangleContainsScreenPoint(rect, pointer, uiCamera);
    }

    private void ClearHoverContextAndHidePanel()
    {
        ResetTransientPageState();
        RefreshAll();
    }

    private void PositionHoverPanelsNearNode(NodeUiBinding source)
    {
        if (source == null)
            return;

        RectTransform nodeAnchor = ResolveNodeAnchorRect(source);
        if (nodeAnchor == null)
            return;

        Rect safeArea = ResolveScreenSafeAreaRect();

        RectTransform actionPanel = hoverActionsRoot != null && hoverActionsRoot.activeInHierarchy
            ? hoverActionsRoot.transform as RectTransform
            : null;

        RectTransform equipPanel = equipPanelRoot != null && equipPanelRoot.activeInHierarchy
            ? equipPanelRoot.transform as RectTransform
            : null;

        RectTransform secondaryAnchor = nodeAnchor;
        if (actionPanel != null)
        {
            PositionPanelNearAnchor(actionPanel, nodeAnchor, actionPanelOffsetFromNode, safeArea);
            secondaryAnchor = actionPanel;
        }

        if (equipPanel != null)
            PositionPanelNearAnchor(equipPanel, secondaryAnchor, equipPanelOffsetFromActionPanel, safeArea);
    }

    private void PositionDetailPanelNearNode(NodeUiBinding source)
    {
        if (source == null)
            return;

        RectTransform panel = ResolveDetailPanelRect();
        if (panel == null || !panel.gameObject.activeInHierarchy)
            return;

        RectTransform actionPanel = hoverActionsRoot != null && hoverActionsRoot.activeInHierarchy
            ? hoverActionsRoot.transform as RectTransform
            : null;

        RectTransform anchor = actionPanel != null
            ? actionPanel
            : ResolveNodeAnchorRect(source);
        if (anchor == null)
            return;

        Rect safeArea = ResolveScreenSafeAreaRect();
        if (usePivotBasedDetailPanelPositioning)
            PositionPanelPivotNearAnchor(panel, anchor, detailPanelOffsetFromActionPanel, safeArea);
        else
            PositionPanelNearAnchor(panel, anchor, detailPanelOffsetFromActionPanel, safeArea);
    }

    private void PositionPanelNearAnchor(RectTransform panel, RectTransform anchor, Vector2 offset, Rect safeArea)
    {
        if (panel == null || anchor == null)
            return;

        Camera anchorCamera = ResolveUiCameraForRect(anchor);
        anchor.GetWorldCorners(_tempCornersA);
        Vector2 anchorCenter = ScreenPointFromWorld((_tempCornersA[0] + _tempCornersA[2]) * 0.5f, anchorCamera);

        Camera panelCamera = ResolveUiCameraForRect(panel);
        Vector2 size = GetScreenSize(panel, panelCamera);

        // Offsets are interpreted as center-to-center deltas (sign-sensitive).
        Vector2 resolvedOffset = ResolveBestOffsetForSafeArea(panel, size, anchorCenter, offset, safeArea);
        Vector2 desiredCenter = anchorCenter + resolvedOffset;
        Vector2 desired = ConvertCenterToPivotScreenPosition(panel, size, desiredCenter);
        desired = ClampPanelScreenPosition(panel, size, desired, safeArea);
        SetPanelScreenPosition(panel, desired);
    }

    private void PositionPanelPivotNearAnchor(RectTransform panel, RectTransform anchor, Vector2 offset, Rect safeArea)
    {
        if (panel == null || anchor == null)
            return;

        Camera anchorCamera = ResolveUiCameraForRect(anchor);
        anchor.GetWorldCorners(_tempCornersA);
        Vector2 anchorCenter = ScreenPointFromWorld((_tempCornersA[0] + _tempCornersA[2]) * 0.5f, anchorCamera);

        Camera panelCamera = ResolveUiCameraForRect(panel);
        Vector2 size = GetScreenSize(panel, panelCamera);

        Vector2 resolvedOffset = ResolveBestPivotOffsetForSafeArea(panel, size, anchorCenter, offset, safeArea);
        Vector2 desired = anchorCenter + resolvedOffset;
        desired = ClampPanelScreenPosition(panel, size, desired, safeArea);
        SetPanelScreenPosition(panel, desired);
    }

    private Vector2 ResolveBestOffsetForSafeArea(
        RectTransform panel,
        Vector2 size,
        Vector2 anchorCenter,
        Vector2 preferredOffset,
        Rect safeArea)
    {
        if (panel == null)
            return preferredOffset;

        Vector2[] candidates = new Vector2[4];
        int count = 0;
        AddOffsetCandidate(candidates, ref count, preferredOffset);

        if (autoFlipHorizontalOnOverflow)
            AddOffsetCandidate(candidates, ref count, new Vector2(-preferredOffset.x, preferredOffset.y));
        if (autoFlipVerticalOnOverflow)
            AddOffsetCandidate(candidates, ref count, new Vector2(preferredOffset.x, -preferredOffset.y));
        if (autoFlipHorizontalOnOverflow && autoFlipVerticalOnOverflow)
            AddOffsetCandidate(candidates, ref count, new Vector2(-preferredOffset.x, -preferredOffset.y));

        Vector2 best = preferredOffset;
        float bestOverflow = float.PositiveInfinity;
        float bestPenalty = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            Vector2 candidate = candidates[i];
            Vector2 center = anchorCenter + candidate;
            Vector2 pivot = ConvertCenterToPivotScreenPosition(panel, size, center);
            Vector2 overflow = ComputePanelOverflow(panel, size, pivot, safeArea);
            float overflowScore = overflow.x + overflow.y;
            float penalty = (candidate - preferredOffset).sqrMagnitude;

            bool better = overflowScore < bestOverflow - 0.001f ||
                          (Mathf.Abs(overflowScore - bestOverflow) <= 0.001f && penalty < bestPenalty);
            if (!better)
                continue;

            best = candidate;
            bestOverflow = overflowScore;
            bestPenalty = penalty;
        }

        return best;
    }

    private static void AddOffsetCandidate(Vector2[] buffer, ref int count, Vector2 candidate)
    {
        if (buffer == null || count >= buffer.Length)
            return;

        for (int i = 0; i < count; i++)
        {
            if ((buffer[i] - candidate).sqrMagnitude <= 0.0001f)
                return;
        }

        buffer[count++] = candidate;
    }

    private Vector2 ResolveBestPivotOffsetForSafeArea(
        RectTransform panel,
        Vector2 size,
        Vector2 anchorCenter,
        Vector2 preferredOffset,
        Rect safeArea)
    {
        if (panel == null)
            return preferredOffset;

        Vector2[] candidates = new Vector2[4];
        int count = 0;
        AddOffsetCandidate(candidates, ref count, preferredOffset);

        if (autoFlipHorizontalOnOverflow)
            AddOffsetCandidate(candidates, ref count, new Vector2(-preferredOffset.x, preferredOffset.y));
        if (autoFlipVerticalOnOverflow)
            AddOffsetCandidate(candidates, ref count, new Vector2(preferredOffset.x, -preferredOffset.y));
        if (autoFlipHorizontalOnOverflow && autoFlipVerticalOnOverflow)
            AddOffsetCandidate(candidates, ref count, new Vector2(-preferredOffset.x, -preferredOffset.y));

        Vector2 best = preferredOffset;
        float bestOverflow = float.PositiveInfinity;
        float bestPenalty = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            Vector2 candidate = candidates[i];
            Vector2 pivot = anchorCenter + candidate;
            Vector2 overflow = ComputePanelOverflow(panel, size, pivot, safeArea);
            float overflowScore = overflow.x + overflow.y;
            float penalty = (candidate - preferredOffset).sqrMagnitude;

            bool better = overflowScore < bestOverflow - 0.001f ||
                          (Mathf.Abs(overflowScore - bestOverflow) <= 0.001f && penalty < bestPenalty);
            if (!better)
                continue;

            best = candidate;
            bestOverflow = overflowScore;
            bestPenalty = penalty;
        }

        return best;
    }

    private static Vector2 ConvertCenterToPivotScreenPosition(RectTransform panel, Vector2 size, Vector2 center)
    {
        if (panel == null)
            return center;

        float x = center.x + size.x * (panel.pivot.x - 0.5f);
        float y = center.y + size.y * (panel.pivot.y - 0.5f);
        return new Vector2(x, y);
    }

    private Rect ResolveScreenSafeAreaRect()
    {
        Rect safe = Screen.safeArea;
        float padding = Mathf.Max(0f, panelEdgePadding);
        float minX = safe.xMin + padding;
        float maxX = safe.xMax - padding;
        float minY = safe.yMin + padding;
        float maxY = safe.yMax - padding;

        if (maxX < minX)
        {
            float centerX = safe.center.x;
            minX = centerX;
            maxX = centerX;
        }

        if (maxY < minY)
        {
            float centerY = safe.center.y;
            minY = centerY;
            maxY = centerY;
        }

        return Rect.MinMaxRect(minX, minY, maxX, maxY);
    }

    private static Vector2 ClampPanelScreenPosition(RectTransform panel, Vector2 size, Vector2 desired, Rect safeArea)
    {
        if (panel == null)
            return desired;

        float minX = safeArea.xMin + size.x * panel.pivot.x;
        float maxX = safeArea.xMax - size.x * (1f - panel.pivot.x);
        if (maxX < minX)
            desired.x = safeArea.center.x;
        else
            desired.x = Mathf.Clamp(desired.x, minX, maxX);

        float minY = safeArea.yMin + size.y * panel.pivot.y;
        float maxY = safeArea.yMax - size.y * (1f - panel.pivot.y);
        if (maxY < minY)
            desired.y = safeArea.center.y;
        else
            desired.y = Mathf.Clamp(desired.y, minY, maxY);

        return desired;
    }

    private static Vector2 ComputePanelOverflow(RectTransform panel, Vector2 size, Vector2 pivotPosition, Rect safeArea)
    {
        if (panel == null)
            return Vector2.zero;

        float left = pivotPosition.x - size.x * panel.pivot.x;
        float right = pivotPosition.x + size.x * (1f - panel.pivot.x);
        float bottom = pivotPosition.y - size.y * panel.pivot.y;
        float top = pivotPosition.y + size.y * (1f - panel.pivot.y);

        float overflowX = Mathf.Max(0f, safeArea.xMin - left) + Mathf.Max(0f, right - safeArea.xMax);
        float overflowY = Mathf.Max(0f, safeArea.yMin - bottom) + Mathf.Max(0f, top - safeArea.yMax);
        return new Vector2(overflowX, overflowY);
    }

    private static void SetPanelScreenPosition(RectTransform panel, Vector2 screenPosition)
    {
        if (panel == null)
            return;

        RectTransform parent = panel.parent as RectTransform;
        if (parent == null)
            return;

        Camera uiCamera = ResolveUiCameraForRect(parent);
        if (RectTransformUtility.ScreenPointToLocalPointInRectangle(parent, screenPosition, uiCamera, out Vector2 localPoint))
            panel.anchoredPosition = localPoint;
    }

    private static RectTransform ResolveNodeAnchorRect(NodeUiBinding binding)
    {
        if (binding == null)
            return null;

        RectTransform hoverRect = GetRectTransform(binding.hoverTarget);
        if (IsActiveRect(hoverRect))
            return hoverRect;

        RectTransform highRect = GetRectTransform(binding.onHighVisual);
        if (IsActiveRect(highRect))
            return highRect;

        RectTransform onRect = GetRectTransform(binding.onDarkVisual);
        if (IsActiveRect(onRect))
            return onRect;

        RectTransform offRect = GetRectTransform(binding.offDarkVisual);
        if (IsActiveRect(offRect))
            return offRect;

        RectTransform unlockRect = GetRectTransform(binding.unlockButton);
        if (IsActiveRect(unlockRect))
            return unlockRect;

        RectTransform equipRect = GetRectTransform(binding.equipButton);
        if (IsActiveRect(equipRect))
            return equipRect;

        // Last resort for editor-time misconfiguration visibility.
        return hoverRect != null ? hoverRect :
               highRect != null ? highRect :
               onRect != null ? onRect :
               offRect != null ? offRect :
               unlockRect != null ? unlockRect :
               equipRect;
    }

    private RectTransform ResolveRightPanelRoot()
    {
        if (rightPanelRoot != null)
            return rightPanelRoot;

        if (hoverActionsRoot != null)
            rightPanelRoot = hoverActionsRoot.transform as RectTransform;

        return rightPanelRoot;
    }

    private RectTransform ResolveDetailPanelRect()
    {
        if (detailPanelRect != null)
            return detailPanelRect;

        if (detailPanelRoot != null)
            detailPanelRect = detailPanelRoot.transform as RectTransform;

        return detailPanelRect;
    }

    private void RefreshDetailPanelVisuals()
    {
        bool show = _showDetailPanel && _detailNode != null && _detailNode.node != null;
        SetActive(detailPanelRoot, show);
        if (!show)
            return;

        CombatSkillTreeNodeSO node = _detailNode.node;

        if (detailNameText != null)
            detailNameText.text = GetNodeDisplayNameForDetail(node);

        if (detailDescText != null)
        {
            string description = node != null ? node.GetDescription() : string.Empty;
            detailDescText.text = string.IsNullOrWhiteSpace(description) ? string.Empty : description.Trim();
        }

        if (detailPrereqText != null)
            detailPrereqText.text = BuildNodePrerequisiteHint(node);

        ForceDetailPanelLayoutRebuild();
        PositionDetailPanelNearNode(_detailNode);
    }

    private void ForceDetailPanelLayoutRebuild()
    {
        RectTransform panel = ResolveDetailPanelRect();
        if (panel == null)
            return;

        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(panel);
        Canvas.ForceUpdateCanvases();
    }

    private string BuildNodePrerequisiteHint(CombatSkillTreeNodeSO node)
    {
        if (node == null)
            return string.Empty;

        InventoryService inventory = InventoryService.HasInstance ? InventoryService.Instance : null;
        string requiredPermitId = InventoryService.NormalizeId(node.requiredPermitId);
        CombatSkillTreeNodeSO[] prerequisites = node.prerequisites;
        bool hasPermitRequirement = !string.IsNullOrEmpty(requiredPermitId);

        if ((prerequisites == null || prerequisites.Length == 0) && !hasPermitRequirement)
            return string.Empty;

        var builder = new StringBuilder();
        bool wroteAny = false;

        for (int i = 0; i < prerequisites.Length; i++)
        {
            CombatSkillTreeNodeSO prerequisite = prerequisites[i];
            if (prerequisite == null)
                continue;

            bool unlocked = _boundTree != null && _boundTree.IsNodeUnlocked(prerequisite);
            if (wroteAny)
                builder.AppendLine();
            builder.Append("- ");
            builder.Append(GetNodeName(prerequisite));
            builder.Append(unlocked
                ? $" ({Localize("skilltree.prerequisite.unlocked", "Unlocked")})"
                : $" ({Localize("skilltree.prerequisite.locked", "Locked")})");
            wroteAny = true;
        }

        if (hasPermitRequirement)
        {
            bool hasPermit = inventory != null && inventory.HasPermit(requiredPermitId);
            if (wroteAny)
                builder.AppendLine();

            builder.Append("- ");
            builder.Append(inventory != null
                ? inventory.GetPermitRequirementLabel(requiredPermitId)
                : requiredPermitId);
            builder.Append(hasPermit
                ? $" ({Localize("skilltree.prerequisite.read", "Read")})"
                : $" ({Localize("skilltree.prerequisite.unread", "Unread")})");
            wroteAny = true;
        }

        return wroteAny ? builder.ToString() : string.Empty;
    }

    private static string GetNodeDisplayNameForDetail(CombatSkillTreeNodeSO node)
    {
        return node != null ? node.GetDisplayName() : string.Empty;
    }

    private Vector2 GetScreenSize(RectTransform rect, Camera uiCamera)
    {
        if (rect == null)
            return Vector2.zero;

        rect.GetWorldCorners(_tempCornersB);
        Vector2 bl = ScreenPointFromWorld(_tempCornersB[0], uiCamera);
        Vector2 tr = ScreenPointFromWorld(_tempCornersB[2], uiCamera);
        return new Vector2(Mathf.Abs(tr.x - bl.x), Mathf.Abs(tr.y - bl.y));
    }

    private static Vector2 ScreenPointFromWorld(Vector3 worldPoint, Camera uiCamera)
    {
        if (uiCamera != null)
            return RectTransformUtility.WorldToScreenPoint(uiCamera, worldPoint);
        return new Vector2(worldPoint.x, worldPoint.y);
    }

    private static Camera ResolveUiCameraForRect(RectTransform rect)
    {
        if (rect == null)
            return null;

        Canvas canvas = rect.GetComponentInParent<Canvas>();
        if (canvas == null)
            return null;
        if (canvas.renderMode == RenderMode.ScreenSpaceOverlay)
            return null;
        return canvas.worldCamera;
    }

    private static bool IsActiveRect(RectTransform rect)
    {
        return rect != null && rect.gameObject.activeInHierarchy;
    }

    private static RectTransform GetRectTransform(Selectable selectable)
    {
        return selectable != null ? selectable.transform as RectTransform : null;
    }

    private static RectTransform GetRectTransform(GameObject gameObject)
    {
        return gameObject != null ? gameObject.transform as RectTransform : null;
    }

    private bool IsNodeUnlocked(CombatSkillTreeNodeSO node)
    {
        return _boundTree != null && node != null && _boundTree.IsNodeUnlocked(node);
    }

    private bool CanUnlockNode(CombatSkillTreeNodeSO node)
    {
        return _boundTree != null && node != null && _boundTree.CanUnlockNode(node, out _);
    }

    private bool IsNodeEquipped(NodeUiBinding binding)
    {
        if (binding == null || binding.node == null)
            return false;

        if (_boundTree == null && _boundSkills == null)
            return false;

        if (_boundTree != null && _boundTree.IsNodeUnlocked(binding.node) && binding.node.defaultEquipped)
            return true;

        CombatSkillSO equippedS1 = _boundSkills != null ? _boundSkills.EquippedSkill1 : null;
        CombatSkillSO equippedS2 = _boundSkills != null ? _boundSkills.EquippedSkill2 : null;
        CombatComboSO equippedCombo = _boundSkills != null ? _boundSkills.EquippedLightCombo : null;

        CombatBranchOptionSO branchCandidate = ResolveBranchCandidate(binding);
        if (branchCandidate != null && _boundTree != null && _boundTree.IsBranchOptionEquipped(branchCandidate))
            return true;

        CombatSkillSO[] nodeSkills = binding.node.unlockedSkills;
        if (nodeSkills != null)
        {
            for (int i = 0; i < nodeSkills.Length; i++)
            {
                CombatSkillSO skill = nodeSkills[i];
                if (skill == null)
                    continue;
                if (skill == equippedS1 || skill == equippedS2)
                    return true;
            }
        }

        CombatComboSO[] nodeCombos = binding.node.unlockedLightCombos;
        if (nodeCombos != null)
        {
            for (int i = 0; i < nodeCombos.Length; i++)
            {
                if (nodeCombos[i] == equippedCombo)
                    return true;
            }
        }

        return false;
    }

    private bool HasEquipCandidate(NodeUiBinding binding)
    {
        return ResolveSkillCandidate(binding) != null ||
               ResolveComboCandidate(binding) != null ||
               ResolveBranchCandidate(binding) != null;
    }

    private bool IsBranchConfigured(NodeUiBinding binding)
    {
        if (binding == null || binding.node == null)
            return false;

        CombatBranchOptionSO[] options = binding.node.unlockedBranchOptions;
        return options != null && options.Length > 0;
    }

    private CombatSkillSO ResolveSkillCandidate(NodeUiBinding binding)
    {
        if (_boundSkills == null || binding == null || binding.node == null || !IsNodeUnlocked(binding.node))
            return null;

        CombatSkillSO[] skillsFromNode = binding.node.unlockedSkills;
        if (skillsFromNode == null)
            return null;

        for (int i = 0; i < skillsFromNode.Length; i++)
        {
            CombatSkillSO skill = skillsFromNode[i];
            if (skill != null && _boundSkills.CanEquipSkill(skill))
                return skill;
        }

        return null;
    }

    private CombatComboSO ResolveComboCandidate(NodeUiBinding binding)
    {
        if (_boundSkills == null || binding == null || binding.node == null || !IsNodeUnlocked(binding.node))
            return null;

        CombatComboSO[] combosFromNode = binding.node.unlockedLightCombos;
        if (combosFromNode == null)
            return null;

        for (int i = 0; i < combosFromNode.Length; i++)
        {
            CombatComboSO combo = combosFromNode[i];
            if (combo != null && _boundSkills.CanEquipLightCombo(combo))
                return combo;
        }

        return null;
    }

    private CombatBranchOptionSO ResolveBranchCandidate(NodeUiBinding binding)
    {
        if (_boundTree == null || binding == null || binding.node == null || !IsNodeUnlocked(binding.node))
            return null;

        return ResolveFirstUnlockedBranchOption(binding.node.unlockedBranchOptions);
    }

    private CombatBranchOptionSO ResolveBranchCandidateForNode(CombatSkillTreeNodeSO node)
    {
        if (_boundTree == null || node == null || !IsNodeUnlocked(node))
            return null;

        return ResolveFirstUnlockedBranchOption(node.unlockedBranchOptions);
    }

    private CombatBranchOptionSO ResolveFirstUnlockedBranchOption(CombatBranchOptionSO[] options)
    {
        if (_boundTree == null || options == null || options.Length == 0)
            return null;

        for (int i = 0; i < options.Length; i++)
        {
            CombatBranchOptionSO option = options[i];
            if (option == null)
                continue;
            if (_boundTree.IsBranchOptionUnlocked(option))
                return option;
        }

        return null;
    }

    private NodeUiBinding FindBindingByNode(CombatSkillTreeNodeSO node)
    {
        if (node == null || nodeBindings == null)
            return null;

        for (int i = 0; i < nodeBindings.Length; i++)
        {
            NodeUiBinding binding = nodeBindings[i];
            if (binding == null || binding.node == null)
                continue;
            if (binding.node == node)
                return binding;
        }

        return null;
    }

    private bool EquipBranchWithAncestors(NodeUiBinding sourceBinding)
    {
        if (_boundTree == null || sourceBinding == null || sourceBinding.node == null)
            return false;
        if (!IsNodeUnlocked(sourceBinding.node))
            return false;

        List<CombatBranchOptionSO> chain = new();
        HashSet<CombatSkillTreeNodeSO> visitedNodes = new();
        HashSet<CombatSkillTreeNodeSO> visitingNodes = new();
        if (!CollectBranchChainRecursive(sourceBinding.node, chain, visitedNodes, visitingNodes))
            return false;

        bool anyApplied = false;
        for (int i = 0; i < chain.Count; i++)
        {
            CombatBranchOptionSO option = chain[i];
            if (option == null)
                continue;
            if (!_boundTree.IsBranchOptionUnlocked(option))
                continue;
            if (_boundTree.IsBranchOptionEquipped(option))
            {
                anyApplied = true;
                continue;
            }

            bool equipped = _boundTree.EquipBranchOption(option);
            if (!equipped && !_boundTree.IsBranchOptionEquipped(option))
                return false;

            anyApplied = true;
        }

        CombatBranchOptionSO selfOption = ResolveBranchCandidate(sourceBinding);
        if (selfOption == null)
            return anyApplied;

        return _boundTree.IsBranchOptionEquipped(selfOption);
    }

    private bool TryToggleBranchNode(NodeUiBinding binding, bool requireBranchOnly)
    {
        if (_boundTree == null || binding == null || binding.node == null)
            return false;

        if (!IsBranchConfigured(binding))
            return false;

        if (!IsNodeUnlocked(binding.node))
        {
            SetStatus(Localize("skilltree.node_locked", "Node is still locked."));
            return true;
        }

        CombatSkillSO skillCandidate = ResolveSkillCandidate(binding);
        CombatComboSO comboCandidate = ResolveComboCandidate(binding);
        if (requireBranchOnly && (skillCandidate != null || comboCandidate != null))
            return false;

        CombatBranchOptionSO branchCandidate = ResolveBranchCandidate(binding);
        if (branchCandidate == null)
        {
            SetStatus(Localize("skilltree.no_branch_option", "No branch option configured for this node."));
            return true;
        }

        if (_boundTree.IsBranchOptionEquipped(branchCandidate))
        {
            bool unequipped = UnequipBranchWithDescendants(binding);
            SetStatus(unequipped
                ? LocalizeFormat("skilltree.branch_unequipped_chain_format", "Unequipped branch chain: {0}", GetBranchName(branchCandidate))
                : LocalizeFormat("skilltree.branch_unequip_failed_format", "Branch unequip failed: {0}", GetBranchName(branchCandidate)));
            return true;
        }

        bool equipped = EquipBranchWithAncestors(binding);
        SetStatus(equipped
            ? LocalizeFormat("skilltree.branch_equipped_chain_format", "Equipped branch chain: {0}", GetBranchName(branchCandidate))
            : LocalizeFormat("skilltree.branch_equip_failed_format", "Branch equip failed: {0}", GetBranchName(branchCandidate)));
        return true;
    }

    private bool UnequipBranchWithDescendants(NodeUiBinding sourceBinding)
    {
        if (_boundTree == null || sourceBinding == null || sourceBinding.node == null)
            return false;

        CombatBranchOptionSO selfOption = ResolveBranchCandidate(sourceBinding);
        if (selfOption == null)
            return false;

        List<CombatBranchOptionSO> descendantOptions = new();
        HashSet<CombatSkillTreeNodeSO> visitedNodes = new();
        CollectDescendantBranchOptions(sourceBinding.node, descendantOptions, visitedNodes);

        bool changed = false;

        // Remove children first, then parent branch.
        for (int i = 0; i < descendantOptions.Count; i++)
        {
            CombatBranchOptionSO option = descendantOptions[i];
            if (option == null || !_boundTree.IsBranchOptionEquipped(option))
                continue;

            if (_boundTree.UnequipBranchOption(option))
                changed = true;
        }

        if (_boundTree.IsBranchOptionEquipped(selfOption) && _boundTree.UnequipBranchOption(selfOption))
            changed = true;

        return changed;
    }

    private void CollectDescendantBranchOptions(
        CombatSkillTreeNodeSO parentNode,
        List<CombatBranchOptionSO> options,
        HashSet<CombatSkillTreeNodeSO> visitedNodes)
    {
        if (_boundTree == null || parentNode == null || options == null || visitedNodes == null)
            return;

        IReadOnlyList<CombatSkillTreeNodeSO> allNodes = _boundTree.AllNodes;
        if (allNodes == null || allNodes.Count == 0)
            return;

        for (int i = 0; i < allNodes.Count; i++)
        {
            CombatSkillTreeNodeSO candidate = allNodes[i];
            if (candidate == null || candidate == parentNode)
                continue;
            if (!HasDirectPrerequisite(candidate, parentNode))
                continue;
            if (!visitedNodes.Add(candidate))
                continue;

            CombatBranchOptionSO option = ResolveBranchCandidateForNode(candidate);
            if (option != null && !options.Contains(option))
                options.Add(option);

            CollectDescendantBranchOptions(candidate, options, visitedNodes);
        }
    }

    private static bool HasDirectPrerequisite(CombatSkillTreeNodeSO node, CombatSkillTreeNodeSO prerequisite)
    {
        if (node == null || prerequisite == null)
            return false;

        CombatSkillTreeNodeSO[] prerequisites = node.prerequisites;
        if (prerequisites == null || prerequisites.Length == 0)
            return false;

        for (int i = 0; i < prerequisites.Length; i++)
        {
            if (prerequisites[i] == prerequisite)
                return true;
        }

        return false;
    }

    private bool CollectBranchChainRecursive(
        CombatSkillTreeNodeSO node,
        List<CombatBranchOptionSO> chain,
        HashSet<CombatSkillTreeNodeSO> visitedNodes,
        HashSet<CombatSkillTreeNodeSO> visitingNodes)
    {
        if (node == null)
            return true;
        if (visitedNodes.Contains(node))
            return true;
        if (visitingNodes.Contains(node))
            return false;

        visitingNodes.Add(node);

        CombatSkillTreeNodeSO[] prerequisites = node.prerequisites;
        if (prerequisites != null)
        {
            for (int i = 0; i < prerequisites.Length; i++)
            {
                CombatSkillTreeNodeSO prerequisite = prerequisites[i];
                if (prerequisite == null)
                    continue;
                if (!CollectBranchChainRecursive(prerequisite, chain, visitedNodes, visitingNodes))
                    return false;
            }
        }

        CombatBranchOptionSO option = ResolveBranchCandidateForNode(node);
        if (option != null && !chain.Contains(option))
            chain.Add(option);

        visitingNodes.Remove(node);
        visitedNodes.Add(node);
        return true;
    }

    private bool IsSkillSlotDoubleClick(int slotIndex)
    {
        if (slotIndex < 0 || slotIndex >= _lastSkillSlotClickTimes.Length)
            return false;

        float now = Time.unscaledTime;
        float previous = _lastSkillSlotClickTimes[slotIndex];
        _lastSkillSlotClickTimes[slotIndex] = now;
        return now - previous <= slotDoubleClickThreshold;
    }

    private bool IsComboSlotDoubleClick()
    {
        float now = Time.unscaledTime;
        float previous = _lastComboSlotClickTime;
        _lastComboSlotClickTime = now;
        return now - previous <= slotDoubleClickThreshold;
    }

    private void UpdateEquipSlot(EquipSlotUiBinding slot, string text, bool interactable)
    {
        if (slot == null)
            return;

        if (slot.nameLabel != null)
            slot.nameLabel.text = text;

        if (slot.button != null)
            slot.button.interactable = interactable;
    }

    private void UpdateSlotVisualFromSkill(EquipSlotUiBinding slot, CombatSkillSO equippedSkill)
    {
        if (slot == null)
            return;

        NodeUiBinding source = FindBindingBySkill(equippedSkill);
        ApplySlotVisualFromNode(slot, source);
    }

    private void UpdateSlotVisualFromCombo(EquipSlotUiBinding slot, CombatComboSO equippedCombo)
    {
        if (slot == null)
            return;

        NodeUiBinding source = FindBindingByCombo(equippedCombo);
        ApplySlotVisualFromNode(slot, source);
    }

    private NodeUiBinding FindBindingBySkill(CombatSkillSO skill)
    {
        if (skill == null || nodeBindings == null)
            return null;

        for (int i = 0; i < nodeBindings.Length; i++)
        {
            NodeUiBinding binding = nodeBindings[i];
            if (binding == null)
                continue;

            CombatSkillSO[] skillsFromNode = binding.node != null ? binding.node.unlockedSkills : null;
            if (skillsFromNode == null)
                continue;

            for (int j = 0; j < skillsFromNode.Length; j++)
            {
                if (skillsFromNode[j] == skill)
                    return binding;
            }
        }

        return null;
    }

    private NodeUiBinding FindBindingByCombo(CombatComboSO combo)
    {
        if (combo == null || nodeBindings == null)
            return null;

        for (int i = 0; i < nodeBindings.Length; i++)
        {
            NodeUiBinding binding = nodeBindings[i];
            if (binding == null)
                continue;

            CombatComboSO[] combosFromNode = binding.node != null ? binding.node.unlockedLightCombos : null;
            if (combosFromNode == null)
                continue;

            for (int j = 0; j < combosFromNode.Length; j++)
            {
                if (combosFromNode[j] == combo)
                    return binding;
            }
        }

        return null;
    }

    private void ApplySlotVisualFromNode(EquipSlotUiBinding slot, NodeUiBinding source)
    {
        if (slot == null)
            return;

        EnsureSlotIconLayoutCaptured(slot);

        Sprite backgroundSprite = null;
        Sprite iconSprite = null;
        RectTransform sourceIconRect = null;
        if (source != null && TryExtractNodeSlotVisualData(source, out Sprite extractedBackground, out Sprite extractedIcon, out RectTransform extractedIconRect))
        {
            backgroundSprite = extractedBackground;
            iconSprite = extractedIcon;
            sourceIconRect = extractedIconRect;
        }

        if (slot.slotBackgroundImage != null)
        {
            slot.slotBackgroundImage.sprite = backgroundSprite;
            slot.slotBackgroundImage.enabled = backgroundSprite != null;
        }

        if (slot.slotIconImage != null)
        {
            slot.slotIconImage.sprite = iconSprite;
            slot.slotIconImage.enabled = iconSprite != null;

            if (iconSprite != null && sourceIconRect != null)
                ApplySlotIconLayoutFromSource(slot, sourceIconRect);
            else
                RestoreSlotIconLayout(slot);
        }
    }

    private void EnsureSlotIconLayoutCaptured(EquipSlotUiBinding slot)
    {
        if (slot == null || slot.slotIconImage == null || slot.iconLayoutCaptured)
            return;

        RectTransform iconRect = slot.slotIconImage.rectTransform;
        if (iconRect == null)
            return;

        slot.defaultIconAnchoredPosition = iconRect.anchoredPosition;
        slot.defaultIconLocalScale = iconRect.localScale;
        slot.iconLayoutCaptured = true;
    }

    private static void ApplySlotIconLayoutFromSource(EquipSlotUiBinding slot, RectTransform sourceIconRect)
    {
        if (slot == null || slot.slotIconImage == null || sourceIconRect == null)
            return;

        RectTransform targetIconRect = slot.slotIconImage.rectTransform;
        if (targetIconRect == null)
            return;

        // Copy the icon's visual offset and scale from node icon to slot icon.
        targetIconRect.anchoredPosition = sourceIconRect.anchoredPosition;
        targetIconRect.localScale = sourceIconRect.localScale;
    }

    private static void RestoreSlotIconLayout(EquipSlotUiBinding slot)
    {
        if (slot == null || slot.slotIconImage == null || !slot.iconLayoutCaptured)
            return;

        RectTransform iconRect = slot.slotIconImage.rectTransform;
        if (iconRect == null)
            return;

        iconRect.anchoredPosition = slot.defaultIconAnchoredPosition;
        iconRect.localScale = slot.defaultIconLocalScale;
    }

    private static bool TryExtractNodeSlotVisualData(
        NodeUiBinding binding,
        out Sprite backgroundSprite,
        out Sprite iconSprite,
        out RectTransform iconRect)
    {
        backgroundSprite = null;
        iconSprite = null;
        iconRect = null;

        if (binding == null || binding.onHighVisual == null)
            return false;

        Image backgroundImage = binding.onHighVisual.GetComponent<Image>();
        if (backgroundImage != null)
            backgroundSprite = backgroundImage.sprite;

        Image iconImage = FindIconImageUnder(binding.onHighVisual.transform);
        if (iconImage != null)
        {
            iconSprite = iconImage.sprite;
            iconRect = iconImage.rectTransform;
        }

        return backgroundSprite != null || iconSprite != null;
    }

    private static Image FindIconImageUnder(Transform root)
    {
        if (root == null)
            return null;

        Image[] images = root.GetComponentsInChildren<Image>(true);
        Image fallback = null;

        for (int i = 0; i < images.Length; i++)
        {
            Image image = images[i];
            if (image == null || image.transform == root)
                continue;

            if (fallback == null)
                fallback = image;

            string nodeName = image.gameObject.name;
            if (!string.IsNullOrEmpty(nodeName) &&
                nodeName.IndexOf("icon", StringComparison.OrdinalIgnoreCase) >= 0)
            {
                return image;
            }
        }

        return fallback;
    }

    private static void SetActive(GameObject target, bool active)
    {
        if (target != null && target.activeSelf != active)
            target.SetActive(active);
    }

    private static string GetNodeName(CombatSkillTreeNodeSO node)
    {
        if (node == null)
            return GameLocalizationService.Instance.Get("skilltree.fallback.node", "Node");
        return node.GetDisplayName();
    }

    private static string GetSkillName(CombatSkillSO skill)
    {
        if (skill == null)
            return GameLocalizationService.Instance.Get("skilltree.fallback.skill", "Skill");
        return skill.GetDisplayName();
    }

    private static string GetBranchName(CombatBranchOptionSO option)
    {
        if (option == null)
            return GameLocalizationService.Instance.Get("skilltree.fallback.branch", "Branch");
        return option.GetDisplayName();
    }

    private void SetStatus(string message)
    {
        if (string.IsNullOrWhiteSpace(message))
            return;

        Debug.Log("[SkillTreeUI] " + message.Trim(), this);
    }

    private void OnLanguageChanged(GameLanguage _)
    {
        RefreshAll();
    }

    private static string GetComboName(CombatComboSO combo)
    {
        return combo != null ? combo.GetDisplayName() : GameLocalizationService.Instance.Get("page.combo", "Combo");
    }

    private static string Localize(string key, string fallback)
    {
        return GameLocalizationService.Instance.Get(key, fallback);
    }

    private static string LocalizeFormat(string key, string fallback, params object[] args)
    {
        return GameLocalizationService.Instance.Format(key, fallback, args);
    }

    private void OnValidate()
    {
        // Keep equip buttons hidden in editor so hover behavior is consistent at runtime.
        ResolveNodeBindings(logErrors: false);
        ResolveLineBindings(logErrors: false);

        if (nodeBindings == null)
            return;

        for (int i = 0; i < nodeBindings.Length; i++)
        {
            NodeUiBinding binding = nodeBindings[i];
            if (binding == null || binding.equipButton == null)
                continue;
            binding.equipButton.gameObject.SetActive(false);
        }
    }
}
