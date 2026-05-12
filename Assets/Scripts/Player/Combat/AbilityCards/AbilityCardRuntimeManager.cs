using System;
using System.Collections.Generic;
using UnityEngine;

[DisallowMultipleComponent]
public sealed class AbilityCardRuntimeManager : MonoBehaviour
{
    private const string RuntimeEntrySourceId = "ability_cards";

    [SerializeField] private AbilityCardCollectionManager collectionManager;
    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private PlayerSkillManager playerSkillManager;
    [SerializeField] private CombatController combatController;
    [SerializeField] private CombatEntryController combatEntryController;
    [SerializeField] private bool autoResolveReferences = true;

    public event Action RuntimeApplied;

    private readonly HashSet<string> _appliedRuntimeTags = new(StringComparer.Ordinal);
    private AbilityCardCollectionManager _boundCollectionManager;
    private AbilityCardLoadoutManager _boundLoadoutManager;

    private void Awake()
    {
        ResolveReferences();
    }

    private void OnEnable()
    {
        ResolveReferences();
        BindManagers();
        PlayerController.Spawned += OnPlayerSpawned;
        ApplyCurrentLoadout();
    }

    private void OnDisable()
    {
        PlayerController.Spawned -= OnPlayerSpawned;
        BindLoadoutManager(null);
        BindCollectionManager(null);
        ClearRuntimeEffects();
    }

    public void ApplyCurrentLoadout()
    {
        ResolveReferences();
        if (loadoutManager == null || collectionManager == null)
            return;

        ResolvedAbilityLoadout resolved = loadoutManager.ResolveCurrentLoadout();
        ApplyResolvedLoadout(resolved);
    }

    private void ApplyResolvedLoadout(ResolvedAbilityLoadout resolved)
    {
        if (resolved == null)
            return;

        if (playerSkillManager != null)
        {
            playerSkillManager.EquipSkill(0, resolved.skill1);
            playerSkillManager.EquipSkill(1, resolved.skill2);
            playerSkillManager.EquipLightCombo(resolved.combo);
        }
        else if (combatController != null)
        {
            combatController.SetSkills(resolved.skill1, resolved.skill2);
            combatController.SetCombo(resolved.combo);
        }

        ApplyRuntimeTags(resolved.runtimeTags);
        ApplyRuntimeEntries(resolved.runtimeEntries);
        RuntimeApplied?.Invoke();
    }

    private void ApplyRuntimeTags(IReadOnlyList<string> desiredTags)
    {
        if (combatController == null)
            return;

        var desired = new HashSet<string>(StringComparer.Ordinal);
        if (desiredTags != null)
        {
            for (int i = 0; i < desiredTags.Count; i++)
            {
                string tag = AbilityCardIdUtility.NormalizeId(desiredTags[i]);
                if (!string.IsNullOrEmpty(tag))
                    desired.Add(tag);
            }
        }

        var toRemove = new List<string>();
        foreach (string tag in _appliedRuntimeTags)
        {
            if (!desired.Contains(tag))
                toRemove.Add(tag);
        }

        for (int i = 0; i < toRemove.Count; i++)
        {
            string tag = toRemove[i];
            combatController.RemoveRuntimeTag(tag);
            _appliedRuntimeTags.Remove(tag);
        }

        foreach (string tag in desired)
        {
            if (_appliedRuntimeTags.Contains(tag) && combatController.HasRuntimeTag(tag))
                continue;

            combatController.AddRuntimeTag(tag);
            _appliedRuntimeTags.Add(tag);
        }
    }

    private void ApplyRuntimeEntries(List<CombatEntrySO> runtimeEntries)
    {
        if (combatEntryController == null)
            return;

        if (runtimeEntries == null || runtimeEntries.Count == 0)
        {
            combatEntryController.RemoveSource(RuntimeEntrySourceId);
            return;
        }

        combatEntryController.SetEntrySource(RuntimeEntrySourceId, runtimeEntries);
    }

    private void ClearRuntimeEffects()
    {
        if (combatController != null)
        {
            foreach (string tag in _appliedRuntimeTags)
                combatController.RemoveRuntimeTag(tag);
        }

        _appliedRuntimeTags.Clear();
        if (combatEntryController != null)
            combatEntryController.RemoveSource(RuntimeEntrySourceId);
    }

    private void ResolveReferences()
    {
        if (!autoResolveReferences)
            return;

        if (collectionManager == null)
            collectionManager = GetComponentInParent<AbilityCardCollectionManager>();
        if (collectionManager == null)
            collectionManager = FindObjectOfType<AbilityCardCollectionManager>(true);

        if (loadoutManager == null)
            loadoutManager = GetComponentInParent<AbilityCardLoadoutManager>();
        if (loadoutManager == null)
            loadoutManager = FindObjectOfType<AbilityCardLoadoutManager>(true);

        if (playerSkillManager == null)
            playerSkillManager = GetComponentInParent<PlayerSkillManager>();
        if (playerSkillManager == null)
            playerSkillManager = FindObjectOfType<PlayerSkillManager>(true);

        if (combatController == null)
            combatController = GetComponentInParent<CombatController>();
        if (combatController == null)
            combatController = FindObjectOfType<CombatController>(true);

        if (combatEntryController == null)
            combatEntryController = GetComponentInParent<CombatEntryController>();
        if (combatEntryController == null)
            combatEntryController = FindObjectOfType<CombatEntryController>(true);
    }

    private void BindManagers()
    {
        BindCollectionManager(collectionManager);
        BindLoadoutManager(loadoutManager);
    }

    private void BindCollectionManager(AbilityCardCollectionManager manager)
    {
        if (_boundCollectionManager == manager)
            return;

        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged -= OnDependenciesChanged;

        _boundCollectionManager = manager;
        if (_boundCollectionManager != null)
            _boundCollectionManager.CollectionChanged += OnDependenciesChanged;
    }

    private void BindLoadoutManager(AbilityCardLoadoutManager manager)
    {
        if (_boundLoadoutManager == manager)
            return;

        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged -= OnDependenciesChanged;

        _boundLoadoutManager = manager;
        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged += OnDependenciesChanged;
    }

    private void OnDependenciesChanged()
    {
        ApplyCurrentLoadout();
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (autoResolveReferences && player != null)
        {
            if (playerSkillManager == null)
                playerSkillManager = player.GetComponentInChildren<PlayerSkillManager>(true);
            if (combatController == null)
                combatController = player.GetComponentInChildren<CombatController>(true);
            if (combatEntryController == null)
                combatEntryController = player.GetComponentInChildren<CombatEntryController>(true);
        }

        ApplyCurrentLoadout();
    }
}
