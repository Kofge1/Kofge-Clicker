using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using KofgeClicker;

internal static class RepeatPauseChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.NonPublic | BindingFlags.Public;
    private static readonly Assembly App = typeof(MainForm).Assembly;

    internal static void InputAndPrecision()
    {
        var culture = CultureInfo.CurrentCulture;
        try
        {
            foreach (var language in new[] { "en-US", "ru-RU" })
            {
                CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language);
                using var editor = new PillValueEditor();
                foreach (var sample in new[]
                {
                    (Text: "1.5", Seconds: true, Expected: 1500),
                    (Text: language == "ru-RU" ? "1,234" : "1.234", Seconds: true, Expected: 1234),
                    (Text: "0.0005", Seconds: true, Expected: 1),
                    (Text: "1500", Seconds: false, Expected: 1500),
                    (Text: "1800", Seconds: true, Expected: 1_800_000),
                    (Text: "86400", Seconds: true, Expected: 86_400_000),
                    (Text: "86400000", Seconds: false, Expected: 86_400_000),
                    (Text: "86401", Seconds: true, Expected: 86_400_000),
                    (Text: "2147483647", Seconds: false, Expected: 86_400_000),
                    (Text: "-1", Seconds: true, Expected: 0),
                    (Text: "abc", Seconds: true, Expected: 1500),
                    (Text: "", Seconds: true, Expected: 1500),
                    (Text: "9999999999999999999999999999999999", Seconds: true, Expected: 1500)
                })
                {
                    editor.Text = sample.Text;
                    Assert((int)Static("MainForm", "ParseMacroRepeatDelay", editor, 1500, sample.Seconds)! == sample.Expected,
                        "Repeat pause conversion failed for " + sample.Text + " in " + language);
                }
                foreach (var milliseconds in new[] { 0, 1, 999, 1000, 1501, 600_001, 86_399_999, 86_400_000 })
                {
                    editor.Text = (string)Static("MainForm", "FormatMacroRepeatDelay", milliseconds, true)!;
                    Assert((int)Static("MainForm", "ParseMacroRepeatDelay", editor, 0, true)! == milliseconds,
                        "Formatting seconds lost millisecond precision.");
                }
            }
        }
        finally { CultureInfo.CurrentCulture = culture; }
    }

    internal static void UnitsAndPersistence()
    {
        foreach (var language in new[] { "ru", "en" })
        {
            using var f = new Fixture(language);
            var before = File.ReadAllBytes(f.MacroPath);
            Assert(f.Unit.SelectedIndex == 1, "A stored pause >=1000 ms did not choose seconds.");
            for (var index = 0; index < 10; index++) { f.Unit.SelectedIndex = 0; f.Unit.SelectedIndex = 1; }
            Assert(f.DelayMilliseconds == 1500 && File.ReadAllBytes(f.MacroPath).SequenceEqual(before),
                "Switching units changed or rewrote the macro.");
            Call(f.Delay, "BeginEdit");
            var input = (TextBox)Field(f.Delay, "_editor");
            input.Text = language == "ru" ? "2,345" : "2.345";
            f.Unit.SelectedIndex = 0;
            Assert(input.Text == "2345" && f.DelayMilliseconds == 1500,
                "Unit conversion lost pending input or prematurely modified the macro.");
            Call(f.Main, "CommitMacroPlaybackOptions");
            Assert(f.DelayMilliseconds == 2345 && f.Unit.SelectedIndex == 0, "Pending pause was not saved in the selected unit.");
            Call(f.Delay, "CancelEdit");

            f.Unit.SelectedIndex = 1;
            f.Delay.Text = "1800";
            Call(f.Main, "CommitMacroPlaybackOptions");
            Assert(f.DelayMilliseconds == 1_800_000, "A pause longer than ten minutes was truncated.");
            var json = File.ReadAllText(f.MacroPath);
            Assert(json.Contains("\"RepeatDelayMilliseconds\": 1800000") && !json.Contains("RepeatDelaySeconds"),
                "The existing macro field/format was replaced.");
            f.Reopen();
            Assert(f.DelayMilliseconds == 1_800_000 && f.Unit.SelectedIndex == 1 && f.Delay.Text == "1800",
                "Restart did not preserve the long pause or its converted display.");
            var list = (IList)Field(f.Main, "_macros");
            var other = list.Cast<object>().Single(m => (string)Get(m, "Id") != f.MacroId);
            Call(f.Main, "RefreshMacroList", Get(other, "Id"));
            Assert(f.Unit.SelectedIndex == 0 && f.Delay.Text == "250", "Changing macros reused the previous macro's units/value.");
            Call(f.Main, "RefreshMacroList", f.MacroId);
            f.Unit.SelectedIndex = 0;
            Call(f.Main, "CommitMacroPlaybackOptions");
            Assert(f.DelayMilliseconds == 1_800_000 && f.Delay.Text == "1800000",
                "Viewing a long pause in milliseconds shortened it.");
            f.Unit.SelectedIndex = 1;
            Assert(f.Delay.Text == "1800", "Long-pause round-trip conversion changed the duration.");
        }
    }

    internal static void LayoutAndBusyState()
    {
        foreach (var language in new[] { "ru", "en" })
        {
            using var f = new Fixture(language);
            Assert(f.Unit.Items.SequenceEqual(language == "ru" ? new[] { "мс", "сек" } : new[] { "ms", "s" }),
                "Repeat pause units are not localized.");
            Assert(f.Delay.Parent == f.Unit.Parent && f.Delay.Right < f.Unit.Left &&
                f.Unit.Parent!.ClientRectangle.Contains(f.Unit.Bounds), "Repeat pause controls overlap or exceed the panel.");
            foreach (Control sibling in f.Unit.Parent!.Controls)
                if (sibling != f.Unit && sibling.Visible)
                    Assert(!sibling.Bounds.IntersectsWith(f.Unit.Bounds), "Unit dropdown overlaps " + sibling.GetType().Name);
            var output = Environment.GetEnvironmentVariable("KOFGE_REPEAT_PAUSE_SCREENSHOTS");
            if (!string.IsNullOrEmpty(output))
            {
                Directory.CreateDirectory(output);
                using var bitmap = new Bitmap(f.Main.ClientSize.Width, f.Main.ClientSize.Height);
                f.Main.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                var style = (bool)Type("PixelUiPreview").GetProperty("Enabled", Members)!.GetValue(null)! ? "pixel" : "classic";
                bitmap.Save(Path.Combine(output, $"repeat-pause-{style}-{language}.png"));
            }
            FieldInfo saving = typeof(MainForm).GetField("_macroSaveInProgress", Members)!;
            saving.SetValue(f.Main, true);
            Call(f.Main, "RefreshMacroControls");
            Assert(!f.Delay.Enabled && !f.Unit.Enabled, "Units remain interactive while a macro is being saved.");
            f.Unit.SelectedIndex = 0;
            Assert(f.Unit.SelectedIndex == 1 && f.DelayMilliseconds == 1500, "A busy unit change modified playback options.");
            saving.SetValue(f.Main, false);
            Call(f.Main, "RefreshMacroControls");
            Assert(f.Delay.Enabled && f.Unit.Enabled, "Units did not re-enable after saving.");
            ((IList)Field(f.Main, "_macros")).Clear();
            Call(f.Main, "RefreshMacroList", new object?[] { null });
            Assert(!f.Unit.Enabled, "Units are active with no selected macro.");
        }
    }

    internal static void PlaybackAndCancellation()
    {
        var macro = New("MacroDefinition");
        Set(macro, "RepeatCount", 2);
        Set(macro, "RepeatDelayMilliseconds", 150);
        using var player = (IDisposable)New("MacroPlayer");
        var watch = Stopwatch.StartNew();
        var shortTask = (Task)Call(player, "PlayAsync", macro, IntPtr.Zero)!;
        Assert(shortTask.Wait(3000), "A short repeat pause did not complete.");
        Assert(Get(Get(shortTask, "Result"), "Status").ToString() == "Completed" && watch.ElapsedMilliseconds >= 125,
            "The repeat pause was skipped during playback.");
        Set(macro, "RepeatDelayMilliseconds", 86_400_000);
        var task = (Task)Call(player, "PlayAsync", macro, IntPtr.Zero)!;
        Thread.Sleep(50);
        Assert(!task.IsCompleted, "A long repeat pause was skipped.");
        watch.Restart();
        Call(player, "Stop");
        Assert(task.Wait(2000) && watch.ElapsedMilliseconds < 2000 &&
            Get(Get(task, "Result"), "Status").ToString() == "Cancelled", "Stop did not interrupt a long repeat pause.");
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly object _translations = Type("LocalizationService").GetField("_current", Members)!.GetValue(null)!;
        private readonly object _language = Type("LocalizationService").GetProperty("CurrentLanguageCode", Members)!.GetValue(null)!;
        private readonly object? _snapshot = Type("PixelUiPreview").GetProperty("SnapshotDataDirectory", Members)!.GetValue(null);
        private readonly string _directory = Path.Combine(Path.GetTempPath(), "Kofge-RepeatPause-" + Guid.NewGuid().ToString("N"));
        internal MainForm Main { get; private set; } = null!;
        internal string MacroId { get; }
        internal string MacroPath => Path.Combine(_directory, "Macros", MacroId + ".json");
        internal PillValueEditor Delay => (PillValueEditor)Field(Main, "_txtMacroRepeatDelay");
        internal PillDropdown Unit => (PillDropdown)Field(Main, "_cmbMacroRepeatDelayUnit");
        internal int DelayMilliseconds => (int)Get(Call(Main, "GetSelectedMacro")!, "RepeatDelayMilliseconds");
        internal Fixture(string language)
        {
            Type("PixelUiPreview").GetProperty("SnapshotDataDirectory", Members)!.SetValue(null, _directory);
            Directory.CreateDirectory(_directory);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language == "ru" ? "ru-RU" : "en-US");
            var ini = new IniFile(Path.Combine(_directory, "settings.ini"));
            ini.WriteString("Main", "Language", language);
            ini.WriteString("Main", "AutoEnabled", "0");
            ini.WriteString("App", "FirstRunTourCompleted", "1");
            ini.WriteString("App", "LastSeenWhatsNewVersion", "v1.1.4");
            var storage = New("MacroStorage", Path.Combine(_directory, "Macros"));
            var macro = New("MacroDefinition");
            Set(macro, "Name", "Repeat pause test");
            Set(macro, "RepeatDelayMilliseconds", 1500);
            MacroId = (string)Get(macro, "Id");
            Call(storage, "Save", macro);
            var other = New("MacroDefinition");
            Set(other, "Name", "Other macro");
            Set(other, "RepeatDelayMilliseconds", 250);
            Call(storage, "Save", other);
            Reopen();
        }
        internal void Reopen()
        {
            Main?.Dispose();
            Main = new MainForm { ShowInTaskbar = false, Opacity = 0 };
            ((AtomicPageHost)Field(Main, "_pageHost")).SelectedIndex = 2;
            Call(Main, "UpdateTabHeaderVisuals");
            Call(Main, "RefreshMacroList", MacroId);
            Main.Show();
            Application.DoEvents();
        }
        public void Dispose()
        {
            Main.Dispose();
            CultureInfo.CurrentCulture = _culture;
            Type("LocalizationService").GetField("_current", Members)!.SetValue(null, _translations);
            Type("LocalizationService").GetProperty("CurrentLanguageCode", Members)!.SetValue(null, _language);
            Type("PixelUiPreview").GetProperty("SnapshotDataDirectory", Members)!.SetValue(null, _snapshot);
            Directory.Delete(_directory, true);
        }
    }

    private static Type Type(string name) => App.GetType($"KofgeClicker.{name}", true)!;
    private static object New(string name, params object[] args) => Activator.CreateInstance(Type(name), Members, null, args, null)!;
    private static object Get(object target, string name) => target.GetType().GetProperty(name, Members)!.GetValue(target)!;
    private static object Field(object target, string name) => target.GetType().GetField(name, Members)!.GetValue(target)!;
    private static void Set(object target, string name, object value) => target.GetType().GetProperty(name, Members)!.SetValue(target, value);
    private static object? Call(object target, string name, params object?[] args) => target.GetType().GetMethod(name, Members)!.Invoke(target, args);
    private static object? Static(string type, string name, params object[] args) => Type(type).GetMethod(name, Members)!.Invoke(null, args);
    private static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
}
