using System;
using Mirrorhold.E0;
using TMPro;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.InputSystem;


[Serializable]
public class PauseEvent : UnityEvent<bool>
{
}

public class PauseMenu : MonoBehaviour
{
    
    [SerializeField] private GameObject PauseMenuObject;
    [SerializeField] private PauseEvent OnPause;
    [SerializeField] private SettingsNavigation settings;
    [SerializeField] private MusicManager settingsMusicPrefab;
    [SerializeField] private MonoBehaviour bindingsOwner;
    private IPlanningControls desk;
    public E0KeyBindings KeyBindings => desk?.KeyBindings;
    private E0PauseControls controls;
    private TMP_Dropdown[] dropdowns;
    private bool dropdownWasOpen;

    private void Start()
    {
        desk = bindingsOwner as IPlanningControls ?? FindAnyObjectByType<E0CouncilDesk>();
        if (settings)
        {
            controls = settings.GetComponentInChildren<E0PauseControls>(true);
            dropdowns = settings.GetComponentsInChildren<TMP_Dropdown>(true);
        }
        if (!MusicManager.Instance && settingsMusicPrefab) Instantiate(settingsMusicPrefab);
    }

    private void LateUpdate()
    {
        dropdownWasOpen = dropdowns != null && Array.Exists(dropdowns, d => d.IsExpanded);
    }

    void Update()
    {
        CheckForPause();
    }


    private void CheckForPause()
    {
        if (controls && controls.isActiveAndEnabled && controls.CapturingInput) return;
        bool escape = Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame;
        bool pausePressed = KeyBindings?.Pressed(E0Command.Pause) ?? escape;
        if (pausePressed || (escape && settings && settings.gameObject.activeSelf))
        {
            if (settings && settings.IsOpenOrSwitching)
            {
                if (dropdownWasOpen)
                {
                    foreach (var dropdown in dropdowns) if (dropdown.IsExpanded) dropdown.Hide();
                    return;
                }
                settings.Back();
            }
            else if (PauseMenuObject.activeSelf)
            {
                ResumeGame();
            }
            else
            {
                PauseGame();
            }
        }
    }

    public void OpenSettings()
    {
        settings.OpenSettings();
    }
    public void ResumeGame()
    {
        OnPause.Invoke(false);
        PauseMenuObject.SetActive(false);
        Time.timeScale = 1;
        Debug.Log("Time scale: " + Time.timeScale);
    }


    private void PauseGame()
    {
        (desk as E0CouncilDesk)?.SaveNotebook(false);
        OnPause.Invoke(true);
        Time.timeScale = 0;
        PauseMenuObject.SetActive(true);
        Debug.Log("Time scale: " + Time.timeScale);
    }

    public void QuitToMenu()
    {
        Time.timeScale = 1;
        (desk as E0CouncilDesk)?.SaveNotebook(false);
        UnityEngine.SceneManagement.SceneManager.LoadScene("Menu");
    }
}
