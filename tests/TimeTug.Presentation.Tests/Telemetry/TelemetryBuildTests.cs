using TimeTug.Engine;
using TimeTug.Presentation.Startup;
using TimeTug.Presentation.Telemetry;

namespace TimeTug.Presentation.Tests.Telemetry;

public sealed class TelemetryBuildTests
{
    private static TelemetryBuild Build(string version = "2.3.0.0", Flavour flavour = Flavour.Store) =>
        TelemetryBuild.Create(Path.Combine("data", "state"), version, new Version(10, 0, 26100, 4), flavour);

    [Theory]
    [InlineData(Flavour.Store, TelemetryChannel.MicrosoftStore)]
    [InlineData(Flavour.Direct, TelemetryChannel.Direct)]
    [InlineData(Flavour.Dev, TelemetryChannel.Development)]
    public void Each_flavour_has_its_channel(Flavour flavour, TelemetryChannel channel) => Build(flavour: flavour).Channel.Should().Be(channel);

    [Theory]
    [InlineData("unknown")]
    [InlineData("0.0.0.0")]
    public void A_build_without_a_version_is_a_developers_and_never_sends(string version)
    {
        var build = Build(version);

        build.Channel.Should().Be(TelemetryChannel.Development);
        build.AppVersion.Should().Be("0.0.0.0");
    }

    [Fact]
    public void The_engine_and_the_crash_file_get_the_same_values()
    {
        var build = Build();
        var options = build.Options(new TelemetryChoices(TelemetryConsent.Granted, TelemetryConsent.Denied));

        options.Directory.Should().Be(Path.Combine("data", "state", "telemetry")).And.Be(build.Directory);
        options.SummariesConsent.Should().Be(TelemetryConsent.Granted);
        options.CrashConsent.Should().Be(TelemetryConsent.Denied);
        options.EndpointOverride.Should().BeNull();
        build.CrashApp.Should().Be(new CrashAppInfo("2.3.0.0", "10.0.26100", TelemetryChannel.MicrosoftStore));
        (options.AppVersion, options.OsVersion, options.Channel).Should().Be((build.CrashApp.Version, build.CrashApp.OsVersion, build.CrashApp.Channel));
    }
}
