using System.Diagnostics;
using System.Net;
using FriendCore.IntegrationTests.Infrastructure;
using Xunit.Abstractions;

namespace FriendCore.IntegrationTests.Auth;

[CollectionDefinition("RegistrationTiming", DisableParallelization = true)]
public sealed class RegistrationTimingCollection;

[Collection("RegistrationTiming")]
public sealed class RegistrationTimingTests(FriendCoreApiFactory factory, ITestOutputHelper output)
    : IClassFixture<FriendCoreApiFactory>
{
    private const int WarmupSamples = 3;
    private const int Samples = 30;

    [Fact]
    [Trait("Category", "Timing")]
    public async Task Measure_NewExistingAllowedAndExistingThrottledPaths()
    {
        factory.Clock.Reset();
        var client = factory.CreateClient();

        for (var i = 0; i < WarmupSamples; i++)
            await TakeSampleAsync(client);

        var newEmail = new List<double>(Samples);
        var existingAllowed = new List<double>(Samples);
        var existingThrottled = new List<double>(Samples);

        for (var i = 0; i < Samples; i++)
        {
            var sample = await TakeSampleAsync(client);
            newEmail.Add(sample.NewEmail);
            existingAllowed.Add(sample.ExistingAllowed);
            existingThrottled.Add(sample.ExistingThrottled);
        }

        output.WriteLine($"Registration timings over {Samples} samples (ms):");
        WriteStats("new email", newEmail);
        WriteStats("existing, notice enqueued", existingAllowed);
        WriteStats("existing, throttled", existingThrottled);

        Assert.All(newEmail, value => Assert.True(value > 0));
        Assert.All(existingAllowed, value => Assert.True(value > 0));
        Assert.All(existingThrottled, value => Assert.True(value > 0));
    }

    private async Task<(double NewEmail, double ExistingAllowed, double ExistingThrottled)> TakeSampleAsync(
        HttpClient client)
    {
        var email = AuthScenarios.UniqueEmail();

        var newEmail = await MeasureAsync(() => AuthScenarios.Register(client, email));
        var existingAllowed = await MeasureAsync(() => AuthScenarios.Register(client, email));
        var existingThrottled = await MeasureAsync(() => AuthScenarios.Register(client, email));

        await factory.WaitForEmailsAsync();
        return (newEmail, existingAllowed, existingThrottled);
    }

    private static async Task<double> MeasureAsync(Func<Task<HttpResponseMessage>> send)
    {
        var stopwatch = Stopwatch.StartNew();
        using var response = await send();
        await response.Content.ReadAsStringAsync();
        stopwatch.Stop();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        return stopwatch.Elapsed.TotalMilliseconds;
    }

    private void WriteStats(string label, List<double> samples)
    {
        samples.Sort();
        output.WriteLine(FormattableString.Invariant(
            $"{label,-28} p50={Percentile(samples, 50):F1} ms  p95={Percentile(samples, 95):F1} ms  p99={Percentile(samples, 99):F1} ms  max={samples[^1]:F1} ms"));
    }

    private static double Percentile(IReadOnlyList<double> sorted, double percentile)
    {
        var rank = (int)Math.Ceiling(percentile / 100d * sorted.Count) - 1;
        return sorted[Math.Clamp(rank, 0, sorted.Count - 1)];
    }
}
