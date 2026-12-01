using UnityEngine;
using UnityEngine.SceneManagement;

public sealed class E0IntroExit : MonoBehaviour
{
    public void EnterDistrict() => SceneManager.LoadSceneAsync("E0");
}
