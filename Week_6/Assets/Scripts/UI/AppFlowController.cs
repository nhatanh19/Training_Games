using UnityEngine;

/// <summary>
/// Orchestrates top-level screen transitions between Loading, MainHub (Home/Shop/Collection), and Gameplay.
/// </summary>
public class AppFlowController : MonoBehaviour
{
    public static AppFlowController Instance { get; private set; }

    [Header("Screen Canvases (Wired in Scene)")]
    [SerializeField] private LoadingScreenController loadingScreen;
    [SerializeField] private MainHubController mainHub;
    [SerializeField] private HUDController hudController;
    [SerializeField] private GameObject gameplayWorldRoot;

    public AppScreen CurrentScreen { get; private set; } = AppScreen.Loading;
    public bool IsGameplayActive => CurrentScreen == AppScreen.Gameplay;
    public bool IsTransitioning { get; private set; }

    private bool _shopOpenedFromGameplay;

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
        }
        else if (Instance != this)
        {
            Destroy(gameObject);
        }
    }

    public void StartAppFlow()
    {
        CurrentScreen = AppScreen.Loading;
        _shopOpenedFromGameplay = false;

        if (mainHub != null) mainHub.HideImmediate();
        if (hudController != null) hudController.gameObject.SetActive(false);
        if (gameplayWorldRoot != null) gameplayWorldRoot.SetActive(false);

        if (loadingScreen != null)
        {
            loadingScreen.PlayLoading(() => EnterHome(HubTab.Home));
        }
        else
        {
            EnterHome(HubTab.Home);
        }
    }

    public void EnterHome(HubTab initialTab = HubTab.Home)
    {
        _shopOpenedFromGameplay = false;
        CurrentScreen = initialTab switch
        {
            HubTab.Shop => AppScreen.Shop,
            HubTab.Collection => AppScreen.Collection,
            _ => AppScreen.Home
        };

        UIManager.Instance?.HideAllPopups();
        if (hudController != null) hudController.gameObject.SetActive(false);
        if (gameplayWorldRoot != null) gameplayWorldRoot.SetActive(false);

        GameManager.Instance?.EnterMenuState();

        if (mainHub != null)
        {
            mainHub.ShowHub(initialTab, showBackToGameplay: false);
        }
    }

    public void EnterGameplay()
    {
        int targetIndex = ProgressManager.Instance != null
            ? ProgressManager.Instance.HighestCompletedLevel
            : (GameManager.Instance != null ? GameManager.Instance.CurrentLevelIndex : 0);
        TransitionToLevel(targetIndex);
    }

    public void EnterLevelFromMap(int levelIndex)
    {
        int clamped = Mathf.Max(0, levelIndex);
        if (ProgressManager.Instance != null && !ProgressManager.Instance.IsLevelUnlocked(clamped + 1))
        {
            return;
        }
        TransitionToLevel(clamped);
    }

    public void TransitionToLevel(int targetLevelIndex)
    {
        if (IsTransitioning) return;

        if (loadingScreen == null)
        {
            _shopOpenedFromGameplay = false;
            CurrentScreen = AppScreen.Gameplay;
            UIManager.Instance?.HideAllPopups();
            if (mainHub != null) mainHub.HideHub();
            if (gameplayWorldRoot != null) gameplayWorldRoot.SetActive(true);
            if (hudController != null)
            {
                hudController.gameObject.SetActive(true);
            }
            GameManager.Instance?.StartLevel(targetLevelIndex);
            if (hudController != null) hudController.RefreshAll();
            return;
        }

        IsTransitioning = true;
        GameInputManager.SetLock(true);
        loadingScreen.PlayLevelTransition(
            targetLevelIndex + 1,
            onMidpointLoad: () =>
            {
                _shopOpenedFromGameplay = false;
                CurrentScreen = AppScreen.Gameplay;

                UIManager.Instance?.HideAllPopups();
                if (mainHub != null) mainHub.HideHub();
                if (gameplayWorldRoot != null) gameplayWorldRoot.SetActive(true);
                if (hudController != null) hudController.gameObject.SetActive(true);

                GameManager.Instance?.StartLevel(targetLevelIndex);
                if (hudController != null) hudController.RefreshAll();
                GameInputManager.SetLock(true);
            },
            onCompleted: () =>
            {
                IsTransitioning = false;
                if (GameManager.Instance != null &&
                    GameManager.Instance.CurrentState == GameState.Playing &&
                    (UIManager.Instance == null || !UIManager.Instance.IsAnyPopupOpen()))
                {
                    GameInputManager.SetLock(false);
                }
                hudController?.PlayDifficultyIntroIfNeeded();
            });
    }

    public void OpenShopFromGameplay()
    {
        if (CurrentScreen != AppScreen.Gameplay || mainHub == null) return;
        _shopOpenedFromGameplay = true;
        GameInputManager.SetLock(true);
        mainHub.ShowHub(HubTab.Shop, showBackToGameplay: true);
    }

    public void ReturnFromShopOverlay()
    {
        if (!_shopOpenedFromGameplay)
        {
            EnterHome(HubTab.Home);
            return;
        }

        _shopOpenedFromGameplay = false;
        CurrentScreen = AppScreen.Gameplay;
        if (mainHub != null) mainHub.HideHub();
        if (hudController != null) hudController.RefreshCoinImmediate();
        GameInputManager.SetLock(false);
    }

    public void OnHubTabChanged(HubTab tab)
    {
        if (_shopOpenedFromGameplay) return;
        CurrentScreen = tab switch
        {
            HubTab.Shop => AppScreen.Shop,
            HubTab.Collection => AppScreen.Collection,
            _ => AppScreen.Home
        };
    }
}
