namespace KofgeClicker;

public sealed partial class MainForm
{
    private void QueueWhatsNewDialog()
    {
        if (_whatsNewDialogHandled
            || _whatsNewDialogQueued
            || !_startupCompleted
            || IsDisposed
            || !Visible
            || WindowState == FormWindowState.Minimized)
        {
            return;
        }

        _whatsNewDialogQueued = true;
        BeginInvoke(new Action(ShowWhatsNewDialogIfNeeded));
    }

    private void ShowWhatsNewDialogIfNeeded()
    {
        _whatsNewDialogQueued = false;
        if (_whatsNewDialogHandled
            || IsDisposed
            || !Visible
            || WindowState == FormWindowState.Minimized)
        {
            return;
        }

        const string settingKey = "LastSeenWhatsNewVersion";
        var lastSeenVersion = _ini.ReadString("App", settingKey, string.Empty);
        if (UpdateChecker.VersionsEqual(lastSeenVersion, AppVersion.Display)
            || UpdateChecker.IsNewerVersion(lastSeenVersion, AppVersion.Display))
        {
            _whatsNewDialogHandled = true;
            QueueReviewPromptIfEligible();
            return;
        }

        _whatsNewDialogHandled = true;

        using var dialog = new WhatsNewDialog(AppVersion.Display, GetWhatsNewItems());
        dialog.ShowDialog(this);
        _ini.UpdateSections(
        [
            ("App", new List<KeyValuePair<string, string>> { new(settingKey, AppVersion.Display) })
        ], flushToDisk: false);
        Activate();
    }

    private static WhatsNewItem[] GetWhatsNewItems() =>
    [
        new(L("WhatsNew.JournalPauseUnitsTitle"), L("WhatsNew.JournalPauseUnitsText")),
        new(L("WhatsNew.JournalPauseConversionTitle"), L("WhatsNew.JournalPauseConversionText")),
        new(L("WhatsNew.JournalPauseCompatibilityTitle"), L("WhatsNew.JournalPauseCompatibilityText"))
    ];
}
