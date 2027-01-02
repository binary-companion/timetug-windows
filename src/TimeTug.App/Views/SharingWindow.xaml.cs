using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using TimeTug.App.Controls;
using TimeTug.App.Theming;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Telemetry;
using Windows.Graphics;

namespace TimeTug.App.Views;

/// <summary>Asks someone who already uses TimeTug, once, whether it may share. Closing the window means no; quitting leaves the question for the next launch.</summary>
public sealed partial class SharingWindow : Window
{
    private const int WidthInDips = 520;
    private const int HeightInDips = 480;
    private readonly SharingQuestion _question;

    public SharingWindow(SharingQuestion question, ILocalizer text, ThemeService? theme = null)
    {
        ArgumentNullException.ThrowIfNull(question);
        ArgumentNullException.ThrowIfNull(text);
        _question = question;
        InitializeComponent();
        Title = "TimeTug";
        QuestionBox.Attach(question, text);
        ContinueButton.Content = text.GetString("Telemetry_Continue");
        AutomationProperties.SetName(ContinueButton, text.GetString("Telemetry_Continue"));
        var attachment = theme?.Attach(this, Root);
        Closed += (_, _) => attachment?.Dispose();
        // Raised only when the person closes the window, not when the app does.
        AppWindow.Closing += (_, _) => question.Decline();
        Root.Loaded += OnLoaded;
    }

    internal SharingQuestionView View => QuestionBox;

    private void OnContinue(object sender, RoutedEventArgs e)
    {
        _question.Confirm();
        Close();
    }

    private void OnLoaded(object sender, RoutedEventArgs e)
    {
        var scale = Root.XamlRoot.RasterizationScale;
        var work = DisplayArea.GetFromWindowId(AppWindow.Id, DisplayAreaFallback.Nearest).WorkArea;
        var size = new SizeInt32(Math.Min((int)(WidthInDips * scale), work.Width), Math.Min((int)(HeightInDips * scale), work.Height));
        AppWindow.Resize(size);
        AppWindow.Move(new PointInt32(work.X + ((work.Width - size.Width) / 2), work.Y + ((work.Height - size.Height) / 2)));
        QuestionBox.FocusFirst();
    }
}
