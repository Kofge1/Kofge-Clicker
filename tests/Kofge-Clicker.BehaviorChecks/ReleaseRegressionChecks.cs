using System.Collections;
using System.Reflection;
using System.Text.Json;
using KofgeClicker;

internal static class ReleaseRegressionChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Assembly App = typeof(MainForm).Assembly;

    internal static void ProductionIdentity()
    {
        Assert(App.GetName().Name == "Kofge-Clicker", "A beta assembly was substituted for production.");
        Assert(!(bool)App.GetType("KofgeClicker.PixelUiPreview", true)!
            .GetProperty("IsPreviewBuild", Members)!.GetValue(null)!, "Production uses preview isolation.");
        var paths = App.GetType("KofgeClicker.AppPaths", true)!;
        Assert((string)paths.GetProperty("AppFolderName", Members)!.GetValue(null)! == "Kofge-Clicker",
            "Production settings/macro directory changed.");
        var startup = App.GetType("KofgeClicker.WindowsStartupRegistration", true)!;
        Assert((string)startup.GetProperty("RunValueName", Members)!.GetValue(null)! == "Kofge-Clicker" &&
            (bool)startup.GetProperty("IncludeLegacyEntries", Members)!.GetValue(null)!,
            "Production startup registration was replaced by beta restrictions.");
        Assert((string)App.GetType("KofgeClicker.UiAppearance", true)!
            .GetProperty("DefaultStyle", Members)!.GetValue(null)! == "Classic", "The production default style changed.");
    }

    internal static void LargeMacroSaveMemory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Kofge-Release-Save-" + Guid.NewGuid().ToString("N"));
        var storage = New("MacroStorage", directory);
        var macro = New("MacroDefinition");
        Set(macro, "Name", "Large macro memory check");
        var events = (IList)Get(macro, "Events");
        var move = Enum.Parse(App.GetType("KofgeClicker.MacroEventType", true)!, "MouseMove");
        for (var index = 0; index < 30_000; index++)
        {
            var item = New("MacroEvent");
            Set(item, "Type", move);
            Set(item, "OffsetMicroseconds", index * 1000L);
            Set(item, "X", index % 1920);
            Set(item, "Y", index % 1080);
            events.Add(item);
        }
        try
        {
            // Warm serializer metadata before measuring the application save path.
            var warm = New("MacroDefinition");
            Set(warm, "Name", "Warmup");
            Call(storage, "Save", warm);
            var options = (JsonSerializerOptions)storage.GetType().GetField("JsonOptions", Members)!.GetValue(null)!;
            var reference = Path.Combine(directory, "reference.txt");
            var baselineBefore = GC.GetAllocatedBytesForCurrentThread();
            File.WriteAllText(reference, JsonSerializer.Serialize(macro, macro.GetType(), options));
            var baselineAllocated = GC.GetAllocatedBytesForCurrentThread() - baselineBefore;
            var before = GC.GetAllocatedBytesForCurrentThread();
            Call(storage, "Save", macro);
            var allocated = GC.GetAllocatedBytesForCurrentThread() - before;
            var file = Path.Combine(directory, (string)Get(macro, "Id") + ".json");
            var bytes = new FileInfo(file).Length;
            Console.WriteLine($"INFO macro-save events=30000 bytes={bytes} stringSaveAllocatedBytes={baselineAllocated} streamSaveAllocatedBytes={allocated}");
            Assert(allocated < baselineAllocated / 2, "Saving still allocates a complete JSON string.");
            Assert(File.ReadAllBytes(file).SequenceEqual(File.ReadAllBytes(reference)),
                "Stream serialization changed the JSON bytes or data.");
            var loaded = ((IEnumerable)Call(storage, "LoadAll")!).Cast<object>()
                .Single(item => (string)Get(item, "Id") == (string)Get(macro, "Id"));
            Assert(((IList)Get(loaded, "Events")).Count == events.Count, "A large macro lost events on save/load.");
            Assert(!Directory.EnumerateFiles(directory, "*.tmp").Any(), "Temporary files survived a successful save.");
        }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    internal static void RecorderDurationBoundary()
    {
        var recorder = New("MacroRecorder");
        Call(recorder, "Start", true, null);
        var frequency = System.Diagnostics.Stopwatch.Frequency;
        var started = System.Diagnostics.Stopwatch.GetTimestamp() - (24L * 60 * 60 + 1) * frequency;
        recorder.GetType().GetField("_startedAt", Members)!.SetValue(recorder, started);
        Call(recorder, "EnsureKeyDown", (uint)Keys.F24);
        var snapshot = Call(recorder, "GetSnapshot", 6)!;
        Assert((long)Get(snapshot, "ElapsedMicroseconds") == 24L * 60 * 60 * 1_000_000,
            "The UI cannot detect the storage duration boundary.");
        var macro = Call(recorder, "Stop", "durationboundary", "Duration boundary")!;
        var events = (IList)Get(macro, "Events");
        var offset = (long)Get(events[0]!, "OffsetMicroseconds");
        Assert(offset <= 24L * 60 * 60 * 1_000_000, "Recording creates events that storage rejects after 24 hours.");
        var directory = Path.Combine(Path.GetTempPath(), "Kofge-Release-Duration-" + Guid.NewGuid().ToString("N"));
        try { Call(New("MacroStorage", directory), "Save", macro); }
        finally { if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }

    internal static void SaveFailureCleanup()
    {
        var directory = Path.Combine(Path.GetTempPath(), "Kofge-Release-Failure-" + Guid.NewGuid().ToString("N"));
        var storage = New("MacroStorage", directory);
        var macro = New("MacroDefinition");
        Set(macro, "Name", "Keep original");
        var file = Path.Combine(directory, (string)Get(macro, "Id") + ".json");
        try
        {
            Call(storage, "Save", macro);
            var original = File.ReadAllBytes(file);
            File.SetAttributes(file, FileAttributes.ReadOnly);
            Set(macro, "Name", "Must not replace read-only file");
            try
            {
                Call(storage, "Save", macro);
                throw new InvalidOperationException("Saving unexpectedly overwrote a read-only macro.");
            }
            catch (TargetInvocationException ex) when (ex.InnerException is IOException or UnauthorizedAccessException) { }
            Assert(File.ReadAllBytes(file).SequenceEqual(original), "A failed save damaged the existing macro.");
            Assert(!File.Exists(file + ".tmp"), "A failed save leaked its temporary file.");
        }
        finally
        {
            if (File.Exists(file)) File.SetAttributes(file, FileAttributes.Normal);
            if (Directory.Exists(directory)) Directory.Delete(directory, true);
        }
    }

    private static object New(string name, params object?[] args) => Activator.CreateInstance(
        App.GetType("KofgeClicker." + name, true)!, Members, null, args, null)!;
    private static object Get(object owner, string name) => owner.GetType().GetProperty(name, Members)!.GetValue(owner)!;
    private static void Set(object owner, string name, object value) => owner.GetType().GetProperty(name, Members)!.SetValue(owner, value);
    private static object? Call(object owner, string name, params object?[] args) => owner.GetType().GetMethod(name, Members)!.Invoke(owner, args);
    private static void Assert(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }
}
