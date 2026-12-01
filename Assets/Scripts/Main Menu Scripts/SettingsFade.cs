using System;
using System.Collections;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

public sealed class SettingsFade : MonoBehaviour
{
    [SerializeField] private CanvasGroup curtain;
    [SerializeField] private AnimationClip cover;
    [SerializeField] private AnimationClip reveal;
    [SerializeField, Min(0f)] private float secondsPerFade = .24f;

    public bool IsRunning { get; private set; }

    private void Awake()
    {
        // Non-legacy clips need an Animator on the sampled object in standalone players.
        if (!curtain.TryGetComponent<Animator>(out _))
            curtain.gameObject.AddComponent<Animator>();
    }

    public void Switch(Action atBlack, GameObject destination)
    {
        if (IsRunning) return;
        IsRunning = true;
        gameObject.SetActive(true);
        // Keep keyboard Submit on the curtain while its raycaster blocks pointer input.
        EventSystem.current?.SetSelectedGameObject(curtain.gameObject);
        StartCoroutine(SwitchScreen(atBlack, destination));
    }

    private IEnumerator SwitchScreen(Action atBlack, GameObject destination)
    {
        yield return Play(cover);
        atBlack();
        yield return null;
        yield return Play(reveal);
        IsRunning = false;
        gameObject.SetActive(false);
        if (!EventSystem.current || !destination || !destination.activeInHierarchy) yield break;
        foreach (var control in destination.GetComponentsInChildren<Selectable>())
        {
            if (!control.IsInteractable()) continue;
            control.Select();
            break;
        }
    }

    private IEnumerator Play(AnimationClip clip)
    {
        // Sample the team's original CanvasGroup curves using real time, including while paused.
        for (float elapsed = 0f; elapsed < secondsPerFade; elapsed += Time.unscaledDeltaTime)
        {
            clip.SampleAnimation(curtain.gameObject, clip.length * elapsed / secondsPerFade);
            yield return null;
        }
        clip.SampleAnimation(curtain.gameObject, clip.length);
    }
}
