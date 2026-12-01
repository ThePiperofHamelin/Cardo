using System;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;

namespace Mirrorhold.E0
{
    public interface IPlanningControls
    {
        E0KeyBindings KeyBindings { get; }
    }

    public enum E0Command { PanUp, PanLeft, PanDown, PanRight, RotateLeft, RotateRight, ZoomIn, ZoomOut, Pause }

    public sealed class E0KeyBindings : IDisposable
    {
        private struct Slot
        {
            public InputAction action;
            public int index;
            public string previousOverride;
        }

        private const string KeyboardPath = "<Keyboard>/";
        private readonly Slot[] slots = new Slot[9];
        public event Action Changed;

        public E0KeyBindings(InputActionMap map)
        {
            Register(E0Command.PanUp, map["Move"], "w");
            Register(E0Command.PanLeft, map["Move"], "a");
            Register(E0Command.PanDown, map["Move"], "s");
            Register(E0Command.PanRight, map["Move"], "d");
            Register(E0Command.RotateLeft, map["Rotate"], "q");
            Register(E0Command.RotateRight, map["Rotate"], "e");
            Register(E0Command.ZoomIn, map["ZoomIn"], "equals");
            Register(E0Command.ZoomOut, map["ZoomOut"], "minus");
            Register(E0Command.Pause, map["Pause"], "escape");
            foreach (var command in new[] { E0Command.ZoomIn, E0Command.ZoomOut, E0Command.Pause })
                slots[(int)command].action.Enable();
        }

        private static string Preference(E0Command command) => "Cardo.E0.Key." + command;

        private void Register(E0Command command, InputAction action, string key)
        {
            for (int i = 0; i < action.bindings.Count; i++)
            {
                var binding = action.bindings[i];
                if (binding.path != KeyboardPath + key) continue;
                slots[(int)command] = new Slot { action = action, index = i, previousOverride = binding.overridePath };
                var saved = PlayerPrefs.GetString(Preference(command));
                if (saved.StartsWith(KeyboardPath, StringComparison.Ordinal) && saved.Length > KeyboardPath.Length)
                    action.ApplyBindingOverride(i, saved);
                return;
            }
            throw new InvalidOperationException("Missing primary binding for " + command);
        }

        public bool Pressed(E0Command command) => slots[(int)command].action.WasPressedThisFrame();

        public string Label(E0Command command)
        {
            var slot = slots[(int)command];
            string path = slot.action.bindings[slot.index].effectivePath;
            switch (path)
            {
                case KeyboardPath + "equals": return "Plus";
                case KeyboardPath + "minus": return "Minus";
                case KeyboardPath + "escape": return "Esc";
                default: return InputControlPath.ToHumanReadableString(path, InputControlPath.HumanReadableStringOptions.OmitDevice);
            }
        }

        public bool Rebind(E0Command command, KeyControl key, out string message)
        {
            switch (key.keyCode)
            {
                case Key.LeftCtrl: case Key.RightCtrl: case Key.LeftShift: case Key.RightShift:
                case Key.LeftAlt: case Key.RightAlt: case Key.LeftMeta: case Key.RightMeta:
                case Key.Escape: case Key.PrintScreen:
                    message = "That key is reserved. Choose another key.";
                    return false;
            }
            string path = KeyboardPath + key.name;
            var target = slots[(int)command];
            foreach (var slot in slots)
                for (int i = 0; i < slot.action.bindings.Count; i++)
                {
                    if (slot.action == target.action && i == target.index) continue;
                    if (string.Equals(slot.action.bindings[i].effectivePath, path, StringComparison.OrdinalIgnoreCase))
                    {
                        message = "That key is in use. Choose another key.";
                        return false;
                    }
                }
            if (path == target.action.bindings[target.index].path)
            {
                target.action.RemoveBindingOverride(target.index);
                PlayerPrefs.DeleteKey(Preference(command));
            }
            else
            {
                target.action.ApplyBindingOverride(target.index, path);
                PlayerPrefs.SetString(Preference(command), path);
            }
            Changed?.Invoke();
            message = "Binding updated.";
            return true;
        }

        public void ResetDefaults()
        {
            for (int i = 0; i < slots.Length; i++)
            {
                slots[i].action.RemoveBindingOverride(slots[i].index);
                PlayerPrefs.DeleteKey(Preference((E0Command)i));
            }
            Changed?.Invoke();
        }

        public void Dispose()
        {
            foreach (var slot in slots)
            {
                if (slot.previousOverride == null) slot.action.RemoveBindingOverride(slot.index);
                else slot.action.ApplyBindingOverride(slot.index, slot.previousOverride);
            }
            foreach (var command in new[] { E0Command.ZoomIn, E0Command.ZoomOut, E0Command.Pause })
                slots[(int)command].action.Disable();
        }
    }
}
