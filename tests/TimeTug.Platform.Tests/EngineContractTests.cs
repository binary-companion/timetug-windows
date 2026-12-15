using System.Diagnostics;
using System.Security.Cryptography;
using TimeTug.Engine;
using TimeTug.Platform.Broker;
using TimeTug.Platform.Tests.Broker;
using TimeTug.Presentation.Abstractions;
using TimeTug.Presentation.Accounts;
using Xunit.Abstractions;

namespace TimeTug.Platform.Tests;

/// <summary>
/// What this app relies on from the real <c>TimeTug.Engine</c> package (native library and managed wrapper), driven through
/// the app's own <see cref="WindowsEngineHost"/>. A new engine version must keep every one of these; a failure here is a
/// reason to stop an engine bump, not to change the app.
/// </summary>
public sealed class EngineContractTests : IDisposable
{
    private static readonly TimeSpan Limit = TimeSpan.FromSeconds(20);
    private static readonly DateTimeOffset ClockStart = new(2027, 1, 15, 8, 0, 0, 123, TimeSpan.Zero);
    private readonly string _data = Path.Combine(Path.GetTempPath(), "tt-win-contract-" + Guid.NewGuid().ToString("N"));
    private readonly ITestOutputHelper _output;

    public EngineContractTests(ITestOutputHelper output)
    {
        _output = output;
        Directory.CreateDirectory(_data);
    }

    public void Dispose()
    {
        try { Directory.Delete(_data, recursive: true); }
        catch (IOException) { }
        catch (UnauthorizedAccessException) { }
    }

    private sealed class NoForms : IAccountFormService
    {
        public ValueTask<IReadOnlyDictionary<string, string>?> ShowAsync(AccountFormRequest request, CancellationToken cancellationToken) =>
            ValueTask.FromResult<IReadOnlyDictionary<string, string>?>(null);
    }

    private sealed class NoLauncher : IUrlLauncher
    {
        public ValueTask<bool> LaunchAsync(string url) => ValueTask.FromResult(false);
    }

    private sealed class FixedWindow : IBrokerParentWindow
    {
        public nint Handle => 1;
    }

    private static IEngineHost Host(string? microsoftClientId) =>
        WindowsEngineHost.Create(new NoLauncher(), new NoForms(), new RecordingDiagnostics(), microsoftClientId, new FixedWindow(),
                                 new BrokerSignInIntent(), (_, _) => new FakeBrokerClient());

    private IEngine Start(IEngineHost host) => EngineFactory.Create(new EngineOptions
    {
        DataDirectory = _data,
        Platform = "windows",
        TimeZone = "Europe/Zurich",
        Testing = true,
        TestClockStart = ClockStart,
        Host = host,
    });

    private static async Task<T> First<T>(IAsyncEnumerable<T> items, Func<T, bool> match)
    {
        using var cancel = new CancellationTokenSource(Limit);
        await foreach (var item in items.WithCancellation(cancel.Token))
        {
            if (match(item))
            {
                return item;
            }
        }

        throw new InvalidOperationException("the stream ended");
    }

    private static async Task<ReadyInfo> Ready(IEngine engine)
    {
        await engine.SendAsync(new EngineCommand.Start());
        var ready = await First(engine.Events, e => e is EngineEvent.Ready);
        return ((EngineEvent.Ready)ready).Info;
    }

    [Fact]
    public async Task The_plain_windows_host_offers_no_system_calendar_no_text_generation_and_no_external_tokens()
    {
        var host = Host(null);
        host.Should().NotBeAssignableTo<IExternalTokenHost>();
        try
        {
            await using var engine = Start(host);
            var ready = await Ready(engine);

            ready.Platform.Should().Be("windows");
            ready.ProtocolVersions.Should().Equal(1);
            ready.EngineVersion.Should().NotBeNullOrWhiteSpace();

            // Evidence for an engine bump: which engine answered and which native file this process loaded.
            var native = Process.GetCurrentProcess().Modules.Cast<ProcessModule>()
                .FirstOrDefault(m => string.Equals(m.ModuleName, "TimeTugEngineC.dll", StringComparison.OrdinalIgnoreCase));
            native.Should().NotBeNull("the engine runs in this process");
            _output.WriteLine("engine version: " + ready.EngineVersion);
            _output.WriteLine("engine library: " + native!.FileName);
            _output.WriteLine("process architecture: " + System.Runtime.InteropServices.RuntimeInformation.ProcessArchitecture);
            ready.Capabilities.SystemCalendar.Should().BeFalse("Windows supplies no system-calendar adapter");
            ready.Capabilities.TextGeneration.Should().BeFalse("Windows supplies no text generator");
            ready.Capabilities.ExternalTokens.Should().BeFalse("no Microsoft client id, so no broker");
        }
        finally
        {
            (host as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public async Task The_brokered_windows_host_offers_external_tokens_and_nothing_else()
    {
        var host = Host("client-id-for-test");
        host.Should().BeAssignableTo<IExternalTokenHost>();
        try
        {
            await using var engine = Start(host);
            var ready = await Ready(engine);

            ready.Capabilities.ExternalTokens.Should().BeTrue("a client id and an available broker were supplied");
            ready.Capabilities.SystemCalendar.Should().BeFalse();
            ready.Capabilities.TextGeneration.Should().BeFalse();
        }
        finally
        {
            (host as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public async Task Browser_sign_in_stays_available_without_a_broker()
    {
        var host = Host(null);
        try
        {
            await using var engine = Start(host);
            await Ready(engine);
            var state = await First(engine.State, s => s.AvailableAccountKinds.Count > 0);

            state.AvailableAccountKinds.Select(k => k.Id).Should().Contain(["google", "microsoft"]);
        }
        finally
        {
            (host as IDisposable)?.Dispose();
        }
    }

    [Fact]
    public async Task Settings_written_by_one_engine_are_restored_by_the_next()
    {
        var host = Host(null);
        try
        {
            await using (var engine = Start(host))
            {
                await Ready(engine);
                await First(engine.State, s => s.AvailableAccountKinds.Count > 0);
                await engine.SendAsync(new EngineCommand.ApplySettings { LeadTime = 120 });
                await First(engine.State, s => s.Settings.Takeover.LeadTime == 120);
            }

            await using (var engine = Start(host))
            {
                await Ready(engine);
                var state = await First(engine.State, s => s.AvailableAccountKinds.Count > 0);
                state.Settings.Takeover.LeadTime.Should().Be(120);
            }
        }
        finally
        {
            (host as IDisposable)?.Dispose();
        }
    }

    /// <summary>The synthetic data folder of an older engine (scripts/vm/upgrade-fixtures) is loaded with no migration, and after
    /// one start and stop the folder holds exactly the bytes TimeTug.Engine 2.1.10 left there (data/engine-restore).</summary>
    [Fact]
    public async Task An_older_data_folder_is_restored_and_written_back_byte_for_byte()
    {
        var fixtures = Path.Combine(AppContext.BaseDirectory, "upgrade-fixtures");
        var expected = Path.Combine(AppContext.BaseDirectory, "data", "engine-restore");
        string[] names = ["accounts.json", "sync-state.json", "dedup-state.json", "takeover-ledger.json"];
        foreach (var name in names)
        {
            File.Copy(Path.Combine(fixtures, name), Path.Combine(_data, name));
        }

        var host = Host(null);
        try
        {
            await using (var engine = Start(host))
            {
                await Ready(engine);
                var state = await First(engine.State, s => s.AvailableAccountKinds.Count > 0 && s.Accounts.Count > 0);
                state.Accounts.Should().ContainSingle();
                state.Ledger.Count.Should().Be(4);
            }
        }
        finally
        {
            (host as IDisposable)?.Dispose();
        }

        Directory.GetFiles(_data).Select(Path.GetFileName).Should().BeEquivalentTo(names, "the engine adds no file to an existing folder");
        foreach (var name in names)
        {
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(_data, name))))
                .Should().Be(Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(Path.Combine(expected, name)))), name);
        }
    }
}
