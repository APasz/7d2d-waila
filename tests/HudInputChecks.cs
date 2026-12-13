using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text;
using System.Xml.Linq;
using InControl;
using UnityEngine;
using Waila;
using HudFixture = HudBehaviorChecks.HudFixture;

internal static class HudInputChecks
{
    internal static void Run(HudDefinition definition, Action<bool, string> check)
    {
        try
        {
            CheckBindings(definition, check);
            CheckRuntime(definition, check);
            CheckInputTransitions(definition, check);
            CheckDisconnectedControllers(definition, check);
        }
        finally { ResetInput(); }
    }

    internal static void ResetInput()
    {
        Input.HeldKeys.Clear();
        Input.PressedKeys.Clear();
        InputManager.ActiveDevice = new InputDevice();
        Application.isFocused = true;
    }

    private static void CheckBindings(HudDefinition definition, Action<bool, string> check)
    {
        HudSettings defaults = definition.Defaults;
        check(!defaults.Binding.IsBound && defaults.KeyMode == HudKeyMode.Toggle &&
            !defaults.ShowNativeBarWhenHidden && !defaults.KeepEffectsWhenHidden, "Hotkeys start unbound with minimal hidden UI.");
        foreach (HudBinding binding in new[]
        {
            new HudBinding(KeyCode.H, control: true, shift: true), new HudBinding(KeyCode.Mouse3, alt: true),
            new HudBinding(KeyCode.None, InputControlType.RightTrigger, command: true)
        })
        {
            HudSettings changed = defaults.With(binding: binding, keyMode: HudKeyMode.HoldToShow,
                showNativeBarWhenHidden: true, keepEffectsWhenHidden: true);
            XElement xml = changed.ToXml();
            using MemoryStream stream = new MemoryStream(Encoding.UTF8.GetBytes(xml.ToString()));
            HudSettings restored = SettingsStore.Read(stream, defaults);
            check(XNode.DeepEquals(restored.ToXml(), xml) && ReferenceEquals(changed, changed.With(binding: binding)),
                "Keyboard, mouse and controller chords persist with typed settings and unchanged edits reuse their snapshot.");
            foreach (XAttribute attribute in xml.Attributes().Where(attribute => attribute.Name.LocalName.StartsWith("hotkey_", StringComparison.Ordinal) ||
                attribute.Name.LocalName.StartsWith("hidden_", StringComparison.Ordinal)).ToArray())
                attribute.Remove();
            check(HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y, changed).Binding.Equals(binding) &&
                HudSettings.Read(xml, changed.Anchor, changed.X, changed.Y, changed).KeepEffectsWhenHidden,
                "Old files inherit configured binding, mode and hidden-display defaults.");
        }
        foreach (Action invalid in new Action[]
        {
            () => new HudBinding(KeyCode.Escape), () => new HudBinding(KeyCode.LeftControl),
            () => new HudBinding(KeyCode.AltGr), () => new HudBinding(KeyCode.LeftWindows),
            () => new HudBinding(KeyCode.JoystickButton0), () => new HudBinding((KeyCode)999),
            () => new HudBinding(KeyCode.H, InputControlType.Action1), () => new HudBinding(KeyCode.None, control: true),
            () => new HudBinding(KeyCode.None, InputControlType.LeftStickUp)
        })
        {
            bool rejected = false;
            try { invalid(); }
            catch (FormatException) { rejected = true; }
            check(rejected, "Invalid, reserved, analog-stick and ambiguous input bindings fail validation.");
        }
        foreach ((string name, string value) in new[]
        {
            ("hotkey_key", "999"), ("hotkey_key", "Escape"), ("hotkey_mode", "0"),
            ("hotkey_controller", "LeftStickUp"), ("hotkey_ctrl", "yes"), ("hidden_effects", "native")
        })
        {
            XElement invalid = defaults.ToXml();
            invalid.SetAttributeValue(name, value);
            bool rejected = false;
            try { HudSettings.Read(invalid, defaults.Anchor, defaults.X, defaults.Y); }
            catch (FormatException) { rejected = true; }
            check(rejected, "Malformed persisted hotkey preferences fail explicitly.");
        }
        Input.HeldKeys.UnionWith(new[] { KeyCode.H, KeyCode.RightControl });
        HudBinding chord = new HudBinding(KeyCode.H, control: true);
        check(chord.IsHeld && !new HudBinding(KeyCode.H).IsHeld, "Either modifier side works and unrequested modifiers cannot fire a chord.");
        Input.HeldKeys.Add(KeyCode.LeftShift);
        check(!chord.IsHeld, "Extra modifiers must match the saved binding exactly.");
        ResetInput();
        Input.HeldKeys.Add(KeyCode.Mouse4);
        Input.PressedKeys.Add(KeyCode.Mouse4);
        check(HudBinding.TryCapture(out HudBinding mouse) && mouse.Key == KeyCode.Mouse4 && mouse.IsHeld,
            "Mouse buttons can be captured and read without depending on a keyboard event.");
        ResetInput();
        InputControl trigger = InputManager.ActiveDevice.GetControl(InputControlType.LeftTrigger);
        trigger.IsPressed = trigger.WasPressed = true;
        check(HudBinding.TryCapture(out HudBinding controller) && controller.Controller == InputControlType.LeftTrigger && controller.IsHeld,
            "Mapped controller triggers support both capture and hold state.");
        ResetInput();
    }

    private static void CheckRuntime(HudDefinition definition, Action<bool, string> check)
    {
        HudDefinition bound = new HudDefinition(definition.Defaults.With(binding: new HudBinding(KeyCode.H)));
        using (HudFixture fixture = new HudFixture(bound))
        {
            fixture.Poll();
            HudSettings saved = ModApi.Preferences!.Current;
            int reads = fixture.World.Reads;
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            check(fixture.Hud.HiddenByKeybind && !fixture.Content.IsVisible && fixture.World.Reads == reads &&
                ReferenceEquals(saved, ModApi.Preferences.Current) && !ModApi.Preferences.Dirty,
                "A toggle hides immediately, stops target reads and never dirties saved preferences.");
            fixture.Hud.Update(0f);
            check(fixture.Hud.HiddenByKeybind, "Holding the toggle does not repeat it.");
            fixture.Hud.OnClose();
            fixture.Hud.OnOpen();
            fixture.Hud.Update(0f);
            check(fixture.Hud.HiddenByKeybind, "Opening and closing a pause menu preserves session visibility and consumes its held input.");
            Input.HeldKeys.Clear();
            fixture.Hud.Update(0f);
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            check(!fixture.Hud.HiddenByKeybind && fixture.Content.IsVisible && fixture.World.Reads > reads,
                "Showing the HUD reacquires its target immediately, before the next configured poll.");
            Input.HeldKeys.Clear();
            fixture.Hud.Update(0f);
            foreach ((string name, Action<bool> block) in new (string, Action<bool>)[]
            {
                ("typing/chat/console", active => fixture.Ui.windowManager.InputActive = active),
                ("modal menu", active => fixture.Ui.windowManager.ModalOpen = active),
                ("cursor menu", active => fixture.Ui.windowManager.CursorOpen = active),
                ("locked input", active => fixture.Ui.windowManager.IsInputLocked = active),
                ("application focus", active => Application.isFocused = !active),
                ("global HUD hiding", active => fixture.Ui.windowManager.HudEnabled = !active),
                ("death", active => fixture.Player.Alive = !active)
            })
            {
                block(true);
                Input.HeldKeys.Add(KeyCode.H);
                fixture.Hud.Update(0f);
                block(false);
                fixture.Hud.Update(0f);
                check(!fixture.Hud.HiddenByKeybind, $"A key held through {name} cannot trigger on returning to gameplay.");
                Input.HeldKeys.Clear();
                fixture.Hud.Update(0f);
            }
            fixture.Focus(new EntityPlayer { EntityName = "Target" });
            fixture.Poll();
            check(fixture.Hud.HasEntityTarget, "Prepare a focused entity for hotkey lifecycle checks.");
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            check(!fixture.Hud.HasEntityTarget, "Hotkey hiding releases lingering and focused entity references immediately.");
            foreach (bool restoreNative in new[] { false, true })
            {
                ModApi.Preferences.Update(saved.With(showNativeBarWhenHidden: restoreNative));
                fixture.Hud.Update(0f);
                check(fixture.Hud.ReplacesNativeBar(false) == !restoreNative && fixture.Hud.ReplacesNativeBar(true) == !restoreNative,
                    "The hidden native-bar choice applies independently to both replacement categories.");
            }
            ModApi.Preferences.Update(saved.With(enabled: false));
            fixture.Hud.Update(0f);
            check(!fixture.Hud.ReplacesNativeBar(false) && !fixture.Hud.ReplacesNativeBar(true),
                "Enabled off restores native bars regardless of the session's hidden state.");
        }
        ResetInput();
        foreach (HudKeyMode mode in new[] { HudKeyMode.HoldToHide, HudKeyMode.HoldToShow })
        {
            using HudFixture fixture = new HudFixture(new HudDefinition(bound.Defaults.With(keyMode: mode)));
            fixture.Poll();
            check(fixture.Content.IsVisible == (mode == HudKeyMode.HoldToHide), "Hold modes have the correct idle visibility.");
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible == (mode == HudKeyMode.HoldToShow), "Holding the input applies the selected visibility mode.");
            Input.HeldKeys.Clear();
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible == (mode == HudKeyMode.HoldToHide), "Releasing restores each hold mode immediately.");
            ModApi.Preferences!.Update(bound.Defaults.With(keyMode: mode, binding: default(HudBinding)));
            fixture.Hud.Update(0f);
            check(fixture.Content.IsVisible, "An unbound Hold-to-show mode cannot strand the HUD invisibly.");
        }
        using (HudFixture fixture = new HudFixture(bound))
        {
            fixture.Poll();
            check(fixture.Content.IsVisible && !fixture.Hud.HiddenByKeybind, "A new HUD session starts with no persisted toggle state.");
            for (int index = 0; index < 100; index++)
                fixture.Hud.Update(0f);
            long before = GC.GetAllocatedBytesForCurrentThread();
            int keyReads = Input.KeyReads;
            for (int index = 0; index < 1000; index++)
                fixture.Hud.Update(0f);
            check(before == GC.GetAllocatedBytesForCurrentThread(), "Idle hotkey polling creates no managed allocations.");
            check(Input.KeyReads - keyReads == 1000, "An idle keyboard binding reads its trigger only once per active frame.");
            fixture.Hud.OnClose();
            keyReads = Input.KeyReads;
            fixture.Hud.Update(0f);
            check(Input.KeyReads == keyReads, "Closed HUDs do not poll their configured input.");
        }
    }

    private static void CheckInputTransitions(HudDefinition definition, Action<bool, string> check)
    {
        HudDefinition bound = new HudDefinition(definition.Defaults.With(binding: new HudBinding(KeyCode.H)));
        using (HudFixture fixture = new HudFixture(bound))
        {
            fixture.Poll();
            fixture.Ui.windowManager.ModalOpen = true;
            fixture.Hud.Update(0f);
            fixture.Ui.windowManager.ModalOpen = false;
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            check(!fixture.Hud.HiddenByKeybind, "An input arriving on the menu-closing frame must be released before it can toggle Waila.");
            Input.HeldKeys.Clear();
            fixture.Hud.Update(0f);
            Application.isFocused = false;
            Input.HeldKeys.Add(KeyCode.H);
            Application.isFocused = true;
            fixture.Hud.Update(0f);
            check(!fixture.Hud.HiddenByKeybind, "Focus loss suspends input even when Unity sends no HUD update while unfocused.");
            Input.HeldKeys.Clear();
            fixture.Hud.Update(0f);
            ModApi.Preferences!.Update(bound.Defaults.With(binding: new HudBinding(KeyCode.H, control: true)));
            fixture.Hud.Update(0f);
            Input.HeldKeys.UnionWith(new[] { KeyCode.H, KeyCode.LeftControl });
            fixture.Hud.Update(0f);
            check(fixture.Hud.HiddenByKeybind, "A complete chord toggles on its trigger press.");
            Input.HeldKeys.Remove(KeyCode.LeftControl);
            fixture.Hud.Update(0f);
            Input.HeldKeys.Add(KeyCode.RightControl);
            fixture.Hud.Update(0f);
            check(fixture.Hud.HiddenByKeybind, "Changing modifier sides while holding the trigger cannot toggle repeatedly.");
        }
        ResetInput();
        foreach (Action<HudFixture> replace in new Action<HudFixture>[]
        {
            fixture => fixture.Player.world = new World(),
            fixture => fixture.Ui.entityPlayer = new EntityPlayerLocal { world = fixture.World },
            fixture => fixture.Ui.xui = new XUi(),
            fixture => fixture.Hud.WindowGroup.playerUI = new LocalPlayerUI { entityPlayer = fixture.Player, xui = fixture.Ui.xui }
        })
        {
            using HudFixture fixture = new HudFixture(bound);
            fixture.Poll();
            Input.HeldKeys.Add(KeyCode.H);
            fixture.Hud.Update(0f);
            Input.HeldKeys.Clear();
            fixture.Hud.OnClose();
            replace(fixture);
            fixture.Hud.OnOpen();
            fixture.Hud.Update(0f);
            check(!fixture.Hud.HiddenByKeybind, "Replacing player, world or UI while the HUD is closed starts a fresh visibility session.");
        }
        ResetInput();
        using (HudFixture fixture = new HudFixture(new HudDefinition(definition.Defaults.With(
            binding: new HudBinding(KeyCode.None, InputControlType.Action1)))))
        {
            fixture.Poll();
            InputDevice replacement = new InputDevice();
            replacement.GetControl(InputControlType.Action1).IsPressed = true;
            InputManager.ActiveDevice = replacement;
            fixture.Hud.Update(0f);
            check(!fixture.Hud.HiddenByKeybind, "A held button on a newly active controller must be released before it can toggle Waila.");
            replacement.GetControl(InputControlType.Action1).IsPressed = false;
            fixture.Hud.Update(0f);
            replacement.GetControl(InputControlType.Action1).IsPressed = true;
            fixture.Hud.Update(0f);
            check(fixture.Hud.HiddenByKeybind, "A newly active controller works after its input is released and pressed again.");
        }
        ResetInput();
        using (HudFixture fixture = new HudFixture(bound))
        {
            WeakReference world = CloseOldWorld(fixture);
            GC.Collect();
            GC.WaitForPendingFinalizers();
            GC.Collect();
            check(!world.IsAlive, "Remembering a closed HUD session cannot retain its disconnected world.");
        }
        check(Application.FocusSubscribers == 0, "HUD cleanup releases application-focus handlers.");
    }

    private static void CheckDisconnectedControllers(HudDefinition definition, Action<bool, string> check)
    {
        foreach (HudKeyMode mode in Enum.GetValues(typeof(HudKeyMode)))
        {
            ResetInput();
            HudBinding binding = new HudBinding(KeyCode.None, InputControlType.Action1);
            HudSettings settings = definition.Defaults.With(binding: binding, keyMode: mode);
            InputDevice device = InputManager.ActiveDevice;
            InputControl button = device.GetControl(binding.Controller);
            HudInput input = default;
            input.Update(settings, allowed: true, reset: false);
            button.IsPressed = button.WasPressed = true;
            input.Update(settings, allowed: true, reset: false);
            for (int index = 0; index < 100; index++)
                input.Update(settings, allowed: true, reset: false);
            long allocations = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1000; index++)
                input.Update(settings, allowed: true, reset: false);
            check(GC.GetAllocatedBytesForCurrentThread() == allocations,
                "Steady controller polling allocates no managed memory in any visibility mode.");
            device.IsAttached = false;
            input.Update(settings, allowed: true, reset: false);
            check(!binding.TriggerHeld && !HudBinding.AnyTriggerHeld() && !HudBinding.TryCapture(out _),
                "Disconnected controllers cannot supply stale triggers, block capture or create bindings.");
            check(input.Hidden == (mode != HudKeyMode.HoldToHide),
                "Disconnecting releases hold modes while preserving the session's toggle choice.");
            device.IsAttached = true;
            input.Update(settings, allowed: true, reset: false);
            check(input.Hidden == (mode != HudKeyMode.HoldToHide),
                "Reattaching the same controller with a held button requires release before any mode can act.");
            button.IsPressed = false;
            input.Update(settings, allowed: true, reset: false);
            button.IsPressed = true;
            input.Update(settings, allowed: true, reset: false);
            check(input.Hidden == (mode == HudKeyMode.HoldToHide),
                "A reattached controller works after its held button is released and pressed again.");
        }
        ResetInput();
        InputManager.ActiveDevice.IsAttached = false;
        Input.HeldKeys.Add(KeyCode.H);
        Input.PressedKeys.Add(KeyCode.H);
        check(HudBinding.AnyTriggerHeld() && HudBinding.TryCapture(out HudBinding keyboard) && keyboard.Key == KeyCode.H,
            "A disconnected active controller cannot prevent keyboard capture.");
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static WeakReference CloseOldWorld(HudFixture fixture)
    {
        World world = new World();
        fixture.Player.world = world;
        fixture.Hud.Update(0f);
        fixture.Hud.OnClose();
        fixture.Player.world = fixture.World;
        return new WeakReference(world);
    }
}
