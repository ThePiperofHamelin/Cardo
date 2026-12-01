using System.Collections;
using Mirrorhold.E0;
using TMPro;
using UnityEngine;

public class IntroSequence : MonoBehaviour
{
    [SerializeField, TextArea(2, 5)] private string[] passages;
    [SerializeField] private float firstScrollDuration = 20f;
    [SerializeField] private float secondsPerPassage = 3f;
    [SerializeField] private TMP_Text openingPassage;
    [SerializeField, Min(0f)] private float openingHoldSeconds = 15f;
    [SerializeField] private GameObject cinemaBars;
    [SerializeField] private float fadeDuration = 0.5f;
    [SerializeField] private float secondsBetweenPassages = 0.5f;
    [SerializeField] private GameObject instructionText;

    [SerializeField] private GameObject skipButton;
    public UnityEngine.Events.UnityEvent onFinished = new UnityEngine.Events.UnityEvent();
    private bool skipOpeningRequested;

    public void SkipOpeningPassage()
    {
        skipOpeningRequested = true;
        HideOpening();
    }

    private IEnumerator Start()
    {
        TMP_Text introText = GetComponent<TMP_Text>();
        if (instructionText != null)
            instructionText.SetActive(false);

        introText.maxVisibleCharacters = int.MaxValue;
        introText.text = "";

        bool campaign = gameObject.scene.name == "E0Intro";
        int first = 0;
        var store = campaign ? DistrictSaveStore.Open() : null;
        if (campaign && DistrictSaveStore.ResumeRequested)
        {
            DistrictSaveStore.ResumeRequested = false;
            store.TryRead(data => {
                if (!data.intro || data.passage >= passages.Length) return false;
                first = data.passage;
                return true;
            });
            if (first > 0) HideOpening();
        }
        for (int i = first; i < passages.Length; i++)
        {
            if (campaign && !store.Save(new DistrictCheckpoint { intro = true, passage = i }, out string error))
                Debug.LogWarning(error);
            if (i == 0)
            {
                yield return ShowOpening(passages[i]);
            }
            else
            {
                introText.text = passages[i];
                yield return FadeText(introText, 0f, 1f);
                yield return new WaitForSecondsRealtime(secondsPerPassage);
                yield return FadeText(introText, 1f, 0f);
                introText.text = "";
            }

            yield return new WaitForSecondsRealtime(secondsBetweenPassages);
        }
        cinemaBars.SetActive(false);                
        if (instructionText != null)
            instructionText.SetActive(true);
        onFinished.Invoke();
    }
    private IEnumerator ShowOpening(string passage)
    {
        skipOpeningRequested = false;
        openingPassage.text = passage;
        openingPassage.alpha = 0f;
        openingPassage.gameObject.SetActive(true);
        skipButton.SetActive(true);
        yield return FadeText(openingPassage, 0f, 1f, true);

        float endTime = Time.unscaledTime + openingHoldSeconds;
        while (!skipOpeningRequested && Time.unscaledTime < endTime)
            yield return null;
        if (!skipOpeningRequested)
            yield return FadeText(openingPassage, 1f, 0f, true);
        HideOpening();
    }

    private void HideOpening()
    {
        openingPassage.alpha = 0f;
        openingPassage.gameObject.SetActive(false);
        skipButton.SetActive(false);
    }

    private IEnumerator FadeText(TMP_Text text, float from, float to, bool skippable = false)
    {
        for (float elapsed = 0f; elapsed < fadeDuration; elapsed += Time.unscaledDeltaTime)
        {
            if (skippable && skipOpeningRequested) yield break;
            text.alpha = Mathf.Lerp(from, to, elapsed / fadeDuration);
            yield return null;
        }

        if (!skippable || !skipOpeningRequested) text.alpha = to;
    }
}
