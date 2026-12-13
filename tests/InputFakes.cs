using System.Collections.Generic;

namespace InControl;

public enum InputControlType
{
    None, Action1, Action2, Action3, Action4, Action5, Action6, Action7, Action8, Action9, Action10, Action11, Action12,
    LeftBumper, RightBumper, LeftTrigger, RightTrigger, LeftStickButton, RightStickButton,
    DPadUp, DPadDown, DPadLeft, DPadRight, Back, Start, Select, Options, Pause, Menu, Share, View, LeftStickUp
}

public sealed class InputControl
{
    public bool IsPressed { get; set; }
    public bool WasPressed { get; set; }
}

public sealed class InputDevice
{
    public bool IsAttached { get; set; } = true;
    private readonly Dictionary<InputControlType, InputControl> controls = new Dictionary<InputControlType, InputControl>();
    public InputControl GetControl(InputControlType type)
    {
        if (!controls.TryGetValue(type, out InputControl? control))
            controls.Add(type, control = new InputControl());
        return control;
    }
}

public static class InputManager
{
    public static InputDevice ActiveDevice { get; set; } = new InputDevice();
}
