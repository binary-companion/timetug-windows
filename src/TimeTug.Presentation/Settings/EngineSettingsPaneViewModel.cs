using CommunityToolkit.Mvvm.ComponentModel;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Engine;

namespace TimeTug.Presentation.Settings;

/// <summary>
/// The shared plumbing of the engine-settings panes (Tug Rules, Calendars, AI): the engine state subscription, the rejected-patch message,
/// the disposed guard and UI-thread dispatch. Each pane keeps its own settings values, revert logic and public API.
/// </summary>
public abstract class EngineSettingsPaneViewModel : ObservableObject, IDisposable
{
    private readonly IUiDispatcher _ui;
    private readonly ILocalizer _text;
    private IDisposable? _subscription;
    private bool _disposed;

    protected EngineSettingsPaneViewModel(ISettingsClient settings, IUiDispatcher ui, ILocalizer text)
    {
        ArgumentNullException.ThrowIfNull(settings);
        ArgumentNullException.ThrowIfNull(ui);
        ArgumentNullException.ThrowIfNull(text);
        SettingsClient = settings;
        _ui = ui;
        _text = text;
    }

    /// <summary>Why the last change was not saved, or null.</summary>
    public string? Message
    {
        get;
        protected set
        {
            if (SetProperty(ref field, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => Message is not null;

    protected ISettingsClient SettingsClient { get; }

    /// <summary>The words shown when the engine refuses a change or does not answer.</summary>
    protected string ChangeNotSaved => _text.GetString("Settings_ChangeNotSaved");

    protected void Listen(IEngineClient engine)
    {
        ArgumentNullException.ThrowIfNull(engine);
        _subscription = engine.State.Subscribe(new ActionObserver<AppState>(state => OnUi(() => Apply(state))));
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _subscription?.Dispose();
        GC.SuppressFinalize(this);
    }

    protected abstract void Apply(AppState state);

    /// <summary>Runs an action on the UI thread unless the pane was disposed.</summary>
    protected void OnUi(Action action) => _ui.RunOnUi(() =>
    {
        if (!_disposed)
        {
            action();
        }
    });
}
