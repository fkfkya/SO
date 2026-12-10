using System.Net;
using System.Net.Http.Json;
using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Tests;

public class PickupCodeTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly ParcelScenario _scenario = new(factory);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("12345")]
    public async Task IssueWithoutValidCode_IsForbidden_AndParcelStaysAwaiting(string? code)
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var response = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertNotIssuedAsync(id);
    }

    [Fact]
    public async Task IssueWithWrongCode_IsForbidden()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var response = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue",
            new { code = await WrongCodeAsync(id) });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        await AssertNotIssuedAsync(id);
    }

    [Fact]
    public async Task AfterFiveWrongCodes_CorrectCodeIsRejected_ButReturnStillWorks()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");
        var wrongCode = await WrongCodeAsync(id);
        for (var attempt = 0; attempt < Parcel.MaxFailedPickupAttempts; attempt++)
        {
            await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code = wrongCode });
        }

        var correct = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue",
            new { code = await _scenario.PickupCodeAsync(id) });

        Assert.Equal(HttpStatusCode.Forbidden, correct.StatusCode);
        await AssertNotIssuedAsync(id);
        var operatorView = await _scenario.ViewAsync("operator1", id);
        Assert.True(operatorView.GetProperty("pickupBlocked").GetBoolean());
        var refusal = await operatorClient.PostAsJsonAsync($"/parcels/{id}/return", new { reason = "CustomerRefused" });
        Assert.Equal(HttpStatusCode.OK, refusal.StatusCode);
    }

    [Fact]
    public async Task ParallelWrongCodes_DoNotExceedAttemptLimit()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");
        var wrongCode = await WrongCodeAsync(id);

        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ =>
            operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code = wrongCode })));

        Assert.Equal(Parcel.MaxFailedPickupAttempts, (await _scenario.LoadAsync(id)).FailedPickupAttempts);
    }

    [Fact]
    public async Task PickupCode_IsVisibleOnlyToRecipient()
    {
        var id = await _scenario.AwaitingPickupAsync(seller: "seller1", buyer: "buyer1");

        var buyerView = await _scenario.ViewAsync("buyer1", id);
        var sellerJson = await (await factory.CreateClientForAsync("seller1")).GetStringAsync($"/parcels/{id}");
        var operatorJson = await (await factory.CreateClientForAsync("operator1")).GetStringAsync($"/parcels/{id}");
        var operatorList = await (await factory.CreateClientForAsync("operator1")).GetStringAsync("/parcels");

        var code = buyerView.GetProperty("pickupCode").GetString();
        Assert.Matches("^[0-9]{6}$", code);
        Assert.DoesNotContain("pickupCode", sellerJson);
        Assert.DoesNotContain("pickupCode", operatorJson);
        Assert.DoesNotContain("pickupCode", operatorList);
        Assert.DoesNotContain(code!, operatorJson);
    }

    [Fact]
    public async Task PickupCode_IsNotStoredInDatabase()
    {
        var columns = await factory.WithDbAsync(db => db.Database
            .SqlQueryRaw<string>(
                "SELECT column_name AS \"Value\" FROM information_schema.columns WHERE table_name = 'Parcels'")
            .ToListAsync());

        Assert.DoesNotContain(columns, c => c.Contains("code", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public async Task SecondIssueWithSameCode_IsRejected_WithSingleIssueRecord()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var code = await _scenario.PickupCodeAsync(id);
        var operatorClient = await factory.CreateClientForAsync("operator1");
        (await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code })).EnsureSuccessStatusCode();

        var second = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code });

        Assert.Equal(HttpStatusCode.Conflict, second.StatusCode);
        Assert.Single(await _scenario.HistoryAsync(id), c => c.ToStatus == ParcelStatus.Issued);
        var buyerView = await _scenario.ViewAsync("buyer1", id);
        Assert.Equal(System.Text.Json.JsonValueKind.Null, buyerView.GetProperty("pickupCode").ValueKind);
    }

    private async Task<string> WrongCodeAsync(Guid id)
    {
        var code = int.Parse(await _scenario.PickupCodeAsync(id));
        return ((code + 1) % 1_000_000).ToString("D6");
    }

    private async Task AssertNotIssuedAsync(Guid id)
    {
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(id)).Status);
        Assert.DoesNotContain(await _scenario.HistoryAsync(id), c => c.ToStatus == ParcelStatus.Issued);
    }
}
