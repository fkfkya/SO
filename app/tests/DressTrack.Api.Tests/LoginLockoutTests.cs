using System.Net;
using System.Net.Http.Json;
using DressTrack.Api.Endpoints;

namespace DressTrack.Api.Tests;

public class LoginLockoutTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const string WrongPassword = "wrong-password";

    [Fact]
    public async Task FiveWrongPasswords_BlockCorrectPassword_UntilLockoutEnds()
    {
        var client = factory.CreateClient();
        await FailLoginsAsync(client, "operator1", AuthEndpoints.MaxFailedLogins);

        var duringLockout = await LoginAsync(client, "operator1", ApiFactory.SeedPassword);
        var unknownLogin = await LoginAsync(client, "no-such-user", WrongPassword);
        factory.Clock.Advance(AuthEndpoints.LockoutDuration);
        var afterLockout = await LoginAsync(client, "operator1", ApiFactory.SeedPassword);

        Assert.Equal(HttpStatusCode.Unauthorized, duringLockout.StatusCode);
        Assert.Equal(await VisibleErrorAsync(unknownLogin), await VisibleErrorAsync(duringLockout));
        Assert.Equal(HttpStatusCode.OK, afterLockout.StatusCode);
    }

    [Fact]
    public async Task SuccessfulLogin_ResetsFailedAttemptCounter()
    {
        var client = factory.CreateClient();
        var almostLocked = AuthEndpoints.MaxFailedLogins - 1;

        await FailLoginsAsync(client, "seller2", almostLocked);
        (await LoginAsync(client, "seller2", ApiFactory.SeedPassword)).EnsureSuccessStatusCode();
        await FailLoginsAsync(client, "seller2", almostLocked);
        var response = await LoginAsync(client, "seller2", ApiFactory.SeedPassword);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task LockoutOfOneAccount_DoesNotAffectAnother()
    {
        var client = factory.CreateClient();
        await FailLoginsAsync(client, "buyer2", AuthEndpoints.MaxFailedLogins);

        var otherAccount = await LoginAsync(client, "buyer1", ApiFactory.SeedPassword);

        Assert.Equal(HttpStatusCode.OK, otherAccount.StatusCode);
    }

    private static async Task FailLoginsAsync(HttpClient client, string login, int attempts)
    {
        for (var attempt = 0; attempt < attempts; attempt++)
        {
            Assert.Equal(HttpStatusCode.Unauthorized, (await LoginAsync(client, login, WrongPassword)).StatusCode);
        }
    }

    private static Task<HttpResponseMessage> LoginAsync(HttpClient client, string login, string password) =>
        client.PostAsJsonAsync("/auth/login", new LoginRequest(login, password));

    private static async Task<string> VisibleErrorAsync(HttpResponseMessage response)
    {
        var problem = await response.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>();
        return $"{problem.GetProperty("status")}|{problem.GetProperty("title")}|{problem.GetProperty("detail")}";
    }
}
