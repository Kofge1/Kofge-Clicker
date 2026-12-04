using System.Diagnostics;
using System.Reflection;
using System.Runtime.InteropServices;
using KofgeClicker;

internal static class IdleRecoveryChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Assembly App = typeof(MainForm).Assembly;

    internal static void HookThreadLifecycle()
    {
        var type = App.GetType("KofgeClicker.InputHookThread", true)!;
        var installs = 0;
        var uninstalls = 0;
        var installThread = 0;
        using var refreshed = new AutoResetEvent(false);
        using var loop = (IDisposable)Activator.CreateInstance(type, Members, null,
            [ (Action)(() =>
            {
                installThread = Environment.CurrentManagedThreadId;
                if (Interlocked.Increment(ref installs) > 1) refreshed.Set();
            }), (Action)(() => Interlocked.Increment(ref uninstalls)) ], null)!;
        Call(loop, "Start");
        var thread = (Thread)Field(loop, "_thread");
        var dispatcher = (Control)Field(loop, "_dispatcher");
        Assert(installThread != Environment.CurrentManagedThreadId && thread.IsAlive,
            "Input hooks still run on the UI thread.");
        Call(loop, "Start");
        Assert(installs == 1, "Starting twice duplicated input hooks.");

        using var completedWhileUiBlocked = new ManualResetEventSlim();
        dispatcher.BeginInvoke((Action)(() => completedWhileUiBlocked.Set()));
        // Deliberately do not pump UI messages, as during cold rendering/page faults.
        Assert(completedWhileUiBlocked.Wait(2000), "Hook loop waits for the UI message pump.");
        Call(loop, "RequestRefresh");
        Assert(refreshed.WaitOne(2000), "Hook refresh is blocked by the UI thread.");
        Assert(installThread == thread.ManagedThreadId, "Refresh moved hooks onto another thread.");

        dispatcher.BeginInvoke((Action)(() =>
        {
            SetField(loop, "_lastHeartbeatTick", Environment.TickCount64 - 20_000);
            Call(loop, "OnHeartbeat");
        }));
        Assert(refreshed.WaitOne(2000), "A prolonged pause does not refresh input hooks.");
        var count = installs;
        dispatcher.BeginInvoke((Action)(() => Call(loop, "OnHeartbeat")));
        using var settled = new ManualResetEventSlim();
        dispatcher.BeginInvoke((Action)(() => settled.Set()));
        Assert(settled.Wait(2000) && installs == count, "Normal idle ticks keep reinstalling hooks.");
        loop.Dispose();
        Assert(!thread.IsAlive && uninstalls == 1, "Input hooks or their thread survived disposal.");
        Call(loop, "RequestRefresh");
        Assert(installs == count, "Disposed hooks were restarted.");
    }

    internal static void HookFailureAndRetry()
    {
        var type = App.GetType("KofgeClicker.InputHookThread", true)!;
        var errorType = App.GetType("KofgeClicker.GlobalInputHookException", true)!;
        var attempts = 0;
        using var attempted = new AutoResetEvent(false);
        using var loop = (IDisposable)Activator.CreateInstance(type, Members, null,
            [(Action)(() =>
            {
                var attempt = Interlocked.Increment(ref attempts);
                attempted.Set();
                if (attempt == 2)
                    throw (Exception)Activator.CreateInstance(errorType, Members, null, ["keyboard", 5], null)!;
            }), (Action)(() => { })], null)!;
        Call(loop, "Start");
        attempted.WaitOne(0);
        Call(loop, "RequestRefresh");
        Assert(attempted.WaitOne(2000), "Refresh failure was not exercised.");
        var dispatcher = (Control)Field(loop, "_dispatcher");
        dispatcher.BeginInvoke((Action)(() => Call(loop, "OnHeartbeat")));
        Assert(attempted.WaitOne(2000) && attempts >= 3, "Failed hook install is not retried.");
    }

    internal static void NativeHookRefreshAndState()
    {
        using var hook = new GlobalInputHook();
        hook.Start();
        var loop = Field(hook, "_thread");
        var thread = (Thread)Field(loop, "_thread");
        var dispatcher = (Control)Field(loop, "_dispatcher");
        Assert((IntPtr)Field(hook, "_keyboardHook") != IntPtr.Zero &&
            (IntPtr)Field(hook, "_mouseHook") != IntPtr.Zero, "Native input hooks were not installed.");
        var callbacks = 0;
        var callbackThread = 0;
        var repeat = false;
        using var observed = new AutoResetEvent(false);
        hook.InputChanged += (_, e) =>
        {
            if (e.Token != "F24") return;
            callbackThread = Environment.CurrentManagedThreadId;
            repeat = e.WasAlreadyDown;
            Interlocked.Increment(ref callbacks);
            observed.Set();
        };
        // Exercise the real callback body without sending keys to other applications.
        var structureType = App.GetType("KofgeClicker.NativeMethods+Kbdllhookstruct", true)!;
        var structure = Activator.CreateInstance(structureType)!;
        structureType.GetField("VkCode", Members)!.SetValue(structure, (uint)Keys.F24);
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf(structureType));
        try
        {
            Marshal.StructureToPtr(structure, pointer, false);
            dispatcher.BeginInvoke((Action)(() => Call(hook, "KeyboardHookCallback", 0, (nint)0x0100, pointer)));
            Assert(observed.WaitOne(2000) && callbackThread == thread.ManagedThreadId,
                "A blocked UI prevents keyboard callbacks.");
            Assert(hook.IsTokenDown("F24"), "Physical key-down state was not tracked.");
            Call(hook, "RequestRefresh");
            using var refreshed = new ManualResetEventSlim();
            dispatcher.BeginInvoke((Action)(() => refreshed.Set()));
            Assert(refreshed.Wait(2000), "Native hook refresh did not complete.");
            Assert(!hook.IsTokenDown("F24"), "Refresh retained a stale released key.");
            dispatcher.BeginInvoke((Action)(() => Call(hook, "KeyboardHookCallback", 0, (nint)0x0100, pointer)));
            Assert(observed.WaitOne(2000) && callbacks == 2, "Keyboard stopped working after refresh.");
            Assert(!repeat, "A recovered hotkey was mistaken for a held-key repeat.");
        }
        finally
        {
            using var drained = new ManualResetEventSlim();
            dispatcher.BeginInvoke((Action)(() => drained.Set()));
            drained.Wait(2000);
            hook.Dispose();
            Marshal.FreeHGlobal(pointer);
        }
        Assert(!thread.IsAlive && (IntPtr)Field(hook, "_keyboardHook") == IntPtr.Zero &&
            (IntPtr)Field(hook, "_mouseHook") == IntPtr.Zero, "Native hooks leaked after disposal.");
    }

    internal static void MouseCallbackCompatibility()
    {
        using var hook = new GlobalInputHook();
        hook.Start();
        var dispatcher = (Control)Field(Field(hook, "_thread"), "_dispatcher");
        var mouseType = App.GetType("KofgeClicker.NativeMethods+Msllhookstruct", true)!;
        var structure = Activator.CreateInstance(mouseType)!;
        var pointer = Marshal.AllocHGlobal(Marshal.SizeOf(mouseType));
        var callbacks = 0;
        var observedClicks = 0;
        var suppressed = 0;
        var injected = false;
        hook.InputChanged += (_, e) => { callbacks++; injected = e.IsInjected; };
        hook.MouseDownObserved += (_, _, _, _) => observedClicks++;
        hook.ShouldSuppressMouseInput = (_, _, _, _, _) => { suppressed++; return true; };
        try
        {
            void Invoke(uint flags, nuint extra, int message, bool expectSuppressed)
            {
                mouseType.GetField("Flags", Members)!.SetValue(structure, flags);
                mouseType.GetField("DwExtraInfo", Members)!.SetValue(structure, extra);
                Marshal.StructureToPtr(structure, pointer, false);
                using var done = new ManualResetEventSlim();
                nint result = 0;
                dispatcher.BeginInvoke((Action)(() =>
                {
                    result = (nint)Call(hook, "MouseHookCallback", 0, (nint)message, pointer)!;
                    done.Set();
                }));
                Assert(done.Wait(2000), "Mouse hook waited for the UI thread.");
                if (expectSuppressed) Assert(result == 1, "A configured physical mouse bind was not suppressed.");
            }

            Invoke(0, 0, 0x0201, true);
            Assert(callbacks == 1 && observedClicks == 1 && suppressed == 1 && hook.IsTokenDown("LButton"),
                "Physical mouse input no longer reaches click tests/hotkeys.");
            Invoke(1, 0, 0x0202, false);
            Assert(callbacks == 2 && injected && suppressed == 1 && !hook.IsTokenDown("LButton"),
                "Injected mouse flags or released-button state changed.");
            var extra = (nuint)App.GetType("KofgeClicker.NativeMethods", true)!
                .GetField("KofgeClickerExtraInfo", Members)!.GetValue(null)!;
            Invoke(1, extra, 0x0201, false);
            Assert(callbacks == 2 && observedClicks == 1 && suppressed == 1,
                "Self-generated clicks leak into physical hotkeys or recordings.");
        }
        finally
        {
            hook.Dispose();
            Marshal.FreeHGlobal(pointer);
        }
    }

    internal static void TrayRestorePaintsChildren()
    {
        var foreground = GetForegroundWindow();
        var preview = App.GetType("KofgeClicker.PixelUiPreview", true)!;
        var property = preview.GetProperty("SnapshotDataDirectory", Members)!;
        var previousDirectory = property.GetValue(null);
        var directory = Path.Combine(Path.GetTempPath(), "Kofge-Idle-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        property.SetValue(null, directory);
        var checkCrossThread = Control.CheckForIllegalCrossThreadCalls;
        Control.CheckForIllegalCrossThreadCalls = true;
        try
        {
            using var main = new MainForm();
            main.Shown -= (EventHandler)Delegate.CreateDelegate(typeof(EventHandler), main,
                typeof(MainForm).GetMethod("OnFormShown", Members)!);
            SetField(main, "_firstRunTourHandled", true);
            SetField(main, "_whatsNewDialogHandled", true);
            main.FormBorderStyle = FormBorderStyle.None;
            main.StartPosition = FormStartPosition.Manual;
            main.Location = new Point(-1600, 40);
            main.Opacity = 1;
            main.Show();
            var handle = main.Handle;
            var host = (AtomicPageHost)Field(main, "_pageHost");
            var settings = (AppSettings)Field(main, "_settings");
            settings.TogglePowerHotkey = "F24";
            var painted = 0;
            using var nativeRestore = new RestoreProbe(main);
            var opacityChanges = 0;
            main.StyleChanged += (_, _) => opacityChanges++;
            foreach (var page in host.Pages) page.Paint += (_, _) => painted++;
            for (var index = 0; index < host.PageCount; index++)
            {
                host.SelectedIndex = index;
                var handles = Descendants(main).Where(control => control.IsHandleCreated)
                    .ToDictionary(control => control, control => control.Handle);
                Call(main, "HideToTray", true);
                Assert(!main.Visible, "A tray-hidden window is still visible.");
                painted = 0;
                var styleChangesBefore = opacityChanges;
                nativeRestore.Reset();
                var restoreStarted = Stopwatch.GetTimestamp();
                Call(main, "ShowFromTray");
                Console.WriteLine($"INFO tray-restore page={index} elapsedMs={Stopwatch.GetElapsedTime(restoreStarted).TotalMilliseconds:F1} topmostChanges={nativeRestore.TopmostChanges} nativePaints={nativeRestore.Paints}");
                Assert(main.Visible && main.WindowState == FormWindowState.Normal && main.Opacity == 1,
                    "Restoring from tray leaves an invisible/minimized window.");
                Assert((GetWindowLongPtr(main.Handle, -20).ToInt64() & 8) == 0,
                    "Tray restore left the application permanently topmost.");
                Assert(painted > 0, "Tray restore did not synchronously paint the page.");
                Assert(opacityChanges == styleChangesBefore, "Tray restore needlessly changed layered window styles.");
                Assert(main.Handle == handle, "Tray restore recreated all native window handles.");
                Assert(handles.All(pair => pair.Key.IsHandleCreated && pair.Key.Handle == pair.Value),
                    "Tray restore recreated native child controls or discarded their warm caches.");
                var enabled = settings.AutoEnabled;
                Call(main, "OnGlobalInputChanged", null, new GlobalInputEventArgs
                {
                    Token = "F24", IsDown = true, IsInjected = false, IsSelfGenerated = false,
                    WasAlreadyDown = false, Ctrl = false, Shift = false, Alt = false
                });
                Pump(60);
                Assert(settings.AutoEnabled != enabled, "Clicker power hotkey stopped working after tray restore.");
            }
            Call(main, "MinimizeToTaskbarForMacroPlayback");
            Assert(main.Visible && main.ShowInTaskbar && main.WindowState == FormWindowState.Minimized,
                "Macro playback no longer minimizes to the taskbar.");
            Call(main, "HideToTray", true);
            // A hidden HWND can remain natively iconic until it is shown again.
            Assert(!main.Visible, "Moving a minimized window to the tray made it visible.");
            Call(main, "ShowFromTray");
            Assert(main.Visible && main.WindowState == FormWindowState.Normal && main.Handle == handle,
                "Restoring after taskbar minimization recreated or lost the main window.");
            Assert(GetForegroundWindow() == main.Handle, "Restored window is not in the foreground.");
            nativeRestore.Reset();
            Call(main, "BringWindowToFront");
            Assert(nativeRestore.TopmostChanges == 0,
                "Activating an already foreground window still toggles topmost styles.");
            // Suppression must not access Control.Handle from the new input thread.
            Exception? crossThreadError = null;
            var worker = new Thread(() =>
            {
                try { Call(main, "ShouldSuppressPhysicalMouseInput", "XButton1", true, false, false, false); }
                catch (Exception ex) { crossThreadError = ex; }
            });
            worker.Start();
            Assert(worker.Join(2000) && crossThreadError is null, "Mouse suppression crosses into UI controls.");
        }
        finally
        {
            Control.CheckForIllegalCrossThreadCalls = checkCrossThread;
            property.SetValue(null, previousDirectory);
            if (foreground != IntPtr.Zero) _ = SetForegroundWindow(foreground);
            Directory.Delete(directory, true);
        }
    }

    private static void Pump(int milliseconds)
    {
        var watch = Stopwatch.StartNew();
        while (watch.ElapsedMilliseconds < milliseconds)
        {
            Application.DoEvents();
            Thread.Sleep(1);
        }
    }
    private static IEnumerable<Control> Descendants(Control root)
    {
        foreach (Control child in root.Controls)
        {
            yield return child;
            foreach (var nested in Descendants(child)) yield return nested;
        }
    }
    private static object Field(object owner, string name) => owner.GetType().GetField(name, Members)!.GetValue(owner)!;
    private static void SetField(object owner, string name, object value) => owner.GetType().GetField(name, Members)!.SetValue(owner, value);
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Members)!.Invoke(owner, args);
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    private sealed class RestoreProbe : NativeWindow, IDisposable
    {
        private bool _topmost;
        internal int TopmostChanges { get; private set; }
        internal int Paints { get; private set; }
        internal RestoreProbe(Control owner)
        {
            AssignHandle(owner.Handle);
            _topmost = (GetWindowLongPtr(Handle, -20).ToInt64() & 8) != 0;
        }
        internal void Reset() => (TopmostChanges, Paints) = (0, 0);
        protected override void WndProc(ref Message message)
        {
            if (message.Msg == 0x000F) Paints++;
            if (message.Msg == 0x0047)
            {
                var topmost = (GetWindowLongPtr(Handle, -20).ToInt64() & 8) != 0;
                if (topmost != _topmost) TopmostChanges++;
                _topmost = topmost;
            }
            base.WndProc(ref message);
        }
        public void Dispose() => ReleaseHandle();
    }

    [DllImport("user32.dll", EntryPoint = "GetWindowLongPtrW")]
    private static extern nint GetWindowLongPtr(IntPtr window, int index);

    [DllImport("user32.dll")]
    private static extern IntPtr GetForegroundWindow();
    [DllImport("user32.dll")]
    private static extern bool SetForegroundWindow(IntPtr window);
}
