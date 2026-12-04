using System;
using System.Collections;
using DG.Tweening;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;

/// <summary>
/// Drives the LoadingCanvas progress bar, percentage label, and smooth fade transition into MainHub.
/// </summary>
public class LoadingScreenController : MonoBehaviour
{
    [Header("UI References (Authored in Prefab)")]
    [SerializeField] private CanvasGroup canvasGroup;
    [SerializeField] private Image progressFillImage;
    [SerializeField] private TextMeshProUGUI percentText;
    [SerializeField] private TextMeshProUGUI statusText;
    [SerializeField] private LocalizationTableSO localization;

    [Header("Timing")]
    [SerializeField, Min(0.2f)] private float loadingDuration = 1.35f;
    [SerializeField, Min(0.05f)] private float fadeOutDuration = 0.28f;
    [SerializeField, Min(0.05f)] private float transitionFadeInDuration = 0.18f;
    [SerializeField, Min(0.15f)] private float transitionLoadDuration = 0.55f;
    [SerializeField, Min(0.05f)] private float transitionFadeOutDuration = 0.24f;

    [Header("Progress Bar Layout")]
    [SerializeField, Min(0f)] private float fillHorizontalPadding = 12f;
    [SerializeField, Min(0f)] private float fillVerticalPadding = 9f;

    private Sequence _sequence;
    private Coroutine _startupCoroutine;

    public void PlayLoading(Action onCompleted)
    {
        StopStartupCoroutine();
        _sequence?.Kill();
        _sequence = null;
        gameObject.SetActive(true);

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = false;
        }

        if (statusText != null && localization != null)
        {
            statusText.text = localization.Get("loading_status");
        }

        SetProgress(0f);
        _startupCoroutine = StartCoroutine(PlayLoadingAfterSplashRoutine(onCompleted));
    }

    private IEnumerator PlayLoadingAfterSplashRoutine(Action onCompleted)
    {
        float waitElapsed = 0f;
        while (!SplashScreen.isFinished && waitElapsed < 6f)
        {
            waitElapsed += Time.unscaledDeltaTime;
            yield return null;
        }

        // Allow one visible frame after Unity splash ends before animating progress.
        yield return null;

        _startupCoroutine = null;
        StartLoadingSequence(onCompleted);
    }

    private void StartLoadingSequence(Action onCompleted)
    {
        _sequence?.Kill();
        SetProgress(0f);

        _sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        _sequence.Append(DOVirtual.Float(0f, 1f, loadingDuration, SetProgress).SetEase(Ease.InOutCubic));
        _sequence.AppendInterval(0.08f);
        if (canvasGroup != null)
        {
            _sequence.Append(canvasGroup.DOFade(0f, fadeOutDuration).SetEase(Ease.OutQuad));
        }
        _sequence.OnComplete(() =>
        {
            _sequence = null;
            gameObject.SetActive(false);
            onCompleted?.Invoke();
        });
    }

    public void PlayLevelTransition(int levelNumber, Action onMidpointLoad, Action onCompleted = null)
    {
        StopStartupCoroutine();
        _sequence?.Kill();
        _sequence = null;
        gameObject.SetActive(true);
        GameInputManager.SetLock(true);

        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = true;
            canvasGroup.interactable = false;
        }

        if (statusText != null && localization != null)
        {
            statusText.text = localization.Format("home_level_number", Mathf.Max(1, levelNumber));
        }

        SetProgress(0f);

        _sequence = DOTween.Sequence().SetUpdate(true).SetLink(gameObject);
        float fadeInDur = Mathf.Max(0.05f, transitionFadeInDuration);
        if (canvasGroup != null)
        {
            _sequence.Append(canvasGroup.DOFade(1f, fadeInDur).SetEase(Ease.OutQuad));
            _sequence.Join(DOVirtual.Float(0f, 0.35f, fadeInDur, SetProgress).SetEase(Ease.OutQuad));
        }
        else
        {
            _sequence.Append(DOVirtual.Float(0f, 0.35f, fadeInDur, SetProgress).SetEase(Ease.OutQuad));
        }

        _sequence.AppendCallback(() => onMidpointLoad?.Invoke());
        _sequence.Append(DOVirtual.Float(0.35f, 1f, Mathf.Max(0.15f, transitionLoadDuration), SetProgress).SetEase(Ease.InOutCubic));
        _sequence.AppendInterval(0.06f);
        if (canvasGroup != null)
        {
            _sequence.Append(canvasGroup.DOFade(0f, Mathf.Max(0.05f, transitionFadeOutDuration)).SetEase(Ease.OutQuad));
        }

        _sequence.OnComplete(() =>
        {
            _sequence = null;
            gameObject.SetActive(false);
            onCompleted?.Invoke();
        });
    }

    private void SetProgress(float value)
    {
        float clamped = Mathf.Clamp01(value);
        if (progressFillImage != null)
        {
            if (progressFillImage.type == Image.Type.Filled)
            {
                progressFillImage.enabled = true;
                progressFillImage.fillAmount = clamped;
            }
            else
            {
                RectTransform fillRect = progressFillImage.rectTransform;
                RectTransform parentRect = fillRect.parent as RectTransform;
                float parentWidth = parentRect != null
                    ? (parentRect.rect.width > 0f ? parentRect.rect.width : parentRect.sizeDelta.x)
                    : 0f;
                float maxFillWidth = Mathf.Max(0f, parentWidth - fillHorizontalPadding * 2f);
                float targetWidth = maxFillWidth * clamped;

                fillRect.anchorMin = new Vector2(0f, 0f);
                fillRect.anchorMax = new Vector2(0f, 1f);
                fillRect.pivot = new Vector2(0f, 0.5f);
                fillRect.anchoredPosition = new Vector2(fillHorizontalPadding, 0f);
                fillRect.sizeDelta = new Vector2(targetWidth, -fillVerticalPadding * 2f);
                progressFillImage.enabled = clamped > 0.001f && targetWidth > 0.5f;
            }
        }
        if (percentText != null)
        {
            percentText.text = $"{Mathf.RoundToInt(clamped * 100f)}%";
        }
    }

    private void StopStartupCoroutine()
    {
        if (_startupCoroutine != null)
        {
            StopCoroutine(_startupCoroutine);
            _startupCoroutine = null;
        }
    }

    private void OnDisable()
    {
        StopStartupCoroutine();
    }

    private void OnDestroy()
    {
        StopStartupCoroutine();
        _sequence?.Kill();
        _sequence = null;
    }
}
