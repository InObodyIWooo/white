using System;
using UnityEngine;

public sealed class GameSaveService : MonoBehaviour
{
    [Serializable]
    private sealed class GameSaveSlotData
    {
        public bool hasGameSave;
        public bool tutorialCompleted;
        public string displayName = string.Empty;
        public string currentScene = string.Empty;
        public string currentSpawnPointId = string.Empty;
        public bool hasFallbackPosition;
        public Vector3 fallbackPosition;
        public float playSeconds;
        public string combatSkillTreeStateJson = string.Empty;
        public string abilityCardCollectionStateJson = string.Empty;
        public string abilityCardLoadoutStateJson = string.Empty;
        public string inventoryStateJson = string.Empty;
        public string playerEquipmentStateJson = string.Empty;
    }

    [Serializable]
    private sealed class GameSaveCollectionData
    {
        public int selectedSlotIndex;
        public GameSaveSlotData[] slots;
    }

    public struct SaveSlotSummary
    {
        public int SlotIndex;
        public bool HasSave;
        public bool TutorialCompleted;
        public string DisplayName;
        public string SceneName;
        public float PlaySeconds;
    }

    private const string SaveKey = "game.save.slots.v1";

    [SerializeField, Min(1)] private int defaultSlotCount = 4;

    public static GameSaveService Instance
    {
        get
        {
            if (_instance != null)
                return _instance;

            _instance = FindObjectOfType<GameSaveService>(true);
            if (_instance != null)
                return _instance;

            GameObject go = new GameObject(nameof(GameSaveService));
            _instance = go.AddComponent<GameSaveService>();
            return _instance;
        }
    }

    public static bool HasInstance => _instance != null;

    public event Action SaveChanged;

    public int SlotCount
    {
        get
        {
            EnsureDataShape();
            return _data.slots.Length;
        }
    }

    public int SelectedSlotIndex
    {
        get
        {
            EnsureDataShape();
            return ClampSlotIndex(_data.selectedSlotIndex);
        }
    }

    public void EnsureSlotCapacity(int requiredSlotCount)
    {
        if (requiredSlotCount <= 0)
            return;

        EnsureDataShape();
        if (_data.slots.Length >= requiredSlotCount)
            return;

        var expanded = new GameSaveSlotData[requiredSlotCount];
        for (int i = 0; i < expanded.Length; i++)
            expanded[i] = i < _data.slots.Length ? _data.slots[i] : new GameSaveSlotData();

        _data.slots = expanded;
        _data.selectedSlotIndex = ClampSlotIndex(_data.selectedSlotIndex);
        Save();
        SaveChanged?.Invoke();
    }

    public bool HasGameSave => GetSelectedSlot().hasGameSave;
    public bool TutorialCompleted => GetSelectedSlot().tutorialCompleted;
    public string CurrentDisplayName => GetSelectedSlot().displayName;
    public string CurrentScene => GetSelectedSlot().currentScene;
    public string CurrentSpawnPointId => GetSelectedSlot().currentSpawnPointId;
    public bool HasFallbackPosition => GetSelectedSlot().hasFallbackPosition;
    public Vector3 FallbackPosition => GetSelectedSlot().fallbackPosition;
    public float CurrentPlaySeconds => Mathf.Max(0f, GetSelectedSlot().playSeconds);

    private static GameSaveService _instance;
    private GameSaveCollectionData _data = new GameSaveCollectionData();
    private bool _initialized;
    private bool _isInitializing;

    private void Awake()
    {
        if (_instance != null && _instance != this)
        {
            Destroy(gameObject);
            return;
        }

        _instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureInitialized();
    }

    public void EnsureInitialized()
    {
        if (_initialized || _isInitializing)
            return;

        _isInitializing = true;
        try
        {
            Load();
            _initialized = true;
        }
        finally
        {
            _isInitializing = false;
        }
    }

    public void SelectSlot(int slotIndex)
    {
        EnsureDataShape();

        int clamped = ClampSlotIndex(slotIndex);
        if (_data.selectedSlotIndex == clamped)
            return;

        _data.selectedSlotIndex = clamped;
        Save();
        SaveChanged?.Invoke();
    }

    public bool IsSlotOccupied(int slotIndex)
    {
        if (!IsValidSlotIndex(slotIndex))
            return false;
        return GetSlot(slotIndex).hasGameSave;
    }

    public bool TryGetSlotSummary(int slotIndex, out SaveSlotSummary summary)
    {
        if (!IsValidSlotIndex(slotIndex))
        {
            summary = default;
            return false;
        }

        GameSaveSlotData slot = GetSlot(slotIndex);
        summary = new SaveSlotSummary
        {
            SlotIndex = slotIndex,
            HasSave = slot.hasGameSave,
            TutorialCompleted = slot.tutorialCompleted,
            DisplayName = slot.displayName,
            SceneName = slot.currentScene,
            PlaySeconds = Mathf.Max(0f, slot.playSeconds)
        };
        return true;
    }

    public void RenameSlot(int slotIndex, string displayName)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        string sanitized = SanitizeDisplayName(displayName);
        if (string.Equals(slot.displayName, sanitized, StringComparison.Ordinal))
            return;

        slot.displayName = sanitized;
        Save();
        SaveChanged?.Invoke();
    }

    public void BeginNewGameInSlot(int slotIndex, string tutorialSceneName, string tutorialSpawnPointId)
    {
        EnsureDataShape();
        int clamped = ClampSlotIndex(slotIndex);
        _data.selectedSlotIndex = clamped;

        GameSaveSlotData slot = GetSlot(clamped);
        slot.hasGameSave = true;
        slot.tutorialCompleted = false;
        slot.displayName = string.IsNullOrWhiteSpace(slot.displayName) ? BuildDefaultSlotName(clamped) : slot.displayName;
        slot.currentScene = tutorialSceneName ?? string.Empty;
        slot.currentSpawnPointId = tutorialSpawnPointId ?? string.Empty;
        slot.hasFallbackPosition = false;
        slot.fallbackPosition = Vector3.zero;
        slot.playSeconds = 0f;
        slot.combatSkillTreeStateJson = string.Empty;
        slot.abilityCardCollectionStateJson = string.Empty;
        slot.abilityCardLoadoutStateJson = string.Empty;
        slot.inventoryStateJson = string.Empty;
        slot.playerEquipmentStateJson = string.Empty;

        Save();
        SaveChanged?.Invoke();
    }

    public void BeginNewGame(string tutorialSceneName, string tutorialSpawnPointId)
    {
        BeginNewGameInSlot(SelectedSlotIndex, tutorialSceneName, tutorialSpawnPointId);
    }

    public void MarkTutorialCompletedForSlot(int slotIndex, string villageSceneName, string villageSpawnPointId)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        slot.hasGameSave = true;
        slot.tutorialCompleted = true;
        slot.currentScene = villageSceneName ?? string.Empty;
        slot.currentSpawnPointId = villageSpawnPointId ?? string.Empty;
        slot.hasFallbackPosition = false;
        slot.fallbackPosition = Vector3.zero;

        Save();
        SaveChanged?.Invoke();
    }

    public void MarkTutorialCompleted(string villageSceneName, string villageSpawnPointId)
    {
        MarkTutorialCompletedForSlot(SelectedSlotIndex, villageSceneName, villageSpawnPointId);
    }

    public void SaveCurrentLocationForSlot(int slotIndex, string sceneName, string spawnPointId, Vector3 fallbackPosition, bool hasFallbackPosition)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        slot.hasGameSave = true;
        slot.currentScene = sceneName ?? string.Empty;
        slot.currentSpawnPointId = spawnPointId ?? string.Empty;
        slot.hasFallbackPosition = hasFallbackPosition;
        slot.fallbackPosition = fallbackPosition;

        Save();
        SaveChanged?.Invoke();
    }

    public void SaveCurrentLocation(string sceneName, string spawnPointId, Vector3 fallbackPosition, bool hasFallbackPosition)
    {
        SaveCurrentLocationForSlot(SelectedSlotIndex, sceneName, spawnPointId, fallbackPosition, hasFallbackPosition);
    }

    public bool TryGetSavedLocationForSlot(int slotIndex, out string sceneName, out string spawnPointId, out Vector3 fallbackPosition, out bool hasFallbackPosition)
    {
        sceneName = string.Empty;
        spawnPointId = string.Empty;
        fallbackPosition = Vector3.zero;
        hasFallbackPosition = false;

        if (!IsValidSlotIndex(slotIndex))
            return false;

        GameSaveSlotData slot = GetSlot(slotIndex);
        sceneName = slot.currentScene;
        spawnPointId = slot.currentSpawnPointId;
        fallbackPosition = slot.fallbackPosition;
        hasFallbackPosition = slot.hasFallbackPosition;
        return slot.hasGameSave && slot.tutorialCompleted && !string.IsNullOrWhiteSpace(sceneName);
    }

    public bool TryGetSavedLocation(out string sceneName, out string spawnPointId, out Vector3 fallbackPosition, out bool hasFallbackPosition)
    {
        return TryGetSavedLocationForSlot(SelectedSlotIndex, out sceneName, out spawnPointId, out fallbackPosition, out hasFallbackPosition);
    }

    public void SaveCombatSkillTreeStateForSlot(int slotIndex, string stateJson)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        string normalized = string.IsNullOrWhiteSpace(stateJson) ? string.Empty : stateJson;
        if (string.Equals(slot.combatSkillTreeStateJson, normalized, StringComparison.Ordinal))
            return;

        slot.combatSkillTreeStateJson = normalized;
        Save();
        SaveChanged?.Invoke();
    }

    public void SaveCombatSkillTreeState(string stateJson)
    {
        SaveCombatSkillTreeStateForSlot(SelectedSlotIndex, stateJson);
    }

    public bool TryGetCombatSkillTreeStateForSlot(int slotIndex, out string stateJson)
    {
        stateJson = string.Empty;
        if (!IsValidSlotIndex(slotIndex))
            return false;

        GameSaveSlotData slot = GetSlot(slotIndex);
        stateJson = string.IsNullOrWhiteSpace(slot.combatSkillTreeStateJson) ? string.Empty : slot.combatSkillTreeStateJson;
        return !string.IsNullOrWhiteSpace(stateJson);
    }

    public bool TryGetCombatSkillTreeState(out string stateJson)
    {
        return TryGetCombatSkillTreeStateForSlot(SelectedSlotIndex, out stateJson);
    }

    public void SaveAbilityCardCollectionStateForSlot(int slotIndex, string stateJson)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        string normalized = string.IsNullOrWhiteSpace(stateJson) ? string.Empty : stateJson;
        if (string.Equals(slot.abilityCardCollectionStateJson, normalized, StringComparison.Ordinal))
            return;

        slot.abilityCardCollectionStateJson = normalized;
        Save();
        SaveChanged?.Invoke();
    }

    public void SaveAbilityCardCollectionState(string stateJson)
    {
        SaveAbilityCardCollectionStateForSlot(SelectedSlotIndex, stateJson);
    }

    public bool TryGetAbilityCardCollectionStateForSlot(int slotIndex, out string stateJson)
    {
        stateJson = string.Empty;
        if (!IsValidSlotIndex(slotIndex))
            return false;

        GameSaveSlotData slot = GetSlot(slotIndex);
        stateJson = string.IsNullOrWhiteSpace(slot.abilityCardCollectionStateJson) ? string.Empty : slot.abilityCardCollectionStateJson;
        return !string.IsNullOrWhiteSpace(stateJson);
    }

    public bool TryGetAbilityCardCollectionState(out string stateJson)
    {
        return TryGetAbilityCardCollectionStateForSlot(SelectedSlotIndex, out stateJson);
    }

    public void SaveAbilityCardLoadoutStateForSlot(int slotIndex, string stateJson)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        string normalized = string.IsNullOrWhiteSpace(stateJson) ? string.Empty : stateJson;
        if (string.Equals(slot.abilityCardLoadoutStateJson, normalized, StringComparison.Ordinal))
            return;

        slot.abilityCardLoadoutStateJson = normalized;
        Save();
        SaveChanged?.Invoke();
    }

    public void SaveAbilityCardLoadoutState(string stateJson)
    {
        SaveAbilityCardLoadoutStateForSlot(SelectedSlotIndex, stateJson);
    }

    public bool TryGetAbilityCardLoadoutStateForSlot(int slotIndex, out string stateJson)
    {
        stateJson = string.Empty;
        if (!IsValidSlotIndex(slotIndex))
            return false;

        GameSaveSlotData slot = GetSlot(slotIndex);
        stateJson = string.IsNullOrWhiteSpace(slot.abilityCardLoadoutStateJson) ? string.Empty : slot.abilityCardLoadoutStateJson;
        return !string.IsNullOrWhiteSpace(stateJson);
    }

    public bool TryGetAbilityCardLoadoutState(out string stateJson)
    {
        return TryGetAbilityCardLoadoutStateForSlot(SelectedSlotIndex, out stateJson);
    }

    public void SaveInventoryStateForSlot(int slotIndex, string stateJson)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        string normalized = string.IsNullOrWhiteSpace(stateJson) ? string.Empty : stateJson;
        if (string.Equals(slot.inventoryStateJson, normalized, StringComparison.Ordinal))
            return;

        slot.inventoryStateJson = normalized;
        Save();
        SaveChanged?.Invoke();
    }

    public void SaveInventoryState(string stateJson)
    {
        SaveInventoryStateForSlot(SelectedSlotIndex, stateJson);
    }

    public void SavePlayerEquipmentStateForSlot(int slotIndex, string stateJson)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        string normalized = string.IsNullOrWhiteSpace(stateJson) ? string.Empty : stateJson;
        if (string.Equals(slot.playerEquipmentStateJson, normalized, StringComparison.Ordinal))
            return;

        slot.playerEquipmentStateJson = normalized;
        Save();
        SaveChanged?.Invoke();
    }

    public void SavePlayerEquipmentState(string stateJson)
    {
        SavePlayerEquipmentStateForSlot(SelectedSlotIndex, stateJson);
    }

    public bool TryGetInventoryStateForSlot(int slotIndex, out string stateJson)
    {
        stateJson = string.Empty;
        if (!IsValidSlotIndex(slotIndex))
            return false;

        GameSaveSlotData slot = GetSlot(slotIndex);
        stateJson = string.IsNullOrWhiteSpace(slot.inventoryStateJson) ? string.Empty : slot.inventoryStateJson;
        return !string.IsNullOrWhiteSpace(stateJson);
    }

    public bool TryGetInventoryState(out string stateJson)
    {
        return TryGetInventoryStateForSlot(SelectedSlotIndex, out stateJson);
    }

    public bool TryGetPlayerEquipmentStateForSlot(int slotIndex, out string stateJson)
    {
        stateJson = string.Empty;
        if (!IsValidSlotIndex(slotIndex))
            return false;

        GameSaveSlotData slot = GetSlot(slotIndex);
        stateJson = string.IsNullOrWhiteSpace(slot.playerEquipmentStateJson) ? string.Empty : slot.playerEquipmentStateJson;
        return !string.IsNullOrWhiteSpace(stateJson);
    }

    public bool TryGetPlayerEquipmentState(out string stateJson)
    {
        return TryGetPlayerEquipmentStateForSlot(SelectedSlotIndex, out stateJson);
    }

    public void AddPlayTimeToSelectedSlot(float deltaSeconds, bool saveImmediately = false)
    {
        AddPlayTimeToSlot(SelectedSlotIndex, deltaSeconds, saveImmediately);
    }

    public void AddPlayTimeToSlot(int slotIndex, float deltaSeconds, bool saveImmediately = false)
    {
        if (deltaSeconds <= 0f || !IsValidSlotIndex(slotIndex))
            return;

        GameSaveSlotData slot = GetSlot(slotIndex);
        if (!slot.hasGameSave)
            return;

        slot.playSeconds = Mathf.Max(0f, slot.playSeconds + deltaSeconds);
        if (!saveImmediately)
            return;

        Save();
        SaveChanged?.Invoke();
    }

    public void ClearGameSave()
    {
        _data = CreateDefaultData(Mathf.Max(1, defaultSlotCount));
        Save();
        SaveChanged?.Invoke();
    }

    public void ClearSlot(int slotIndex)
    {
        if (!IsValidSlotIndex(slotIndex))
            return;

        _data.slots[slotIndex] = new GameSaveSlotData();
        Save();
        SaveChanged?.Invoke();
    }

    public float GetPlaySeconds(int slotIndex)
    {
        if (!IsValidSlotIndex(slotIndex))
            return 0f;
        return Mathf.Max(0f, GetSlot(slotIndex).playSeconds);
    }

    public void Save()
    {
        EnsureDataShape();
        string json = JsonUtility.ToJson(_data);
        PlayerPrefs.SetString(SaveKey, json);
        PlayerPrefs.Save();
    }

    public void Load()
    {
        if (TryLoadCurrentFormat())
            return;

        _data = CreateDefaultData(Mathf.Max(1, defaultSlotCount));
    }

    private bool TryLoadCurrentFormat()
    {
        if (!PlayerPrefs.HasKey(SaveKey))
            return false;

        string json = PlayerPrefs.GetString(SaveKey, string.Empty);
        if (string.IsNullOrWhiteSpace(json))
            return false;

        GameSaveCollectionData loaded = JsonUtility.FromJson<GameSaveCollectionData>(json);
        _data = loaded ?? CreateDefaultData(Mathf.Max(1, defaultSlotCount));
        EnsureDataShape();
        return true;
    }

    private GameSaveCollectionData CreateDefaultData(int slotCount)
    {
        int count = Mathf.Max(1, slotCount);
        var data = new GameSaveCollectionData
        {
            selectedSlotIndex = 0,
            slots = new GameSaveSlotData[count]
        };

        for (int i = 0; i < count; i++)
            data.slots[i] = new GameSaveSlotData();
        return data;
    }

    private void EnsureDataShape()
    {
        if (!_initialized && !_isInitializing)
            EnsureInitialized();

        int minimum = Mathf.Max(1, defaultSlotCount);

        if (_data == null)
            _data = CreateDefaultData(minimum);

        if (_data.slots == null || _data.slots.Length == 0)
            _data.slots = new GameSaveSlotData[minimum];

        if (_data.slots.Length < minimum)
        {
            var expanded = new GameSaveSlotData[minimum];
            for (int i = 0; i < _data.slots.Length; i++)
                expanded[i] = _data.slots[i];
            _data.slots = expanded;
        }

        for (int i = 0; i < _data.slots.Length; i++)
        {
            if (_data.slots[i] == null)
                _data.slots[i] = new GameSaveSlotData();
            else if (_data.slots[i].displayName == null)
                _data.slots[i].displayName = string.Empty;

            if (_data.slots[i].combatSkillTreeStateJson == null)
                _data.slots[i].combatSkillTreeStateJson = string.Empty;
            if (_data.slots[i].abilityCardCollectionStateJson == null)
                _data.slots[i].abilityCardCollectionStateJson = string.Empty;
            if (_data.slots[i].abilityCardLoadoutStateJson == null)
                _data.slots[i].abilityCardLoadoutStateJson = string.Empty;
            if (_data.slots[i].inventoryStateJson == null)
                _data.slots[i].inventoryStateJson = string.Empty;
            if (_data.slots[i].playerEquipmentStateJson == null)
                _data.slots[i].playerEquipmentStateJson = string.Empty;
        }

        _data.selectedSlotIndex = ClampSlotIndex(_data.selectedSlotIndex);
    }

    private int ClampSlotIndex(int slotIndex)
    {
        int count = _data != null && _data.slots != null ? _data.slots.Length : Mathf.Max(1, defaultSlotCount);
        count = Mathf.Max(1, count);
        return Mathf.Clamp(slotIndex, 0, count - 1);
    }

    private bool IsValidSlotIndex(int slotIndex)
    {
        EnsureDataShape();
        return slotIndex >= 0 && slotIndex < _data.slots.Length;
    }

    private GameSaveSlotData GetSlot(int slotIndex)
    {
        EnsureDataShape();
        int clamped = ClampSlotIndex(slotIndex);
        GameSaveSlotData slot = _data.slots[clamped];
        if (slot == null)
        {
            slot = new GameSaveSlotData();
            _data.slots[clamped] = slot;
        }

        return slot;
    }

    private GameSaveSlotData GetSelectedSlot()
    {
        return GetSlot(SelectedSlotIndex);
    }

    private static string SanitizeDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return string.Empty;

        string trimmed = displayName.Trim();
        const int maxLength = 24;
        if (trimmed.Length > maxLength)
            trimmed = trimmed.Substring(0, maxLength);
        return trimmed;
    }

    public static bool IsGeneratedDefaultDisplayName(string displayName)
    {
        if (string.IsNullOrWhiteSpace(displayName))
            return false;

        string trimmed = displayName.Trim();
        if (string.Equals(trimmed, "NewGame", StringComparison.Ordinal))
            return true;
        if (string.Equals(trimmed, "新游戏", StringComparison.Ordinal))
            return true;

        if (!Application.isPlaying)
            return false;

        string localized = GameLocalizationService.Instance.Get("save.default_display_name", "NewGame");
        return string.Equals(trimmed, localized, StringComparison.Ordinal);
    }

    private static string BuildDefaultSlotName(int _slotIndex)
    {
        if (!Application.isPlaying)
            return "NewGame";

        return GameLocalizationService.Instance.Get("save.default_display_name", "NewGame");
    }
}
