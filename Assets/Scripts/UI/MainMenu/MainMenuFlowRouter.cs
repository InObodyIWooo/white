using UnityEngine;

public sealed class MainMenuFlowRouter : MonoBehaviour
{
    [Header("References")]
    [SerializeField] private MainMenuController mainMenuController;

    [Header("Start Routing")]
    [SerializeField] private bool preferGameSessionFlow = true;
    [SerializeField] private bool useRouteIdForStart;
    [SerializeField] private string startRouteId = "chapter.1";
    [SerializeField] private string startSceneOverride;

    private GameSessionManager _gameSessionManager;
    private SceneFlowManager _sceneFlowManager;

    private void Awake()
    {
        if (mainMenuController == null)
            mainMenuController = FindObjectOfType<MainMenuController>(true);
    }

    private void OnEnable()
    {
        if (mainMenuController == null)
            mainMenuController = FindObjectOfType<MainMenuController>(true);

        if (mainMenuController == null)
            return;

        mainMenuController.StartGameRequested += HandleStartRequested;
        mainMenuController.SaveSlotSelected += HandleSaveSlotSelected;
        mainMenuController.QuitGameRequested += HandleQuitRequested;
    }

    private void OnDisable()
    {
        if (mainMenuController == null)
            return;

        mainMenuController.StartGameRequested -= HandleStartRequested;
        mainMenuController.SaveSlotSelected -= HandleSaveSlotSelected;
        mainMenuController.QuitGameRequested -= HandleQuitRequested;
    }

    public void HandleStartRequested()
    {
        if (preferGameSessionFlow)
        {
            GameSessionManager session = ResolveGameSessionManager();
            if (session != null)
            {
                session.StartGameFromMainMenu();
                return;
            }
        }

        SceneFlowManager flow = ResolveSceneFlowManager();
        if (flow == null)
        {
            Debug.LogWarning("[MainMenuFlowRouter] SceneFlowManager not found.");
            return;
        }

        if (useRouteIdForStart && !string.IsNullOrWhiteSpace(startRouteId))
        {
            flow.LoadByRoute(startRouteId);
            return;
        }

        if (!string.IsNullOrWhiteSpace(startSceneOverride))
        {
            flow.LoadScene(startSceneOverride);
            return;
        }

        flow.LoadDefaultGameplay();
    }

    public void HandleQuitRequested()
    {
        SceneFlowManager flow = ResolveSceneFlowManager();
        if (flow == null)
        {
            Debug.LogWarning("[MainMenuFlowRouter] SceneFlowManager not found.");
            return;
        }

        flow.QuitGame();
    }

    public void HandleSaveSlotSelected(int slotIndex)
    {
        if (preferGameSessionFlow)
        {
            GameSessionManager session = ResolveGameSessionManager();
            if (session != null)
            {
                session.StartGameFromMainMenu(slotIndex);
                return;
            }
        }

        HandleStartRequested();
    }

    private GameSessionManager ResolveGameSessionManager()
    {
        if (_gameSessionManager != null)
            return _gameSessionManager;

        _gameSessionManager = AppManager.ResolveGameSessionManager();
        if (_gameSessionManager != null)
            return _gameSessionManager;

        _gameSessionManager = GameSessionManager.Instance;
        return _gameSessionManager;
    }

    private SceneFlowManager ResolveSceneFlowManager()
    {
        if (_sceneFlowManager != null)
            return _sceneFlowManager;

        _sceneFlowManager = AppManager.ResolveSceneFlowManager();
        if (_sceneFlowManager != null)
            return _sceneFlowManager;

        _sceneFlowManager = FindObjectOfType<SceneFlowManager>(true);
        return _sceneFlowManager;
    }
}
