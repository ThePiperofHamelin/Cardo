using System;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;


public class SettingsNavigation : MonoBehaviour
{
    [SerializeField] private GameObject[] _pages;
    [SerializeField] private Button[] _tab_buttons;
    [SerializeField] private SettingsFade fadePrefab;
    [SerializeField] private GameObject returnScreen;
    private SettingsFade fade;
    private int activeTab;

    public bool IsOpenOrSwitching => gameObject.activeSelf || (fade && fade.IsRunning);

    private void OnEnable()
    {
        SetTab(0);
    }

    public void OpenSettings()
    {
        if (gameObject.activeSelf || !returnScreen) return;
        Transition(() =>
        {
            returnScreen.SetActive(false);
            gameObject.SetActive(true);
        }, gameObject);
    }

    public void Back()
    {
        if (!gameObject.activeSelf || !returnScreen) return;
        PlayerPrefs.Save();
        Transition(() =>
        {
            gameObject.SetActive(false);
            returnScreen.SetActive(true);
        }, returnScreen);
    }

    public void ShowTab(int index)
    {
        if (!isActiveAndEnabled || index < 0 || index >= _pages.Length || index == activeTab) return;
        Transition(() => SetTab(index), gameObject);
    }

    private void SetTab(int index)
    {
        activeTab = index;
        for (int i = 0; i < _pages.Length; i++)
        {
            _pages[i].SetActive(i == index);
            _tab_buttons[i].interactable = i != index;
        }
    }

    private void Transition(Action change, GameObject destination)
    {
        if (!fade)
        {
            fade = Instantiate(fadePrefab);
            SceneManager.MoveGameObjectToScene(fade.gameObject, gameObject.scene);
        }
        fade.Switch(change, destination);
    }

    private void OnDestroy()
    {
        if (fade) Destroy(fade.gameObject);
    }
}
