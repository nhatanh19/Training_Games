using System;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

public enum LevelNodeState
{
    Completed,
    Current,
    Locked
}

/// <summary>
/// Single level node tile inside the 4-column Level Map grid.
/// </summary>
public class LevelMapNodeView : MonoBehaviour
{
    [Header("Core Visuals (Authored in Prefab)")]
    [SerializeField] private Button button;
    [SerializeField] private Image frameImage;
    [SerializeField] private TextMeshProUGUI levelNumberText;

    [Header("Status & Lock")]
    [SerializeField] private GameObject statusBadgeRoot;
    [SerializeField] private Image statusBadgeImage;
    [SerializeField] private TextMeshProUGUI statusBadgeText;
    [SerializeField] private GameObject lockIconRoot;

    [Header("Difficulty Ribbon")]
    [SerializeField] private GameObject difficultyBadgeRoot;
    [SerializeField] private Image difficultyBadgeImage;
    [SerializeField] private TextMeshProUGUI difficultyBadgeText;

    private static readonly Color CompletedFrameColor = new Color(0.24f, 0.78f, 0.42f, 1f);
    private static readonly Color CurrentFrameColor = new Color(1.00f, 0.76f, 0.16f, 1f);
    private static readonly Color LockedFrameColor = new Color(0.36f, 0.45f, 0.62f, 0.92f);

    private static readonly Color CompletedBadgeColor = new Color(0.11f, 0.50f, 0.24f, 1f);
    private static readonly Color CurrentBadgeColor = new Color(0.90f, 0.36f, 0.08f, 1f);
    private static readonly Color HardBadgeColor = new Color(0.56f, 0.24f, 0.92f, 1f);
    private static readonly Color SuperHardBadgeColor = new Color(0.88f, 0.18f, 0.28f, 1f);

    private Action<LevelMapNodeView, int, LevelNodeState> _onClicked;
    private Tween _pulseTween;
    private Tween _shakeTween;
    private bool _bound;

    public int LevelNumber { get; private set; }
    public LevelNodeState State { get; private set; }

    private void Awake()
    {
        Bind();
    }

    private void OnDisable()
    {
        KillTweens();
    }

    private void OnDestroy()
    {
        KillTweens();
    }

    private void Bind()
    {
        if (_bound) return;
        _bound = true;
        if (button != null)
        {
            button.onClick.AddListener(HandleClicked);
        }
    }

    public void Configure(
        int levelNumber,
        LevelNodeState state,
        LevelDifficulty difficulty,
        LocalizationTableSO localization,
        Action<LevelMapNodeView, int, LevelNodeState> onClicked)
    {
        Bind();
        KillTweens();

        LevelNumber = Mathf.Max(1, levelNumber);
        State = state;
        _onClicked = onClicked;

        if (levelNumberText != null)
        {
            levelNumberText.text = LevelNumber.ToString();
            levelNumberText.color = state == LevelNodeState.Locked
                ? new Color(0.84f, 0.87f, 0.92f, 0.85f)
                : Color.white;
        }

        ApplyStateVisuals(state, localization);
        ApplyDifficultyVisuals(difficulty, state, localization);
    }

    public void PlayLockedShake()
    {
        _shakeTween?.Kill();
        transform.localRotation = Quaternion.identity;
        _shakeTween = transform.DOShakeRotation(0.28f, new Vector3(0f, 0f, 9f), 14, 90f)
            .SetUpdate(true)
            .SetLink(gameObject)
            .OnComplete(() =>
            {
                _shakeTween = null;
                transform.localRotation = Quaternion.identity;
            });
    }

    private void ApplyStateVisuals(LevelNodeState state, LocalizationTableSO localization)
    {
        switch (state)
        {
            case LevelNodeState.Completed:
                if (frameImage != null) frameImage.color = CompletedFrameColor;
                if (statusBadgeRoot != null) statusBadgeRoot.SetActive(true);
                if (statusBadgeImage != null) statusBadgeImage.color = CompletedBadgeColor;
                if (statusBadgeText != null)
                {
                    statusBadgeText.text = localization != null ? localization.Get("map_done_badge") : "DONE";
                }
                if (lockIconRoot != null) lockIconRoot.SetActive(false);
                break;

            case LevelNodeState.Current:
                if (frameImage != null) frameImage.color = CurrentFrameColor;
                if (statusBadgeRoot != null) statusBadgeRoot.SetActive(true);
                if (statusBadgeImage != null) statusBadgeImage.color = CurrentBadgeColor;
                if (statusBadgeText != null)
                {
                    statusBadgeText.text = localization != null ? localization.Get("map_current_badge") : "CURRENT";
                }
                if (lockIconRoot != null) lockIconRoot.SetActive(false);

                _pulseTween = transform.DOScale(1.025f, 0.75f)
                    .SetEase(Ease.InOutSine)
                    .SetLoops(-1, LoopType.Yoyo)
                    .SetUpdate(true)
                    .SetLink(gameObject);
                break;

            default:
                if (frameImage != null) frameImage.color = LockedFrameColor;
                if (statusBadgeRoot != null) statusBadgeRoot.SetActive(false);
                if (lockIconRoot != null) lockIconRoot.SetActive(true);
                break;
        }
    }

    private void ApplyDifficultyVisuals(LevelDifficulty difficulty, LevelNodeState state, LocalizationTableSO localization)
    {
        bool showDifficulty = difficulty != LevelDifficulty.Normal;
        if (difficultyBadgeRoot != null) difficultyBadgeRoot.SetActive(showDifficulty);
        if (!showDifficulty) return;

        float alpha = state == LevelNodeState.Locked ? 0.65f : 1f;
        if (difficultyBadgeImage != null)
        {
            Color baseColor = difficulty == LevelDifficulty.SuperHard ? SuperHardBadgeColor : HardBadgeColor;
            baseColor.a = alpha;
            difficultyBadgeImage.color = baseColor;
        }

        if (difficultyBadgeText != null)
        {
            string key = difficulty == LevelDifficulty.SuperHard ? "difficulty_superhard" : "difficulty_hard";
            difficultyBadgeText.text = localization != null ? localization.Get(key) : key;
        }
    }

    private void HandleClicked()
    {
        _onClicked?.Invoke(this, LevelNumber, State);
    }

    private void KillTweens()
    {
        _pulseTween?.Kill();
        _pulseTween = null;
        _shakeTween?.Kill();
        _shakeTween = null;
        transform.localScale = Vector3.one;
        transform.localRotation = Quaternion.identity;
    }
}
