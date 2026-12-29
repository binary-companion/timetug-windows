using System.Xml.Linq;
using TimeTug.Presentation.Abstractions;

namespace TimeTug.Presentation.Tests.Welcome;

internal sealed class FakeSubject<T>(bool replay) : IObservable<T>
{
    private readonly List<IObserver<T>> _observers = [];
    private T? _latest;
    private bool _has;

    public IDisposable Subscribe(IObserver<T> observer)
    {
        _observers.Add(observer);
        if (replay && _has)
        {
            observer.OnNext(_latest!);
        }

        return new Unsubscribe(() => _observers.Remove(observer));
    }

    public void Emit(T value)
    {
        _latest = value;
        _has = true;
        foreach (var observer in _observers.ToArray())
        {
            observer.OnNext(value);
        }
    }

    private sealed class Unsubscribe(Action action) : IDisposable
    {
        public void Dispose() => action();
    }
}

internal sealed class ImmediateDispatcher : IUiDispatcher
{
    public bool HasThreadAccess => true;

    public void Post(Action action) => action();

    public Task InvokeAsync(Action action)
    {
        action();
        return Task.CompletedTask;
    }
}

/// <summary>Reads the real Strings/en-US/Resources.resw, so a test fails when a string the view model needs is missing.</summary>
internal sealed class ReswLocalizer : ILocalizer
{
    private readonly Dictionary<string, string> _strings;

    public ReswLocalizer()
    {
        var path = Path.Combine(FindRoot(), "src", "TimeTug.App", "Strings", "en-US", "Resources.resw");
        _strings = XDocument.Load(path).Descendants("data")
            .ToDictionary(d => (string)d.Attribute("name")!, d => (string)d.Element("value")!, StringComparer.Ordinal);
    }

    public string GetString(string key) => _strings.TryGetValue(key, out var value) ? value : throw new KeyNotFoundException("Missing string: " + key);

    public string? TryGetString(string key) => _strings.GetValueOrDefault(key);

    private static string FindRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "TimeTug.sln")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("TimeTug.sln not found above " + AppContext.BaseDirectory);
    }
}
