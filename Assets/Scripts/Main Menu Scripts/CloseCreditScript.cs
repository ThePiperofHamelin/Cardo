using UnityEngine;
using UnityEngine.InputSystem;

public class CloseCreditScript : MonoBehaviour
{
    [SerializeField] private GameObject MainMenu;
    private float initializationTime;


    void OnEnable()
    {
        initializationTime = Time.unscaledTime;
    }
    void Update()
    {
        CheckPress();
    }

    private void CheckPress()
    {
    float timeSinceInitialization = Time.unscaledTime - initializationTime;
     if (timeSinceInitialization > 1)
        {
        if (Keyboard.current != null && Keyboard.current.escapeKey.wasPressedThisFrame) {
        CloseCredits();  
        }
    }           
    }

    private void CloseCredits()
    {
        gameObject.SetActive(false);
        MainMenu.SetActive(true);
    }
}
