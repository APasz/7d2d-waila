using System;
using System.Linq;
using InControl;
using UnityEngine;
using Waila;

internal static class BindingCaptureChecks
{
    internal static void Run(SettingsPanel panel, Action<bool, string> check)
    {
        SettingsStore preferences = ModApi.Preferences!;
        HudSettings original = preferences.Current;
        XUiController bind = panel.RequiredButton(SettingsUi.BindId);
        XUiController clear = panel.RequiredButton(SettingsUi.ClearBindingId);
        GUIWindowManager windowManager = panel.WindowGroup.playerUI!.windowManager;
        var actionSets = Platform.PlatformManager.NativePlatform.Input.ActionSets;
        bool[] originalActions = actionSets.Select(actions => actions.Enabled).ToArray();
        try
        {
            bind.Pressed(-1);
            clear.Pressed(-1);
            check(ReferenceEquals(original, preferences.Current), "Hidden binding controls cannot edit preferences.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Controls)).Pressed(-1);
            Input.HeldKeys.Add(KeyCode.Mouse0);
            bind.Pressed(-1);
            panel.Update(0f);
            check(!preferences.Current.Binding.IsBound && actionSets.All(actions => !actions.Enabled) && windowManager.IsInputLocked,
                "The opening click is never captured, and native menu actions are suspended while listening.");
            Input.HeldKeys.Clear();
            panel.Update(0f);
            Input.HeldKeys.UnionWith(new[] { KeyCode.H, KeyCode.RightControl, KeyCode.LeftShift });
            Input.PressedKeys.Add(KeyCode.H);
            panel.Update(0f);
            check(!preferences.Current.Binding.IsBound, "Capture waits for release before changing saved preferences.");
            Input.HeldKeys.Remove(KeyCode.H);
            Input.PressedKeys.Clear();
            panel.Update(0f);
            HudBinding chord = preferences.Current.Binding;
            check(chord.Key == KeyCode.H && chord.Control && chord.Shift &&
                panel.RequiredView<XUiV_Label>(SettingsUi.BindingValueId).Text == chord.DisplayValue() && actionSets.Select(actions => actions.Enabled).SequenceEqual(originalActions) &&
                !windowManager.IsInputLocked,
                "Binding capture records both keyboard modifier sides and refreshes the displayed chord.");
            HudInputChecks.ResetInput();
            foreach (bool controller in new[] { false, true })
            {
                bind.Pressed(-1);
                panel.Update(0f);
                if (controller)
                {
                    InputControl button = InputManager.ActiveDevice.GetControl(InputControlType.Action1);
                    button.WasPressed = button.IsPressed = true;
                }
                else
                {
                    Input.HeldKeys.Add(KeyCode.Mouse4);
                    Input.PressedKeys.Add(KeyCode.Mouse4);
                }
                panel.Update(0f);
                Input.HeldKeys.Clear();
                Input.PressedKeys.Clear();
                if (controller)
                {
                    InputControl button = InputManager.ActiveDevice.GetControl(InputControlType.Action1);
                    button.WasPressed = button.IsPressed = false;
                }
                panel.Update(0f);
                check(controller ? preferences.Current.Binding.Controller == InputControlType.Action1 :
                    preferences.Current.Binding.Key == KeyCode.Mouse4,
                    "Settings capture supports mapped controller controls and extra mouse buttons.");
            }
            HudSettings before = preferences.Current;
            InputDevice originalController = InputManager.ActiveDevice;
            bind.Pressed(-1);
            panel.Update(0f);
            InputControl trigger = originalController.GetControl(InputControlType.LeftTrigger);
            trigger.IsPressed = trigger.WasPressed = true;
            panel.Update(0f);
            InputManager.ActiveDevice = new InputDevice();
            panel.Update(0f);
            check(ReferenceEquals(before, preferences.Current), "Switching active controllers cannot commit a binding while its original button remains held.");
            originalController.IsAttached = false;
            panel.Update(0f);
            check(ReferenceEquals(before, preferences.Current) && actionSets.Select(actions => actions.Enabled).SequenceEqual(originalActions),
                "Disconnecting the controller during capture cancels its binding and restores menu actions.");
            HudInputChecks.ResetInput();
            bind.Pressed(-1);
            Input.PressedKeys.Add(KeyCode.Escape);
            Input.HeldKeys.Add(KeyCode.Escape);
            panel.Update(0f);
            check(actionSets.All(actions => !actions.Enabled), "Escape stays isolated from native menu actions until it is released.");
            for (int index = 0; index < 100; index++)
                panel.Update(0f);
            long allocations = GC.GetAllocatedBytesForCurrentThread();
            for (int index = 0; index < 1000; index++)
                panel.Update(0f);
            check(allocations == GC.GetAllocatedBytesForCurrentThread(), "Waiting for Escape release neither reformats the hint nor allocates every frame.");
            HudInputChecks.ResetInput();
            panel.Update(0f);
            check(ReferenceEquals(before, preferences.Current) && actionSets.Select(actions => actions.Enabled).SequenceEqual(originalActions) && panel.ViewComponent.IsVisible,
                "Escape cancels capture, restores menu actions and keeps the settings panel open.");
            HudInputChecks.ResetInput();
            bind.Pressed(-1);
            panel.Update(0f);
            Input.HeldKeys.Add(KeyCode.J);
            Input.PressedKeys.Add(KeyCode.J);
            panel.Update(0f);
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(-1);
            HudInputChecks.ResetInput();
            panel.Update(0f);
            check(ReferenceEquals(before, preferences.Current), "Leaving Controls cancels pending capture instead of binding the navigation click.");
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Controls)).Pressed(-1);
            bind.Pressed(-1);
            panel.Update(0f);
            Application.isFocused = false;
            check(actionSets.Select(actions => actions.Enabled).SequenceEqual(originalActions) && !windowManager.IsInputLocked,
                "Focus loss restores captured input immediately, without waiting for a UI update.");
            HudInputChecks.ResetInput();
            Input.PressedKeys.Add(KeyCode.J);
            panel.Update(0f);
            check(ReferenceEquals(before, preferences.Current), "Losing application focus cancels binding capture.");
            HudInputChecks.ResetInput();
            bind.Pressed(-1);
            panel.Update(0f);
            ModApi.PreviewOwner = null;
            Input.HeldKeys.Add(KeyCode.J);
            Input.PressedKeys.Add(KeyCode.J);
            panel.Update(0f);
            bind.Pressed(-1);
            clear.Pressed(-1);
            check(ReferenceEquals(before, preferences.Current), "A superseded settings owner cannot capture, bind or clear an input.");
            ModApi.PreviewOwner = panel;
            HudInputChecks.ResetInput();
            CheckContextReplacement(panel, check);
            PlayerActionsBase failingActions = actionSets[1];
            failingActions.BeforeEnabledChange = enabled =>
            {
                if (enabled)
                    return;
                failingActions.BeforeEnabledChange = null;
                throw new InvalidOperationException("Simulated action-set suspension failure.");
            };
            bool rejected = false;
            try { bind.Pressed(-1); }
            catch (InvalidOperationException) { rejected = true; }
            check(rejected && actionSets.Select(actions => actions.Enabled).SequenceEqual(originalActions) && !windowManager.IsInputLocked,
                "A failed capture start rolls back partial action suspension and its input lock before reporting the error.");
            CheckRestoreFailure(panel, check);
            bind.Pressed(-1);
            panel.Update(0f);
            panel.OnClose();
            check(actionSets.Select(actions => actions.Enabled).SequenceEqual(originalActions) && !windowManager.IsInputLocked &&
                ReferenceEquals(before, preferences.Current), "Closing settings during capture restores native input and discards the unfinished binding.");
            panel.OnOpen();
            panel.WindowGroup.Controller.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.Controls)).Pressed(-1);
            bind.Pressed(-1);
            panel.Update(0f);
            clear.Pressed(-1);
            panel.Update(0f);
            check(!preferences.Current.Binding.IsBound &&
                panel.RequiredView<XUiV_Label>(SettingsUi.BindingValueId).Text == Text.Get("wailaBindingUnbound"),
                "Clear removes the complete chord and cancels an active capture.");
            windowManager.IsInputLocked = true;
            foreach (PlayerActionsBase actions in actionSets)
                actions.Enabled = false;
            bind.Pressed(-1);
            bind.Pressed(-1);
            check(actionSets.All(actions => !actions.Enabled) && windowManager.IsInputLocked,
                "Ending capture restores an already locked or disabled input state.");
            for (int index = 0; index < actionSets.Count; index++)
                actionSets[index].Enabled = originalActions[index];
            windowManager.IsInputLocked = false;
            preferences.Update(original.With(binding: chord, keyMode: HudKeyMode.HoldToShow,
                showNativeBarWhenHidden: true, keepEffectsWhenHidden: true, maxDistance: 12f));
            panel.RequiredButton(SettingsUi.ResetId).Pressed(-1);
            check(!preferences.Current.Binding.IsBound && preferences.Current.KeyMode == HudKeyMode.Toggle &&
                !preferences.Current.ShowNativeBarWhenHidden && !preferences.Current.KeepEffectsWhenHidden && preferences.Current.MaxDistance == 12f,
                "Reset Controls restores all keybind preferences while retaining other pages.");
        }
        finally
        {
            HudInputChecks.ResetInput();
            for (int index = 0; index < actionSets.Count; index++)
                actionSets[index].Enabled = originalActions[index];
            preferences.Update(original);
            panel.RequiredButton(SettingsUi.TabId(SettingsPage.General)).Pressed(-1);
        }
    }

    private static void CheckRestoreFailure(SettingsPanel panel, Action<bool, string> check)
    {
        var actionSets = Platform.PlatformManager.NativePlatform.Input.ActionSets;
        bool[] states = actionSets.Select(actions => actions.Enabled).ToArray();
        XUiController bind = panel.RequiredButton(SettingsUi.BindId);
        GUIWindowManager manager = panel.WindowGroup.playerUI!.windowManager;
        try
        {
            foreach (Action endCapture in new Action[] { () => bind.Pressed(-1), () => panel.OnClose() })
            {
                foreach (PlayerActionsBase actions in actionSets)
                    actions.Enabled = true;
                bind.Pressed(-1);
                actionSets[0].BeforeEnabledChange = enabled =>
                {
                    if (enabled)
                        throw new InvalidOperationException("Simulated action-set restoration failure.");
                };
                int failures = ModApi.Failures.Count;
                endCapture();
                check(ModApi.Failures.Count == failures + 1 && !manager.IsInputLocked && actionSets.Skip(1).All(actions => actions.Enabled),
                    "A failing action-set restore still releases the menu lock and restores all other action sets before reporting the error.");
                if (!panel.IsOpen)
                {
                    check(ModApi.PreviewOwner == null, "Closing after a failed restore still releases preview ownership.");
                    panel.OnOpen();
                    panel.WindowGroup.Controller.RequiredButton(SettingsUi.MenuButtonId).Pressed(-1);
                    panel.RequiredButton(SettingsUi.TabId(SettingsPage.Controls)).Pressed(-1);
                }
                actionSets[0].BeforeEnabledChange = null;
                bind.Pressed(-1);
                bind.Pressed(-1);
                check(!manager.IsInputLocked && actionSets.Skip(1).All(actions => actions.Enabled),
                    "A failed restore releases its capture context and permits a new capture.");
            }
        }
        finally
        {
            actionSets[0].BeforeEnabledChange = null;
            for (int index = 0; index < actionSets.Count; index++)
                actionSets[index].Enabled = states[index];
        }
    }

    private static void CheckContextReplacement(SettingsPanel panel, Action<bool, string> check)
    {
        SettingsStore preferences = ModApi.Preferences!;
        HudSettings snapshot = preferences.Current;
        XUiWindowGroup group = panel.WindowGroup;
        LocalPlayerUI playerUi = group.playerUI!;
        XUi ui = playerUi.xui;
        var actionSets = Platform.PlatformManager.NativePlatform.Input.ActionSets;
        bool[] states = actionSets.Select(actions => actions.Enabled).ToArray();
        foreach (Action replace in new Action[]
        {
            () => playerUi.xui = new XUi(),
            () => ui.Destroyed = true,
            () => group.playerUI = new LocalPlayerUI { xui = ui },
            () => panel.WindowGroup = new XUiWindowGroup { playerUI = playerUi },
            () => ModApi.Preferences = new SettingsStore(System.IO.Path.Combine(System.IO.Path.GetTempPath(), Guid.NewGuid().ToString("N")), snapshot)
        })
        {
            try
            {
                panel.RequiredButton(SettingsUi.BindId).Pressed(-1);
                panel.Update(0f);
                Input.HeldKeys.Add(KeyCode.J);
                Input.PressedKeys.Add(KeyCode.J);
                panel.Update(0f);
                replace();
                HudInputChecks.ResetInput();
                panel.Update(0f);
                check(ReferenceEquals(snapshot, preferences.Current) && actionSets.Select(actions => actions.Enabled).SequenceEqual(states) &&
                    !playerUi.windowManager.IsInputLocked, "Replacing or destroying capture's UI, owner or settings cancels its pending input and restores the original lock.");
            }
            finally
            {
                panel.WindowGroup = group;
                group.playerUI = playerUi;
                playerUi.xui = ui;
                ui.Destroyed = false;
                ModApi.Preferences = preferences;
                HudInputChecks.ResetInput();
            }
        }
    }
}
