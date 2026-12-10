using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DressTrack.Api.Domain;

namespace DressTrack.Api.Tests;

public class ParcelLifecycleTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly ParcelScenario _scenario = new(factory);

    [Fact]
    public async Task Parcel_GoesFromCreationToIssue_WithAuthorsInHistory()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var code = await _scenario.PickupCodeAsync(id);
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var issue = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code });

        Assert.Equal(HttpStatusCode.OK, issue.StatusCode);
        var history = await _scenario.HistoryAsync(id);
        Assert.Equal(
            [ParcelStatus.Created, ParcelStatus.Shipped, ParcelStatus.AwaitingPickup, ParcelStatus.Issued],
            history.Select(c => c.ToStatus));
        var seller = await factory.UserIdAsync("seller1");
        var operatorId = await factory.UserIdAsync("operator1");
        Assert.Equal([seller, seller, operatorId, operatorId], history.Select(c => c.ChangedBy!.Value));
    }

    [Fact]
    public async Task RefusedParcel_IsReturnedToSeller_WithReason()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var refusal = await operatorClient.PostAsJsonAsync($"/parcels/{id}/return",
            new { reason = "WrongSize", comment = "Мал в плечах" });
        var confirmation = await sellerClient.PostAsync($"/parcels/{id}/returned", null);

        Assert.Equal(HttpStatusCode.OK, refusal.StatusCode);
        Assert.Equal(HttpStatusCode.OK, confirmation.StatusCode);
        var view = await _scenario.ViewAsync("seller1", id);
        Assert.Equal("ReturnedToSeller", view.GetProperty("status").GetString());
        Assert.Equal("WrongSize", view.GetProperty("returnReason").GetString());
        var history = await _scenario.HistoryAsync(id);
        Assert.Equal("WrongSize", history.Single(c => c.ToStatus == ParcelStatus.Returning).Reason);
    }

    [Fact]
    public async Task CreatedParcel_CanBeCancelledBySeller()
    {
        var id = await _scenario.CreateAsync();
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsync($"/parcels/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(ParcelStatus.Cancelled, (await _scenario.LoadAsync(id)).Status);
    }

    [Theory]
    [InlineData("buyer1", "issue")]
    [InlineData("buyer1", "return")]
    [InlineData("seller1", "issue")]
    [InlineData("seller1", "return")]
    public async Task ActionOfAnotherRole_IsForbidden_AndChangesNothing(string login, string action)
    {
        var id = await _scenario.AwaitingPickupAsync();
        var code = await _scenario.PickupCodeAsync(id);
        var historyBefore = (await _scenario.HistoryAsync(id)).Count;
        var client = await factory.CreateClientForAsync(login);
        object body = action == "issue" ? new { code } : new { reason = "WrongSize" };

        var response = await client.PostAsJsonAsync($"/parcels/{id}/{action}", body);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(id)).Status);
        Assert.Equal(historyBefore, (await _scenario.HistoryAsync(id)).Count);
    }

    [Theory]
    [InlineData("operator1")]
    [InlineData("buyer1")]
    public async Task NonSeller_CannotCreateParcel(string login)
    {
        var client = await factory.CreateClientForAsync(login);
        var countBefore = await factory.WithDbAsync(db => Task.FromResult(db.Parcels.Count()));

        var response = await client.PostAsJsonAsync("/parcels", new
        {
            orderNumber = "ORD-X",
            recipientId = await factory.UserIdAsync("buyer1"),
            pickupPointId = ParcelScenario.Point1,
            items = ParcelScenario.DefaultItems
        });

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(countBefore, await factory.WithDbAsync(db => Task.FromResult(db.Parcels.Count())));
    }

    [Fact]
    public async Task OperatorOfParcelPoint_CannotCancelParcel()
    {
        var id = await _scenario.CreateAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var response = await operatorClient.PostAsync($"/parcels/{id}/cancel", null);

        Assert.Equal(HttpStatusCode.Forbidden, response.StatusCode);
        Assert.Equal(ParcelStatus.Created, (await _scenario.LoadAsync(id)).Status);
    }

    [Fact]
    public async Task IssueOfParcelThatHasNotArrived_IsRejected()
    {
        var id = await _scenario.ShippedAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var response = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code = "000000" });

        await AssertRejectedWithoutTransitionAsync(id, response, ParcelStatus.Shipped, 2);
    }

    [Fact]
    public async Task ReturnOfIssuedParcel_IsRejected_WithoutReturnRecord()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");
        var code = await _scenario.PickupCodeAsync(id);
        (await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code })).EnsureSuccessStatusCode();

        var response = await operatorClient.PostAsJsonAsync($"/parcels/{id}/return", new { reason = "Defect" });

        await AssertRejectedWithoutTransitionAsync(id, response, ParcelStatus.Issued, 4);
        Assert.Null((await _scenario.LoadAsync(id)).ReturnReason);
    }

    [Theory]
    [InlineData("cancel")]
    [InlineData("ship")]
    public async Task SellerActionAfterShipping_IsRejected(string action)
    {
        var id = await _scenario.ShippedAsync();
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsync($"/parcels/{id}/{action}", null);

        await AssertRejectedWithoutTransitionAsync(id, response, ParcelStatus.Shipped, 2);
    }

    [Fact]
    public async Task SellerCannotConfirmReturnOfParcelThatIsNotReturning()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsync($"/parcels/{id}/returned", null);

        await AssertRejectedWithoutTransitionAsync(id, response, ParcelStatus.AwaitingPickup, 3);
    }

    [Theory]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task HistoryHasNoModificationEndpoints(string method)
    {
        var id = await _scenario.ShippedAsync();
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.SendAsync(
            new HttpRequestMessage(new HttpMethod(method), $"/parcels/{id}/history")
            {
                Content = JsonContent.Create(Array.Empty<object>())
            });

        Assert.Equal(HttpStatusCode.MethodNotAllowed, response.StatusCode);
        Assert.Equal(2, (await _scenario.HistoryAsync(id)).Count);
    }

    private async Task AssertRejectedWithoutTransitionAsync(Guid id, HttpResponseMessage response,
        ParcelStatus expectedStatus, int expectedHistoryCount)
    {
        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(expectedStatus, (await _scenario.LoadAsync(id)).Status);
        Assert.Equal(expectedHistoryCount, (await _scenario.HistoryAsync(id)).Count);
        var problem = await response.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(409, problem.GetProperty("status").GetInt32());
    }
}
