using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.App.Controls;

/// <summary>The question whether TimeTug may share, in the welcome window and in <see cref="Views.SharingWindow"/>. The window has the button.</summary>
public sealed partial class SharingQuestionView : UserControl
{
    private SharingQuestion? _question;

    public SharingQuestionView() => InitializeComponent();

    /// <summary>The switches (for the self-test).</summary>
    internal ToggleSwitch Summaries => SummariesSwitch;

    internal ToggleSwitch CrashReports => CrashReportsSwitch;

    public void Attach(SharingQuestion question, ILocalizer text)
    {
        ArgumentNullException.ThrowIfNull(text);
        _question = question;
        Question.Text = text.GetString("Telemetry_Question");
        Introduction.Text = text.GetString("Telemetry_Introduction");
        SummariesTitle.Text = text.GetString("SettingsText_" + TelemetryModel.Ids.Summaries);
        SummariesDetail.Text = text.GetString("Telemetry_SummariesDetail");
        CrashReportsTitle.Text = text.GetString("SettingsText_" + TelemetryModel.Ids.CrashReports);
        CrashReportsDetail.Text = text.GetString("Telemetry_CrashReportsDetail");
        Promise.Text = string.Join(' ', text.GetString("Telemetry_Never"), text.GetString("Telemetry_Retention"), text.GetString("Telemetry_ChangeLater"));
        PolicyLink.Content = text.GetString("Telemetry_PrivacyPolicy");
        AutomationProperties.SetName(PolicyLink, text.GetString("Telemetry_PrivacyPolicy"));
        Describe(SummariesSwitch, SummariesTitle, SummariesDetail);
        Describe(CrashReportsSwitch, CrashReportsTitle, CrashReportsDetail);
    }

    internal void FocusFirst() => SummariesSwitch.Focus(FocusState.Programmatic);

    private static void Describe(ToggleSwitch control, TextBlock title, TextBlock detail)
    {
        AutomationProperties.SetName(control, title.Text);
        AutomationProperties.SetHelpText(control, detail.Text);
    }

    private void OnToggled(object sender, RoutedEventArgs e)
    {
        if (_question is { } question)
        {
            question.Summaries = SummariesSwitch.IsOn;
            question.CrashReports = CrashReportsSwitch.IsOn;
        }
    }
}
