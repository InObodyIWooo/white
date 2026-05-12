using System;
using System.Collections;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class InGameAbilityCardSkillHintPanelController : MonoBehaviour
{
    [Serializable]
    private sealed class SlotUiBinding
    {
        public GameObject root;
        public Image icon;
        public Image mask;
    }

    [SerializeField] private AbilityCardLoadoutManager loadoutManager;
    [SerializeField] private PlayerController playerController;
    [SerializeField] private bool autoResolveReferences = true;
    [SerializeField] private bool hideSlotRootWhenCardMissing;

    [Header("Visual")]
    [SerializeField] private Color readyIconColor = Color.white;
    [SerializeField] private Color cooldownIconColor = new Color(1f, 1f, 1f, 0.65f);
    [SerializeField] private Color missingIconColor = new Color(1f, 1f, 1f, 0.35f);

    [Header("Slots")]
    [SerializeField] private SlotUiBinding comboSlot = new();
    [SerializeField] private SlotUiBinding skill1Slot = new();
    [SerializeField] private SlotUiBinding skill2Slot = new();

    private AbilityCardLoadoutManager _boundLoadoutManager;
    private IPlayerCooldownReadOnly _boundCooldowns;
    private PlayerController _boundPlayerController;
    private bool _usingSceneManagerFallback;
    private Coroutine _deferredRefreshRoutine;

    private void Awake()
    {
        ResolveReferences();
        RefreshAll();
    }

    private void OnEnable()
    {
        SubscribeSceneLoadedEvent();
        ResolveReferences();
        BindLoadoutManager(loadoutManager);
        BindPlayerController(playerController);
        PlayerController.Spawned += OnPlayerSpawned;
        PlayerController.Despawned += OnPlayerDespawned;
        RefreshAll();
        StartDeferredRefresh();
    }

    private void OnDisable()
    {
        StopDeferredRefresh();
        UnsubscribeSceneLoadedEvent();
        PlayerController.Spawned -= OnPlayerSpawned;
        PlayerController.Despawned -= OnPlayerDespawned;
        BindLoadoutManager(null);
        BindPlayerController(null);
    }

    public void SetLoadoutManager(AbilityCardLoadoutManager value)
    {
        loadoutManager = value;
        BindLoadoutManager(loadoutManager);
        RefreshAll();
    }

    public void SetPlayerController(PlayerController value)
    {
        playerController = value;
        BindPlayerController(playerController);
        RefreshAll();
    }

    private void OnPlayerSpawned(PlayerController player)
    {
        if (autoResolveReferences && player != null)
        {
            playerController = player;
            loadoutManager = player.GetComponentInChildren<AbilityCardLoadoutManager>(true);
        }

        StartDeferredRefresh();
    }

    private void OnPlayerDespawned(PlayerController player)
    {
        if (_boundPlayerController != null && player == _boundPlayerController)
        {
            BindPlayerController(null);
            RefreshAll();
        }
    }

    private void ResolveReferences()
    {
        if (!autoResolveReferences)
            return;

        if (loadoutManager == null)
        {
            if (playerController != null)
                loadoutManager = playerController.GetComponentInChildren<AbilityCardLoadoutManager>(true);
        }

        if (loadoutManager == null)
            loadoutManager = GetComponentInParent<AbilityCardLoadoutManager>();
        if (loadoutManager == null)
            loadoutManager = FindObjectOfType<AbilityCardLoadoutManager>(true);

        if (playerController == null)
            playerController = GetComponentInParent<PlayerController>();
        if (playerController == null)
            playerController = FindObjectOfType<PlayerController>(true);
    }

    private void SubscribeSceneLoadedEvent()
    {
        if (AppManager.Instance != null)
        {
            AppManager.SceneLoaded += OnSceneLoaded;
            _usingSceneManagerFallback = false;
            return;
        }

        SceneManager.sceneLoaded += OnSceneLoaded;
        _usingSceneManagerFallback = true;
    }

    private void UnsubscribeSceneLoadedEvent()
    {
        if (_usingSceneManagerFallback)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        else
            AppManager.SceneLoaded -= OnSceneLoaded;

        _usingSceneManagerFallback = false;
    }

    private void OnSceneLoaded(Scene _, LoadSceneMode __)
    {
        StartDeferredRefresh();
    }

    private void BindLoadoutManager(AbilityCardLoadoutManager manager)
    {
        if (_boundLoadoutManager == manager)
            return;

        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged -= OnLoadoutChanged;

        _boundLoadoutManager = manager;
        if (_boundLoadoutManager != null)
            _boundLoadoutManager.LoadoutChanged += OnLoadoutChanged;
    }

    private void BindPlayerController(PlayerController player)
    {
        if (_boundPlayerController == player)
            return;

        BindCooldowns(null);
        _boundPlayerController = player;
        BindCooldowns(_boundPlayerController != null ? _boundPlayerController.CooldownReadOnly : null);
    }

    private void BindCooldowns(IPlayerCooldownReadOnly cooldowns)
    {
        if (_boundCooldowns == cooldowns)
            return;

        if (_boundCooldowns != null)
            _boundCooldowns.CooldownChanged -= OnCooldownChanged;

        _boundCooldowns = cooldowns;
        if (_boundCooldowns != null)
            _boundCooldowns.CooldownChanged += OnCooldownChanged;
    }

    private void OnLoadoutChanged()
    {
        RefreshAll();
    }

    private void OnCooldownChanged(CooldownSnapshot _)
    {
        RefreshCooldownVisuals();
    }

    private void RefreshAll()
    {
        AbilityCardLoadoutManager activeLoadoutManager = _boundLoadoutManager != null ? _boundLoadoutManager : loadoutManager;

        RefreshSlot(comboSlot, activeLoadoutManager != null ? activeLoadoutManager.EquippedComboCard : null, hasCooldown: false, default);
        RefreshSlot(skill1Slot, activeLoadoutManager != null ? activeLoadoutManager.EquippedSkillCard1 : null, hasCooldown: true, ResolveCooldownSnapshot(PlayerCooldownIds.Skill1));
        RefreshSlot(skill2Slot, activeLoadoutManager != null ? activeLoadoutManager.EquippedSkillCard2 : null, hasCooldown: true, ResolveCooldownSnapshot(PlayerCooldownIds.Skill2));
    }

    private void RefreshCooldownVisuals()
    {
        RefreshAll();
    }

    private CooldownSnapshot ResolveCooldownSnapshot(string cooldownId)
    {
        if (_boundCooldowns == null || string.IsNullOrWhiteSpace(cooldownId))
            return default;

        return _boundCooldowns.GetSnapshot(cooldownId);
    }

    private void RefreshSlot(SlotUiBinding binding, AbilityCardDefinitionSO card, bool hasCooldown, CooldownSnapshot snapshot)
    {
        if (binding == null)
            return;

        bool hasCard = card != null;
        if (binding.root != null && hideSlotRootWhenCardMissing)
            binding.root.SetActive(hasCard);

        if (binding.icon != null)
        {
            binding.icon.sprite = hasCard ? card.icon : null;
            binding.icon.enabled = hasCard && card.icon != null;
            binding.icon.color = ResolveIconColor(hasCard, hasCooldown, snapshot);
        }

        if (binding.mask != null)
        {
            bool showCooldown = hasCard &&
                                hasCooldown &&
                                snapshot.Duration > 0.0001f &&
                                !snapshot.IsReady;

            binding.mask.gameObject.SetActive(showCooldown);
            if (showCooldown)
                binding.mask.fillAmount = snapshot.NormalizedRemaining;
            else
                binding.mask.fillAmount = 0f;
        }
    }

    private Color ResolveIconColor(bool hasCard, bool hasCooldown, CooldownSnapshot snapshot)
    {
        if (!hasCard)
            return missingIconColor;

        if (hasCooldown && snapshot.Duration > 0.0001f && !snapshot.IsReady)
            return cooldownIconColor;

        return readyIconColor;
    }

    private void StartDeferredRefresh()
    {
        StopDeferredRefresh();
        _deferredRefreshRoutine = StartCoroutine(DeferredRefreshRoutine());
    }

    private void StopDeferredRefresh()
    {
        if (_deferredRefreshRoutine == null)
            return;

        StopCoroutine(_deferredRefreshRoutine);
        _deferredRefreshRoutine = null;
    }

    private IEnumerator DeferredRefreshRoutine()
    {
        yield return null;
        yield return new WaitForEndOfFrame();
        yield return null;

        ResolveReferences();
        BindLoadoutManager(loadoutManager);
        BindPlayerController(playerController);
        RefreshAll();
        _deferredRefreshRoutine = null;
    }
}
