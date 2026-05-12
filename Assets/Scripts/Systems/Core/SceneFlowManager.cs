using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using System;

public sealed class SceneFlowManager : MonoBehaviour
{
    [Serializable]
    private sealed class SceneRoute
    {
        public string routeId = string.Empty;
        public string sceneName = string.Empty;
    }

    [Header("Default Scenes")]
    [SerializeField] private string mainMenuSceneName = "MainMenu";
    [SerializeField] private string defaultGameplaySceneName = "Chapter1";

    [Header("Scene Routes")]
    [SerializeField] private SceneRoute[] sceneRoutes;

    [Header("Transition")]
    [SerializeField] private bool resetTimeScaleBeforeLoad = true;
    [SerializeField] private bool closeSettingsPanelBeforeLoad = true;
    [SerializeField] private bool deactivateActiveEventSystemsBeforeLoad = true;

    public string MainMenuSceneName => mainMenuSceneName;
    public string DefaultGameplaySceneName => defaultGameplaySceneName;

    public void StartGame()
    {
        LoadDefaultGameplay();
    }

    public void LoadDefaultGameplay()
    {
        LoadScene(defaultGameplaySceneName);
    }

    public void LoadMainMenu()
    {
        LoadScene(mainMenuSceneName);
    }

    public void LoadByRoute(string routeId)
    {
        if (!TryResolveRoute(routeId, out string sceneName))
        {
            Debug.LogWarning($"[SceneFlow] Unknown route id: {routeId}");
            return;
        }

        LoadScene(sceneName);
    }

    public void LoadScene(string sceneName)
    {
        if (string.IsNullOrWhiteSpace(sceneName))
        {
            Debug.LogWarning("[SceneFlow] Scene name is empty.");
            return;
        }

        PrepareTransition();
        SceneManager.LoadScene(sceneName);
    }

    public void QuitGame()
    {
        PrepareTransition();
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void PrepareTransition()
    {
        if (resetTimeScaleBeforeLoad)
            Time.timeScale = 1f;

        if (closeSettingsPanelBeforeLoad)
            SettingsPanelController.CloseGlobal();

        if (deactivateActiveEventSystemsBeforeLoad)
            DeactivateActiveEventSystems();
    }

    private static void DeactivateActiveEventSystems()
    {
        EventSystem[] systems = FindObjectsOfType<EventSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            EventSystem system = systems[i];
            if (system == null)
                continue;

            GameObject go = system.gameObject;
            if (go != null && go.activeSelf)
                go.SetActive(false);
        }
    }

    private bool TryResolveRoute(string routeId, out string sceneName)
    {
        sceneName = string.Empty;
        if (string.IsNullOrWhiteSpace(routeId) || sceneRoutes == null)
            return false;

        string key = routeId.Trim();
        for (int i = 0; i < sceneRoutes.Length; i++)
        {
            SceneRoute route = sceneRoutes[i];
            if (route == null || string.IsNullOrWhiteSpace(route.routeId) || string.IsNullOrWhiteSpace(route.sceneName))
                continue;

            if (!string.Equals(route.routeId.Trim(), key, StringComparison.OrdinalIgnoreCase))
                continue;

            sceneName = route.sceneName.Trim();
            return !string.IsNullOrWhiteSpace(sceneName);
        }

        return false;
    }
}
