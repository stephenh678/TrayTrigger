using System.Text.RegularExpressions;
using TrayTrigger.Services;
using Xunit;
using static TrayTrigger.Tests.SourceTree;

namespace TrayTrigger.Tests;

/// <summary>
/// Every lookup's HttpClient comes from MetadataHttpLimits.CreateClient, so each has the same pooling, response cap
/// and a timeout: a call that forgets its own per-request timeout still ends. UpdateService keeps its own client.
/// </summary>
public class HttpClientGuardTests
{
    [Fact]
    public void HttpClients_ComeFromTheFactory()
    {
        var files = Sources("*.cs").Where(f => f != "Services/MetadataHttpLimits.cs" && f != "Services/UpdateService.cs");
        var offenders = Offenders(files, new Regex(@"new HttpClient\b|HttpClient\s+\w+\s*=\s*new\s*\("));

        Assert.True(offenders.Count == 0,
            "Use MetadataHttpLimits.CreateClient(timeout) (Services/MetadataHttpLimits.cs). Found:\n" + string.Join('\n', offenders));
    }

    [Fact]
    public void ClientWithoutItsOwnTimeout_StillHasTheBackstop()
    {
        using var client = MetadataHttpLimits.CreateClient();
        Assert.Equal(MetadataHttpLimits.MaxRequestTime, client.Timeout);
        Assert.Equal(MetadataHttpLimits.MaxResponseBytes, client.MaxResponseContentBufferSize);
    }

    [Fact]
    public void ClientWithItsOwnTimeout_KeepsIt()
    {
        using var client = MetadataHttpLimits.CreateClient(TimeSpan.FromSeconds(5));
        Assert.Equal(TimeSpan.FromSeconds(5), client.Timeout);
    }
}
