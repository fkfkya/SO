using System.Net.Http.Json;
using System.Text.Json;
using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;

namespace DressTrack.Api.Tests;

public sealed class ParcelScenario(ApiFactory factory)
{
    public const int Point1 = 1;
    public const int Point2 = 2;
    public const string StorageCell = "B-07";

    public static object[] DefaultItems => [new { name = "Пальто", size = "L", quantity = 1, price = 12990m }];

    public async Task<Guid> CreateAsync(string seller = "seller1", string buyer = "buyer1",
        int pickupPointId = Point1)
    {
        var client = await factory.CreateClientForAsync(seller);
        var response = await client.PostAsJsonAsync("/parcels", new
        {
            orderNumber = "ORD-" + Guid.NewGuid().ToString("N")[..8],
            recipientId = await factory.UserIdAsync(buyer),
            pickupPointId,
            items = DefaultItems
        });
        response.EnsureSuccessStatusCode();
        var created = await response.Content.ReadFromJsonAsync<JsonElement>();
        return created.GetProperty("id").GetGuid();
    }

    public async Task<Guid> ShippedAsync(string seller = "seller1", string buyer = "buyer1",
        int pickupPointId = Point1)
    {
        var id = await CreateAsync(seller, buyer, pickupPointId);
        var client = await factory.CreateClientForAsync(seller);
        (await client.PostAsync($"/parcels/{id}/ship", null)).EnsureSuccessStatusCode();
        return id;
    }

    public async Task<Guid> AwaitingPickupAsync(string seller = "seller1", string buyer = "buyer1",
        int pickupPointId = Point1)
    {
        var id = await ShippedAsync(seller, buyer, pickupPointId);
        var client = await factory.CreateClientForAsync(OperatorOf(pickupPointId));
        (await client.PostAsJsonAsync($"/parcels/{id}/arrive", new { storageCell = StorageCell }))
            .EnsureSuccessStatusCode();
        return id;
    }

    public async Task<string> PickupCodeAsync(Guid id, string buyer = "buyer1")
    {
        var view = await ViewAsync(buyer, id);
        return view.GetProperty("pickupCode").GetString()!;
    }

    public async Task<JsonElement> ViewAsync(string login, Guid id)
    {
        var client = await factory.CreateClientForAsync(login);
        return await client.GetFromJsonAsync<JsonElement>($"/parcels/{id}");
    }

    public Task<Parcel> LoadAsync(Guid id) =>
        factory.WithDbAsync(db => db.Parcels.AsNoTracking().Include(p => p.Items).SingleAsync(p => p.Id == id));

    public Task<List<ParcelStatusChange>> HistoryAsync(Guid id) =>
        factory.WithDbAsync(db => db.StatusChanges.AsNoTracking()
            .Where(c => c.ParcelId == id).OrderBy(c => c.Id).ToListAsync());

    public static string OperatorOf(int pickupPointId) => pickupPointId == Point1 ? "operator1" : "operator2";
}
