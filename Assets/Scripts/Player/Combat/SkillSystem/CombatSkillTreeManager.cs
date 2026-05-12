using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class CombatSkillTreeManager : MonoBehaviour
{
    private sealed class NodeEntry
    {
        public CombatSkillTreeNodeSO Node;
        public CombatSkillTreeSO Tree;
    }

    [SerializeField] private CombatController combat;
    [SerializeField] private PlayerSkillManager skillManager;
    [SerializeField] private CombatSkillTreeSO[] trees;

    [Header("State Policy")]
    [SerializeField] private bool autoUnlockDefaultNodes = true;
    [SerializeField] private bool autoLoadStateFromSelectedSlot = true;
    [SerializeField] private bool autoSaveStateToSelectedSlot = true;
    [SerializeField] private bool restrictEquipToTreeUnlocks = true;
    [SerializeField] private bool treatUnconfiguredAssetsAsUnlocked = true;

    [Header("Editable Runtime State")]
    [SerializeField] private List<string> unlockedNodeIds = new();
    [SerializeField] private List<string> equippedOptionIds = new();

    public event Action TreeStateChanged;

    public IReadOnlyList<CombatSkillTreeSO> Trees => trees;
    public IReadOnlyList<CombatSkillTreeNodeSO> AllNodes => _allNodesList;
    public IReadOnlyList<CombatBranchOptionSO> AllBranchOptions => _allOptionsList;
    public IReadOnlyList<string> UnlockedNodeIds => unlockedNodeIds;
    public IReadOnlyList<string> EquippedOptionIds => equippedOptionIds;
    public IReadOnlyList<CombatSkillSO> UnlockedSkills => _unlockedSkillsList;
    public IReadOnlyList<CombatComboSO> UnlockedLightCombos => _unlockedCombosList;
    public IReadOnlyList<CombatBranchOptionSO> UnlockedBranchOptions => _unlockedOptionsList;

    private readonly Dictionary<string, NodeEntry> _nodesById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, CombatBranchOptionSO> _optionsById = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _optionOwnerNodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<string>> _nodeOwnedOptionIds = new(StringComparer.Ordinal);
    private readonly HashSet<string> _alwaysUnlockedOptionIds = new(StringComparer.Ordinal);

    private readonly HashSet<string> _unlockedNodeSet = new(StringComparer.Ordinal);
    private readonly HashSet<string> _equippedOptionSet = new(StringComparer.Ordinal);
    private readonly HashSet<string> _unlockedOptionSet = new(StringComparer.Ordinal);
    private readonly HashSet<string> _desiredRuntimeTagSet = new(StringComparer.Ordinal);
    private readonly HashSet<string> _appliedRuntimeTagSet = new(StringComparer.Ordinal);

    private readonly HashSet<CombatSkillSO> _knownTreeSkills = new();
    private readonly HashSet<CombatComboSO> _knownTreeCombos = new();
    private readonly HashSet<CombatSkillSO> _unlockedSkillSet = new();
    private readonly HashSet<CombatComboSO> _unlockedComboSet = new();

    private readonly List<CombatSkillTreeNodeSO> _allNodesList = new();
    private readonly List<CombatBranchOptionSO> _allOptionsList = new();
    private readonly List<CombatSkillSO> _unlockedSkillsList = new();
    private readonly List<CombatComboSO> _unlockedCombosList = new();
    private readonly List<CombatBranchOptionSO> _unlockedOptionsList = new();

    private readonly List<string> _tempIds = new();
    private bool _initialized;
    private bool _isInitializing;
    private bool _isApplyingState;
    private InventoryService _boundInventory;

    private void Awake()
    {
        InitializeIfNeeded();
    }

    private void OnEnable()
    {
        BindInventoryService(ResolveInventoryService());
    }

    private void OnDisable()
    {
        BindInventoryService(null);
    }

    private void LateUpdate()
    {
        if (!_initialized || _desiredRuntimeTagSet.Count == 0)
            return;

        if (combat == null)
            combat = ResolveCombatController();
        if (combat == null || combat.Context == null)
            return;

        foreach (string tag in _desiredRuntimeTagSet)
        {
            if (combat.HasRuntimeTag(tag))
                continue;

            ApplyRuntimeTags();
            break;
        }
    }

    public void RebuildDefinitions()
    {
        InitializeIfNeeded();
        RebuildDefinitionIndex();
        ApplyState(notifyStateChanged: true, saveState: true);
    }

    public bool IsNodeUnlocked(string nodeId)
    {
        InitializeIfNeeded();
        string id = NormalizeId(nodeId);
        return !string.IsNullOrEmpty(id) && _unlockedNodeSet.Contains(id);
    }

    public bool IsNodeUnlocked(CombatSkillTreeNodeSO node)
    {
        if (node == null)
            return false;
        return IsNodeUnlocked(node.nodeId);
    }

    public bool CanUnlockNode(string nodeId, out string reason)
    {
        InitializeIfNeeded();

        string id = NormalizeId(nodeId);
        if (string.IsNullOrEmpty(id))
        {
            reason = Localize("skilltree.reason.node_id_empty", "Node id is empty.");
            return false;
        }

        if (!_nodesById.TryGetValue(id, out NodeEntry entry) || entry.Node == null)
        {
            reason = LocalizeFormat(
                "skilltree.reason.node_missing_format",
                "Node '{0}' does not exist in current trees.",
                id);
            return false;
        }

        if (_unlockedNodeSet.Contains(id))
        {
            reason = Localize("skilltree.reason.node_already_unlocked", "Node already unlocked.");
            return false;
        }

        CombatSkillTreeNodeSO[] prerequisites = entry.Node.prerequisites;
        if (prerequisites != null)
        {
            for (int i = 0; i < prerequisites.Length; i++)
            {
                CombatSkillTreeNodeSO prerequisite = prerequisites[i];
                if (prerequisite == null)
                    continue;

                string prerequisiteId = NormalizeId(prerequisite.nodeId);
                if (string.IsNullOrEmpty(prerequisiteId))
                    continue;

                if (_unlockedNodeSet.Contains(prerequisiteId))
                    continue;

                string prerequisiteName = !string.IsNullOrWhiteSpace(prerequisite.GetDisplayName())
                    ? prerequisite.GetDisplayName()
                    : prerequisiteId;
                reason = LocalizeFormat(
                    "skilltree.reason.missing_prerequisite_format",
                    "Missing prerequisite '{0}'.",
                    prerequisiteName);
                return false;
            }
        }

        string requiredPermitId = NormalizeId(entry.Node.requiredPermitId);
        if (!string.IsNullOrEmpty(requiredPermitId))
        {
            InventoryService inventory = ResolveInventoryService();
            if (inventory == null || !inventory.HasPermit(requiredPermitId))
            {
                string permitLabel = inventory != null
                    ? inventory.GetPermitRequirementLabel(requiredPermitId)
                    : requiredPermitId;
                reason = LocalizeFormat(
                    "skilltree.reason.missing_requirement_format",
                    "Missing requirement '{0}'.",
                    permitLabel);
                return false;
            }
        }

        reason = string.Empty;
        return true;
    }

    public bool CanUnlockNode(CombatSkillTreeNodeSO node, out string reason)
    {
        if (node == null)
        {
            reason = Localize("skilltree.reason.node_null", "Node is null.");
            return false;
        }

        return CanUnlockNode(node.nodeId, out reason);
    }

    public bool UnlockNode(string nodeId)
    {
        InitializeIfNeeded();
        if (!CanUnlockNode(nodeId, out _))
            return false;

        string id = NormalizeId(nodeId);
        if (!_unlockedNodeSet.Add(id))
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public bool UnlockNode(CombatSkillTreeNodeSO node)
    {
        if (node == null)
            return false;
        return UnlockNode(node.nodeId);
    }

    public bool LockNode(string nodeId, bool lockDependentsRecursively = true)
    {
        InitializeIfNeeded();

        string id = NormalizeId(nodeId);
        if (string.IsNullOrEmpty(id))
            return false;

        if (!_unlockedNodeSet.Remove(id))
            return false;

        if (lockDependentsRecursively)
            LockDependents(id);

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public void ResetToDefaultState()
    {
        InitializeIfNeeded();

        _unlockedNodeSet.Clear();
        _equippedOptionSet.Clear();
        ApplyState(notifyStateChanged: true, saveState: true);
    }

    public bool IsSkillUnlocked(CombatSkillSO skill)
    {
        InitializeIfNeeded();

        if (skill == null || !restrictEquipToTreeUnlocks)
            return true;

        if (_unlockedSkillSet.Contains(skill))
            return true;

        return treatUnconfiguredAssetsAsUnlocked && !_knownTreeSkills.Contains(skill);
    }

    public bool IsLightComboUnlocked(CombatComboSO combo)
    {
        InitializeIfNeeded();

        if (combo == null || !restrictEquipToTreeUnlocks)
            return true;

        if (_unlockedComboSet.Contains(combo))
            return true;

        return treatUnconfiguredAssetsAsUnlocked && !_knownTreeCombos.Contains(combo);
    }

    public bool IsBranchOptionUnlocked(string optionId)
    {
        InitializeIfNeeded();
        string id = NormalizeId(optionId);
        return !string.IsNullOrEmpty(id) && _unlockedOptionSet.Contains(id);
    }

    public bool IsBranchOptionUnlocked(CombatBranchOptionSO option)
    {
        if (option == null)
            return false;
        return IsBranchOptionUnlocked(option.optionId);
    }

    public bool IsBranchOptionEquipped(string optionId)
    {
        InitializeIfNeeded();
        string id = NormalizeId(optionId);
        return !string.IsNullOrEmpty(id) && _equippedOptionSet.Contains(id);
    }

    public bool IsBranchOptionEquipped(CombatBranchOptionSO option)
    {
        if (option == null)
            return false;
        return IsBranchOptionEquipped(option.optionId);
    }

    public bool EquipBranchOption(string optionId)
    {
        InitializeIfNeeded();

        string id = NormalizeId(optionId);
        if (string.IsNullOrEmpty(id))
            return false;

        if (!_optionsById.TryGetValue(id, out CombatBranchOptionSO option) || option == null)
            return false;
        if (!_unlockedOptionSet.Contains(id))
            return false;

        bool changed = false;
        string groupId = NormalizeId(option.exclusiveGroupId);
        if (!string.IsNullOrEmpty(groupId))
        {
            _tempIds.Clear();
            foreach (string equippedId in _equippedOptionSet)
            {
                if (string.Equals(equippedId, id, StringComparison.Ordinal))
                    continue;

                if (!_optionsById.TryGetValue(equippedId, out CombatBranchOptionSO equippedOption) || equippedOption == null)
                    continue;

                string equippedGroup = NormalizeId(equippedOption.exclusiveGroupId);
                if (!string.Equals(equippedGroup, groupId, StringComparison.Ordinal))
                    continue;

                _tempIds.Add(equippedId);
            }

            for (int i = 0; i < _tempIds.Count; i++)
            {
                if (_equippedOptionSet.Remove(_tempIds[i]))
                    changed = true;
            }
        }

        if (_equippedOptionSet.Add(id))
            changed = true;

        if (!changed)
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return _equippedOptionSet.Contains(id);
    }

    public bool EquipBranchOption(CombatBranchOptionSO option)
    {
        if (option == null)
            return false;
        return EquipBranchOption(option.optionId);
    }

    public bool UnequipBranchOption(string optionId)
    {
        InitializeIfNeeded();

        string id = NormalizeId(optionId);
        if (string.IsNullOrEmpty(id))
            return false;

        if (!_equippedOptionSet.Remove(id))
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public bool UnequipBranchOption(CombatBranchOptionSO option)
    {
        if (option == null)
            return false;
        return UnequipBranchOption(option.optionId);
    }

    public bool UnequipBranchGroup(string groupId)
    {
        InitializeIfNeeded();

        string normalizedGroup = NormalizeId(groupId);
        if (string.IsNullOrEmpty(normalizedGroup))
            return false;

        bool changed = false;
        _tempIds.Clear();

        foreach (string optionId in _equippedOptionSet)
        {
            if (!_optionsById.TryGetValue(optionId, out CombatBranchOptionSO option) || option == null)
                continue;

            string optionGroup = NormalizeId(option.exclusiveGroupId);
            if (!string.Equals(optionGroup, normalizedGroup, StringComparison.Ordinal))
                continue;

            _tempIds.Add(optionId);
        }

        for (int i = 0; i < _tempIds.Count; i++)
        {
            if (_equippedOptionSet.Remove(_tempIds[i]))
                changed = true;
        }

        if (!changed)
            return false;

        ApplyState(notifyStateChanged: true, saveState: true);
        return true;
    }

    public string ExportStateJson(bool prettyPrint = false)
    {
        InitializeIfNeeded();

        SyncSerializedStateFromSets();
        var data = new CombatSkillTreeStateData
        {
            unlockedNodeIds = new List<string>(unlockedNodeIds),
            equippedOptionIds = new List<string>(equippedOptionIds)
        };
        return JsonUtility.ToJson(data, prettyPrint);
    }

    public bool ImportStateJson(string json, bool notifyStateChanged = true, bool saveAfterImport = true)
    {
        InitializeIfNeeded();
        return TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport);
    }

    private bool TryImportStateJsonInternal(string json, bool notifyStateChanged, bool saveAfterImport)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        CombatSkillTreeStateData data;
        try
        {
            data = JsonUtility.FromJson<CombatSkillTreeStateData>(json);
        }
        catch
        {
            return false;
        }

        if (data == null)
            return false;

        _unlockedNodeSet.Clear();
        if (data.unlockedNodeIds != null)
        {
            for (int i = 0; i < data.unlockedNodeIds.Count; i++)
            {
                string id = NormalizeId(data.unlockedNodeIds[i]);
                if (!string.IsNullOrEmpty(id))
                    _unlockedNodeSet.Add(id);
            }
        }

        _equippedOptionSet.Clear();
        if (data.equippedOptionIds != null)
        {
            for (int i = 0; i < data.equippedOptionIds.Count; i++)
            {
                string id = NormalizeId(data.equippedOptionIds[i]);
                if (!string.IsNullOrEmpty(id))
                    _equippedOptionSet.Add(id);
            }
        }

        ApplyState(notifyStateChanged, saveAfterImport);
        return true;
    }

    public bool SaveStateToSlot(int slotIndex)
    {
        InitializeIfNeeded();

        GameSaveService saveService = GameSaveService.Instance;
        if (saveService == null)
            return false;

        saveService.SaveCombatSkillTreeStateForSlot(slotIndex, ExportStateJson(false));
        return true;
    }

    public bool SaveStateToSelectedSlot()
    {
        InitializeIfNeeded();

        GameSaveService saveService = GameSaveService.Instance;
        if (saveService == null)
            return false;

        saveService.SaveCombatSkillTreeState(ExportStateJson(false));
        return true;
    }

    public bool LoadStateFromSlot(int slotIndex, bool notifyStateChanged = true)
    {
        InitializeIfNeeded();

        GameSaveService saveService = GameSaveService.Instance;
        if (saveService == null)
            return false;

        if (!saveService.TryGetCombatSkillTreeStateForSlot(slotIndex, out string json))
            return false;

        return TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport: false);
    }

    public bool LoadStateFromSelectedSlot(bool notifyStateChanged = true)
    {
        InitializeIfNeeded();

        GameSaveService saveService = GameSaveService.Instance;
        if (saveService == null)
            return false;

        if (!saveService.TryGetCombatSkillTreeState(out string json))
            return false;

        return TryImportStateJsonInternal(json, notifyStateChanged, saveAfterImport: false);
    }

    private void InitializeIfNeeded()
    {
        if (_initialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            combat = combat != null ? combat : ResolveCombatController();
            skillManager = skillManager != null ? skillManager : ResolveSkillManager();
            BindInventoryService(ResolveInventoryService());

            RebuildDefinitionIndex();
            LoadStateFromSerializedLists();

            // Mark initialized before ApplyState/ValidateLoadout callbacks to prevent recursion.
            _initialized = true;

            bool loaded = false;
            if (autoLoadStateFromSelectedSlot)
            {
                GameSaveService saveService = GameSaveService.Instance;
                if (saveService != null && saveService.TryGetCombatSkillTreeState(out string json))
                    loaded = TryImportStateJsonInternal(json, notifyStateChanged: false, saveAfterImport: false);
            }

            if (!loaded)
                ApplyState(notifyStateChanged: false, saveState: false);
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void BindInventoryService(InventoryService inventory)
    {
        if (_boundInventory == inventory)
            return;

        if (_boundInventory != null)
            _boundInventory.InventoryChanged -= OnInventoryChanged;

        _boundInventory = inventory;

        if (_boundInventory != null)
            _boundInventory.InventoryChanged += OnInventoryChanged;
    }

    private void OnInventoryChanged()
    {
        TreeStateChanged?.Invoke();
    }

    private static InventoryService ResolveInventoryService()
    {
        return InventoryService.Instance;
    }

    private void RebuildDefinitionIndex()
    {
        _nodesById.Clear();
        _optionsById.Clear();
        _optionOwnerNodes.Clear();
        _nodeOwnedOptionIds.Clear();
        _alwaysUnlockedOptionIds.Clear();
        _knownTreeSkills.Clear();
        _knownTreeCombos.Clear();
        _allNodesList.Clear();
        _allOptionsList.Clear();

        if (trees == null)
            return;

        for (int treeIndex = 0; treeIndex < trees.Length; treeIndex++)
        {
            CombatSkillTreeSO tree = trees[treeIndex];
            if (tree == null)
                continue;

            AddKnownSkills(tree.alwaysUnlockedSkills);
            AddKnownCombos(tree.alwaysUnlockedLightCombos);
            RegisterBranchOptions(tree.alwaysUnlockedBranchOptions, ownerNodeId: null, alwaysUnlocked: true);

            CombatSkillTreeNodeSO[] nodes = tree.nodes;
            if (nodes == null)
                continue;

            for (int nodeIndex = 0; nodeIndex < nodes.Length; nodeIndex++)
            {
                CombatSkillTreeNodeSO node = nodes[nodeIndex];
                if (node == null)
                    continue;

                string nodeId = NormalizeId(node.nodeId);
                if (string.IsNullOrEmpty(nodeId) || _nodesById.ContainsKey(nodeId))
                    continue;

                _nodesById.Add(nodeId, new NodeEntry
                {
                    Node = node,
                    Tree = tree
                });
                _allNodesList.Add(node);

                AddKnownSkills(node.unlockedSkills);
                AddKnownCombos(node.unlockedLightCombos);
                RegisterBranchOptions(node.unlockedBranchOptions, ownerNodeId: nodeId, alwaysUnlocked: false);
            }
        }
    }

    private void RegisterBranchOptions(CombatBranchOptionSO[] options, string ownerNodeId, bool alwaysUnlocked)
    {
        if (options == null)
            return;

        for (int i = 0; i < options.Length; i++)
        {
            CombatBranchOptionSO option = options[i];
            if (option == null)
                continue;

            string optionId = NormalizeId(option.optionId);
            if (string.IsNullOrEmpty(optionId))
                continue;

            if (!_optionsById.ContainsKey(optionId))
            {
                _optionsById.Add(optionId, option);
                _allOptionsList.Add(option);
            }

            AddKnownSkills(option.grantedSkills);
            AddKnownCombos(option.grantedLightCombos);

            if (alwaysUnlocked)
            {
                _alwaysUnlockedOptionIds.Add(optionId);
                continue;
            }

            if (string.IsNullOrEmpty(ownerNodeId))
                continue;

            if (!_optionOwnerNodes.TryGetValue(optionId, out List<string> owners))
            {
                owners = new List<string>();
                _optionOwnerNodes.Add(optionId, owners);
            }

            bool exists = false;
            for (int ownerIndex = 0; ownerIndex < owners.Count; ownerIndex++)
            {
                if (string.Equals(owners[ownerIndex], ownerNodeId, StringComparison.Ordinal))
                {
                    exists = true;
                    break;
                }
            }

            if (!exists)
                owners.Add(ownerNodeId);

            if (!_nodeOwnedOptionIds.TryGetValue(ownerNodeId, out List<string> nodeOwnedOptions))
            {
                nodeOwnedOptions = new List<string>();
                _nodeOwnedOptionIds.Add(ownerNodeId, nodeOwnedOptions);
            }

            bool nodeOwnsOption = false;
            for (int optionIndex = 0; optionIndex < nodeOwnedOptions.Count; optionIndex++)
            {
                if (string.Equals(nodeOwnedOptions[optionIndex], optionId, StringComparison.Ordinal))
                {
                    nodeOwnsOption = true;
                    break;
                }
            }

            if (!nodeOwnsOption)
                nodeOwnedOptions.Add(optionId);
        }
    }

    private void AddKnownSkills(CombatSkillSO[] skills)
    {
        if (skills == null)
            return;

        for (int i = 0; i < skills.Length; i++)
        {
            if (skills[i] != null)
                _knownTreeSkills.Add(skills[i]);
        }
    }

    private void AddKnownCombos(CombatComboSO[] combos)
    {
        if (combos == null)
            return;

        for (int i = 0; i < combos.Length; i++)
        {
            if (combos[i] != null)
                _knownTreeCombos.Add(combos[i]);
        }
    }

    private void LoadStateFromSerializedLists()
    {
        _unlockedNodeSet.Clear();
        if (unlockedNodeIds != null)
        {
            for (int i = 0; i < unlockedNodeIds.Count; i++)
            {
                string id = NormalizeId(unlockedNodeIds[i]);
                if (!string.IsNullOrEmpty(id))
                    _unlockedNodeSet.Add(id);
            }
        }

        _equippedOptionSet.Clear();
        if (equippedOptionIds != null)
        {
            for (int i = 0; i < equippedOptionIds.Count; i++)
            {
                string id = NormalizeId(equippedOptionIds[i]);
                if (!string.IsNullOrEmpty(id))
                    _equippedOptionSet.Add(id);
            }
        }
    }

    private void ApplyState(bool notifyStateChanged, bool saveState)
    {
        if (_isApplyingState)
            return;

        _isApplyingState = true;
        try
        {
            bool changed = !IsSerializedStateSynchronized();
            changed |= SanitizeUnlockedNodes();
            changed |= RebuildDerivedUnlocksAndTags();
            SyncSerializedStateFromSets();
            ApplyRuntimeTags();

            if (skillManager == null)
                skillManager = ResolveSkillManager();
            skillManager?.ValidateLoadoutAgainstUnlocks();

            if (saveState && autoSaveStateToSelectedSlot && changed)
                SaveStateToSelectedSlot();

            if (!notifyStateChanged)
                return;

            TreeStateChanged?.Invoke();
        }
        finally
        {
            _isApplyingState = false;
        }
    }

    private bool IsSerializedStateSynchronized()
    {
        return IsIdListMatchingSet(unlockedNodeIds, _unlockedNodeSet)
            && IsIdListMatchingSet(equippedOptionIds, _equippedOptionSet);
    }

    private static bool IsIdListMatchingSet(List<string> ids, HashSet<string> set)
    {
        int setCount = set != null ? set.Count : 0;
        if (ids == null || ids.Count == 0)
            return setCount == 0;

        var normalized = new HashSet<string>(StringComparer.Ordinal);
        for (int i = 0; i < ids.Count; i++)
        {
            string id = NormalizeId(ids[i]);
            if (!string.IsNullOrEmpty(id))
                normalized.Add(id);
        }

        if (normalized.Count != setCount)
            return false;

        foreach (string id in normalized)
        {
            if (set == null || !set.Contains(id))
                return false;
        }

        return true;
    }

    private bool SanitizeUnlockedNodes()
    {
        bool changed = false;

        _tempIds.Clear();
        foreach (string nodeId in _unlockedNodeSet)
        {
            if (_nodesById.ContainsKey(nodeId))
                continue;
            _tempIds.Add(nodeId);
        }

        for (int i = 0; i < _tempIds.Count; i++)
        {
            if (_unlockedNodeSet.Remove(_tempIds[i]))
                changed = true;
        }

        if (!autoUnlockDefaultNodes)
            return changed;

        foreach (KeyValuePair<string, NodeEntry> pair in _nodesById)
        {
            if (pair.Value == null || pair.Value.Node == null || !pair.Value.Node.defaultUnlocked)
                continue;
            if (_unlockedNodeSet.Add(pair.Key))
                changed = true;
        }

        return changed;
    }

    private bool RebuildDerivedUnlocksAndTags()
    {
        _unlockedSkillSet.Clear();
        _unlockedComboSet.Clear();
        _unlockedOptionSet.Clear();
        _desiredRuntimeTagSet.Clear();

        if (trees != null)
        {
            for (int treeIndex = 0; treeIndex < trees.Length; treeIndex++)
            {
                CombatSkillTreeSO tree = trees[treeIndex];
                if (tree == null)
                    continue;

                AddSkills(tree.alwaysUnlockedSkills, _unlockedSkillSet);
                AddCombos(tree.alwaysUnlockedLightCombos, _unlockedComboSet);
                AddTags(tree.alwaysActiveRuntimeTags, _desiredRuntimeTagSet);
                AddBranchOptionIds(tree.alwaysUnlockedBranchOptions, _unlockedOptionSet);
            }
        }

        foreach (string nodeId in _unlockedNodeSet)
        {
            if (!_nodesById.TryGetValue(nodeId, out NodeEntry entry) || entry.Node == null)
                continue;

            CombatSkillTreeNodeSO node = entry.Node;
            AddSkills(node.unlockedSkills, _unlockedSkillSet);
            AddCombos(node.unlockedLightCombos, _unlockedComboSet);
            AddTags(node.passiveRuntimeTags, _desiredRuntimeTagSet);
            AddBranchOptionIds(node.unlockedBranchOptions, _unlockedOptionSet);
        }

        foreach (string optionId in _alwaysUnlockedOptionIds)
            _unlockedOptionSet.Add(optionId);

        bool changed = NormalizeEquippedOptions();

        foreach (string optionId in _equippedOptionSet)
        {
            if (!_optionsById.TryGetValue(optionId, out CombatBranchOptionSO option) || option == null)
                continue;

            AddSkills(option.grantedSkills, _unlockedSkillSet);
            AddCombos(option.grantedLightCombos, _unlockedComboSet);
            AddTags(option.grantedRuntimeTags, _desiredRuntimeTagSet);
        }

        RebuildUnlockedLists();
        return changed;
    }

    private bool NormalizeEquippedOptions()
    {
        bool changed = false;

        _tempIds.Clear();
        foreach (string optionId in _equippedOptionSet)
        {
            if (!_optionsById.ContainsKey(optionId) || !_unlockedOptionSet.Contains(optionId))
                _tempIds.Add(optionId);
        }

        for (int i = 0; i < _tempIds.Count; i++)
        {
            if (_equippedOptionSet.Remove(_tempIds[i]))
                changed = true;
        }

        changed |= ApplyDefaultEquippedNodeBranchOptions();

        if (_equippedOptionSet.Count == 0)
            return changed;

        List<string> ordered = BuildEquippedOptionEvaluationOrder();
        HashSet<string> kept = new(StringComparer.Ordinal);
        HashSet<string> usedGroups = new(StringComparer.Ordinal);

        for (int i = 0; i < ordered.Count; i++)
        {
            string optionId = ordered[i];
            if (!_equippedOptionSet.Contains(optionId))
                continue;
            if (!_optionsById.TryGetValue(optionId, out CombatBranchOptionSO option) || option == null)
                continue;

            string groupId = NormalizeId(option.exclusiveGroupId);
            if (!string.IsNullOrEmpty(groupId) && !usedGroups.Add(groupId))
            {
                changed = true;
                continue;
            }

            kept.Add(optionId);
        }

        if (!kept.SetEquals(_equippedOptionSet))
        {
            _equippedOptionSet.Clear();
            foreach (string optionId in kept)
                _equippedOptionSet.Add(optionId);
            changed = true;
        }

        changed |= NormalizeEquippedOptionsByOwnerPrerequisites();
        return changed;
    }

    private bool ApplyDefaultEquippedNodeBranchOptions()
    {
        if (_allNodesList.Count == 0 || _unlockedOptionSet.Count == 0)
            return false;

        bool changed = false;

        for (int i = 0; i < _allNodesList.Count; i++)
        {
            CombatSkillTreeNodeSO node = _allNodesList[i];
            if (node == null || !node.defaultEquipped)
                continue;

            string nodeId = NormalizeId(node.nodeId);
            if (string.IsNullOrEmpty(nodeId) || !_unlockedNodeSet.Contains(nodeId))
                continue;

            CombatBranchOptionSO[] options = node.unlockedBranchOptions;
            if (options == null || options.Length == 0)
                continue;

            for (int optionIndex = 0; optionIndex < options.Length; optionIndex++)
            {
                CombatBranchOptionSO option = options[optionIndex];
                if (option == null)
                    continue;

                string optionId = NormalizeId(option.optionId);
                if (string.IsNullOrEmpty(optionId))
                    continue;
                if (!_unlockedOptionSet.Contains(optionId))
                    continue;
                if (_equippedOptionSet.Contains(optionId))
                    continue;

                string groupId = NormalizeId(option.exclusiveGroupId);
                if (!string.IsNullOrEmpty(groupId) && HasEquippedOptionInGroup(groupId))
                    continue;

                if (_equippedOptionSet.Add(optionId))
                    changed = true;
            }
        }

        return changed;
    }

    private bool HasEquippedOptionInGroup(string groupId)
    {
        if (string.IsNullOrEmpty(groupId))
            return false;

        foreach (string equippedId in _equippedOptionSet)
        {
            if (!_optionsById.TryGetValue(equippedId, out CombatBranchOptionSO equippedOption) || equippedOption == null)
                continue;

            string equippedGroupId = NormalizeId(equippedOption.exclusiveGroupId);
            if (string.Equals(equippedGroupId, groupId, StringComparison.Ordinal))
                return true;
        }

        return false;
    }

    private bool NormalizeEquippedOptionsByOwnerPrerequisites()
    {
        if (_equippedOptionSet.Count == 0)
            return false;

        bool changed = false;
        bool removedAny;
        do
        {
            removedAny = false;
            _tempIds.Clear();

            foreach (string optionId in _equippedOptionSet)
            {
                if (HasValidEquippedOwner(optionId))
                    continue;

                _tempIds.Add(optionId);
            }

            for (int i = 0; i < _tempIds.Count; i++)
            {
                if (_equippedOptionSet.Remove(_tempIds[i]))
                {
                    changed = true;
                    removedAny = true;
                }
            }
        } while (removedAny);

        return changed;
    }

    private bool HasValidEquippedOwner(string optionId)
    {
        if (!_optionOwnerNodes.TryGetValue(optionId, out List<string> owners) || owners == null || owners.Count == 0)
            return true;

        for (int i = 0; i < owners.Count; i++)
        {
            if (AreOwnerPrerequisitesSatisfied(owners[i]))
                return true;
        }

        return false;
    }

    private bool AreOwnerPrerequisitesSatisfied(string ownerNodeId)
    {
        string normalizedOwnerId = NormalizeId(ownerNodeId);
        if (string.IsNullOrEmpty(normalizedOwnerId))
            return true;

        if (!_nodesById.TryGetValue(normalizedOwnerId, out NodeEntry ownerEntry) || ownerEntry == null || ownerEntry.Node == null)
            return false;

        CombatSkillTreeNodeSO[] prerequisites = ownerEntry.Node.prerequisites;
        if (prerequisites == null || prerequisites.Length == 0)
            return true;

        for (int i = 0; i < prerequisites.Length; i++)
        {
            CombatSkillTreeNodeSO prerequisiteNode = prerequisites[i];
            if (prerequisiteNode == null)
                continue;

            string prerequisiteId = NormalizeId(prerequisiteNode.nodeId);
            if (string.IsNullOrEmpty(prerequisiteId))
                continue;

            if (!NodeHasBranchOptions(prerequisiteId))
                continue;

            if (!HasAnyBranchOptionEquipped(prerequisiteId))
                return false;
        }

        return true;
    }

    private bool NodeHasBranchOptions(string nodeId)
    {
        if (string.IsNullOrEmpty(nodeId))
            return false;

        return _nodeOwnedOptionIds.TryGetValue(nodeId, out List<string> optionIds)
            && optionIds != null
            && optionIds.Count > 0;
    }

    private bool HasAnyBranchOptionEquipped(string nodeId)
    {
        if (!_nodeOwnedOptionIds.TryGetValue(nodeId, out List<string> optionIds) || optionIds == null)
            return false;

        for (int i = 0; i < optionIds.Count; i++)
        {
            if (_equippedOptionSet.Contains(optionIds[i]))
                return true;
        }

        return false;
    }

    private List<string> BuildEquippedOptionEvaluationOrder()
    {
        var ordered = new List<string>();

        if (equippedOptionIds != null)
        {
            for (int i = 0; i < equippedOptionIds.Count; i++)
            {
                string id = NormalizeId(equippedOptionIds[i]);
                if (string.IsNullOrEmpty(id))
                    continue;
                if (!_equippedOptionSet.Contains(id))
                    continue;
                if (ordered.Contains(id))
                    continue;
                ordered.Add(id);
            }
        }

        foreach (string id in _equippedOptionSet)
        {
            if (!ordered.Contains(id))
                ordered.Add(id);
        }

        return ordered;
    }

    private void RebuildUnlockedLists()
    {
        _unlockedSkillsList.Clear();
        foreach (CombatSkillSO skill in _unlockedSkillSet)
            _unlockedSkillsList.Add(skill);

        _unlockedCombosList.Clear();
        foreach (CombatComboSO combo in _unlockedComboSet)
            _unlockedCombosList.Add(combo);

        _unlockedOptionsList.Clear();
        foreach (string optionId in _unlockedOptionSet)
        {
            if (_optionsById.TryGetValue(optionId, out CombatBranchOptionSO option) && option != null)
                _unlockedOptionsList.Add(option);
        }
    }

    private void SyncSerializedStateFromSets()
    {
        if (unlockedNodeIds == null)
            unlockedNodeIds = new List<string>();
        if (equippedOptionIds == null)
            equippedOptionIds = new List<string>();

        unlockedNodeIds.Clear();
        foreach (string nodeId in _unlockedNodeSet)
            unlockedNodeIds.Add(nodeId);
        unlockedNodeIds.Sort(StringComparer.Ordinal);

        equippedOptionIds.Clear();
        foreach (string optionId in _equippedOptionSet)
            equippedOptionIds.Add(optionId);
        equippedOptionIds.Sort(StringComparer.Ordinal);
    }

    private void ApplyRuntimeTags()
    {
        if (combat == null)
            combat = ResolveCombatController();
        if (combat == null || combat.Context == null)
            return;

        _tempIds.Clear();
        foreach (string appliedTag in _appliedRuntimeTagSet)
        {
            if (_desiredRuntimeTagSet.Contains(appliedTag))
                continue;
            _tempIds.Add(appliedTag);
        }

        for (int i = 0; i < _tempIds.Count; i++)
        {
            string tag = _tempIds[i];
            combat.RemoveRuntimeTag(tag);
            _appliedRuntimeTagSet.Remove(tag);
        }

        foreach (string desiredTag in _desiredRuntimeTagSet)
        {
            if (_appliedRuntimeTagSet.Contains(desiredTag) && combat.HasRuntimeTag(desiredTag))
                continue;

            combat.AddRuntimeTag(desiredTag);
            _appliedRuntimeTagSet.Add(desiredTag);
        }
    }

    private void LockDependents(string lockedNodeId)
    {
        bool changed = true;
        while (changed)
        {
            changed = false;
            _tempIds.Clear();

            foreach (string unlockedId in _unlockedNodeSet)
            {
                if (string.Equals(unlockedId, lockedNodeId, StringComparison.Ordinal))
                    continue;
                if (!_nodesById.TryGetValue(unlockedId, out NodeEntry entry) || entry.Node == null)
                    continue;

                CombatSkillTreeNodeSO[] prerequisites = entry.Node.prerequisites;
                if (prerequisites == null || prerequisites.Length == 0)
                    continue;

                for (int i = 0; i < prerequisites.Length; i++)
                {
                    CombatSkillTreeNodeSO prerequisite = prerequisites[i];
                    if (prerequisite == null)
                        continue;

                    string prerequisiteId = NormalizeId(prerequisite.nodeId);
                    if (!string.Equals(prerequisiteId, lockedNodeId, StringComparison.Ordinal))
                        continue;

                    _tempIds.Add(unlockedId);
                    break;
                }
            }

            for (int i = 0; i < _tempIds.Count; i++)
            {
                if (_unlockedNodeSet.Remove(_tempIds[i]))
                    changed = true;
            }
        }
    }

    private CombatController ResolveCombatController()
    {
        CombatController resolved = GetComponentInParent<CombatController>();
        if (resolved != null)
            return resolved;
        return GetComponent<CombatController>();
    }

    private PlayerSkillManager ResolveSkillManager()
    {
        PlayerSkillManager resolved = GetComponentInParent<PlayerSkillManager>();
        if (resolved != null)
            return resolved;
        return GetComponent<PlayerSkillManager>();
    }

    private static void AddSkills(CombatSkillSO[] skills, HashSet<CombatSkillSO> target)
    {
        if (skills == null || target == null)
            return;

        for (int i = 0; i < skills.Length; i++)
        {
            CombatSkillSO skill = skills[i];
            if (skill != null)
                target.Add(skill);
        }
    }

    private static void AddCombos(CombatComboSO[] combos, HashSet<CombatComboSO> target)
    {
        if (combos == null || target == null)
            return;

        for (int i = 0; i < combos.Length; i++)
        {
            CombatComboSO combo = combos[i];
            if (combo != null)
                target.Add(combo);
        }
    }

    private static void AddTags(string[] tags, HashSet<string> target)
    {
        if (tags == null || target == null)
            return;

        for (int i = 0; i < tags.Length; i++)
        {
            string tag = NormalizeId(tags[i]);
            if (!string.IsNullOrEmpty(tag))
                target.Add(tag);
        }
    }

    private static void AddBranchOptionIds(CombatBranchOptionSO[] options, HashSet<string> target)
    {
        if (options == null || target == null)
            return;

        for (int i = 0; i < options.Length; i++)
        {
            CombatBranchOptionSO option = options[i];
            if (option == null)
                continue;

            string optionId = NormalizeId(option.optionId);
            if (!string.IsNullOrEmpty(optionId))
                target.Add(optionId);
        }
    }

    private static string NormalizeId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;
        return raw.Trim();
    }

    private static string Localize(string key, string fallback)
    {
        if (!Application.isPlaying)
            return fallback;

        return GameLocalizationService.Instance.Get(key, fallback);
    }

    private static string LocalizeFormat(string key, string fallback, params object[] args)
    {
        if (!Application.isPlaying)
            return string.Format(fallback, args ?? Array.Empty<object>());

        return GameLocalizationService.Instance.Format(key, fallback, args);
    }
}
