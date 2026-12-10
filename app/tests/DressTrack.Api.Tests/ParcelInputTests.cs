using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DressTrack.Api.Domain;

namespace DressTrack.Api.Tests;

public class ParcelInputTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private readonly ParcelScenario _scenario = new(factory);

    [Fact]
    public async Task UpdateWithServerOwnedFields_IsRejected_AndParcelIsUnchanged()
    {
        var id = await _scenario.CreateAsync();
        var before = await _scenario.LoadAsync(id);
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PutAsJsonAsync($"/parcels/{id}", new
        {
            recipientId = before.RecipientId,
            pickupPointId = ParcelScenario.Point2,
            items = ParcelScenario.DefaultItems,
            status = "Issued",
            storeId = 2
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var after = await _scenario.LoadAsync(id);
        Assert.Equal((before.Status, before.StoreId, before.PickupPointId),
            (after.Status, after.StoreId, after.PickupPointId));
    }

    [Fact]
    public async Task UpdateInCreatedStatus_ReplacesItems()
    {
        var id = await _scenario.CreateAsync();
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PutAsJsonAsync($"/parcels/{id}", new
        {
            recipientId = await factory.UserIdAsync("buyer2"),
            pickupPointId = ParcelScenario.Point2,
            items = new[] { new { name = "Шарф", size = "One", quantity = 2, price = 990m } }
        });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var parcel = await _scenario.LoadAsync(id);
        Assert.Equal(ParcelScenario.Point2, parcel.PickupPointId);
        Assert.Equal("Шарф", Assert.Single(parcel.Items).Name);
    }

    [Fact]
    public async Task UpdateAfterShipping_IsRejected_AndDataStaysTheSame()
    {
        var id = await _scenario.ShippedAsync();
        var before = await _scenario.LoadAsync(id);
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PutAsJsonAsync($"/parcels/{id}", new
        {
            recipientId = before.RecipientId,
            pickupPointId = ParcelScenario.Point2,
            items = new[] { new { name = "Подмена", size = "XS", quantity = 1, price = 1m } }
        });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        var after = await _scenario.LoadAsync(id);
        Assert.Equal(ParcelScenario.Point1, after.PickupPointId);
        Assert.Equal(before.Items.Select(i => i.Name), after.Items.Select(i => i.Name));
    }

    [Fact]
    public async Task CreateWithStoreInBody_IsRejected()
    {
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsJsonAsync("/parcels", new
        {
            orderNumber = "ORD-STORE",
            recipientId = await factory.UserIdAsync("buyer1"),
            pickupPointId = ParcelScenario.Point1,
            items = ParcelScenario.DefaultItems,
            storeId = 2
        });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
    }

    [Fact]
    public async Task CreatedParcel_BelongsToSellerStore()
    {
        var id = await _scenario.CreateAsync(seller: "seller2", buyer: "buyer1");

        var parcel = await _scenario.LoadAsync(id);

        Assert.Equal(2, parcel.StoreId);
    }

    [Theory]
    [InlineData("operator1")]
    [InlineData("seller2")]
    public async Task RecipientThatIsNotBuyer_IsRejected(string recipientLogin)
    {
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsJsonAsync("/parcels", new
        {
            orderNumber = "ORD-ROLE",
            recipientId = await factory.UserIdAsync(recipientLogin),
            pickupPointId = ParcelScenario.Point1,
            items = ParcelScenario.DefaultItems
        });

        await AssertValidationErrorAsync(response, "recipientId");
    }

    [Fact]
    public async Task UnknownRecipientAndPoint_AreRejected()
    {
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsJsonAsync("/parcels", new
        {
            orderNumber = "ORD-NONE",
            recipientId = Guid.NewGuid(),
            pickupPointId = 999,
            items = ParcelScenario.DefaultItems
        });

        await AssertValidationErrorAsync(response, "recipientId", "pickupPointId");
    }

    [Fact]
    public async Task ParcelWithTooManyItems_IsRejected()
    {
        var sellerClient = await factory.CreateClientForAsync("seller1");
        var items = Enumerable.Range(0, 51)
            .Select(i => new { name = $"Вещь {i}", size = "M", quantity = 1, price = 100m });

        var response = await sellerClient.PostAsJsonAsync("/parcels", new
        {
            orderNumber = "ORD-BIG",
            recipientId = await factory.UserIdAsync("buyer1"),
            pickupPointId = ParcelScenario.Point1,
            items
        });

        await AssertValidationErrorAsync(response, "items");
    }

    [Fact]
    public async Task ArriveWithClientDeadline_IsRejected_AndServerSetsSevenDays()
    {
        var id = await _scenario.ShippedAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");
        var arrivedAt = factory.Clock.GetUtcNow();

        var withDeadline = await operatorClient.PostAsJsonAsync($"/parcels/{id}/arrive",
            new { storageCell = "A-12", storageDeadline = arrivedAt.AddDays(30) });
        var withoutDeadline = await operatorClient.PostAsJsonAsync($"/parcels/{id}/arrive",
            new { storageCell = "A-12" });

        Assert.Equal(HttpStatusCode.BadRequest, withDeadline.StatusCode);
        Assert.Equal(HttpStatusCode.OK, withoutDeadline.StatusCode);
        var parcel = await _scenario.LoadAsync(id);
        Assert.Equal(arrivedAt + Parcel.StoragePeriod, parcel.StorageDeadline!.Value, TimeSpan.FromMilliseconds(1));
    }

    [Fact]
    public async Task AuthorFromRequestBody_IsIgnored()
    {
        var id = await _scenario.CreateAsync();
        var sellerClient = await factory.CreateClientForAsync("seller1");

        var response = await sellerClient.PostAsJsonAsync($"/parcels/{id}/ship",
            new { changedBy = await factory.UserIdAsync("seller2") });

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        var shipped = (await _scenario.HistoryAsync(id)).Single(c => c.ToStatus == ParcelStatus.Shipped);
        Assert.Equal(await factory.UserIdAsync("seller1"), shipped.ChangedBy);
    }

    [Fact]
    public async Task OperatorCannotUseServiceReturnReason()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var response = await operatorClient.PostAsJsonAsync($"/parcels/{id}/return",
            new { reason = "StorageExpired" });

        await AssertValidationErrorAsync(response, "reason");
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(id)).Status);
    }

    private static async Task AssertValidationErrorAsync(HttpResponseMessage response,
        params string[] fields)
    {
        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var errors = (await response.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.All(fields, field => Assert.True(errors.TryGetProperty(field, out _), $"no error for {field}"));
    }
}
