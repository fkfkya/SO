using System.Net;
using System.Net.Http.Json;
using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Tests;

public class ParcelBindingTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly ParcelScenario _scenario = new(factory);

    [Theory]
    [InlineData("issue")]
    [InlineData("return")]
    public async Task OperatorOfAnotherPoint_GetsNotFound_AndParcelIsUnchanged(string action)
    {
        var id = await _scenario.AwaitingPickupAsync(pickupPointId: ParcelScenario.Point1);
        var code = await _scenario.PickupCodeAsync(id);
        var foreignOperator = await factory.CreateClientForAsync("operator2");
        object body = action == "issue" ? new { code } : new { reason = "Defect" };

        var response = await foreignOperator.PostAsJsonAsync($"/parcels/{id}/{action}", body);

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(id)).Status);
        Assert.Equal(3, (await _scenario.HistoryAsync(id)).Count);
    }

    [Fact]
    public async Task OperatorOfParcelPoint_CanIssueIt()
    {
        var id = await _scenario.AwaitingPickupAsync(pickupPointId: ParcelScenario.Point1);
        var code = await _scenario.PickupCodeAsync(id);
        var ownOperator = await factory.CreateClientForAsync("operator1");

        var response = await ownOperator.PostAsJsonAsync($"/parcels/{id}/issue", new { code });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task SellerOfAnotherStore_CannotCancelOrUpdate()
    {
        var id = await _scenario.CreateAsync(seller: "seller1");
        var foreignSeller = await factory.CreateClientForAsync("seller2");

        var cancel = await foreignSeller.PostAsync($"/parcels/{id}/cancel", null);
        var update = await foreignSeller.PutAsJsonAsync($"/parcels/{id}", new
        {
            recipientId = await factory.UserIdAsync("buyer2"),
            pickupPointId = ParcelScenario.Point2,
            items = ParcelScenario.DefaultItems
        });

        Assert.Equal(HttpStatusCode.NotFound, cancel.StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, update.StatusCode);
        var parcel = await _scenario.LoadAsync(id);
        Assert.Equal((ParcelStatus.Created, ParcelScenario.Point1), (parcel.Status, parcel.PickupPointId));
    }

    [Fact]
    public async Task ForeignAndMissingParcel_GiveSameResponseOnCommands()
    {
        var id = await _scenario.CreateAsync(seller: "seller1");
        var foreignSeller = await factory.CreateClientForAsync("seller2");

        var foreign = await foreignSeller.PostAsync($"/parcels/{id}/ship", null);
        var missing = await foreignSeller.PostAsync($"/parcels/{Guid.NewGuid()}/ship", null);

        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        Assert.Equal(await missing.Content.ReadAsStringAsync(), await foreign.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task OperatorMovedToAnotherPoint_LosesAccessWithOldToken()
    {
        var id = await _scenario.AwaitingPickupAsync(pickupPointId: ParcelScenario.Point1);
        var tokenIssuedBeforeMove = await factory.CreateClientForAsync("operator1");
        Assert.Equal(HttpStatusCode.OK, (await tokenIssuedBeforeMove.GetAsync($"/parcels/{id}")).StatusCode);

        await MoveOperatorAsync("operator1", ParcelScenario.Point2);
        try
        {
            var response = await tokenIssuedBeforeMove.GetAsync($"/parcels/{id}");

            Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
        }
        finally
        {
            await MoveOperatorAsync("operator1", ParcelScenario.Point1);
        }
    }

    private Task<int> MoveOperatorAsync(string login, int pickupPointId) =>
        factory.WithDbAsync(db => db.Users.Where(u => u.Login == login)
            .ExecuteUpdateAsync(s => s.SetProperty(u => u.PickupPointId, pickupPointId)));
}
