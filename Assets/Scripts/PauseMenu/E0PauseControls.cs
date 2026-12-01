using System;
using Mirrorhold.E0;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

public sealed class E0PauseControls : MonoBehaviour
{
    [Serializable]
    public struct Entry
    {
        public E0Command command;
        public Button button;
        public TMP_Text label;
    }

    [SerializeField] private Entry[] bindings;
    [SerializeField] private Button restore;
    [SerializeField] private TMP_Text status;
    private E0KeyBindings keys;
    private int listening = -1;
    private int captureFrame = -1;
    private const string Instructions = "Select a key to change it.";
    public bool CapturingInput => listening >= 0 || captureFrame == Time.frameCount;

    private void Awake()
    {
        for (int i = 0; i < bindings.Length; i++)
        {
            int index = i;
            bindings[i].button.onClick.AddListener(() => Listen(index));
        }
        restore.onClick.AddListener(Restore);
    }

    private void OnEnable()
    {
        keys = FindAnyObjectByType<PauseMenu>().KeyBindings;
        listening = -1;
        Refresh(Instructions);
    }

    private void OnDisable() => listening = -1;

    private void Listen(int index)
    {
        listening = index;
        captureFrame = Time.frameCount;
        EventSystem.current?.SetSelectedGameObject(null);
        Refresh("Press a key. Esc cancels.");
    }

    private void Update()
    {
        if (listening < 0 || captureFrame == Time.frameCount || Keyboard.current == null) return;
        foreach (var key in Keyboard.current.allKeys)
        {
            if (!key.wasPressedThisFrame) continue;
            captureFrame = Time.frameCount;
            if (key.keyCode == Key.Escape)
            {
                listening = -1;
                Refresh("Change cancelled.");
            }
            else
            {
                if (keys.Rebind(bindings[listening].command, key, out string message)) listening = -1;
                Refresh(message);
            }
            break;
        }
    }

    private void Restore()
    {
        listening = -1;
        keys.ResetDefaults();
        Refresh("Default bindings restored.");
    }

    private void Refresh(string message)
    {
        for (int i = 0; i < bindings.Length; i++)
        {
            var command = bindings[i].command;
            string modifier = command == E0Command.ZoomIn || command == E0Command.ZoomOut ? "Ctrl + " : "";
            bindings[i].label.text = i == listening ? "…" : modifier + keys.Label(command);
        }
        status.text = message;
    }
}
