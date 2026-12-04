using Microsoft.Win32;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;

namespace KofgeClicker;

public sealed partial class MainForm
{
    private void StartRecordHotkeyFor(string targetName)
    {
        if (_recordingTargetName is not null)
        {
            return;
        }

        _recordingTargetName = targetName;
        _recordStartTick = Environment.TickCount64;
        SetRecordingDisplay(targetName, L("Hotkeys.RecordingPrompt"));
        RefreshHotkeyDisplay(targetName);
        _recordTimeoutTimer.Start();
        UpdateStatus(refreshTrayMenu: false);
    }

    private void StopRecordingHotkey()
    {
        _recordTimeoutTimer.Stop();
        if (_recordingTargetName is null)
        {
            return;
        }

        var previousTarget = _recordingTargetName;
        _recordingTargetName = null;
        _recordStartTick = 0;
        SetRecordingDisplay(previousTarget, FormatHotkeyDisplay(GetEffectiveHotkeyForTarget(previousTarget)));
        UpdateStatus(refreshTrayMenu: false);
    }

    private void FinishRecordedHotkey(string finalKey)
    {
        if (_recordingTargetName is null)
        {
            return;
        }

        var target = _recordingTargetName;
        _recordingTargetName = null;
        _recordStartTick = 0;
        _recordTimeoutTimer.Stop();

        if (IsServiceHotkeyTarget(target) && IsRestrictedBareServiceMouseHotkey(finalKey))
        {
            ShowHotkeyValidationMessage(L("Validation.UnsafeServiceAssignment"));
            RestoreRecordedHotkeyDisplay(target);
            return;
        }

        if (TryFindHotkeyConflict(target, finalKey, out var conflictingTarget, out var conflictingHotkey))
        {
            ShowHotkeyValidationMessage(L(
                "Validation.HotkeyConflict",
                FormatHotkeyDisplay(finalKey),
                GetHotkeyTargetDisplayName(target),
                GetHotkeyTargetDisplayName(conflictingTarget),
                FormatHotkeyDisplay(conflictingHotkey)));
            RestoreRecordedHotkeyDisplay(target);
            return;
        }

        SetHotkeyTargetValue(target, finalKey);
        ApplySettings();
        SetRecordingDisplay(target, FormatHotkeyDisplay(GetEffectiveHotkeyForTarget(target)));
        RefreshHotkeyDisplay(target);
    }

    private void ClearHotkeyFor(string targetName)
    {
        if (!IsServiceHotkeyTarget(targetName) || _recordingTargetName is not null)
        {
            return;
        }

        SetHotkeyTargetValue(targetName, UnassignedHotkey);
        ApplySettings();
        SetRecordingDisplay(targetName, FormatHotkeyDisplay(GetEffectiveHotkeyForTarget(targetName)));
        RefreshHotkeyDisplay(targetName);
    }

    private void RestoreRecordedHotkeyDisplay(string target)
    {
        SetRecordingDisplay(target, FormatHotkeyDisplay(GetEffectiveHotkeyForTarget(target)));
        RefreshHotkeyDisplay(target);
        UpdateStatus(refreshTrayMenu: false);
    }

    private void ShowHotkeyValidationMessage(string text)
    {
        ThemedMessageDialog.Show(this, L("Hotkeys.Title"), text);
    }

    private static bool IsServiceHotkeyTarget(string targetName) => targetName != "triggerKey";

    private string GetHotkeyTargetDisplayName(string targetName)
    {
        return targetName switch
        {
            "panicHotkey" => L(PanicHotkeyCaptionKey),
            "showWindowHotkey" => L("Hotkeys.ShowWindow"),
            "togglePowerHotkey" => L("Hotkeys.ToggleEnabled"),
            "profileHotkey" => L("Hotkeys.NextProfile"),
            "macroRecordHotkey" => L("Hotkeys.MacroRecord"),
            "macroPlayHotkey" => L("Hotkeys.MacroPlay"),
            "macroStopHotkey" => L("Hotkeys.MacroStop"),
            _ => L("Validation.ClickerActivation")
        };
    }

    private void SetRecordingDisplay(string targetName, string value)
    {
        switch (targetName)
        {
            case "panicHotkey":
                SetServiceHotkeyDisplay(_txtPanicHotkey, value);
                break;
            case "showWindowHotkey":
                SetServiceHotkeyDisplay(_txtShowWindowHotkey, value);
                break;
            case "togglePowerHotkey":
                SetServiceHotkeyDisplay(_txtTogglePowerHotkey, value);
                break;
            case "profileHotkey":
                SetServiceHotkeyDisplay(_txtProfileHotkey, value);
                break;
            case "macroRecordHotkey":
                SetServiceHotkeyDisplay(_txtMacroRecordHotkey, value);
                break;
            case "macroPlayHotkey":
                SetServiceHotkeyDisplay(_txtMacroPlayHotkey, value);
                break;
            case "macroStopHotkey":
                SetServiceHotkeyDisplay(_txtMacroStopHotkey, value);
                break;
            default:
                _txtTriggerHotkey.Text = value;
                break;
        }
    }

    private static void SetServiceHotkeyDisplay(InfoPill pill, string value)
    {
        pill.Text = value;
        pill.ShowClearGlyph = !string.Equals(value, L("Hotkeys.Unassigned"), StringComparison.Ordinal)
            && !string.Equals(value, L("Hotkeys.RecordingPrompt"), StringComparison.Ordinal);
    }

    private void RefreshHotkeyDisplay(string targetName)
    {
        switch (targetName)
        {
            case "panicHotkey":
                _txtPanicHotkey.Invalidate();
                _txtPanicHotkey.Update();
                break;
            case "showWindowHotkey":
                _txtShowWindowHotkey.Invalidate();
                _txtShowWindowHotkey.Update();
                break;
            case "togglePowerHotkey":
                _txtTogglePowerHotkey.Invalidate();
                _txtTogglePowerHotkey.Update();
                break;
            case "profileHotkey":
                _txtProfileHotkey.Invalidate();
                _txtProfileHotkey.Update();
                break;
            case "macroRecordHotkey":
                _txtMacroRecordHotkey.Invalidate();
                _txtMacroRecordHotkey.Update();
                break;
            case "macroPlayHotkey":
                _txtMacroPlayHotkey.Invalidate();
                _txtMacroPlayHotkey.Update();
                break;
            case "macroStopHotkey":
                _txtMacroStopHotkey.Invalidate();
                _txtMacroStopHotkey.Update();
                break;
            default:
                _txtTriggerHotkey.Invalidate();
                _txtTriggerHotkey.Update();
                break;
        }
    }

    private void RefreshAllHotkeyDisplays()
    {
        _txtTriggerHotkey.Invalidate();
        _txtTriggerHotkey.Update();
        _txtPanicHotkey.Invalidate();
        _txtPanicHotkey.Update();
        _txtShowWindowHotkey.Invalidate();
        _txtShowWindowHotkey.Update();
        _txtTogglePowerHotkey.Invalidate();
        _txtTogglePowerHotkey.Update();
        _txtProfileHotkey.Invalidate();
        _txtProfileHotkey.Update();
        _txtMacroRecordHotkey.Invalidate();
        _txtMacroRecordHotkey.Update();
        _txtMacroPlayHotkey.Invalidate();
        _txtMacroPlayHotkey.Update();
        _txtMacroStopHotkey.Invalidate();
        _txtMacroStopHotkey.Update();
    }

    private void OnGlobalInputChanged(object? sender, GlobalInputEventArgs e)
    {
        if (e.IsSelfGenerated || IsDisposed || !IsHandleCreated)
        {
            return;
        }

        TrackKeyboardLayoutSwitchGesture(e);
        _ = TryBeginInvoke(() =>
        {
            if (!_resourcesDisposed && !IsDisposed && !Disposing)
                HandleGlobalInput(e);
        });
    }

    private void TrackKeyboardLayoutSwitchGesture(GlobalInputEventArgs e)
    {
        if (HotkeyHelper.IsMouseToken(e.Token))
        {
            return;
        }

        var token = e.Token;
        if (token is not ("Alt" or "Shift" or "LWin" or "RWin" or "Space"))
        {
            return;
        }

        var altPressed = token.Equals("Alt", StringComparison.OrdinalIgnoreCase) ? e.IsDown : e.Alt;
        var shiftPressed = token.Equals("Shift", StringComparison.OrdinalIgnoreCase) ? e.IsDown : e.Shift;
        var winPressed = token is "LWin" or "RWin"
            ? e.IsDown
            : NativeMethods.IsPressed(NativeMethods.VkLWin) || NativeMethods.IsPressed(NativeMethods.VkRWin);
        var spacePressed = token.Equals("Space", StringComparison.OrdinalIgnoreCase)
            ? e.IsDown
            : NativeMethods.IsPressed(NativeMethods.VkSpace);
        var isLayoutSwitchChord = (altPressed && shiftPressed)
            || (winPressed && spacePressed);

        var now = Environment.TickCount64;
        if (isLayoutSwitchChord)
        {
            Volatile.Write(ref _keyboardLayoutPauseUntilTick, now + 750);
            InputDiagnostics.Write($"KeyboardLayoutSwitchPause token={token} shift={shiftPressed} alt={altPressed} win={winPressed}");
            return;
        }

        if (!e.IsDown
            && e.Token is "Alt" or "Shift" or "LWin" or "RWin" or "Space"
            && now < Volatile.Read(ref _keyboardLayoutPauseUntilTick))
        {
            Volatile.Write(ref _keyboardLayoutPauseUntilTick, now + 300);
        }
    }

    private void HandleGlobalInput(GlobalInputEventArgs e)
    {
        if (_recordingTargetName is not null)
        {
            HandleRecordingInput(e);
            return;
        }

        if (IsMacroSessionActive())
        {
            var stopHotkey = GetEffectiveMacroStopHotkey(_settings.MacroStopHotkey);
            if (MatchesChordPress(GetEffectiveChord(stopHotkey), e))
            {
                if (_macroRecorder.IsRecording)
                {
                    _macroRecorder.DiscardTrailingHotkey(stopHotkey);
                    StopMacroRecording(showWindow: true);
                }
                else if (_macroCountdownCts is not null)
                {
                    _macroCountdownCts.Cancel();
                    ShowFromTray();
                }
                else if (_macroPlaybackCountdownCts is not null)
                {
                    _macroPlaybackCountdownCts.Cancel();
                }
                else
                {
                    _macroPlayer.Stop();
                }

                return;
            }

            if (MatchesChordPress(GetEffectiveChord(GetEffectivePanicHotkey(_settings.PanicHotkey)), e))
            {
                CancelMacroActivityForShutdown();
                PanicStop();
                return;
            }

            if (IsMacroPlaybackSessionActive())
            {
                HandleClickerTriggerInput(e);
            }

            return;
        }

        if (MatchesChordPress(GetEffectiveChord(GetEffectivePanicHotkey(_settings.PanicHotkey)), e))
        {
            InputDiagnostics.Write($"ServiceHotkey Panic token={e.Token}");
            PrepareForServiceHotkey(GetEffectivePanicHotkey(_settings.PanicHotkey));
            PanicStop();
            return;
        }

        if (MatchesChordPress(GetEffectiveChord(GetEffectiveShowWindowHotkey(_settings.ShowWindowHotkey)), e))
        {
            InputDiagnostics.Write($"ServiceHotkey ShowWindow token={e.Token}");
            PrepareForServiceHotkey(GetEffectiveShowWindowHotkey(_settings.ShowWindowHotkey));
            ShowFromTrayHotkey();
            return;
        }

        if (MatchesChordPress(GetEffectiveChord(GetEffectiveTogglePowerHotkey(_settings.TogglePowerHotkey)), e))
        {
            InputDiagnostics.Write($"ServiceHotkey TogglePower token={e.Token}");
            PrepareForServiceHotkey(GetEffectiveTogglePowerHotkey(_settings.TogglePowerHotkey));
            ToggleEnabledState();
            return;
        }

        if (MatchesChordPress(GetEffectiveChord(GetEffectiveProfileHotkey(_settings.ProfileHotkey)), e))
        {
            InputDiagnostics.Write($"ServiceHotkey NextProfile token={e.Token}");
            PrepareForServiceHotkey(GetEffectiveProfileHotkey(_settings.ProfileHotkey));
            SwitchToNextProfile();
            return;
        }

        if (MatchesChordPress(GetEffectiveChord(GetEffectiveMacroRecordHotkey(_settings.MacroRecordHotkey)), e))
        {
            InputDiagnostics.Write($"ServiceHotkey MacroRecord token={e.Token}");
            PrepareForServiceHotkey(GetEffectiveMacroRecordHotkey(_settings.MacroRecordHotkey));
            BeginMacroRecording();
            return;
        }

        if (MatchesChordPress(GetEffectiveChord(GetEffectiveMacroPlayHotkey(_settings.MacroPlayHotkey)), e))
        {
            InputDiagnostics.Write($"ServiceHotkey MacroPlay token={e.Token}");
            PrepareForServiceHotkey(GetEffectiveMacroPlayHotkey(_settings.MacroPlayHotkey));
            BeginMacroPlayback();
            return;
        }

        HandleClickerTriggerInput(e);
    }

    private void HandleClickerTriggerInput(GlobalInputEventArgs e)
    {
        var trigger = GetEffectiveChord(GetEffectiveTriggerKey(_settings.TriggerKey));
        if (_settings.CurrentMode == "hold")
        {
            if (_isActive && ShouldStopHoldFromEvent(trigger, e))
            {
                StopClicking(ClickStopReason.HotkeyReleased, updateStatus: false);
                return;
            }

            if (MatchesChordPress(trigger, e) && _settings.AutoEnabled && !_isActive)
            {
                if (!CanClickInCurrentContext())
                {
                    return;
                }

                StartHoldClicking();
                return;
            }

            if (_isActive && !IsHotkeyStillPressed(_settings.TriggerKey))
            {
                StopClicking(ClickStopReason.HotkeyReleased, updateStatus: false);
            }

            return;
        }

        if (MatchesChordPress(trigger, e) && _settings.AutoEnabled)
        {
            if (!_isActive && !CanClickInCurrentContext())
            {
                return;
            }

            ToggleClicking();
        }
    }

    private void HandleRecordingInput(GlobalInputEventArgs e)
    {
        if (!e.IsDown || e.WasAlreadyDown || HotkeyHelper.IsModifierToken(e.Token))
        {
            return;
        }

        // Mirror the AHK WatchMouse delay so the click used on the Bind button
        // is not accidentally captured as the new mouse hotkey.
        if (HotkeyHelper.IsMouseToken(e.Token) && Environment.TickCount64 - _recordStartTick < 150)
        {
            return;
        }

        var chord = new HotkeyChord(e.Ctrl, e.Shift, e.Alt, e.Token).ToStoredString();
        if (Regex.IsMatch(chord, @"^[\^\+\!]+$"))
        {
            return;
        }

        FinishRecordedHotkey(chord);
    }

    private void StartHoldClicking()
    {
        if (!_settings.AutoEnabled || _isActive ||
            !CanStartClickerDuringCurrentActivity() ||
            !CanClickInCurrentContext())
        {
            return;
        }

        _isActive = true;
        ResetHumanizedEngine();
        StartClickLoop();
    }

    private void ToggleClicking()
    {
        if (!_settings.AutoEnabled)
        {
            return;
        }

        if (_isActive)
        {
            StopClicking(ClickStopReason.Manual);
            ShowTransientBalloon(L("Tray.ClickerOff"));
            return;
        }

        if (!CanStartClickerDuringCurrentActivity() || !CanClickInCurrentContext())
        {
            return;
        }

        _isActive = true;
        ResetHumanizedEngine();
        StartClickLoop();
        ShowTransientBalloon(L("Tray.ClickerOn"));
        UpdateStatus();
    }

    private void StartClickingFromTray()
    {
        if (!_settings.AutoEnabled || _settings.CurrentMode != "toggle" || _isActive ||
            !CanStartClickerDuringCurrentActivity())
        {
            return;
        }

        _isActive = true;
        ResetHumanizedEngine();
        StartClickLoop();
        UpdateStatus();
    }

    private bool CanStartClickerDuringCurrentActivity()
    {
        return !IsMacroSessionActive() || IsMacroPlaybackSessionActive();
    }

    private void StopClickingFromTray()
    {
        if (_isActive)
        {
            StopClicking(ClickStopReason.Manual);
        }
    }

    private void PanicStop()
    {
        if (_isActive || _mouseButtonHeldByClicker.Length > 0 || MouseButtonSafety.HasPressedButtons)
        {
            StopClicking(ClickStopReason.Panic, updateStatus: false);
        }
        else
        {
            _clickCts?.Cancel();
            Interlocked.Increment(ref _clickSessionVersion);
            InputDiagnostics.Write("PanicStop quiet close no active clicker state");
        }

        SaveSettings();
        _allowClose = true;
        Close();
    }

    private void ToggleEnabledState()
    {
        ApplyAutoEnabledState(!_settings.AutoEnabled, updateCheckbox: true);
    }

    private void ApplyAutoEnabledState(bool newValue, bool updateCheckbox)
    {
        var stateChanged = _settings.AutoEnabled != newValue;
        if (updateCheckbox && _chkEnabled.Checked != newValue)
        {
            _suppressUiEvents = true;
            try
            {
                _chkEnabled.Checked = newValue;
            }
            finally
            {
                _suppressUiEvents = false;
            }
        }

        if (!stateChanged)
        {
            return;
        }

        _settings.AutoEnabled = newValue;
        InputDiagnostics.Write($"AutoEnabledChanged value={newValue} active={_isActive}");
        if (!newValue)
        {
            StopClicking(ClickStopReason.Disabled, updateStatus: false);
        }

        QueueAutoEnabledSettingSave();
        UpdateStatus(refreshTrayMenu: false);
        QueueTrayMenuRefresh();
    }

    private void ShowFromTrayHotkey()
    {
        if (Visible && WindowState != FormWindowState.Minimized)
        {
            HideToTray();
            return;
        }

        ShowFromTray();
    }

    private void ShowFromTray()
    {
        var started = Stopwatch.GetTimestamp();
        _inputHook.RequestRefresh();
        BringWindowToFront();
        var activated = Stopwatch.GetTimestamp();
        RevealPaintedWindow();
        var painted = Stopwatch.GetTimestamp();
        QueueFirstRunTour();
        InputDiagnostics.Write($"TrayRestore elapsedMs={Stopwatch.GetElapsedTime(started).TotalMilliseconds:F0} activateMs={Stopwatch.GetElapsedTime(started, activated).TotalMilliseconds:F0} paintMs={Stopwatch.GetElapsedTime(activated, painted).TotalMilliseconds:F0}");
    }

    private void BringWindowToFront()
    {
        PrepareWindowForTaskbar();
        WindowState = FormWindowState.Normal;
        ResumeLayoutAfterMinimize();
        EnsureWindowOnScreen();
        if (!Visible)
        {
            Show();
        }

        NativeMethods.ShowWindow(Handle, NativeMethods.SwRestore);
        NativeMethods.ShowWindow(Handle, NativeMethods.SwShow);
        EnsureWindowOnScreen();
        if (NativeMethods.GetForegroundWindow() != Handle)
        {
            var activated = NativeMethods.SetForegroundWindow(Handle);
            if (!activated || NativeMethods.GetForegroundWindow() != Handle)
            {
                // Keep the existing fallback for windows that refuse normal activation.
                NativeMethods.SetWindowPos(
                    Handle,
                    NativeMethods.HwndTopmost,
                    0,
                    0,
                    0,
                    0,
                    NativeMethods.SwpNomove | NativeMethods.SwpNosize | NativeMethods.SwpNoactivate);
                NativeMethods.SetWindowPos(
                    Handle,
                    NativeMethods.HwndNotopmost,
                    0,
                    0,
                    0,
                    0,
                    NativeMethods.SwpNomove | NativeMethods.SwpNosize);
                NativeMethods.SetForegroundWindow(Handle);
            }
        }
        BringToFront();
        Activate();
    }

    private void PrepareWindowForTaskbar()
    {
        ShowInTaskbar = true;
        SetTrayWindowMode(false);
    }

    private void MinimizeToTaskbarForMacroPlayback()
    {
        PrepareWindowForTaskbar();
        if (!Visible)
        {
            Show();
        }

        WindowState = FormWindowState.Minimized;
    }

    private void EnsureWindowOnScreen()
    {
        WindowPlacement.ClampToWorkingArea(this);
    }

    private void HideToTray(bool silent = false)
    {
        Hide();
        if (WindowState == FormWindowState.Minimized)
        {
            // Keep a tray-hidden window in a restorable managed state. Leaving it
            // minimized here can create a taskbar button that animates but cannot
            // bring the form back after a background macro session.
            WindowState = FormWindowState.Normal;
        }

        ResumeLayoutAfterMinimize();
        // Hide removes the taskbar entry. Toggling ShowInTaskbar also recreates
        // every native child handle and discards the warm UI drawing caches.
        SetTrayWindowMode(true);
        if (!silent)
        {
            ShowTransientBalloon(L("Tray.Running"));
        }

    }

    private void RefreshTrayMenu()
    {
        var visible = Visible && WindowState != FormWindowState.Minimized;
        _trayMenu.Items.Clear();
        _trayMenu.Items.Add(visible ? L("Tray.Hide") : L("Tray.Open"), null, (_, _) =>
        {
            if (visible)
            {
                HideToTray();
            }
            else
            {
                ShowFromTray();
            }
        });
        _trayMenu.Items.Add(_settings.AutoEnabled ? L("Tray.Disable") : L("Tray.Enable"), null, (_, _) => ToggleEnabledState());

        if (_settings.CurrentMode == "toggle")
        {
            _trayMenu.Items.Add(_isActive ? L("Tray.StopClicking") : L("Tray.StartClicking"), null, (_, _) =>
            {
                if (_isActive)
                {
                    StopClickingFromTray();
                }
                else
                {
                    StartClickingFromTray();
                }
            });
        }
        else
        {
            var item = _trayMenu.Items.Add(L("Tray.HoldMode"));
            item.Enabled = false;
        }

        var profilesMenu = new ToolStripMenuItem(L("Tray.Profiles"));
        foreach (var profile in _profiles)
        {
            var item = new ToolStripMenuItem(profile.Name)
            {
                Checked = profile.Id == _activeProfileId
            };
            item.Click += (_, _) => SwitchToProfileById(profile.Id);
            profilesMenu.DropDownItems.Add(item);
        }

        _trayMenu.Items.Add(profilesMenu);
        _trayMenu.Items.Add(new ToolStripSeparator());
        _trayMenu.Items.Add(L("Tray.Exit"), null, (_, _) => ExitHandler());
    }

    private void ExitHandler()
    {
        _allowClose = true;
        _trayIcon.Visible = false;
        Hide();
        Close();
    }

    private void RequestCloseWindow()
    {
        if (_settings.CloseToTrayOnClose)
        {
            HideToTray();
            return;
        }

        ExitHandler();
    }


}
