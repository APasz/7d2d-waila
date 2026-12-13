using System;
using System.Linq;
using System.Xml.Linq;
using InControl;
using UnityEngine;

namespace Waila;

internal enum HudKeyMode
{
    Toggle,
    HoldToHide,
    HoldToShow
}

/// <summary>One keyboard/mouse key or mapped controller control, with optional keyboard modifiers.</summary>
internal readonly struct HudBinding : IEquatable<HudBinding>
{
    private static readonly KeyCode[] keys = ((KeyCode[])Enum.GetValues(typeof(KeyCode))).Distinct().Where(IsBindableKey).ToArray();
    private static readonly InputControlType[] controllerButtons =
    {
        InputControlType.Action1, InputControlType.Action2, InputControlType.Action3, InputControlType.Action4,
        InputControlType.Action5, InputControlType.Action6, InputControlType.Action7, InputControlType.Action8,
        InputControlType.Action9, InputControlType.Action10, InputControlType.Action11, InputControlType.Action12,
        InputControlType.LeftBumper, InputControlType.RightBumper, InputControlType.LeftTrigger, InputControlType.RightTrigger,
        InputControlType.LeftStickButton, InputControlType.RightStickButton,
        InputControlType.DPadUp, InputControlType.DPadDown, InputControlType.DPadLeft, InputControlType.DPadRight,
        InputControlType.Back, InputControlType.Start, InputControlType.Select, InputControlType.Options,
        InputControlType.Pause, InputControlType.Menu, InputControlType.Share, InputControlType.View
    };

    internal KeyCode Key { get; }
    internal InputControlType Controller { get; }
    internal bool Control { get; }
    internal bool Shift { get; }
    internal bool Alt { get; }
    internal bool Command { get; }
    internal bool IsBound => Key != KeyCode.None || Controller != InputControlType.None;
    internal bool TriggerHeld => ReadTrigger(null);
    internal bool IsHeld => IsBound && TriggerHeld && ModifiersMatch;
    internal bool ModifiersMatch => Control == Held(KeyCode.LeftControl, KeyCode.RightControl) &&
        Shift == Held(KeyCode.LeftShift, KeyCode.RightShift) && Alt == Held(KeyCode.LeftAlt, KeyCode.RightAlt) &&
        Command == Held(KeyCode.LeftCommand, KeyCode.RightCommand);

    internal static InputDevice? ActiveController
    {
        get
        {
            InputDevice device = InputManager.ActiveDevice;
            return device.IsAttached ? device : null;
        }
    }

    internal bool ReadTrigger(InputDevice? device)
    {
        if (Key != KeyCode.None)
            return Input.GetKey(Key);
        if (Controller == InputControlType.None)
            return false;
        InputDevice controller = device ?? InputManager.ActiveDevice;
        return controller.IsAttached && controller.GetControl(Controller).IsPressed;
    }

    internal HudBinding(KeyCode key, InputControlType controller = InputControlType.None,
        bool control = false, bool shift = false, bool alt = false, bool command = false)
    {
        if ((key != KeyCode.None && !IsBindableKey(key)) ||
            (controller != InputControlType.None && !controllerButtons.Contains(controller)) ||
            (key != KeyCode.None && controller != InputControlType.None) ||
            (key == KeyCode.None && controller == InputControlType.None && (control || shift || alt || command)))
            throw new FormatException("A Waila binding requires one keyboard/mouse key or controller button, with optional modifiers. Escape is reserved.");
        Key = key;
        Controller = controller;
        Control = control;
        Shift = shift;
        Alt = alt;
        Command = command;
    }

    private static bool IsBindableKey(KeyCode key) => Enum.IsDefined(typeof(KeyCode), key) &&
        key > KeyCode.None && key <= KeyCode.Mouse6 && key is not KeyCode.Escape and
        not KeyCode.LeftControl and not KeyCode.RightControl and not KeyCode.LeftShift and not KeyCode.RightShift and
        not KeyCode.LeftAlt and not KeyCode.RightAlt and not KeyCode.LeftCommand and not KeyCode.RightCommand and
        not KeyCode.LeftWindows and not KeyCode.RightWindows and not KeyCode.AltGr;

    private static bool Held(KeyCode left, KeyCode right) => Input.GetKey(left) || Input.GetKey(right);

    internal static bool AnyTriggerHeld()
    {
        if (Input.anyKey)
            foreach (KeyCode key in keys)
                if (Input.GetKey(key))
                    return true;
        InputDevice? device = ActiveController;
        if (device == null)
            return false;
        foreach (InputControlType button in controllerButtons)
            if (device.GetControl(button).IsPressed)
                return true;
        return false;
    }

    internal static bool TryCapture(out HudBinding binding)
    {
        KeyCode key = KeyCode.None;
        InputControlType controller = InputControlType.None;
        if (Input.anyKeyDown)
            foreach (KeyCode candidate in keys)
                if (Input.GetKeyDown(candidate))
                {
                    key = candidate;
                    break;
                }
        if (key == KeyCode.None && ActiveController is InputDevice device)
        {
            foreach (InputControlType candidate in controllerButtons)
                if (device.GetControl(candidate).WasPressed)
                {
                    controller = candidate;
                    break;
                }
        }
        binding = key == KeyCode.None && controller == InputControlType.None ? default : new HudBinding(key, controller,
            Held(KeyCode.LeftControl, KeyCode.RightControl), Held(KeyCode.LeftShift, KeyCode.RightShift),
            Held(KeyCode.LeftAlt, KeyCode.RightAlt), Held(KeyCode.LeftCommand, KeyCode.RightCommand));
        return binding.IsBound;
    }

    internal string DisplayValue()
    {
        if (!IsBound)
            return Text.Get("wailaBindingUnbound");
        string name = Controller != InputControlType.None ? Text.Format("wailaBindingController", Controller) :
            Key >= KeyCode.Mouse0 ? Text.Format("wailaBindingMouse", (int)Key - (int)KeyCode.Mouse0 + 1) :
            Key >= KeyCode.Alpha0 && Key <= KeyCode.Alpha9 ? ((int)Key - (int)KeyCode.Alpha0).ToString(System.Globalization.CultureInfo.InvariantCulture) : Key.ToString();
        return (Control ? "Ctrl+" : string.Empty) + (Shift ? "Shift+" : string.Empty) +
            (Alt ? "Alt+" : string.Empty) + (Command ? "Cmd+" : string.Empty) + name;
    }

    internal static HudBinding Read(XElement root, HudBinding defaults) => new HudBinding(
        XmlConfig.ReadEnum(root, "hotkey_key", defaults.Key), XmlConfig.ReadEnum(root, "hotkey_controller", defaults.Controller),
        XmlConfig.ReadBool(root, "hotkey_ctrl", defaults.Control), XmlConfig.ReadBool(root, "hotkey_shift", defaults.Shift),
        XmlConfig.ReadBool(root, "hotkey_alt", defaults.Alt), XmlConfig.ReadBool(root, "hotkey_command", defaults.Command));

    internal void Write(XElement root)
    {
        root.SetAttributeValue("hotkey_key", Key);
        root.SetAttributeValue("hotkey_controller", Controller);
        root.SetAttributeValue("hotkey_ctrl", Control);
        root.SetAttributeValue("hotkey_shift", Shift);
        root.SetAttributeValue("hotkey_alt", Alt);
        root.SetAttributeValue("hotkey_command", Command);
    }

    public bool Equals(HudBinding other) => Key == other.Key && Controller == other.Controller && Control == other.Control &&
        Shift == other.Shift && Alt == other.Alt && Command == other.Command;
    public override bool Equals(object? obj) => obj is HudBinding other && Equals(other);
    public override int GetHashCode() => ((int)Key * 397 ^ (int)Controller) * 397 ^
        Control.GetHashCode() ^ Shift.GetHashCode() ^ Alt.GetHashCode() ^ Command.GetHashCode();
}

/// <summary>Session visibility; blocked input must be released before it can act again.</summary>
internal struct HudInput
{
    private HudBinding binding;
    private HudKeyMode mode;
    private bool toggledHidden;
    private bool wasTriggerHeld;
    private bool requireRelease;
    private InputDevice? controllerDevice;
    internal bool Hidden { get; private set; }

    internal void Suspend()
    {
        requireRelease = true;
        controllerDevice = null;
    }

    internal void Update(HudSettings settings, bool allowed, bool reset)
    {
        if (reset || !binding.Equals(settings.Binding) || mode != settings.KeyMode)
        {
            binding = settings.Binding;
            mode = settings.KeyMode;
            toggledHidden = false;
            requireRelease = true;
        }
        InputDevice? device = binding.Controller != InputControlType.None ? HudBinding.ActiveController : null;
        if (!ReferenceEquals(device, controllerDevice))
            requireRelease = true;
        controllerDevice = device;
        bool trigger = binding.ReadTrigger(device);
        if (!allowed)
            requireRelease = true;
        else if (!trigger)
            requireRelease = false;
        bool held = allowed && !requireRelease && trigger && binding.ModifiersMatch;
        if (held && !wasTriggerHeld && mode == HudKeyMode.Toggle)
            toggledHidden = !toggledHidden;
        wasTriggerHeld = trigger;
        Hidden = binding.IsBound && (mode switch
        {
            HudKeyMode.Toggle => toggledHidden,
            HudKeyMode.HoldToHide => held,
            HudKeyMode.HoldToShow => !held,
            _ => throw new InvalidOperationException("Unknown Waila keybind mode.")
        });
    }
}
