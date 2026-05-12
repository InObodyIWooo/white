using System;
using System.Collections.Generic;
using UnityEngine;

public sealed class PlayerSkillManager : MonoBehaviour
{
    [SerializeField] private CombatController combat;
    [SerializeField] private CombatEntryController combatEntries;
    [SerializeField] private CombatSkillSO[] allSkills;
    [SerializeField] private CombatComboSO[] allCombos;
    [SerializeField] private CombatSkillSO equippedSkill1;
    [SerializeField] private CombatSkillSO equippedSkill2;
    [SerializeField] private CombatComboSO equippedCombo;
    [SerializeField] private GuardResolver guardResolver;
    [SerializeField] private GuardMeterBank guardMeterBank;
    [SerializeField] private CombatSkillTreeManager skillTreeManager;

    public event Action SkillsChanged;//ui

    public IReadOnlyList<CombatSkillSO> AllSkills => allSkills;
    public IReadOnlyList<CombatComboSO> AllLightCombos => allCombos;
    public CombatSkillSO EquippedSkill1 => equippedSkill1;
    public CombatSkillSO EquippedSkill2 => equippedSkill2;
    public CombatComboSO EquippedLightCombo => equippedCombo;

    private CombatSkillTreeManager _boundSkillTreeManager;
    private CombatSkillSO _defaultEquippedSkill1;
    private CombatSkillSO _defaultEquippedSkill2;
    private CombatComboSO _defaultEquippedCombo;
    private bool _defaultsCaptured;
    private bool _suppressLoadoutPersistence;

    private void Awake()
    {
        if (combat == null)
            combat = GetComponentInParent<CombatController>();
        if (combat == null)
            combat = GetComponent<CombatController>();
        if (combatEntries == null)
            combatEntries = GetComponentInParent<CombatEntryController>();
        if (combatEntries == null)
            combatEntries = GetComponent<CombatEntryController>();
        if (guardResolver == null)
            guardResolver = GetComponentInChildren<GuardResolver>(true);
        if (guardMeterBank == null)
            guardMeterBank = GetComponentInChildren<GuardMeterBank>(true);
        if (skillTreeManager == null)
            skillTreeManager = ResolveSkillTreeManager();

        WarnDuplicateSkillIds();
        CaptureDefaultsIfNeeded();
        ApplyLoadout();
    }

    private void OnEnable()
    {
        if (combatEntries == null)
            combatEntries = GetComponentInParent<CombatEntryController>();
        if (combatEntries == null)
            combatEntries = GetComponent<CombatEntryController>();
        if (skillTreeManager == null)
            skillTreeManager = ResolveSkillTreeManager();
        BindSkillTreeManager(skillTreeManager);
        if (combatEntries != null)
            combatEntries.EntriesChanged += OnEntrySourcesChanged;
        UpdateGuardAvailability();
        ValidateLoadoutAgainstUnlocks();
    }

    private void OnDisable()
    {
        if (combatEntries != null)
            combatEntries.EntriesChanged -= OnEntrySourcesChanged;
        BindSkillTreeManager(null);
    }

    public void EquipSkill1(CombatSkillSO skill)
    {
        if (!CanEquipSkill(skill))
            return;
        equippedSkill1 = skill;
        ApplyLoadout();
    }

    public void EquipSkill2(CombatSkillSO skill)
    {
        if (!CanEquipSkill(skill))
            return;
        equippedSkill2 = skill;
        ApplyLoadout();
    }

    public void EquipSkill(int slotIndex, CombatSkillSO skill)
    {
        if (slotIndex == 0)
            EquipSkill1(skill);
        else if (slotIndex == 1)
            EquipSkill2(skill);
    }

    public void EquipLightCombo(CombatComboSO combo)
    {
        if (!CanEquipLightCombo(combo))
            return;
        equippedCombo = combo;
        ApplyLoadout();
    }

    public void UnequipSkill(int slotIndex)
    {
        EquipSkill(slotIndex, null);
    }

    public void ResetLoadoutToDefaults(bool saveAfterReset = true)
    {
        CaptureDefaultsIfNeeded();

        equippedSkill1 = _defaultEquippedSkill1;
        equippedSkill2 = _defaultEquippedSkill2;
        equippedCombo = _defaultEquippedCombo;
        ValidateLoadoutAgainstUnlocks();

        bool previousSuppress = _suppressLoadoutPersistence;
        _suppressLoadoutPersistence = true;
        try
        {
            ApplyLoadout();
        }
        finally
        {
            _suppressLoadoutPersistence = previousSuppress;
        }

        if (saveAfterReset)
            SaveLoadoutToSelectedSlot();
    }

    public bool IsEquipped(CombatSkillSO skill)
    {
        if (skill == null) return false;
        return skill == equippedSkill1 || skill == equippedSkill2;
    }

    public bool CanEquipSkill(CombatSkillSO skill)
    {
        CombatSkillTreeManager tree = skillTreeManager;
        if (tree == null || skill == null)
            return true;
        return tree.IsSkillUnlocked(skill);
    }

    public bool CanEquipLightCombo(CombatComboSO combo)
    {
        CombatSkillTreeManager tree = skillTreeManager;
        if (tree == null || combo == null)
            return true;
        return tree.IsLightComboUnlocked(combo);
    }

    public void ValidateLoadoutAgainstUnlocks()
    {
        bool changed = false;

        if (!CanEquipSkill(equippedSkill1))
        {
            equippedSkill1 = null;
            changed = true;
        }

        if (!CanEquipSkill(equippedSkill2))
        {
            equippedSkill2 = null;
            changed = true;
        }

        if (!CanEquipLightCombo(equippedCombo))
        {
            equippedCombo = null;
            changed = true;
        }

        if (changed)
            ApplyLoadout();
    }

    public bool SaveLoadoutToSelectedSlot()
    {
        return true;
    }

    public bool LoadLoadoutFromSelectedSlot(bool applyIfFound = true)
    {
        return false;
    }

    public string ExportLoadoutJson(bool prettyPrint = false)
    {
        var data = new CombatLoadoutStateData
        {
            equippedSkill1Id = BuildSkillStateId(equippedSkill1),
            equippedSkill2Id = BuildSkillStateId(equippedSkill2),
            equippedComboId = BuildComboStateId(equippedCombo)
        };
        return JsonUtility.ToJson(data, prettyPrint);
    }

    public bool ImportLoadoutJson(string json, bool applyAfterImport = true, bool saveAfterImport = true)
    {
        if (string.IsNullOrWhiteSpace(json))
            return false;

        CombatLoadoutStateData data;
        try
        {
            data = JsonUtility.FromJson<CombatLoadoutStateData>(json);
        }
        catch
        {
            return false;
        }

        if (data == null)
            return false;

        CombatSkillSO previousSkill1 = equippedSkill1;
        CombatSkillSO previousSkill2 = equippedSkill2;
        CombatComboSO previousCombo = equippedCombo;

        CombatSkillSO resolvedSkill1 = ResolveSkillByStateId(data.equippedSkill1Id);
        CombatSkillSO resolvedSkill2 = ResolveSkillByStateId(data.equippedSkill2Id);
        CombatComboSO resolvedCombo = ResolveComboByStateId(data.equippedComboId);

        equippedSkill1 = resolvedSkill1 != null || string.IsNullOrWhiteSpace(data.equippedSkill1Id)
            ? resolvedSkill1
            : previousSkill1;
        equippedSkill2 = resolvedSkill2 != null || string.IsNullOrWhiteSpace(data.equippedSkill2Id)
            ? resolvedSkill2
            : previousSkill2;
        equippedCombo = resolvedCombo != null || string.IsNullOrWhiteSpace(data.equippedComboId)
            ? resolvedCombo
            : previousCombo;

        if (!string.IsNullOrWhiteSpace(data.equippedSkill1Id) && resolvedSkill1 == null)
            Debug.LogWarning($"[PlayerSkillManager] Could not resolve saved Skill1 id '{data.equippedSkill1Id}'.", this);
        if (!string.IsNullOrWhiteSpace(data.equippedSkill2Id) && resolvedSkill2 == null)
            Debug.LogWarning($"[PlayerSkillManager] Could not resolve saved Skill2 id '{data.equippedSkill2Id}'.", this);
        if (!string.IsNullOrWhiteSpace(data.equippedComboId) && resolvedCombo == null)
            Debug.LogWarning($"[PlayerSkillManager] Could not resolve saved Combo id '{data.equippedComboId}'.", this);

        ValidateLoadoutAgainstUnlocks();

        if (applyAfterImport)
        {
            bool previousSuppress = _suppressLoadoutPersistence;
            _suppressLoadoutPersistence = true;
            try
            {
                ApplyLoadout();
            }
            finally
            {
                _suppressLoadoutPersistence = previousSuppress;
            }
        }

        if (saveAfterImport)
            SaveLoadoutToSelectedSlot();

        return true;
    }

    public void SetSkillTreeManager(CombatSkillTreeManager treeManager)
    {
        skillTreeManager = treeManager;
        if (!isActiveAndEnabled)
            return;

        BindSkillTreeManager(skillTreeManager);
        ValidateLoadoutAgainstUnlocks();
    }

    private void ApplyLoadout()
    {
        combat?.SetSkills(equippedSkill1, equippedSkill2);
        combat?.SetCombo(equippedCombo);
        UpdateGuardAvailability();
        SkillsChanged?.Invoke();

    }

    private void UpdateGuardAvailability()
    {
        bool guardEnabled = IsGuardSkill(equippedSkill1, CombatSkillSlot.Slot1) ||
                            IsGuardSkill(equippedSkill2, CombatSkillSlot.Slot2);
        if (guardResolver != null)
            guardResolver.enabled = guardEnabled;
        if (guardMeterBank != null)
            guardMeterBank.enabled = guardEnabled;

        if (!guardEnabled || guardMeterBank == null)
            return;

        EnsureGuardMeterInitialized(equippedSkill1, CombatSkillSlot.Slot1);
        EnsureGuardMeterInitialized(equippedSkill2, CombatSkillSlot.Slot2);
    }

    private bool IsGuardSkill(CombatSkillSO skill, CombatSkillSlot slot)
    {
        GuardFeatureSO guardFeature = ResolveGuardFeature(skill, slot);
        if (guardFeature == null || !guardFeature.HasGuardProfile)
            return false;

        CombatActionSO start = skill.action;
        if (start == null && skill.combo != null && skill.combo.actions != null && skill.combo.actions.Length > 0)
            start = skill.combo.actions[0];
        if (start == null && skill.starterNode != null)
            start = skill.starterNode.action;
        if (start == null && skill.groundAttackStarterNode != null)
            start = skill.groundAttackStarterNode.action;
        if (start == null && skill.airAttackStarterNode != null)
            start = skill.airAttackStarterNode.action;
        return start != null && start.actionType == CombatActionType.Block;
    }

    private void EnsureGuardMeterInitialized(CombatSkillSO skill, CombatSkillSlot slot)
    {
        if (!IsGuardSkill(skill, slot))
            return;

        GuardFeatureSO guardFeature = ResolveGuardFeature(skill, slot);
        if (guardFeature == null || !guardFeature.HasGuardProfile)
            return;

        guardMeterBank.EnsureMeter(
            guardFeature.ResolveMeterKey(skill),
            guardFeature.GuardMeterProfile,
            guardFeature.ResetGuardMeterOnInitialize);
    }

    private GuardFeatureSO ResolveGuardFeature(CombatSkillSO skill, CombatSkillSlot slot)
    {
        if (skill == null)
            return null;

        GuardFeatureSO baseFeature = GuardFeatureSO.FindOnSkill(skill);
        if (baseFeature != null)
            return baseFeature;

        if (combatEntries == null)
            return null;

        combatEntries.TryFindGrantedFeature(skill, slot, out GuardFeatureSO grantedFeature);
        return grantedFeature;
    }

    private CombatSkillTreeManager ResolveSkillTreeManager()
    {
        CombatSkillTreeManager resolved = GetComponentInParent<CombatSkillTreeManager>();
        if (resolved != null)
            return resolved;
        return GetComponent<CombatSkillTreeManager>();
    }

    private void BindSkillTreeManager(CombatSkillTreeManager tree)
    {
        if (_boundSkillTreeManager == tree)
            return;

        if (_boundSkillTreeManager != null)
            _boundSkillTreeManager.TreeStateChanged -= OnSkillTreeStateChanged;

        _boundSkillTreeManager = tree;
        if (_boundSkillTreeManager != null)
            _boundSkillTreeManager.TreeStateChanged += OnSkillTreeStateChanged;
    }

    private void OnSkillTreeStateChanged()
    {
        ValidateLoadoutAgainstUnlocks();
    }

    private void OnEntrySourcesChanged()
    {
        UpdateGuardAvailability();
    }

    private CombatSkillSO ResolveSkillByStateId(string id)
    {
        string normalized = NormalizeId(id);
        if (string.IsNullOrEmpty(normalized) || allSkills == null)
            return null;

        for (int i = 0; i < allSkills.Length; i++)
        {
            CombatSkillSO skill = allSkills[i];
            if (skill == null)
                continue;

            string skillId = NormalizeId(skill.skillId);
            if (string.Equals(skillId, normalized, StringComparison.Ordinal))
                return skill;

            string fallbackName = NormalizeId(skill.name);
            if (string.Equals(fallbackName, normalized, StringComparison.Ordinal))
                return skill;
        }

        return null;
    }

    private CombatComboSO ResolveComboByStateId(string id)
    {
        string normalized = NormalizeId(id);
        if (string.IsNullOrEmpty(normalized) || allCombos == null)
            return null;

        for (int i = 0; i < allCombos.Length; i++)
        {
            CombatComboSO combo = allCombos[i];
            if (combo == null)
                continue;

            string comboName = NormalizeId(combo.name);
            if (string.Equals(comboName, normalized, StringComparison.Ordinal))
                return combo;
        }

        return null;
    }

    private void CaptureDefaultsIfNeeded()
    {
        if (_defaultsCaptured)
            return;

        _defaultEquippedSkill1 = equippedSkill1;
        _defaultEquippedSkill2 = equippedSkill2;
        _defaultEquippedCombo = equippedCombo;
        _defaultsCaptured = true;
    }

    private static string BuildSkillStateId(CombatSkillSO skill)
    {
        if (skill == null)
            return string.Empty;

        string skillId = NormalizeId(skill.skillId);
        if (!string.IsNullOrEmpty(skillId))
            return skillId;

        return NormalizeId(skill.name);
    }

    private static string BuildComboStateId(CombatComboSO combo)
    {
        if (combo == null)
            return string.Empty;
        return NormalizeId(combo.name);
    }

    private static string NormalizeId(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return string.Empty;
        return raw.Trim();
    }

    private void WarnDuplicateSkillIds()
    {
        if (allSkills == null || allSkills.Length == 0)
            return;

        var firstById = new Dictionary<string, CombatSkillSO>(StringComparer.Ordinal);
        for (int i = 0; i < allSkills.Length; i++)
        {
            CombatSkillSO skill = allSkills[i];
            if (skill == null)
                continue;

            string id = NormalizeId(skill.skillId);
            if (string.IsNullOrEmpty(id))
                continue;

            if (!firstById.TryGetValue(id, out CombatSkillSO first))
            {
                firstById.Add(id, skill);
                continue;
            }

            if (first == skill)
                continue;

            Debug.LogWarning(
                $"[PlayerSkillManager] Duplicate skillId '{id}' found on '{first.name}' and '{skill.name}'. " +
                "Loadout restore by skillId may bind the wrong skill.",
                this);
        }
    }
}
