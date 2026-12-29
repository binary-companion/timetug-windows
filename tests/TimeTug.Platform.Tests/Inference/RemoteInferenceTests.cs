using System.Net;
using System.Text;
using Microsoft.Extensions.Time.Testing;
using TimeTug.Engine;
using TimeTug.Platform.Credentials;
using TimeTug.Platform.Inference;
using TimeTug.Platform.Settings;
using TimeTug.Platform.Tests.Credentials;
using TimeTug.Presentation.Inference;

namespace TimeTug.Platform.Tests.Inference;

public class RemoteInferenceTests
{
    private const string Secret = "sk-test-secret";
    private const string OpenAi = "https://api.openai.com/v1/responses";

    private sealed class Handler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> respond) : HttpMessageHandler
    {
        public List<HttpRequestMessage> Sent { get; } = [];

        public byte[]? LastBody { get; private set; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add(request);
            LastBody = request.Content is null ? null : await request.Content.ReadAsByteArrayAsync(cancellationToken);
            return await respond(request, cancellationToken);
        }
    }

    private static Handler Answering(HttpStatusCode status, string body = "{\"ok\":true}") =>
        new((_, _) => Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) }));

    private sealed class Rig
    {
        public Rig(Handler handler, int perMinute = 20, int perDay = 200)
        {
            Handler = handler;
            Store = new CredentialLockerStore(Vault, Log);
            Keys = new CredentialRemoteKeys(Store);
            Sender = new RemoteInferenceSender(Store, new RemoteUsageLimiter(Settings, Time, perMinute, perDay), new HttpClient(handler), Time);
            foreach (var provider in RemoteProvider.All)
            {
                Sender.Consent.Grant(provider.Id);
            }
        }

        public Handler Handler { get; }

        public FakePasswordVault Vault { get; } = new();

        public RecordingDiagnostics Log { get; } = new();

        public Dictionary<string, object> Settings { get; } = [];

        public FakeTimeProvider Time { get; } = new(new DateTimeOffset(2026, 12, 26, 12, 0, 0, TimeSpan.Zero));

        public CredentialLockerStore Store { get; }

        public CredentialRemoteKeys Keys { get; }

        public RemoteInferenceSender Sender { get; }

        public async Task<Rig> WithKey(string provider = "openai")
        {
            await Keys.SaveAsync(provider, Secret);
            return this;
        }
    }

    private static InferenceRequest Request(string provider = "openai", string url = OpenAi) =>
        new(provider, url, new Dictionary<string, string> { ["content-type"] = "application/json", ["x-extra"] = "1" }, Encoding.UTF8.GetBytes("{\"q\":1}"));

    [Fact]
    public async Task A_request_goes_to_the_providers_address_with_the_key_in_its_header()
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK)).WithKey();

        var response = await rig.Sender.SendAsync(Request(), default);

        response.Status.Should().Be(200);
        Encoding.UTF8.GetString(response.Body).Should().Be("{\"ok\":true}");
        var sent = rig.Handler.Sent.Should().ContainSingle().Subject;
        sent.Method.Should().Be(HttpMethod.Post);
        sent.RequestUri!.AbsoluteUri.Should().Be(OpenAi);
        sent.Headers.Authorization!.ToString().Should().Be("Bearer " + Secret);
        sent.Headers.GetValues("x-extra").Should().Equal("1");
        sent.Content!.Headers.ContentType!.ToString().Should().Be("application/json");
        Encoding.UTF8.GetString(rig.Handler.LastBody!).Should().Be("{\"q\":1}");
        rig.Sender.LastIssue("openai").Should().BeNull();
    }

    [Fact]
    public async Task Anthropic_takes_the_key_in_its_own_header_and_a_header_from_the_engine_cannot_replace_it()
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK)).WithKey("anthropic");
        var request = Request("anthropic", "https://api.anthropic.com/v1/messages");
        request = request with { Headers = new Dictionary<string, string> { ["x-api-key"] = "other" } };

        await rig.Sender.SendAsync(request, default);

        rig.Handler.Sent.Single().Headers.GetValues("x-api-key").Should().Equal(Secret);
    }

    [Theory]
    [InlineData("openai", "https://evil.example/v1/responses")]
    [InlineData("openai", "https://api.anthropic.com/v1/messages")]
    [InlineData("someone", OpenAi)]
    public async Task Nothing_is_sent_anywhere_but_the_known_address_of_the_provider(string provider, string url)
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK)).WithKey();

        var act = async () => await rig.Sender.SendAsync(Request(provider, url), default);

        await act.Should().ThrowAsync<EngineServiceException>();
        rig.Handler.Sent.Should().BeEmpty();
    }

    [Fact]
    public async Task Without_a_key_nothing_is_sent()
    {
        var rig = new Rig(Answering(HttpStatusCode.OK));

        var act = async () => await rig.Sender.SendAsync(Request(), default);

        await act.Should().ThrowAsync<EngineServiceException>();
        rig.Handler.Sent.Should().BeEmpty();
        rig.Sender.LastIssue("openai").Should().Be(RemoteSendIssue.NoKey);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, RemoteSendIssue.BadKey)]
    [InlineData(HttpStatusCode.Forbidden, RemoteSendIssue.BadKey)]
    [InlineData(HttpStatusCode.TooManyRequests, RemoteSendIssue.RateLimited)]
    [InlineData(HttpStatusCode.Found, RemoteSendIssue.ServerError)]
    [InlineData(HttpStatusCode.InternalServerError, RemoteSendIssue.ServerError)]
    public async Task An_error_status_is_returned_and_remembered(HttpStatusCode status, RemoteSendIssue issue)
    {
        var rig = await new Rig(Answering(status)).WithKey();

        (await rig.Sender.SendAsync(Request(), default)).Status.Should().Be((int)status);

        rig.Sender.LastIssue("openai").Should().Be(issue);
    }

    [Fact]
    public async Task A_reply_over_a_megabyte_is_refused()
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK, new string('a', 1_000_001))).WithKey();

        var act = async () => await rig.Sender.SendAsync(Request(), default);

        await act.Should().ThrowAsync<EngineServiceException>();
        rig.Sender.LastIssue("openai").Should().Be(RemoteSendIssue.ServerError);
    }

    [Fact]
    public async Task A_failed_connection_is_unreachable_and_says_nothing_of_the_request()
    {
        var rig = await new Rig(new Handler((_, _) => throw new HttpRequestException("boom " + Secret))).WithKey();

        var act = async () => await rig.Sender.SendAsync(Request(), default);

        (await act.Should().ThrowAsync<HttpRequestException>()).Which.Message.Should().NotContain(Secret);
        rig.Sender.LastIssue("openai").Should().Be(RemoteSendIssue.Offline);
    }

    [Fact]
    public async Task A_slow_answer_is_given_up_after_25_seconds()
    {
        var rig = await new Rig(new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        })).WithKey();

        var pending = rig.Sender.SendAsync(Request(), default).AsTask();
        rig.Time.Advance(TimeSpan.FromSeconds(26));

        await pending.Invoking(p => p).Should().ThrowAsync<EngineServiceException>();
        rig.Sender.LastIssue("openai").Should().Be(RemoteSendIssue.TimedOut);
    }

    [Fact]
    public async Task The_engine_cancelling_stops_the_request()
    {
        var rig = await new Rig(new Handler(async (_, token) =>
        {
            await Task.Delay(Timeout.Infinite, token);
            return new HttpResponseMessage();
        })).WithKey();
        using var cancel = new CancellationTokenSource();

        var pending = rig.Sender.SendAsync(Request(), cancel.Token).AsTask();
        await cancel.CancelAsync();

        await pending.Invoking(p => p).Should().ThrowAsync<OperationCanceledException>();
    }

    [Fact]
    public async Task Requests_are_limited_per_minute()
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK), perMinute: 2).WithKey();
        await rig.Sender.SendAsync(Request(), default);
        await rig.Sender.SendAsync(Request(), default);

        var third = async () => await rig.Sender.SendAsync(Request(), default);
        await third.Should().ThrowAsync<EngineServiceException>();
        rig.Sender.LastIssue("openai").Should().Be(RemoteSendIssue.RateLimited);
        rig.Handler.Sent.Should().HaveCount(2);

        rig.Time.Advance(TimeSpan.FromSeconds(61));
        await rig.Sender.SendAsync(Request(), default);
        rig.Handler.Sent.Should().HaveCount(3);
    }

    [Fact]
    public void The_daily_limit_survives_a_restart_and_resets_the_next_day()
    {
        var settings = new Dictionary<string, object>();
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 12, 26, 23, 0, 0, TimeSpan.Zero));
        var first = new RemoteUsageLimiter(settings, time, perMinute: 100, perDay: 2);
        first.Refusal().Should().BeNull();
        first.Refusal().Should().BeNull();
        first.Refusal().Should().Be(RemoteSendIssue.DailyLimit);

        var restarted = new RemoteUsageLimiter(settings, time, perMinute: 100, perDay: 2);
        restarted.Refusal().Should().Be(RemoteSendIssue.DailyLimit);

        time.Advance(TimeSpan.FromHours(2));
        restarted.Refusal().Should().BeNull();
    }

    [Fact]
    public async Task The_key_is_only_in_the_vault()
    {
        var rig = await new Rig(Answering(HttpStatusCode.Unauthorized, "bad key " + Secret)).WithKey();
        await rig.Sender.SendAsync(Request(), default);

        rig.Vault.Items.Values.Should().Contain(v => v.Contains(Secret));
        rig.Settings.Values.Select(v => v.ToString()).Should().NotContain(v => v!.Contains(Secret));
        rig.Log.Entries.Should().NotContain(e => e.Message.Contains(Secret));
        rig.Settings.Keys.Should().NotContain(k => k.Contains(Secret));
    }

    [Fact]
    public async Task The_key_store_says_only_whether_there_is_a_key()
    {
        var rig = new Rig(Answering(HttpStatusCode.OK));
        (await rig.Keys.HasKeyAsync("openai")).Should().BeFalse();

        await rig.Keys.SaveAsync("openai", Secret);
        (await rig.Keys.HasKeyAsync("openai")).Should().BeTrue();
        (await rig.Keys.HasKeyAsync("jev")).Should().BeFalse();
        (await rig.Store.GetAsync("inference:openai", default))!["apiKey"].Should().Be(Secret);

        await rig.Keys.RemoveAsync("openai");
        (await rig.Keys.HasKeyAsync("openai")).Should().BeFalse();
    }

    [Fact]
    public void The_http_handler_follows_no_redirect_and_keeps_no_cookies()
    {
        using var handler = RemoteInferenceSender.CreateHandler();

        handler.AllowAutoRedirect.Should().BeFalse();
        handler.UseCookies.Should().BeFalse();
    }

    [Fact]
    public void Choices_are_stored_and_withdrawn()
    {
        var values = new Dictionary<string, object>();
        var preferences = new LocalSettingsRemoteInferencePreferences(values);
        preferences.Choice.Should().BeNull();
        preferences.Model("openai").Should().BeNull();
        preferences.TakeConsent("openai").Should().Be(RemoteConsentTake.None);

        preferences.Choice = "openai";
        preferences.SetConsent("openai", true).Should().BeTrue();
        preferences.SetModel("openai", "my-model");

        var again = new LocalSettingsRemoteInferencePreferences(values);
        (again.Choice, again.Model("openai"), again.TakeConsent("openai"), again.TakeConsent("openai"), again.TakeConsent("jev"))
            .Should().Be(("openai", "my-model", RemoteConsentTake.Granted, RemoteConsentTake.None, RemoteConsentTake.None));

        again.SetConsent("openai", true).Should().BeTrue();
        again.SetConsent("openai", false).Should().BeTrue();
        again.TakeConsent("openai").Should().Be(RemoteConsentTake.None);
        again.Choice = null;
        again.Choice.Should().BeNull();
    }

    [Fact]
    public async Task Without_consent_nothing_is_sent_and_no_issue_is_recorded()
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK)).WithKey();
        rig.Sender.Consent.Withdraw("openai");

        var act = async () => await rig.Sender.SendAsync(Request(), default);

        var error = (await act.Should().ThrowAsync<EngineServiceException>()).Which;
        error.Kind.Should().Be(ServiceErrorKind.Cancelled);
        rig.Handler.Sent.Should().BeEmpty();
        rig.Sender.LastIssue("openai").Should().BeNull("consent is checked before the key");
    }

    [Fact]
    public async Task Cancelled_work_is_rejected_once_after_reconsent_then_the_same_body_is_allowed()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var calls = 0;
        var handler = new Handler(async (_, token) =>
        {
            if (Interlocked.Increment(ref calls) == 1)
            {
                started.TrySetResult();
                await Task.Delay(Timeout.Infinite, token);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("{\"ok\":true}") };
        });
        var rig = await new Rig(handler).WithKey();
        var first = rig.Sender.SendAsync(Request(), default).AsTask();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        rig.Sender.Consent.Withdraw("openai");

        var cancelled = (await first.Invoking(p => p).Should().ThrowAsync<EngineServiceException>()).Which;
        cancelled.Kind.Should().Be(ServiceErrorKind.Cancelled);
        rig.Sender.Consent.Grant("openai");

        var staleRetry = async () => await rig.Sender.SendAsync(Request(), default);
        var refused = (await staleRetry.Should().ThrowAsync<EngineServiceException>()).Which;
        refused.Kind.Should().Be(ServiceErrorKind.Cancelled);
        rig.Handler.Sent.Should().ContainSingle("the stale retry is refused before it reaches the network");

        (await rig.Sender.SendAsync(Request(), default)).Status.Should().Be(200);
        rig.Handler.Sent.Should().HaveCount(2, "fresh work with the same body is allowed after the stale retry");
    }

    [Fact]
    public async Task Work_offered_while_withdrawn_is_rejected_once_after_a_new_grant()
    {
        var rig = await new Rig(Answering(HttpStatusCode.OK)).WithKey();
        rig.Sender.Consent.Withdraw("openai");
        var whileOff = async () => await rig.Sender.SendAsync(Request(), default);
        await whileOff.Should().ThrowAsync<EngineServiceException>();
        rig.Sender.Consent.Grant("openai");

        var staleRetry = async () => await rig.Sender.SendAsync(Request(), default);
        await staleRetry.Should().ThrowAsync<EngineServiceException>();
        rig.Handler.Sent.Should().BeEmpty();

        (await rig.Sender.SendAsync(Request(), default)).Status.Should().Be(200);
        rig.Handler.Sent.Should().ContainSingle();
    }
}
