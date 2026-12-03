namespace KofgeClicker;

// Low-level hooks must keep pumping messages even while the main window is busy.
internal sealed class InputHookThread(Action install, Action uninstall) : IDisposable
{
    private readonly object _sync = new();
    private Thread? _thread;
    private Task? _startTask;
    private Control? _dispatcher;
    private bool _disposed;
    private int _refreshQueued;
    private long _lastHeartbeatTick;
    private bool _retryInstall;

    internal void Start()
    {
        Task started;
        lock (_sync)
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            if (_thread is null)
            {
                var ready = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
                _startTask = ready.Task;
                _thread = new Thread(() => Run(ready))
                {
                    IsBackground = true,
                    Name = "Kofge-Clicker input hooks"
                };
                _thread.SetApartmentState(ApartmentState.STA);
                _thread.Start();
            }
            started = _startTask!;
        }

        started.GetAwaiter().GetResult();
    }

    internal void RequestRefresh()
    {
        lock (_sync)
        {
            if (_disposed || _dispatcher is null ||
                Interlocked.Exchange(ref _refreshQueued, 1) != 0)
                return;

            try
            {
                _dispatcher.BeginInvoke((Action)(() =>
                {
                    Interlocked.Exchange(ref _refreshQueued, 0);
                    Refresh();
                }));
            }
            catch (InvalidOperationException)
            {
                Interlocked.Exchange(ref _refreshQueued, 0);
            }
        }
    }

    private void Run(TaskCompletionSource ready)
    {
        using var dispatcher = new Control();
        using var context = new ApplicationContext();
        using var heartbeat = new System.Windows.Forms.Timer { Interval = 2000 };
        try
        {
            _ = dispatcher.Handle;
            lock (_sync)
            {
                if (_disposed)
                {
                    ready.TrySetException(new ObjectDisposedException(nameof(InputHookThread)));
                    return;
                }
                _dispatcher = dispatcher;
            }

            install();
            _lastHeartbeatTick = Environment.TickCount64;
            heartbeat.Tick += (_, _) => OnHeartbeat();
            heartbeat.Start();
            ready.TrySetResult();
            Application.Run(context);
        }
        catch (Exception ex)
        {
            if (!ready.TrySetException(ex))
                InputDiagnostics.Write($"InputHookThreadFailed error={ex.GetType().Name}");
        }
        finally
        {
            heartbeat.Stop();
            uninstall();
            lock (_sync)
            {
                _dispatcher = null;
                _thread = null;
            }
        }
    }

    private void OnHeartbeat()
    {
        var now = Environment.TickCount64;
        var elapsed = now - _lastHeartbeatTick;
        _lastHeartbeatTick = now;
        if (_retryInstall || elapsed > 10_000)
            Refresh();
    }

    private void Refresh()
    {
        lock (_sync)
        {
            if (_disposed)
                return;
        }

        try
        {
            install();
            _retryInstall = false;
            InputDiagnostics.Write("InputHooksRefreshed");
        }
        catch (GlobalInputHookException ex)
        {
            _retryInstall = true;
            InputDiagnostics.Write($"InputHooksRefreshFailed error={ex.NativeErrorCode}");
        }
    }

    public void Dispose()
    {
        Thread? thread;
        lock (_sync)
        {
            if (_disposed)
                return;
            _disposed = true;
            thread = _thread;
            if (_dispatcher is not null)
            {
                try { _dispatcher.BeginInvoke((Action)Application.ExitThread); }
                catch (InvalidOperationException) { }
            }
        }

        if (thread is not null && thread != Thread.CurrentThread && !thread.Join(TimeSpan.FromSeconds(2)))
            InputDiagnostics.Write("InputHookThreadShutdownTimeout elapsedMs=2000");
    }
}
