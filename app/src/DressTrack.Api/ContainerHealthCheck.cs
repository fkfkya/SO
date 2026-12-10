namespace DressTrack.Api;

public static class ContainerHealthCheck
{
    public const string Argument = "--healthcheck";
    private const string DefaultPort = "8080";
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(3);

    public static async Task<int> RunAsync()
    {
        var configuredPorts = Environment.GetEnvironmentVariable("ASPNETCORE_HTTP_PORTS");
        var port = string.IsNullOrWhiteSpace(configuredPorts)
            ? DefaultPort
            : configuredPorts.Split(';', StringSplitOptions.TrimEntries)[0];
        using var client = new HttpClient { Timeout = Timeout };
        try
        {
            using var response = await client.GetAsync($"http://127.0.0.1:{port}/health");
            return response.IsSuccessStatusCode ? 0 : 1;
        }
        catch (HttpRequestException)
        {
            return 1;
        }
        catch (TaskCanceledException)
        {
            return 1;
        }
    }
}
