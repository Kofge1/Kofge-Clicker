using System.Collections;
using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using KofgeClicker;

internal static class Program
{
    private static readonly Assembly App = typeof(HotkeyHelper).Assembly;
    private const BindingFlags Members = BindingFlags.Public | BindingFlags.NonPublic |
        BindingFlags.Instance | BindingFlags.Static;
    private static int _failed;
    private static readonly HashSet<string> SelectedChecks = new(StringComparer.Ordinal);
    private static readonly HashSet<string> ExecutedChecks = new(StringComparer.Ordinal);

    [STAThread]
    private static int Main(string[] args)
    {
        var styleArgument = args.SingleOrDefault(argument => argument.StartsWith("--ui-style=", StringComparison.Ordinal));
        App.GetType("KofgeClicker.UiAppearance", true)!.GetMethod("Initialize", Members)!.Invoke(null,
            [styleArgument is null ? null : styleArgument["--ui-style=".Length..]]);
        SelectedChecks.UnionWith(args.Where(argument => !argument.StartsWith("--ui-style=", StringComparison.Ordinal)));
        Application.EnableVisualStyles();
        Check("production-build-identity", ReleaseRegressionChecks.ProductionIdentity);
        Check("large-macro-save-memory", ReleaseRegressionChecks.LargeMacroSaveMemory);
        Check("recorder-duration-boundary", ReleaseRegressionChecks.RecorderDurationBoundary);
        Check("macro-save-failure-cleanup", ReleaseRegressionChecks.SaveFailureCleanup);
        Check("idle-hook-thread-lifecycle", IdleRecoveryChecks.HookThreadLifecycle);
        Check("idle-hook-failure-and-retry", IdleRecoveryChecks.HookFailureAndRetry);
        Check("idle-native-hook-refresh-and-state", IdleRecoveryChecks.NativeHookRefreshAndState);
        Check("idle-mouse-callback-compatibility", IdleRecoveryChecks.MouseCallbackCompatibility);
        Check("idle-tray-restore-paints-children", IdleRecoveryChecks.TrayRestorePaintsChildren);
        Check("numpad-hotkey-roundtrip", VerifyNumpadHotkeys);
        Check("extended-hotkey-roundtrip", VerifyExtendedHotkeys);
        Check("background-mouse-modifiers", VerifyBackgroundModifiers);
        Check("macro-json-compatibility", VerifyJsonCompatibility);
        Check("macro-shared-start-delay", VerifySharedStartDelay);
        Check("macro-start-delay-cancellation", VerifyStartDelayCancellation);
        Check("macro-start-delay-persistence-and-guidance", VerifyStartDelayPersistenceAndGuidance);
        Check("macro-pending-numeric-input", VerifyMacroPendingNumericInput);
        Check("macro-value-editor-confirm-and-cancel", VerifyMacroValueEditorLifecycle);
        Check("macro-repeat-pause-input-and-precision", RepeatPauseChecks.InputAndPrecision);
        Check("macro-repeat-pause-units-and-persistence", RepeatPauseChecks.UnitsAndPersistence);
        Check("macro-repeat-pause-layout-and-busy-state", RepeatPauseChecks.LayoutAndBusyState);
        Check("macro-repeat-pause-playback-and-cancellation", RepeatPauseChecks.PlaybackAndCancellation);
        Check("background-final-press-duration", VerifyFinalPressDuration);
        Check("background-repeat-delivery", VerifyRepeats);
        Check("background-cancellation-releases-button", VerifyCancellation);
        Check("background-child-button-activation", BackgroundInputChecks.ChildButtonActivation);
        Check("background-keyboard-target-isolation", BackgroundInputChecks.KeyboardTargetIsolation);
        Check("background-keyboard-failure-no-global-fallback", BackgroundInputChecks.KeyboardFailureNoGlobalFallback);
        Check("background-keyboard-modifiers-and-release", BackgroundInputChecks.ModifiersAndRelease);
        Check("background-missing-target-fails-closed", BackgroundInputChecks.MissingTargetFailsClosed);
        Check("background-button-cancellation", BackgroundInputChecks.ButtonCancellation);
        Check("background-nested-controls", BackgroundInputChecks.NestedControls);
        Check("background-minimized-target-releases-keys", BackgroundInputChecks.MinimizedTargetReleasesKeys);
        Check("background-return-to-normal-playback", BackgroundInputChecks.ReturnToNormalPlayback);
        Check("background-help-layout-and-migration", BackgroundInputChecks.HelpLayoutAndMigration);
        Check("background-mouse-timeout-releases-button", BackgroundInputChecks.MouseTimeoutReleasesButton);
        Check("macro-coordinate-overflow", BackgroundInputChecks.CoordinateOverflow);
        Check("journal-ui-edit-isolation-and-history", AuditChecks.JournalEditIsolation);
        Check("update-version-and-hotkey-safety", AuditChecks.VersionAndHotkeySafety);
        Check("journal-batch-edit-and-restore", VerifyJournalEdits);
        Check("journal-pause-units-and-precision", JournalPauseChecks.UnitsAndPrecision);
        Check("journal-long-pause-history-and-storage", JournalPauseChecks.LongPauseHistoryAndStorage);
        Check("journal-pause-limits-and-cancellation", JournalPauseChecks.LimitsAndCancellation);
        Check("journal-pause-localization-and-layout", JournalPauseChecks.LocalizationAndLayout);
        Check("macro-storage-validation", VerifyStorage);
        Check("record-without-mouse-movement", VerifyRecording);
        Check("settings-section-roundtrip", VerifyIniSettings);
        Check("button-animation-hover-retargeting", ButtonAnimationChecks.HoverRetargeting);
        Check("button-animation-press-and-click", ButtonAnimationChecks.PressAndClick);
        Check("button-animation-shared-clock-and-lifecycle", ButtonAnimationChecks.SharedClockAndLifecycle);
        Check("button-animation-primary-and-opt-out", ButtonAnimationChecks.PrimaryAndOptOut);
        Check("button-animation-frame-buffer-reentrancy", ButtonAnimationChecks.ReusableFrameBufferAndReentrancy);
        Check("tooltip-refuses-mouse-activation", TooltipChecks.RefusesMouseActivation);
        Check("tooltip-owner-and-focus", TooltipChecks.OwnerAndFocus);
        Check("button-animation-during-macro", VerifyAnimationDuringMacro);
        Check("page-switch-complete-redraw", PageSwitchChecks.CompletePageRedraw);
        Check("panel-cache-rendering-and-reuse", BackgroundCacheChecks.RenderingAndReuse);
        Check("panel-cache-invalidation-dpi-disposal", BackgroundCacheChecks.InvalidationDpiAndDisposal);
        Check("panel-cache-live-child-controls", BackgroundCacheChecks.ChildControlsStayLive);
        Check("panel-cache-tab-switch-comparison", BackgroundCacheChecks.TabSwitchComparison);
        Check("surface-label-rendering-and-fallback", SurfaceLabelChecks.RenderingAndFallback);
        Check("checked-animation-immediate-state-and-retargeting", CheckedAnimationChecks.ImmediateStateAndRetargeting);
        Check("checked-animation-radio-group-transitions", CheckedAnimationChecks.RadioGroupTransitions);
        Check("checked-animation-shared-clock-and-lifecycle", CheckedAnimationChecks.SharedClockAndLifecycle);
        Check("checked-animation-rendering-and-opt-out", CheckedAnimationChecks.RenderingAndOptOut);
        Check("checked-animation-slow-handler-first-paint", CheckedAnimationChecks.SlowHandlerDoesNotConsumeVisibleTransition);
        Check("checked-animation-delayed-paint-and-reversal", CheckedAnimationChecks.DelayedPaintAndUnpaintedReversal);
        Check("checked-animation-missing-paint-idle", CheckedAnimationChecks.MissingPaintDoesNotKeepClockAlive);
        Check("checked-animation-slow-radio-handler", CheckedAnimationChecks.SlowRadioHandlerKeepsBothTransitionsVisible);
        Check("checked-animation-visible-duration-and-frames", CheckedAnimationChecks.VisibleDurationAndIntermediateFrames);
        Check("checked-animation-moving-gradient-and-reversal", CheckedAnimationChecks.MovingGradientAndReversal);
        Check("checked-animation-group-gradient-direction", CheckedAnimationChecks.GroupGradientDirection);
        Check("checked-animation-app-defaults-and-page-lifecycle", CheckedAnimationChecks.AppDefaultsAndPageLifecycle);
        Check("checked-animation-tour-options-and-disposal", CheckedAnimationChecks.TourOptionsAndDisposal);
        Check("header-gradient-direction-and-immediate-pages", HeaderGradientChecks.DirectionsAndImmediatePages);
        Check("header-gradient-lifecycle-and-settled-parity", HeaderGradientChecks.LifecycleAndSettledParity);
        Check("pixel-preview-font-and-layout", PixelUiChecks.FontAndLayout);
        Check("pixel-preview-rendering-and-interaction-isolation", PixelUiChecks.RenderingAndInteractionIsolation);
        Check("pixel-preview-native-text-grid", PixelUiChecks.NativeTextGrid);
        Check("pixel-preview-position-independent-glyphs", PixelUiChecks.PositionIndependentGlyphs);
        Check("pixel-preview-glyph-layout-and-cache", PixelUiChecks.GlyphLayoutAndCache);
        Check("pixel-preview-border-containment", PixelUiChecks.BorderContainment);
        Check("pixel-preview-optical-text-alignment", PixelUiChecks.OpticalTextAlignment);
        Check("pixel-preview-multiline-spacing", PixelUiChecks.MultilineSpacing);
        Check("pixel-preview-wrapped-label-consistency", PixelUiChecks.WrappedLabelConsistency);
        Check("pixel-preview-uniform-status-grid", PixelUiChecks.UniformStatusGrid);
        Check("pixel-preview-uniform-status-isolation", PixelUiChecks.UniformStatusIsolation);
        Check("removed-ui-performance-setting", PixelAllSurfaceChecks.RemovedPerformanceSetting);
        Check("windows-startup-registration-isolation", StartupRegistrationChecks.Registration);
        Check("ui-appearance-preferences-and-isolation", UiAppearanceChecks.PreferencesAndIsolation);
        Check("shared-palette-with-style-isolation", UiAppearanceChecks.SharedPalette);
        Check("pixel-status-offset", PixelAllSurfaceChecks.StatusOffset);
        if (PixelAllSurfaceChecks.Enabled)
        {
            Check("pixel-all-dialog-surfaces", PixelAllSurfaceChecks.DialogSurfaces);
            Check("pixel-all-tour-pages", PixelAllSurfaceChecks.TourPages);
            Check("pixel-all-main-tabs", PixelAllSurfaceChecks.MainTabs);
            Check("pixel-all-journal-editing", AuditChecks.JournalEditIsolation);
            Check("pixel-color-animation-integrity", PixelAllSurfaceChecks.AnimationColors);
            Check("pixel-journal-and-menu-surfaces", PixelAllSurfaceChecks.JournalAndMenus);
            Check("pixel-input-admin-and-menu-regressions", PixelAllSurfaceChecks.InputAdminAndMenus);
            Check("pixel-card-title-vertical-centering", PixelAllSurfaceChecks.CardTitleAlignment);
            Check("pixel-small-layout-polish", PixelAllSurfaceChecks.SmallLayoutPolish);
            Check("pixel-audit-text-measurement", PixelAuditChecks.Measurement);
            Check("pixel-audit-nested-menu-theme", PixelAuditChecks.NestedMenus);
            Check("pixel-audit-text-cache-memory", PixelAuditChecks.CacheMemory);
            Check("pixel-audit-theme-lifecycle", PixelAuditChecks.ThemeLifecycle);
            Check("pixel-audit-graphics-state", PixelAuditChecks.GraphicsState);
        }
        foreach (var unknown in SelectedChecks.Except(ExecutedChecks))
        {
            _failed++;
            Console.WriteLine($"FAIL unknown check: {unknown}");
        }
        Console.WriteLine($"RESULT checks={ExecutedChecks.Count}, failures={_failed}");
        return _failed == 0 ? 0 : 1;
    }

    private static void Check(string name, Action check)
    {
        if (SelectedChecks.Count > 0 && !SelectedChecks.Contains(name)) return;
        ExecutedChecks.Add(name);
        try
        {
            check();
            Console.WriteLine($"PASS {name}");
        }
        catch (Exception ex)
        {
            _failed++;
            Console.WriteLine($"FAIL {name}: {ex.GetBaseException().Message}");
        }
    }

    private static void VerifyNumpadHotkeys()
    {
        for (var digit = 0; digit <= 9; digit++)
        {
            var key = (int)Keys.NumPad0 + digit;
            var token = HotkeyHelper.FromVirtualKey(key);
            Assert(HotkeyHelper.ToVirtualKey(token) == key, $"Cannot resolve {token}.");
            Assert(HotkeyHelper.NormalizePrimaryToken($"numpad{digit}") == token,
                $"Cannot normalize numpad{digit}.");
        }
    }

    private static void VerifyExtendedHotkeys()
    {
        foreach (var key in new[] { Keys.Multiply, Keys.Add, Keys.Subtract, Keys.Decimal,
                     Keys.Divide, Keys.LWin, Keys.RWin, Keys.VolumeUp, Keys.MediaPlayPause })
        {
            var token = HotkeyHelper.FromVirtualKey((int)key);
            Assert(HotkeyHelper.ToVirtualKey(token) == (int)key, $"Cannot resolve {token}.");
        }

        Assert(HotkeyHelper.ToVirtualKey("F25") is null, "Accepted an invalid function key.");
        Assert(HotkeyHelper.ToVirtualKey("UnknownKey") is null, "Accepted an unknown key.");
        Assert(!HotkeyChord.TryParse("None", out _), "An empty binding became active.");
    }

    private static void VerifyBackgroundModifiers()
    {
        using var player = (IDisposable)New("MacroPlayer");
        var keys = (IDictionary)player.GetType().GetField("_pressedKeys", Members)!.GetValue(player)!;
        var stateType = player.GetType().GetNestedType("PressedKeyState", BindingFlags.NonPublic)!;
        var transportType = player.GetType().GetNestedType("KeyboardPlaybackTransport", BindingFlags.NonPublic)!;
        object State(Keys key)
        {
            var source = New("MacroEvent");
            Set(source, "VirtualKey", (uint)key);
            return Activator.CreateInstance(stateType, Members, null,
                [source, Enum.Parse(transportType, "SendInput"), IntPtr.Zero], null)!;
        }

        uint Flags() => (uint)Call(player, "GetBackgroundMouseKeyState", null, false)!;
        Assert(Flags() == 0, "Unexpected modifier before playback.");
        keys.Add("ctrl", State(Keys.LControlKey));
        Assert(Flags() == 0x0008, "Recorded Ctrl is missing from background mouse flags.");
        keys.Add("shift", State(Keys.RShiftKey));
        Assert(Flags() == 0x000C, "Recorded Shift is missing from background mouse flags.");
        var clickFlags = (uint)Call(player, "BuildBackgroundMouseButtonWParam", "LButton", true)!;
        Assert(clickFlags == 0x000D, "Mouse-button flags lost the recorded modifiers.");
        keys.Clear();
        Assert(Flags() == 0, "Released modifiers remained in background mouse flags.");
    }

    private static void VerifyJsonCompatibility()
    {
        var type = Type("MacroDefinition");
        var legacy = JsonSerializer.Deserialize(
            "{\"FormatVersion\":1,\"Name\":\"legacy\",\"Events\":[]}", type)!;
        Assert(!(bool)Get(legacy, "BackgroundMousePlayback"), "Legacy macro enabled background mode.");
        Assert((int)Get(legacy, "PlaybackStartDelaySeconds") == 3, "Legacy start delay changed.");
        Set(legacy, "BackgroundMousePlayback", true);
        Set(legacy, "RecordedTargetClientWidth", 800);
        Set(legacy, "RecordedTargetClientHeight", 600);
        var copy = JsonSerializer.Deserialize(JsonSerializer.Serialize(legacy, type), type)!;
        Assert((bool)Get(copy, "BackgroundMousePlayback"), "Background setting was lost.");
        Assert((int)Get(copy, "RecordedTargetClientWidth") == 800 &&
            (int)Get(copy, "RecordedTargetClientHeight") == 600, "Target geometry was lost.");
    }

    private static Task StartCountdown(object macro, Action<int> tick, CancellationToken token) =>
        (Task)Static("MacroStartCountdown", "RunAsync", macro, tick, token)!;

    private static void VerifySharedStartDelay()
    {
        foreach (var seconds in new[] { 2, 5 })
        {
            var macro = New("MacroDefinition");
            Set(macro, "PlaybackStartDelaySeconds", seconds);
            var ticks = new List<int>();
            var elapsed = Stopwatch.StartNew();
            Task.Run(() => StartCountdown(macro, ticks.Add, CancellationToken.None))
                .WaitAsync(TimeSpan.FromSeconds(20)).GetAwaiter().GetResult();
            Assert(ticks.SequenceEqual(Enumerable.Range(1, seconds).Reverse()),
                $"The shared countdown ignored a {seconds}-second delay.");
            Assert(elapsed.Elapsed.TotalMilliseconds >= seconds * 1000 - 100,
                "The shared countdown started a session too early.");
        }

        foreach (var value in new[] { 0, -1, int.MinValue })
        {
            var macro = New("MacroDefinition");
            Set(macro, "PlaybackStartDelaySeconds", value);
            var ticks = new List<int>();
            var task = StartCountdown(macro, ticks.Add, CancellationToken.None);
            Assert(task.IsCompletedSuccessfully && ticks.Count == 0,
                "Zero start delay did not start immediately.");
        }

        foreach (var value in Enumerable.Range(1, 10).Concat(new[] { 11, int.MaxValue }))
        {
            var macro = New("MacroDefinition");
            Set(macro, "PlaybackStartDelaySeconds", value);
            using var cts = new CancellationTokenSource();
            var ticks = new List<int>();
            var task = StartCountdown(macro, remaining => { ticks.Add(remaining); cts.Cancel(); }, cts.Token);
            AssertThrows<OperationCanceledException>(() => task.GetAwaiter().GetResult());
            Assert(ticks.SequenceEqual(new[] { Math.Min(value, 10) }), "Countdown limits changed.");
        }
    }

    private static void VerifyStartDelayCancellation()
    {
        foreach (var value in new[] { 0, 2, 5 })
        {
            var macro = New("MacroDefinition");
            Set(macro, "PlaybackStartDelaySeconds", value);
            using var cts = new CancellationTokenSource();
            cts.Cancel();
            var ticks = new List<int>();
            var task = StartCountdown(macro, ticks.Add, cts.Token);
            AssertThrows<OperationCanceledException>(() => task.GetAwaiter().GetResult());
            Assert(task.IsCanceled && ticks.Count == 0, "A canceled session displayed a countdown.");
        }

        var delayed = New("MacroDefinition");
        Set(delayed, "PlaybackStartDelaySeconds", 5);
        using var duringWait = new CancellationTokenSource();
        var notifications = new List<int>();
        var pending = StartCountdown(delayed, notifications.Add, duringWait.Token);
        Assert(!pending.IsCompleted, "The countdown skipped its first wait.");
        duringWait.Cancel();
        AssertThrows<OperationCanceledException>(() => pending.GetAwaiter().GetResult());
        Assert(pending.IsCanceled && notifications.SequenceEqual(new[] { 5 }),
            "Stopping the countdown did not prevent subsequent ticks.");
        var immediate = New("MacroDefinition");
        Set(immediate, "PlaybackStartDelaySeconds", 0);
        Assert(StartCountdown(immediate, _ => throw new InvalidOperationException("Unexpected tick"),
            CancellationToken.None).IsCompletedSuccessfully, "Cancellation leaked to the next session.");
    }

    private static void VerifyStartDelayPersistenceAndGuidance()
    {
        WithTemporaryDirectory(directory =>
        {
            var storage = New("MacroStorage", directory);
            var macro = New("MacroDefinition");
            Set(macro, "Name", "Shared start delay check");
            foreach (var seconds in Enumerable.Range(0, 11))
            {
                Set(macro, "PlaybackStartDelaySeconds", seconds);
                Call(storage, "Save", macro);
                var loaded = ((IEnumerable)Call(storage, "LoadAll")!).Cast<object>().Single();
                Assert((int)Get(loaded, "PlaybackStartDelaySeconds") == seconds &&
                    (int)Get(loaded, "FormatVersion") == 1, "Saving changed the delay or macro format.");
                var json = File.ReadAllText(Directory.GetFiles(directory, "*.json").Single());
                Assert(json.Contains("\"PlaybackStartDelaySeconds\""), "The compatible JSON field was renamed.");
            }
        });

        foreach (var language in new[] { "English", "Russian" })
        {
            var defaults = (IDictionary)Type("LocalizationService").GetField(language, Members)!.GetValue(null)!;
            var legacy = (IDictionary)Type("LocalizationService").GetField($"Legacy{language}Labels", Members)!.GetValue(null)!;
            foreach (var key in new[] { "Tooltips.MacroRecord", "Tooltips.MacroStartDelay" })
            {
                Assert(legacy.Contains(key) && !Equals(legacy[key], defaults[key]),
                    "Existing default tooltips cannot migrate to shared-delay guidance.");
            }
            var delayText = (string)defaults["Tooltips.MacroStartDelay"]!;
            Assert(language == "English" ? delayText.Contains("recording") && delayText.Contains("playback")
                : delayText.Contains("записью") && delayText.Contains("воспроизведением"),
                "The tooltip does not describe both startup paths.");
        }
    }

    private static void WithMacroValueEditor(Action<PillValueEditor, TextBox> action)
    {
        using var window = new Form
        {
            ShowInTaskbar = false,
            StartPosition = FormStartPosition.Manual,
            Location = new Point(100, 120),
            ClientSize = new Size(200, 90),
            Text = "Macro numeric input check"
        };
        using var field = new PillValueEditor { Text = "3", Bounds = new Rectangle(20, 20, 120, 40) };
        window.Controls.Add(field);
        window.Show();
        Application.DoEvents();
        var input = (TextBox)typeof(PillValueEditor).GetField("_editor", Members)!.GetValue(field)!;
        action(field, input);
    }

    private static void VerifyMacroPendingNumericInput()
    {
        WithMacroValueEditor((field, input) =>
        {
            var commits = 0;
            field.ValueCommitted += (_, _) => commits++;
            int Read(int fallback, int minimum, int maximum) =>
                (int)Static("MainForm", "ParseMacroSetting", field, fallback, minimum, maximum)!;
            foreach (var settings in new[] { (Min: 0, Max: 10), (Min: 1, Max: 999), (Min: 0, Max: 600000) })
            {
                foreach (var sample in new[]
                {
                    (Text: "5", Expected: 5), (Text: "0", Expected: settings.Min),
                    (Text: "-1", Expected: settings.Min), (Text: "2147483647", Expected: settings.Max),
                    (Text: "", Expected: 3), (Text: "abc", Expected: 3),
                    (Text: "999999999999999999999", Expected: 3)
                })
                {
                    Call(field, "BeginEdit");
                    input.Text = sample.Text;
                    var beforeRead = commits;
                    Assert((int)Read(3, settings.Min, settings.Max) == sample.Expected,
                        $"Macro settings ignored pending input '{sample.Text}' ({settings.Min}..{settings.Max}).");
                    Assert(field.Text == "3" && input.Text == sample.Text && input.Visible && commits == beforeRead,
                        "Reading macro input committed, canceled or replaced the active edit.");
                    Call(field, "CancelEdit");
                }
            }
            Assert(Read(-5, 1, 999) == 3, "A closed editor did not return its committed value.");
        });
    }

    private static void VerifyMacroValueEditorLifecycle()
    {
        WithMacroValueEditor((field, input) =>
        {
            var commits = 0;
            field.ValueCommitted += (_, _) => commits++;
            Call(field, "BeginEdit");
            input.Text = "5";
            Call(field, "EditorOnKeyDown", input, new KeyEventArgs(Keys.Enter));
            Assert(field.Text == "5" && !input.Visible && commits == 1, "Enter no longer commits exactly once.");
            Call(field, "EditorOnLeave", input, EventArgs.Empty);
            Assert(commits == 1, "Leaving after Enter committed twice.");
            Call(field, "BeginEdit");
            input.Text = "9";
            Call(field, "EditorOnKeyDown", input, new KeyEventArgs(Keys.Escape));
            Assert(field.Text == "5" && !input.Visible, "Escape saved the canceled edit.");
            var beforeLeave = commits;
            Call(field, "BeginEdit");
            input.Text = "7";
            Call(field, "EditorOnLeave", input, EventArgs.Empty);
            Assert(field.Text == "7" && !input.Visible && commits == beforeLeave + 1, "Leaving the field no longer commits once.");
        });
    }

    private static void VerifyFinalPressDuration()
    {
        using var receiver = new MouseReceiver();
        receiver.Show();
        Application.DoEvents();
        var macro = CreateMouseMacro(receiver);
        using var player = (IDisposable)New("MacroPlayer");
        var cursorBefore = Cursor.Position;
        var task = (Task)Call(player, "PlayAsync", macro, receiver.Handle)!;
        Pump(task);
        Assert(receiver.DownCount == 1 && receiver.UpCount == 1,
            $"Unexpected background press/release counts: {receiver.DownCount}/{receiver.UpCount}.");
        var duration = Stopwatch.GetElapsedTime(receiver.DownTimestamp, receiver.UpTimestamp);
        Assert(duration.TotalMilliseconds >= 15,
            $"Final press was released after only {duration.TotalMilliseconds:F2} ms.");
        Assert(Cursor.Position == cursorBefore,
            $"Background playback moved the physical cursor: {cursorBefore} -> {Cursor.Position}.");
        Assert(Get(Get(task, "Result"), "Status").ToString() == "Completed", "Playback did not complete.");
    }

    private static object CreateMouseMacro(MouseReceiver receiver)
    {
        var point = receiver.PointToScreen(new Point(20, 20));
        var macro = New("MacroDefinition");
        Set(macro, "RecordedTargetClientLeft", receiver.PointToScreen(Point.Empty).X);
        Set(macro, "RecordedTargetClientTop", receiver.PointToScreen(Point.Empty).Y);
        Set(macro, "RecordedTargetClientWidth", receiver.ClientSize.Width);
        Set(macro, "RecordedTargetClientHeight", receiver.ClientSize.Height);
        var press = New("MacroEvent");
        Set(press, "Type", Enum.Parse(Type("MacroEventType"), "MouseButton"));
        Set(press, "Token", "LButton");
        Set(press, "IsDown", true);
        Set(press, "X", point.X);
        Set(press, "Y", point.Y);
        ((IList)Get(macro, "Events")).Add(press);
        return macro;
    }

    private static void VerifyRepeats()
    {
        using var receiver = new MouseReceiver();
        receiver.Show();
        var macro = CreateMouseMacro(receiver);
        Set(macro, "RepeatCount", 3);
        var release = New("MacroEvent");
        var press = ((IList)Get(macro, "Events"))[0]!;
        Set(release, "Type", Get(press, "Type"));
        Set(release, "Token", "LButton");
        Set(release, "X", Get(press, "X"));
        Set(release, "Y", Get(press, "Y"));
        Set(release, "OffsetMicroseconds", 1_000L);
        ((IList)Get(macro, "Events")).Add(release);
        using var player = (IDisposable)New("MacroPlayer");
        var task = (Task)Call(player, "PlayAsync", macro, receiver.Handle)!;
        Pump(task);
        Assert(receiver.DownCount == 3 && receiver.UpCount == 3, "A repeated click was lost.");
        Assert(Get(Get(task, "Result"), "Status").ToString() == "Completed", "Repeated playback failed.");
    }

    private static void VerifyAnimationDuringMacro()
    {
        using var receiver = new MouseReceiver();
        using var button = new AccentButton
        {
            Left = 40, Top = 35, Width = 55, Height = 32,
            Text = "Test", AnimateInteractions = true
        };
        receiver.Controls.Add(button);
        var frames = 0;
        button.Invalidated += (_, _) => frames++;
        receiver.Show();
        var macro = CreateMouseMacro(receiver);
        Set(macro, "RepeatCount", 5);
        using var player = (IDisposable)New("MacroPlayer");
        Call(button, "OnMouseEnter", EventArgs.Empty);
        var task = (Task)Call(player, "PlayAsync", macro, receiver.Handle)!;
        Pump(task);
        Assert(receiver.DownCount == 5 && receiver.UpCount == 5,
            "Button animation affected macro clicks.");
        Assert(Get(Get(task, "Result"), "Status").ToString() == "Completed",
            "Macro failed while button animation was running.");
        var animation = typeof(AccentButton).GetField("_interactionAnimation", Members)!.GetValue(button)!;
        Assert(frames > 1 && (float)Get(animation, "HoverAmount") > 0.9f,
            "UI animation did not advance during macro playback.");
    }

    private static void VerifyCancellation()
    {
        using var receiver = new MouseReceiver();
        receiver.Show();
        var macro = CreateMouseMacro(receiver);
        var tail = New("MacroEvent");
        Set(tail, "Type", Enum.Parse(Type("MacroEventType"), "MouseMove"));
        Set(tail, "OffsetMicroseconds", 2_000_000L);
        ((IList)Get(macro, "Events")).Add(tail);
        using var player = (IDisposable)New("MacroPlayer");
        var task = (Task)Call(player, "PlayAsync", macro, receiver.Handle)!;
        var wait = Stopwatch.StartNew();
        while (receiver.DownCount == 0)
        {
            Assert(wait.Elapsed < TimeSpan.FromSeconds(5), "The first click timed out.");
            Application.DoEvents();
            Thread.Yield();
        }
        Pump(Task.Run(() => Call(player, "Stop")));
        Pump(task);
        Assert(receiver.UpCount == 1, "Cancellation left the mouse button pressed.");
        Assert(Get(Get(task, "Result"), "Status").ToString() == "Cancelled", "Playback ignored cancellation.");
    }

    private static void VerifyJournalEdits()
    {
        var macro = New("MacroDefinition");
        var events = (IList)Get(macro, "Events");
        for (var index = 0; index < 4; index++)
        {
            var item = New("MacroEvent");
            Set(item, "Type", Enum.Parse(Type("MacroEventType"), "MouseMove"));
            Set(item, "OffsetMicroseconds", (index + 1) * 1_000L);
            events.Add(item);
        }
        var offsets = (long[])Static("MacroJournalEditor", "CreateOffsets", macro)!;
        Static("MacroJournalEditor", "SetSleepBeforeMany", offsets, new[] { 1, 3 }, 5_000L);
        Assert(offsets.SequenceEqual(new long[] { 1_000, 6_000, 7_000, 12_000 }), "Batch Sleep changed other pauses.");
        var deleted = (IList)Activator.CreateInstance(typeof(List<>).MakeGenericType(Type("MacroDeletedEvent")))!;
        foreach (var index in new[] { 1, 3 })
            deleted.Add(New("MacroDeletedEvent", index, events[index], 5_000L));
        var removed = Static("MacroJournalEditor", "DeleteEvents", events, offsets, new[] { 1, 3 })!;
        var restored = Static("MacroJournalEditor", "RestoreEvents", Get(removed, "Events"),
            Get(removed, "Offsets"), deleted)!;
        Assert(((long[])Get(restored, "Offsets")).SequenceEqual(offsets), "Undo deletion lost timing.");
        var restoredEvents = ((IEnumerable)Get(restored, "Events")).Cast<object>().ToArray();
        Assert(restoredEvents.SequenceEqual(events.Cast<object>()), "Undo deletion changed event order.");
        // The 24-hour limit must fail atomically, without partially editing the timeline.
        var nearLimit = new long[] { 86_399_999_000L, 86_400_000_000L };
        var before = nearLimit.ToArray();
        AssertThrows<InvalidDataException>(() => Static("MacroJournalEditor", "SetSleepBeforeMany",
            nearLimit, new[] { 1 }, 2_000L));
        Assert(nearLimit.SequenceEqual(before), "A rejected edit partially changed the timeline.");
    }

    private static void VerifyStorage()
    {
        WithTemporaryDirectory(directory =>
        {
            var storage = New("MacroStorage", directory);
            var macro = New("MacroDefinition");
            Set(macro, "Name", "Storage check");
            Set(macro, "BackgroundMousePlayback", true);
            Call(storage, "Save", macro);
            var loaded = ((IEnumerable)Call(storage, "LoadAll")!).Cast<object>().ToArray();
            Assert(loaded.Length == 1 && (bool)Get(loaded[0], "BackgroundMousePlayback"), "Macro settings did not survive storage.");
            var invalid = New("MacroDefinition");
            Set(invalid, "Id", "../outside");
            Set(invalid, "Name", "Invalid");
            AssertThrows<InvalidDataException>(() => Call(storage, "Save", invalid));
            var invalidEvent = New("MacroEvent");
            Set(invalidEvent, "OffsetMicroseconds", -1L);
            ((IList)Get(macro, "Events")).Add(invalidEvent);
            AssertThrows<InvalidDataException>(() => Call(storage, "Save", macro));
            Assert(((IEnumerable)Call(storage, "LoadAll")!).Cast<object>().Count() == 1,
                "A rejected save damaged the existing macro.");
        });
    }

    private static void VerifyRecording()
    {
        var recorder = New("MacroRecorder");
        Call(recorder, "Start", false, null);
        object Input(string kind, string token, bool down, int x, int y) => New("ObservedInputEvent",
            Enum.Parse(Type("ObservedInputKind"), kind), token, down, x, y, 0,
            0u, 0u, 0u, 0u, false, "");
        Call(recorder, "Record", Input("MouseMove", "", false, 10, 20));
        Call(recorder, "Record", Input("MouseButton", "LButton", true, 13, 29));
        Call(recorder, "Record", Input("MouseMove", "", false, 30, 40));
        Call(recorder, "Record", Input("MouseButton", "LButton", false, 13, 29));
        var recorded = Call(recorder, "Stop", "test", "Recording check")!;
        var events = ((IEnumerable)Get(recorded, "Events")).Cast<object>().ToArray();
        Assert(events.Length == 2 && events.All(item => Get(item, "Type").ToString() == "MouseButton"),
            "Movement was included despite the setting.");
        Assert(events.All(item => (int)Get(item, "X") == 13 && (int)Get(item, "Y") == 29),
            "Click coordinates were lost.");
    }

    private static void VerifyIniSettings()
    {
        WithTemporaryDirectory(directory =>
        {
            var ini = new IniFile(Path.Combine(directory, "settings.ini"));
            ini.WriteString("Main", "Hotkey", "None");
            ini.WriteString("Profile_Test", "Name", "Test profile");
            ini.WriteString("Main", "CPS", "100");
            Assert(ini.ReadString("Main", "Hotkey") == "None", "Writing another setting restored an empty binding.");
            Assert(ini.ReadInt("Main", "CPS") == 100, "CPS did not round-trip.");
            Assert(ini.ReadString("Profile_Test", "Name") == "Test profile", "Writing Main damaged a profile.");
            ini.DeleteSection("Main");
            Assert(ini.ReadString("Profile_Test", "Name") == "Test profile", "Deleting Main damaged another section.");
        });
    }

    private static void WithTemporaryDirectory(Action<string> action)
    {
        var directory = Path.Combine(Path.GetTempPath(), $"Kofge-BehaviorChecks-{Guid.NewGuid():N}");
        Directory.CreateDirectory(directory);
        try { action(directory); }
        finally { Directory.Delete(directory, true); }
    }

    private static void AssertThrows<T>(Action action) where T : Exception
    {
        try { action(); }
        catch (Exception ex) when (ex.GetBaseException() is T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }

    private static void Pump(Task task)
    {
        var elapsed = Stopwatch.StartNew();
        while (!task.IsCompleted)
        {
            Assert(elapsed.Elapsed < TimeSpan.FromSeconds(5), "Playback timed out.");
            Application.DoEvents();
            Thread.Yield();
        }
        task.GetAwaiter().GetResult();
        Application.DoEvents();
    }

    private sealed class MouseReceiver : Form
    {
        internal long DownTimestamp;
        internal long UpTimestamp;
        internal int DownCount;
        internal int UpCount;

        internal MouseReceiver()
        {
            ShowInTaskbar = false;
            StartPosition = FormStartPosition.Manual;
            Location = new Point(120, 120);
            ClientSize = new Size(100, 80);
            Text = "Kofge-Clicker behavior check";
        }

        protected override bool ShowWithoutActivation => true;

        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x0201)
            {
                DownTimestamp = Stopwatch.GetTimestamp();
                DownCount++;
            }
            else if (message.Msg == 0x0202)
            {
                UpTimestamp = Stopwatch.GetTimestamp();
                UpCount++;
            }
            base.WndProc(ref message);
        }
    }

    private static Type Type(string name) => App.GetType($"KofgeClicker.{name}", true)!;
    private static object New(string name, params object?[] arguments) =>
        Activator.CreateInstance(Type(name), Members, null, arguments, null)!;
    private static object? Call(object target, string method, params object?[] arguments) =>
        target.GetType().GetMethod(method, Members)!.Invoke(target, arguments);
    private static object? Static(string type, string method, params object?[] arguments) =>
        Type(type).GetMethod(method, Members)!.Invoke(null, arguments);
    private static object Get(object target, string property) =>
        target.GetType().GetProperty(property, Members)!.GetValue(target)!;
    private static void Set(object target, string property, object value) =>
        target.GetType().GetProperty(property, Members)!.SetValue(target, value);
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
