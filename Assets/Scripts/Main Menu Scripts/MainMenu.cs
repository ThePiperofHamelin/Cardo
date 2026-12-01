using System.Linq;
using Mirrorhold.E0;
using TMPro;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

public class MainMenu : MonoBehaviour
{
    [SerializeField] string SceneToPlay;

    private void Start()
    {
        if (SceneToPlay != "E0Intro") return;
        var buttons = FindObjectsByType<Button>(FindObjectsInactive.Include, FindObjectsSortMode.None);
        var chapter = buttons.FirstOrDefault(b => b.name == "ChapterSelectButton" ||
            b.GetComponentInChildren<TMP_Text>(true)?.text == "Chapter Select");
        if (!chapter)
        {
            var start = buttons.FirstOrDefault(b => Enumerable.Range(0, b.onClick.GetPersistentEventCount())
                .Any(i => b.onClick.GetPersistentTarget(i) == this && b.onClick.GetPersistentMethodName(i) == nameof(PlayGame)));
            if (!start) return;
            chapter = buttons.FirstOrDefault(b => b != start && b.transform.parent == start.transform.parent &&
                b.GetComponentInChildren<TMP_Text>(true)?.text == "Button");
            if (!chapter)
            {
                chapter = Instantiate(start, start.transform.parent);
                var rect = (RectTransform)chapter.transform;
                rect.anchoredPosition += Vector2.right * (rect.rect.width + 14f);
            }
        }
        chapter.name = "Continue notebook";
        chapter.onClick = new Button.ButtonClickedEvent();
        chapter.onClick.AddListener(ContinueGame);
        var label = chapter.GetComponentInChildren<TMP_Text>(true);
        if (label) label.text = "Continue";
        chapter.gameObject.SetActive(true);
        chapter.interactable = DistrictSaveStore.Open().TryRead(_ => true);
    }

    public void ContinueGame()
    {
        string scene = null;
        if (!DistrictSaveStore.Open().TryRead(data => { scene = data.intro ? SceneToPlay : "E0"; return true; })) return;
        DistrictSaveStore.ResumeRequested = true;
        Time.timeScale = 1f;
        SceneManager.LoadSceneAsync(scene);
    }

    public void PlayGame()
    {
        DistrictSaveStore.ResumeRequested = false;
        SceneManager.LoadSceneAsync(SceneToPlay);
    }

    public void QuitGame()
    {
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#elif UNITY_STANDALONE
        Application.Quit();
#endif
    }
}
