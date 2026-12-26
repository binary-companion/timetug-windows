using System.ComponentModel;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Microsoft.UI.Xaml.Media;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Settings;
using Windows.System;
using Windows.UI;

namespace TimeTug.App.Settings;

/// <summary>
/// The AI pane: whether a model judges duplicates, which external service it is (consent, key, model, connection test) and forgetting what
/// was learned. It shows the view model's values and passes the person's changes to it. A typed key leaves the box as soon as it is saved.
/// </summary>
public sealed partial class AiPage : UserControl
{
    private readonly AiViewModel _model;
    private readonly ILocalizer _text;
    private int _shownChoice = -1;
    private bool _syncing;
    private bool _asking;

    public AiPage(AiViewModel model, SettingsText text, ILocalizer localizer, string title)
    {
        _model = model;
        _text = localizer;
        InitializeComponent();
        Heading.Text = title;
        Intro.Text = model.IntroText;

        var duplicates = text.ControlTitle(AiViewModel.Ids.Inference);
        var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
        header.Children.Add(new TextBlock { Text = model.DuplicatesTitle, VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap });
        var badge = new Border
        {
            CornerRadius = new CornerRadius(10),
            Padding = new Thickness(8, 1, 8, 2),
            Background = new SolidColorBrush(Color.FromArgb(0x26, 0xFF, 0x9E, 0x1A)),
            VerticalAlignment = VerticalAlignment.Center,
            Child = new TextBlock { Text = model.BetaText, FontSize = 12, FontWeight = Microsoft.UI.Text.FontWeights.SemiBold },
        };
        AutomationProperties.SetName(badge, model.BetaAutomationName);
        header.Children.Add(badge);
        DuplicatesCard.Header = header;
        DuplicatesCard.Description = duplicates;
        AutomationProperties.SetName(DuplicatesCard, duplicates);
        AutomationProperties.SetName(DuplicatesSwitch, duplicates);
        SettingsHighlight.SetId(DuplicatesHost, AiViewModel.Ids.Inference);

        ChoiceCard.Header = model.UseTitle;
        AutomationProperties.SetName(ChoiceBox, model.UseTitle);
        ChoiceBox.ItemsSource = model.ChoiceNames;
        KeyCard.Header = model.KeyTitle;
        AutomationProperties.SetName(KeyBox, model.KeyTitle);
        SaveKeyButton.Content = model.SaveKeyText;
        AutomationProperties.SetName(SaveKeyButton, model.SaveKeyText);
        RemoveKeyButton.Content = model.RemoveKeyText;
        AutomationProperties.SetName(RemoveKeyButton, model.RemoveKeyText);
        ModelCard.Header = model.ModelTitle;
        AutomationProperties.SetName(ModelBox, model.ModelTitle);
        TestButton.Content = model.TestText;
        AutomationProperties.SetName(TestButton, model.TestText);
        AutomationProperties.SetName(TestRing, model.TestText);
        ForgetButton.Content = model.ForgetText;
        AutomationProperties.SetName(ForgetButton, model.ForgetText);

        Loaded += (_, _) =>
        {
            model.PropertyChanged += OnModelChanged;
            Sync();
        };
        Unloaded += (_, _) => model.PropertyChanged -= OnModelChanged;
        Sync();
    }

    /// <summary>The controls (for the self-test).</summary>
    internal ToggleSwitch DuplicatesToggle => DuplicatesSwitch;

    internal ComboBox Choices => ChoiceBox;

    internal CheckBox Consent => ConsentBox;

    internal PasswordBox Key => KeyBox;

    internal TextBox ModelName => ModelBox;

    internal Button SaveKey => SaveKeyButton;

    internal Button RemoveKey => RemoveKeyButton;

    internal Button Test => TestButton;

    internal HyperlinkButton Forget => ForgetButton;

    internal TextBlock Hint => HintText;

    internal StackPanel Service => ServicePanel;

    internal StackPanel Provider => ProviderPanel;

    private void OnModelChanged(object? sender, PropertyChangedEventArgs e) => Sync();

    private void Sync()
    {
        _syncing = true;
        try
        {
            DuplicatesSwitch.IsOn = _model.IsOn;
            ServicePanel.Visibility = _model.IsOn ? Visibility.Visible : Visibility.Collapsed;
            var choiceChanged = _shownChoice != _model.ChoiceIndex;
            _shownChoice = _model.ChoiceIndex;
            ChoiceBox.SelectedIndex = _model.ChoiceIndex;
            ProviderPanel.Visibility = _model.HasProvider ? Visibility.Visible : Visibility.Collapsed;
            Explanation.Text = _model.Explanation;
            ConsentBox.Content = _model.ConsentLabel;
            ConsentBox.IsChecked = _model.Consented;
            AutomationProperties.SetName(ConsentBox, _model.ConsentLabel);
            if (choiceChanged)
            {
                KeyBox.Password = string.Empty;   // what was typed for one service is not offered to another
            }

            KeyBox.PlaceholderText = _model.KeyPlaceholder;
            SaveKeyButton.IsEnabled = KeyBox.Password.Length > 0;
            RemoveKeyButton.IsEnabled = _model.HasKey;
            ModelBox.PlaceholderText = _model.DefaultModelName;
            if (choiceChanged || ModelBox.FocusState == FocusState.Unfocused)
            {
                ModelBox.Text = _model.ModelName;
            }

            TestButton.IsEnabled = _model.CanTest;
            TestRing.IsActive = _model.IsTesting;
            HintText.Text = _model.Hint ?? string.Empty;
            HintText.Visibility = _model.Hint is null ? Visibility.Collapsed : Visibility.Visible;
            MessageBar.Title = _model.Message ?? string.Empty;
            MessageBar.IsOpen = _model.HasMessage;
        }
        finally
        {
            _syncing = false;
        }

        if (_model.ConfirmForget && !_asking)
        {
            _ = AskToForgetAsync();
        }
    }

    // ---- the person's changes --------------------------------------------------------------------------------------------------------

    private async void OnDuplicatesToggled(object sender, RoutedEventArgs e)
    {
        if (!_syncing)
        {
            await ChangeAsync(() => _model.SetOnAsync(DuplicatesSwitch.IsOn));
        }
    }

    private async void OnChoiceChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_syncing && ChoiceBox.SelectedIndex >= 0)
        {
            await ChangeAsync(() => _model.ChooseAsync(ChoiceBox.SelectedIndex));
        }
    }

    private async void OnConsentClicked(object sender, RoutedEventArgs e)
    {
        if (!_syncing)
        {
            await ChangeAsync(() => _model.SetConsentAsync(ConsentBox.IsChecked == true));
        }
    }

    private void OnKeyChanged(object sender, RoutedEventArgs e) => SaveKeyButton.IsEnabled = KeyBox.Password.Length > 0;

    private void OnKeyKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            OnSaveKey(sender, e);
        }
    }

    private async void OnSaveKey(object sender, RoutedEventArgs e)
    {
        var key = KeyBox.Password;
        await ChangeAsync(async () =>
        {
            // The box is emptied only once the key is stored, so a failure does not lose what was typed.
            if (await _model.SaveKeyAsync(key) && KeyBox.Password == key)
            {
                KeyBox.Password = string.Empty;
            }
        });
    }

    private async void OnRemoveKey(object sender, RoutedEventArgs e) => await ChangeAsync(_model.RemoveKeyAsync);

    private async void OnModelLostFocus(object sender, RoutedEventArgs e) => await CommitModelAsync();

    private async void OnModelKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            await CommitModelAsync();
        }
    }

    private Task CommitModelAsync() => _syncing || !_model.HasProvider ? Task.CompletedTask : ChangeAsync(() => _model.SetModelAsync(ModelBox.Text));

    private async void OnTest(object sender, RoutedEventArgs e) => await ChangeAsync(() => _model.TestAsync(ModelBox.Text));

    private void OnForget(object sender, RoutedEventArgs e) => _model.BeginForget();

    private async Task AskToForgetAsync()
    {
        _asking = true;
        try
        {
            var dialog = new ContentDialog
            {
                Title = _text.GetString("Ai_ForgetTitle"),
                Content = _text.GetString("Ai_ForgetBody"),
                PrimaryButtonText = _text.GetString("Ai_ForgetConfirm"),
                CloseButtonText = _text.GetString("Ai_ForgetCancel"),
                DefaultButton = ContentDialogButton.Close,
                XamlRoot = XamlRoot,
            };
            Theming.ThemeService.Match(dialog, XamlRoot);
            var result = await dialog.ShowAsync();
            if (result == ContentDialogResult.Primary)
            {
                await ChangeAsync(_model.ForgetLearnedCorrectionsAsync);
            }
            else
            {
                _model.CancelForget();
            }
        }
        finally
        {
            _asking = false;
        }
    }

    private static async Task ChangeAsync(Func<Task> change)
    {
        try
        {
            await change();
        }
        catch (Exception ex) when (ex is ObjectDisposedException or InvalidOperationException)
        {
            // The window is closing; there is nobody left to tell.
        }
    }
}
