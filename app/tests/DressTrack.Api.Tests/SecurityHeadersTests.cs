using System.Net;

namespace DressTrack.Api.Tests;

public class SecurityHeadersTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    [Theory]
    [InlineData("/health", HttpStatusCode.OK)]
    [InlineData("/parcels", HttpStatusCode.Unauthorized)]
    public async Task AnonymousResponses_ForbidSniffingAndCaching(string path, HttpStatusCode expected)
    {
        var response = await factory.CreateClient().GetAsync(path);

        Assert.Equal(expected, response.StatusCode);
        AssertSecurityHeaders(response);
    }

    [Fact]
    public async Task BuyerParcelCard_WithPickupCode_IsNotCacheable()
    {
        var client = await factory.CreateClientForAsync("buyer1");
        var parcelId = await new ParcelScenario(factory).AwaitingPickupAsync();

        var response = await client.GetAsync($"/parcels/{parcelId}");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"pickupCode\":\"", await response.Content.ReadAsStringAsync());
        AssertSecurityHeaders(response);
    }

    private static void AssertSecurityHeaders(HttpResponseMessage response)
    {
        Assert.True(response.Headers.TryGetValues("X-Content-Type-Options", out var sniffing),
            "X-Content-Type-Options must be present");
        Assert.Equal(["nosniff"], sniffing);
        Assert.True(response.Headers.CacheControl?.NoStore, "Cache-Control must contain no-store");
    }
}
