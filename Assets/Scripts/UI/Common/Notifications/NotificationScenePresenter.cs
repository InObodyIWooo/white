using System;
using UnityEngine;
using UnityEngine.SceneManagement;

[DisallowMultipleComponent]
public sealed class NotificationScenePresenter : MonoBehaviour
{
    [Serializable]
    private sealed class SceneNotificationEntry
    {
        public string sceneName = string.Empty;
        public string title = "地图";
        [TextArea(2, 4)] public string message = string.Empty;
        public bool useSceneNameWhenMessageEmpty = true;
        public NotificationToastStyle style = NotificationToastStyle.FadeInCenter;
        [Min(0f)] public float stayDuration = 2f;
        public int priority;
    }

    [Header("References")]
    [SerializeField] private NotificationToastController toastController;

    [Header("Behavior")]
    [SerializeField] private bool showOnSceneLoaded = true;
    [SerializeField] private bool showOnSingleLoadsOnly = true;
    [SerializeField] private bool useSceneManagerFallbackWhenAppManagerMissing = true;
    [SerializeField] private bool suppressImmediateDuplicateSceneName = true;

    [Header("Scene Notifications")]
    [SerializeField] private SceneNotificationEntry[] sceneEntries;

    private bool _usingSceneManagerFallback;
    private string _lastShownSceneName = string.Empty;

    private void OnEnable()
    {
        Subscribe();
    }

    private void OnDisable()
    {
        Unsubscribe();
    }

    public bool TryShowScene(string sceneName)
    {
        SceneNotificationEntry entry = FindEntry(sceneName);
        if (entry == null)
            return false;

        if (suppressImmediateDuplicateSceneName &&
            string.Equals(_lastShownSceneName, sceneName, StringComparison.OrdinalIgnoreCase))
            return false;

        string title = string.IsNullOrWhiteSpace(entry.title) ? "地图" : entry.title.Trim();
        string message = !string.IsNullOrWhiteSpace(entry.message)
            ? entry.message.Trim()
            : entry.useSceneNameWhenMessageEmpty ? sceneName : string.Empty;

        if (string.IsNullOrWhiteSpace(message))
            return false;

        bool shown = ResolveController() != null && ResolveController().Enqueue(
            new NotificationToastRequest(
                title,
                message,
                entry.style,
                entry.stayDuration,
                entry.priority,
                "scene:" + sceneName.Trim()));

        if (shown)
            _lastShownSceneName = sceneName ?? string.Empty;

        return shown;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        if (!showOnSceneLoaded)
            return;

        if (showOnSingleLoadsOnly && mode != LoadSceneMode.Single)
            return;

        TryShowScene(scene.name);
    }

    private void Subscribe()
    {
        if (AppManager.Instance != null)
        {
            AppManager.SceneLoaded += OnSceneLoaded;
            _usingSceneManagerFallback = false;
            return;
        }

        if (!useSceneManagerFallbackWhenAppManagerMissing)
            return;

        SceneManager.sceneLoaded += OnSceneLoaded;
        _usingSceneManagerFallback = true;
    }

    private void Unsubscribe()
    {
        if (_usingSceneManagerFallback)
            SceneManager.sceneLoaded -= OnSceneLoaded;
        else
            AppManager.SceneLoaded -= OnSceneLoaded;

        _usingSceneManagerFallback = false;
    }

    private NotificationToastController ResolveController()
    {
        if (toastController != null)
            return toastController;

        toastController = NotificationToastController.Instance;
        if (toastController == null)
            toastController = FindObjectOfType<NotificationToastController>(true);

        return toastController;
    }

    private SceneNotificationEntry FindEntry(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName) || sceneEntries == null)
            return null;

        for (int i = 0; i < sceneEntries.Length; i++)
        {
            SceneNotificationEntry entry = sceneEntries[i];
            if (entry == null || string.IsNullOrWhiteSpace(entry.sceneName))
                continue;

            if (string.Equals(entry.sceneName.Trim(), sceneName.Trim(), StringComparison.OrdinalIgnoreCase))
                return entry;
        }

        return null;
    }
}
