using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// Full-screen scrollable 4-column Level Map allowing players to inspect progress and replay unlocked levels.
/// </summary>
public class LevelMapScreenController : MonoBehaviour
{
    private const int Columns = 4;
    private const int MinVisibleNodes = 20;

    [Header("Data & Shell")]
    [SerializeField] private LocalizationTableSO localization;
    [SerializeField] private MainHubController mainHub;

    [Header("Header UI (Authored in Prefab)")]
    [SerializeField] private Button closeButton;
    [SerializeField] private TextMeshProUGUI titleText;
    [SerializeField] private TextMeshProUGUI completedCountText;

    [Header("Grid & Pooling")]
    [SerializeField] private ScrollRect scrollRect;
    [SerializeField] private RectTransform gridContainer;
    [SerializeField] private LevelMapNodeView nodeItemPrefab;

    [Header("Feedback Toast")]
    [SerializeField] private GameObject feedbackToastRoot;
    [SerializeField] private TextMeshProUGUI feedbackToastText;

    private readonly List<LevelMapNodeView> _spawnedNodes = new List<LevelMapNodeView>();
    private Coroutine _scrollRoutine;
    private Coroutine _toastRoutine;
    private bool _bound;
    private int _lastHighestUnlocked = 1;
    private int _lastTotalNodes = MinVisibleNodes;

    private void Awake()
    {
        Bind();
        if (feedbackToastRoot != null) feedbackToastRoot.SetActive(false);
    }

    private void OnEnable()
    {
        Bind();
        SettingsController.LanguageChanged += OnLanguageChanged;
        if (feedbackToastRoot != null) feedbackToastRoot.SetActive(false);
        Refresh();
        StartScrollToCurrent();
    }

    private void OnDisable()
    {
        SettingsController.LanguageChanged -= OnLanguageChanged;
        StopCoroutines();
        if (feedbackToastRoot != null) feedbackToastRoot.SetActive(false);
    }

    private void Bind()
    {
        if (_bound) return;
        _bound = true;
        if (closeButton != null)
        {
            closeButton.onClick.AddListener(OnCloseClicked);
        }
    }

    public void SetVisible(bool visible)
    {
        gameObject.SetActive(visible);
    }

    public void Refresh()
    {
        int completed = ProgressManager.Instance != null ? ProgressManager.Instance.HighestCompletedLevel : 0;
        int highestUnlocked = ProgressManager.Instance != null
            ? ProgressManager.Instance.HighestUnlockedLevelNumber
            : 1;

        int minTarget = Mathf.Max(MinVisibleNodes, highestUnlocked + 8);
        int totalNodes = ((minTarget + Columns - 1) / Columns) * Columns;

        _lastHighestUnlocked = highestUnlocked;
        _lastTotalNodes = totalNodes;

        if (titleText != null && localization != null)
        {
            titleText.text = localization.Get("map_title");
        }

        if (completedCountText != null && localization != null)
        {
            completedCountText.text = localization.Format("map_completed_count", completed);
        }

        EnsurePoolSize(totalNodes);

        for (int i = 0; i < _spawnedNodes.Count; i++)
        {
            LevelMapNodeView node = _spawnedNodes[i];
            if (node == null) continue;

            bool shouldShow = i < totalNodes;
            node.gameObject.SetActive(shouldShow);
            if (!shouldShow) continue;

            int levelNum = i + 1;
            LevelNodeState state = levelNum <= completed
                ? LevelNodeState.Completed
                : (levelNum == highestUnlocked ? LevelNodeState.Current : LevelNodeState.Locked);

            LevelDataSO data = LevelLoader.Instance != null
                ? LevelLoader.Instance.GetLevelDataByIndex(levelNum - 1)
                : null;
            LevelDifficulty difficulty = data != null ? data.difficulty : LevelDifficulty.Normal;

            node.Configure(levelNum, state, difficulty, localization, HandleNodeClicked);
        }
    }

    private void EnsurePoolSize(int required)
    {
        if (nodeItemPrefab == null || gridContainer == null) return;

        while (_spawnedNodes.Count < required)
        {
            LevelMapNodeView instance = Instantiate(nodeItemPrefab, gridContainer);
            _spawnedNodes.Add(instance);
        }
    }

    private void HandleNodeClicked(LevelMapNodeView node, int levelNumber, LevelNodeState state)
    {
        if (state == LevelNodeState.Locked)
        {
            AudioManager.Instance?.PlayCrash();
            HapticManager.Instance?.TriggerWarning();
            if (node != null) node.PlayLockedShake();
            ShowLockedToast();
            return;
        }

        AudioManager.Instance?.PlayClick();
        if (mainHub != null) mainHub.CloseLevelMap(returnToHome: false);
        AppFlowController.Instance?.EnterLevelFromMap(levelNumber - 1);
    }

    private void ShowLockedToast()
    {
        if (feedbackToastRoot == null) return;
        if (feedbackToastText != null && localization != null)
        {
            feedbackToastText.text = localization.Get("map_locked_hint");
        }

        if (_toastRoutine != null) StopCoroutine(_toastRoutine);
        _toastRoutine = StartCoroutine(HideToastAfterDelay(1.6f));
    }

    private IEnumerator HideToastAfterDelay(float seconds)
    {
        feedbackToastRoot.SetActive(true);
        yield return new WaitForSecondsRealtime(seconds);
        if (feedbackToastRoot != null) feedbackToastRoot.SetActive(false);
        _toastRoutine = null;
    }

    private void StartScrollToCurrent()
    {
        if (!gameObject.activeInHierarchy || scrollRect == null) return;
        if (_scrollRoutine != null) StopCoroutine(_scrollRoutine);
        _scrollRoutine = StartCoroutine(ScrollToCurrentNextFrame());
    }

    private IEnumerator ScrollToCurrentNextFrame()
    {
        yield return null;
        Canvas.ForceUpdateCanvases();

        if (scrollRect != null)
        {
            int rowIndex = (_lastHighestUnlocked - 1) / Columns;
            int totalRows = Mathf.Max(1, _lastTotalNodes / Columns);
            float t = totalRows <= 1
                ? 1f
                : 1f - Mathf.Clamp01((float)rowIndex / Mathf.Max(1, totalRows - 1));
            scrollRect.verticalNormalizedPosition = Mathf.Clamp01(t);
        }

        _scrollRoutine = null;
    }

    private void OnLanguageChanged(string lang)
    {
        Refresh();
    }

    private void OnCloseClicked()
    {
        AudioManager.Instance?.PlayClick();
        mainHub?.CloseLevelMap(returnToHome: true);
    }

    private void StopCoroutines()
    {
        if (_scrollRoutine != null)
        {
            StopCoroutine(_scrollRoutine);
            _scrollRoutine = null;
        }
        if (_toastRoutine != null)
        {
            StopCoroutine(_toastRoutine);
            _toastRoutine = null;
        }
    }
}
