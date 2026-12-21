using System.Collections;
using System.Diagnostics;
using System.Globalization;
using System.Linq.Expressions;
using System.Reflection;
using System.Text.Json;
using KofgeClicker;

internal static class JournalPauseChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Static |
        BindingFlags.Public | BindingFlags.NonPublic;
    private static readonly Assembly App = typeof(HotkeyHelper).Assembly;

    internal static void UnitsAndPrecision()
    {
        foreach (var language in new[] { "en", "ru" })
        {
            using var f = new Fixture(language, [999_999, 1_999_999, 3_500_000]);
            var decimalSeparator = CultureInfo.CurrentCulture.NumberFormat.NumberDecimalSeparator;
            Assert((string)Static("MacroJournalDialog", "FormatSleepForList", 999_999L)! ==
                $"999{decimalSeparator}999 {(language == "ru" ? "мс" : "ms")}", "Sub-second pause changed units or lost precision.");
            Assert((string)Static("MacroJournalDialog", "FormatSleepForList", 1_000_000L)! ==
                $"1 {(language == "ru" ? "сек" : "s")}", "One second was not automatically converted.");
            Assert((string)Static("MacroJournalDialog", "FormatSleepForList", 1_500_001L)! ==
                $"1{decimalSeparator}500001 {(language == "ru" ? "сек" : "s")}", "Automatic conversion rounded the delay.");

            f.Select(2);
            Assert(f.Unit.SelectedIndex == 1, "A long selected pause did not choose seconds.");
            var before = f.Offsets.ToArray();
            for (var i = 0; i < 10; i++) { f.Unit.SelectedIndex = 0; f.Unit.SelectedIndex = 1; }
            Assert(f.Offsets.SequenceEqual(before) && !(bool)Call(f.Dialog, "HasUnsavedChanges")!,
                "Switching display units modified the macro or created unsaved edits.");
            f.Input.Text = language == "ru" ? "1,234567" : "1.234567";
            f.Unit.SelectedIndex = 0;
            Assert(f.Input.Text == $"1234{decimalSeparator}567", "Pending input did not convert to milliseconds.");
            f.Unit.SelectedIndex = 1;
            Assert((bool)Field(f.Dialog, "_sleepEdited"), "Unit conversion discarded a pending edit.");
            Assert((bool)Call(f.Dialog, "ApplyCurrentSleep")!, "Fractional seconds could not be applied.");
            Assert(f.Offsets[2] - f.Offsets[1] == 1_234_567, "Fractional seconds lost microsecond precision.");
            f.Select(0);
            Assert(f.Unit.SelectedIndex == 0, "A sub-second selected pause did not choose milliseconds.");
            f.Input.Text = "1.5";
            Assert((bool)Call(f.Dialog, "ApplyCurrentSleep")! && f.Offsets[0] == 1_500,
                "Invariant decimal input failed in the selected culture.");
            Call(f.Dialog, "SelectAllVisibleEvents");
            Assert(f.Input.Text.Length == 0, "Mixed pauses did not clear the input.");
            f.Unit.SelectedIndex = 1;
            Assert(f.Input.Text.Length == 0 && !(bool)Field(f.Dialog, "_sleepEdited"),
                "Switching units applied a pause to a mixed selection.");
        }
    }

    internal static void LongPauseHistoryAndStorage()
    {
        using var f = new Fixture("ru", [0, 1_000, 2_000]);
        Call(f.Dialog, "SelectAllVisibleEvents");
        f.Unit.SelectedIndex = 1;
        f.Input.Text = "601.000001";
        Assert((bool)Call(f.Dialog, "ApplyCurrentSleep")!, "Pauses beyond ten minutes are still rejected.");
        var after = new long[] { 601_000_001, 1_202_000_002, 1_803_000_003 };
        Assert(f.Offsets.SequenceEqual(after), "Long batch pause did not apply to each action.");
        Call(f.Dialog, "UndoJournalChange");
        Assert(f.Offsets.SequenceEqual(new long[] { 0, 1_000, 2_000 }), "Undo lost original timing.");
        Call(f.Dialog, "RedoJournalChange");
        Assert(f.Offsets.SequenceEqual(after), "Redo lost the long pauses.");
        var edited = Static("MacroJournalEditor", "CreateEditedCopy", f.Source,
            Field(f.Dialog, "_events"), f.Offsets)!;
        Call(f.Storage, "Save", edited);
        var loaded = ((IEnumerable)Call(f.Storage, "LoadAll")!).Cast<object>().Single();
        var loadedOffsets = ((IList)Get(loaded, "Events")).Cast<object>()
            .Select(item => (long)Get(item, "OffsetMicroseconds"));
        Assert(loadedOffsets.SequenceEqual(after), "Long pauses did not survive saving and loading.");
        Assert(((IList)Get(f.Source, "Events")).Cast<object>()
            .Select(item => (long)Get(item, "OffsetMicroseconds")).SequenceEqual(new long[] { 0, 1_000, 2_000 }),
            "Editing mutated the source macro before Save.");
        Call(f.Dialog, "ResetChanges");
        Assert(f.Offsets.SequenceEqual(new long[] { 0, 1_000, 2_000 }), "Reset did not restore the original delays.");
    }

    internal static void LimitsAndCancellation()
    {
        var offsets = new long[] { 0, 1_000 };
        var original = offsets.ToArray();
        Expect<InvalidDataException>(() => Static("MacroJournalEditor", "SetSleepBeforeMany",
            offsets, new[] { 0, 1 }, 50_000_000_000L));
        Assert(offsets.SequenceEqual(original), "An over-limit batch edit partially modified the timeline.");
        Expect<ArgumentOutOfRangeException>(() => Static("MacroJournalEditor", "SetSleepBeforeMany",
            offsets, new[] { 0 }, 86_400_000_001L));
        Expect<ArgumentOutOfRangeException>(() => Static("MacroJournalEditor", "SetSleepBeforeMany",
            offsets, new[] { 0 }, -1L));
        var boundary = new long[] { 0 };
        Static("MacroJournalEditor", "SetSleepBeforeMany", boundary, new[] { 0 }, 86_400_000_000L);
        Assert(boundary[0] == 86_400_000_000L, "The valid 24-hour boundary was rejected.");

        using var f = new Fixture("en", [3_600_000_000]);
        f.Unit.SelectedIndex = 0;
        f.Input.Text = "600000";
        var parsed = new object[] { 0L };
        Assert((bool)Call(f.Dialog, "TryGetSleepInput", parsed)! && (long)parsed[0] == 600_000_000,
            "The existing millisecond maximum changed.");
        f.Input.Text = "600001";
        Assert(!(bool)Call(f.Dialog, "TryGetSleepInput", parsed)!, "Millisecond input bypassed its existing limit.");
        f.Unit.SelectedIndex = 1;
        f.Input.Text = "86400";
        Assert((bool)Call(f.Dialog, "TryGetSleepInput", parsed)! && (long)parsed[0] == 86_400_000_000,
            "The seconds maximum was not converted safely.");
        foreach (var invalid in new[] { "86400.000001", "600000", "-1", "garbage", "1e9", "1,000", "99999999999999999999999999999999999" })
        {
            f.Input.Text = invalid;
            Assert(!(bool)Call(f.Dialog, "TryGetSleepInput", parsed)!, "Invalid seconds input was accepted: " + invalid);
        }
        using var player = (IDisposable)New("MacroPlayer");
        var task = (Task)Call(player, "PlayAsync", f.Source, IntPtr.Zero)!;
        Thread.Sleep(40);
        Assert(!task.IsCompleted, "A long pause was skipped during playback.");
        var watch = Stopwatch.StartNew();
        Call(player, "Stop");
        Assert(task.Wait(2000), "Stop could not interrupt a long pause.");
        Assert(watch.ElapsedMilliseconds < 2000, "Cancelling a long pause blocked the UI.");
        var result = Get(task, "Result");
        Assert(Get(result, "Status").ToString() == "Cancelled" &&
            (int)Get(Call(player, "GetSnapshot")!, "CompletedEventCount") == 0,
            "Input was emitted before the long pause expired.");
    }

    internal static void LocalizationAndLayout()
    {
        foreach (var language in new[] { "en", "ru" })
        {
            using var f = new Fixture(language, [0, 999_000, 1_999_000, 3_499_001, 604_499_001]);
            // Migrate old stock labels, but retain custom translations.
            var languages = Path.Combine(f.Directory, "Languages");
            var file = Path.Combine(languages, language + ".json");
            File.WriteAllText(file, JsonSerializer.Serialize(new Dictionary<string, string>
            {
                ["Macros.JournalSleepLabel"] = language == "ru" ? "Пауза, мс" : "Sleep, ms",
                ["Macros.SleepInvalid"] = language == "ru" ? "Введите значение от 0 до {0} мс." : "Enter a value from 0 to {0} ms.",
                ["Macros.JournalCoordinates"] = "Custom coordinates"
            }));
            Static("LocalizationService", "Initialize", language);
            Assert((string)Static("LocalizationService", "Get", "Macros.JournalSleepLabel", Array.Empty<object>())! ==
                (language == "ru" ? "Пауза" : "Sleep"), "An old language file retained a fixed-ms label.");
            Assert(((string)Static("LocalizationService", "Get", "Macros.SleepInvalid", new object[] { 86400, "s" })!).Contains("s"),
                "The error text did not migrate to the selected unit.");
            Assert((string)Static("LocalizationService", "Get", "Macros.JournalCoordinates", Array.Empty<object>())! ==
                "Custom coordinates", "A custom translation was overwritten.");
            f.Select(4);
            var controls = new Control[] { f.Input.Parent!, f.Unit, (Control)Field(f.Dialog, "_applyButton"),
                ((Control)Field(f.Dialog, "_xInput")).Parent!, ((Control)Field(f.Dialog, "_yInput")).Parent!,
                (Control)Field(f.Dialog, "_applyCoordinatesButton") };
            foreach (var control in controls)
            {
                Assert(control.Parent!.ClientRectangle.Contains(control.Bounds), "An editor control is outside its panel.");
                foreach (var other in controls.Where(other => other != control))
                    Assert(!control.Bounds.IntersectsWith(other.Bounds), "Pause units overlap another editor control.");
            }
            Assert(f.Unit.Items.SequenceEqual(language == "ru" ? new[] { "мс", "сек" } : new[] { "ms", "s" }),
                "Unit choices are not localized.");
            var output = Environment.GetEnvironmentVariable("KOFGE_JOURNAL_SCREENSHOTS");
            if (!string.IsNullOrEmpty(output))
            {
                System.IO.Directory.CreateDirectory(output);
                using var bitmap = new Bitmap(f.Dialog.Width, f.Dialog.Height);
                f.Dialog.DrawToBitmap(bitmap, new Rectangle(Point.Empty, bitmap.Size));
                var style = (bool)Type("PixelUiPreview").GetProperty("Enabled", Members)!.GetValue(null)! ? "pixel" : "classic";
                bitmap.Save(Path.Combine(output, $"journal-{style}-{language}.png"));
            }
        }
    }

    private sealed class Fixture : IDisposable
    {
        private readonly CultureInfo _culture = CultureInfo.CurrentCulture;
        private readonly object _translations = Type("LocalizationService").GetField("_current", Members)!.GetValue(null)!;
        private readonly object _language = Type("LocalizationService").GetProperty("CurrentLanguageCode", Members)!.GetValue(null)!;
        private readonly object? _snapshot = Type("PixelUiPreview").GetProperty("SnapshotDataDirectory", Members)!.GetValue(null);
        internal string Directory { get; } = Path.Combine(Path.GetTempPath(), "Kofge-JournalPause-" + Guid.NewGuid().ToString("N"));
        internal object Source { get; }
        internal object Storage { get; }
        internal Form Dialog { get; }
        internal PillDropdown Unit => (PillDropdown)Field(Dialog, "_sleepUnitDropdown");
        internal TextBox Input => (TextBox)Field(Dialog, "_sleepInput");
        internal long[] Offsets => (long[])Field(Dialog, "_offsets");
        internal Fixture(string language, long[] offsets)
        {
            Type("PixelUiPreview").GetProperty("SnapshotDataDirectory", Members)!.SetValue(null, Directory);
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo(language == "ru" ? "ru-RU" : "en-US");
            Static("LocalizationService", "Initialize", language);
            Source = New("MacroDefinition");
            Set(Source, "Name", "Pause units test");
            foreach (var offset in offsets)
            {
                var item = New("MacroEvent");
                Set(item, "Type", Enum.Parse(Type("MacroEventType"), "MouseMove"));
                Set(item, "OffsetMicroseconds", offset);
                ((IList)Get(Source, "Events")).Add(item);
            }
            Storage = New("MacroStorage", Path.Combine(Directory, "Macros"));
            var formatType = typeof(Func<,>).MakeGenericType(Type("MacroEvent"), typeof(string));
            var format = Expression.Lambda(formatType, Expression.Constant("Mouse move / Движение мыши"),
                Expression.Parameter(Type("MacroEvent"))).Compile();
            Dialog = (Form)New("MacroJournalDialog", Source, Storage, format);
            Dialog.Show();
            Application.DoEvents();
        }
        internal void Select(int index)
        {
            ((ListView)Field(Dialog, "_timeline")).SelectedIndices.Clear();
            Call(Dialog, "SelectTimelineIndex", index);
            Application.DoEvents();
        }
        public void Dispose()
        {
            Dialog.Dispose();
            CultureInfo.CurrentCulture = _culture;
            Type("LocalizationService").GetField("_current", Members)!.SetValue(null, _translations);
            Type("LocalizationService").GetProperty("CurrentLanguageCode", Members)!.SetValue(null, _language);
            Type("PixelUiPreview").GetProperty("SnapshotDataDirectory", Members)!.SetValue(null, _snapshot);
            System.IO.Directory.Delete(Directory, true);
        }
    }

    private static Type Type(string name) => App.GetType($"KofgeClicker.{name}", true)!;
    private static object New(string name, params object[] args) => Activator.CreateInstance(Type(name), Members, null, args, null)!;
    private static object Get(object target, string name) => target.GetType().GetProperty(name, Members)!.GetValue(target)!;
    private static object Field(object target, string name) => target.GetType().GetField(name, Members)!.GetValue(target)!;
    private static void Set(object target, string name, object value) => target.GetType().GetProperty(name, Members)!.SetValue(target, value);
    private static object? Call(object target, string name, params object[] args) => target.GetType().GetMethod(name, Members)!.Invoke(target, args);
    private static object? Static(string type, string name, params object[] args) => Type(type).GetMethod(name, Members)!.Invoke(null, args);
    private static void Assert(bool condition, string message) { if (!condition) throw new InvalidOperationException(message); }
    private static void Expect<T>(Action action) where T : Exception
    {
        try { action(); } catch (Exception ex) when (ex.GetBaseException() is T) { return; }
        throw new InvalidOperationException($"Expected {typeof(T).Name}.");
    }
}
