using System.ComponentModel;
using Microsoft.UI;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using Microsoft.Windows.Storage.Pickers;
using TimeTug.App.Services;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Settings;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.App.Settings;

/// <summary>The Privacy pane: the two sharing switches, and the telemetry data on this PC (look at it, export it, delete it).</summary>
public sealed partial class PrivacyPage : UserControl
{
    private readonly TelemetryModel _model;
    private readonly ILocalizer _text;
    private readonly WindowId _window;
    private bool _syncing;
    private bool _asking;

    /// <param name="window">The window the save dialog opens over.</param>
    public PrivacyPage(TelemetryModel model, SettingsText text, ILocalizer localizer, WindowId window, string title)
    {
        _model = model;
        _text = localizer;
        _window = window;
        InitializeComponent();
        Heading.Text = title;
        SharingHeader.Text = localizer.GetString("Telemetry_SectionSharing");
        Introduction.Text = localizer.GetString("Telemetry_Introduction");
        Describe(SummariesCard, SummariesSwitch, text.ControlTitle(TelemetryModel.Ids.Summaries), localizer.GetString("Telemetry_SummariesDetail"));
        Describe(CrashReportsCard, CrashReportsSwitch, text.ControlTitle(TelemetryModel.Ids.CrashReports), localizer.GetString("Telemetry_CrashReportsDetail"));
        Promise.Text = localizer.GetString("Telemetry_Never") + " " + localizer.GetString("Telemetry_Retention");
        Label(PolicyLink, "Telemetry_PrivacyPolicy");
        DataHeader.Text = localizer.GetString("Telemetry_SectionOnDevice");
        OnDevice.Text = localizer.GetString("Telemetry_OnDevice");
        Label(PreviewButton, "Telemetry_ShowPreview");
        Label(ExportButton, "Telemetry_Export");
        Label(DeleteButton, "Telemetry_Delete");
        SettingsHighlight.SetId(SummariesHost, TelemetryModel.Ids.Summaries);
        SettingsHighlight.SetId(CrashReportsHost, TelemetryModel.Ids.CrashReports);
        SettingsHighlight.SetId(DataHost, TelemetryModel.Ids.Data);

        // Listen only while the page is on screen: the model lives longer than the window.
        Loaded += (_, _) =>
        {
            model.PropertyChanged += OnModelChanged;
            Sync();
        };
        Unloaded += (_, _) => model.PropertyChanged -= OnModelChanged;
        Sync();
    }

    /// <summary>The switches (for the self-test).</summary>
    internal ToggleSwitch Summaries => SummariesSwitch;

    internal ToggleSwitch CrashReports => CrashReportsSwitch;

    private static void Describe(CommunityToolkit.WinUI.Controls.SettingsCard card, ToggleSwitch control, string title, string detail)
    {
        card.Header = title;
        card.Description = detail;
        AutomationProperties.SetName(card, title);
        AutomationProperties.SetName(control, title);
    }

    private void Label(ContentControl control, string key)
    {
        control.Content = _text.GetString(key);
        AutomationProperties.SetName(control, _text.GetString(key));
    }

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => Sync();

    private void Sync()
    {
        _syncing = true;
        try
        {
            SummariesSwitch.IsOn = _model.SharesSummaries;
            CrashReportsSwitch.IsOn = _model.SharesCrashReports;
            Message.Text = _model.Message ?? string.Empty;
        }
        finally
        {
            _syncing = false;
        }
    }

    private void OnSummariesToggled(object sender, RoutedEventArgs e)
    {
        if (!_syncing)
        {
            _model.SharesSummaries = SummariesSwitch.IsOn;
        }
    }

    private void OnCrashReportsToggled(object sender, RoutedEventArgs e)
    {
        if (!_syncing)
        {
            _model.SharesCrashReports = CrashReportsSwitch.IsOn;
        }
    }

    private async void OnPreview(object sender, RoutedEventArgs e) => await AskAsync(async () =>
    {
        var content = new ScrollViewer
        {
            MaxHeight = 420,
            Content = new TextBlock { Text = await _model.PreviewTextAsync(), FontFamily = new FontFamily("Consolas"), IsTextSelectionEnabled = true, TextWrapping = TextWrapping.Wrap },
        };
        await ShowAsync(new ContentDialog
        {
            Title = _text.GetString("Telemetry_PreviewTitle"),
            Content = content,
            CloseButtonText = _text.GetString("Telemetry_Close"),
            DefaultButton = ContentDialogButton.Close,
        });
    });

    private async void OnExport(object sender, RoutedEventArgs e) => await AskAsync(async () =>
    {
        var picker = new FileSavePicker(_window) { SuggestedFileName = _text.GetString("Telemetry_ExportFileName"), DefaultFileExtension = ".json" };
        picker.FileTypeChoices.Add(_text.GetString("Telemetry_ExportFileType"), [".json"]);
        if (await picker.PickSaveFileAsync() is { } file)
        {
            await _model.ExportAsync(file.Path);
        }
    });

    private async void OnDelete(object sender, RoutedEventArgs e) => await AskAsync(async () =>
    {
        var answer = await ShowAsync(new ContentDialog
        {
            Title = _text.GetString("Telemetry_DeleteQuestion"),
            Content = _text.GetString("Telemetry_DeleteDetail"),
            PrimaryButtonText = _text.GetString("Telemetry_DeleteConfirm"),
            CloseButtonText = _text.GetString("Telemetry_Cancel"),
            DefaultButton = ContentDialogButton.Close,
        });
        if (answer == ContentDialogResult.Primary)
        {
            await _model.DeleteAllAsync();
        }
    });

    private async Task<ContentDialogResult> ShowAsync(ContentDialog dialog)
    {
        dialog.XamlRoot = XamlRoot;
        Theming.ThemeService.Match(dialog, XamlRoot);
        return await dialog.ShowAsync();
    }

    /// <summary>One dialog at a time: a second one in the same window would throw.</summary>
    private async Task AskAsync(Func<Task> work)
    {
        if (_asking)
        {
            return;
        }

        _asking = true;
        try
        {
            await UiHandler.RunAsync(work);
        }
        finally
        {
            _asking = false;
        }
    }
}
