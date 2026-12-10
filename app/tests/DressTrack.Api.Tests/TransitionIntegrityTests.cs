using System.Net;
using System.Net.Http.Json;
using DressTrack.Api.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace DressTrack.Api.Tests;

public class TransitionIntegrityTests(ApiFactory factory) : IClassFixture<ApiFactory>
{
    private const int RaceRepetitions = 50;
    private readonly ParcelScenario _scenario = new(factory);

    [Fact]
    public async Task ParallelIssues_ProduceExactlyOneTransition()
    {
        for (var repetition = 0; repetition < RaceRepetitions; repetition++)
        {
            var id = await _scenario.AwaitingPickupAsync();
            var code = await _scenario.PickupCodeAsync(id);
            var first = await factory.CreateClientForAsync("operator1");
            var second = await factory.CreateClientForAsync("operator1");

            var responses = await Task.WhenAll(
                first.PostAsJsonAsync($"/parcels/{id}/issue", new { code }),
                second.PostAsJsonAsync($"/parcels/{id}/issue", new { code }));

            Assert.Equal([HttpStatusCode.OK, HttpStatusCode.Conflict],
                responses.Select(r => r.StatusCode).Order());
            await AssertSingleTransitionFromAwaitingAsync(id);
        }
    }

    [Fact]
    public async Task ParallelIssueAndRefusal_ProduceExactlyOneTransition()
    {
        for (var repetition = 0; repetition < RaceRepetitions; repetition++)
        {
            var id = await _scenario.AwaitingPickupAsync();
            var code = await _scenario.PickupCodeAsync(id);
            var operatorClient = await factory.CreateClientForAsync("operator1");

            var responses = await Task.WhenAll(
                operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code }),
                operatorClient.PostAsJsonAsync($"/parcels/{id}/return", new { reason = "CustomerRefused" }));

            Assert.Single(responses, r => r.StatusCode == HttpStatusCode.OK);
            var parcel = await _scenario.LoadAsync(id);
            Assert.Contains(parcel.Status, new[] { ParcelStatus.Issued, ParcelStatus.Returning });
            await AssertSingleTransitionFromAwaitingAsync(id);
        }
    }

    [Fact]
    public async Task ParallelIssueAndExpiryJob_AfterDeadline_EndInReturning()
    {
        for (var repetition = 0; repetition < RaceRepetitions; repetition++)
        {
            var id = await _scenario.AwaitingPickupAsync();
            var code = await _scenario.PickupCodeAsync(id);
            factory.Clock.Advance(Parcel.StoragePeriod + TimeSpan.FromSeconds(1));
            var operatorClient = await factory.CreateClientForAsync("operator1");

            var issue = operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code });
            var expiry = RunExpiryAsync();
            await Task.WhenAll(issue, expiry);

            Assert.Equal(HttpStatusCode.Conflict, (await issue).StatusCode);
            Assert.Equal(ParcelStatus.Returning, (await _scenario.LoadAsync(id)).Status);
            await AssertSingleTransitionFromAwaitingAsync(id);
        }
    }

    [Fact]
    public async Task IssueDecidedBeforeDeadline_IsRejectedWhenAppliedAfterDeadline()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var parcel = await _scenario.LoadAsync(id);
        var operatorId = await factory.UserIdAsync("operator1");
        var issue = Transition.Issue(id, parcel.ArrivedAt, operatorId, factory.Clock.GetUtcNow());
        factory.Clock.Advance(Parcel.StoragePeriod);

        var applied = await ApplyAsync(issue);

        Assert.False(applied);
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(id)).Status);
    }

    [Fact]
    public async Task ExpiredParcel_CannotBeIssued_BeforeJobRuns()
    {
        var id = await _scenario.AwaitingPickupAsync();
        var code = await _scenario.PickupCodeAsync(id);
        factory.Clock.Advance(Parcel.StoragePeriod);
        var operatorClient = await factory.CreateClientForAsync("operator1");

        var response = await operatorClient.PostAsJsonAsync($"/parcels/{id}/issue", new { code });

        Assert.Equal(HttpStatusCode.Conflict, response.StatusCode);
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(id)).Status);
    }

    [Fact]
    public async Task ExpiryJob_ReturnsOverdueParcel_AsService()
    {
        var overdue = await _scenario.AwaitingPickupAsync();
        factory.Clock.Advance(TimeSpan.FromDays(1));
        var fresh = await _scenario.AwaitingPickupAsync();
        factory.Clock.Advance(Parcel.StoragePeriod - TimeSpan.FromHours(1));

        await RunExpiryAsync();

        var returned = await _scenario.LoadAsync(overdue);
        Assert.Equal((ParcelStatus.Returning, ReturnReason.StorageExpired), (returned.Status, returned.ReturnReason));
        var change = (await _scenario.HistoryAsync(overdue)).Last();
        Assert.Equal((null, nameof(ReturnReason.StorageExpired)), (change.ChangedBy, change.Reason));
        Assert.Equal(ParcelStatus.AwaitingPickup, (await _scenario.LoadAsync(fresh)).Status);
    }

    [Fact]
    public async Task FailedHistoryInsert_LeavesStatusUnchanged()
    {
        var id = await _scenario.CreateAsync();
        await ExecuteSqlAsync($"""
            CREATE OR REPLACE FUNCTION fail_history_insert() RETURNS trigger LANGUAGE plpgsql AS $$
            BEGIN
                IF NEW."ParcelId" = '{id}' THEN RAISE EXCEPTION 'injected history failure'; END IF;
                RETURN NEW;
            END; $$;
            CREATE TRIGGER inject_history_failure BEFORE INSERT ON "ParcelStatusHistory"
                FOR EACH ROW EXECUTE FUNCTION fail_history_insert();
            """);
        try
        {
            var sellerClient = await factory.CreateClientForAsync("seller1");

            var response = await sellerClient.PostAsync($"/parcels/{id}/ship", null);

            Assert.Equal(HttpStatusCode.InternalServerError, response.StatusCode);
            Assert.Equal(ParcelStatus.Created, (await _scenario.LoadAsync(id)).Status);
            Assert.Single(await _scenario.HistoryAsync(id));
        }
        finally
        {
            await ExecuteSqlAsync("DROP TRIGGER inject_history_failure ON \"ParcelStatusHistory\"");
        }
    }

    [Theory]
    [InlineData("UPDATE \"ParcelStatusHistory\" SET \"ChangedBy\" = NULL")]
    [InlineData("DELETE FROM \"ParcelStatusHistory\"")]
    [InlineData("TRUNCATE \"ParcelStatusHistory\"")]
    public async Task HistoryRows_CannotBeChangedEvenBySql(string statement)
    {
        await _scenario.ShippedAsync();
        var countBefore = await factory.WithDbAsync(db => db.StatusChanges.CountAsync());

        var error = await Assert.ThrowsAsync<PostgresException>(() => ExecuteSqlAsync(statement));

        Assert.Equal(PostgresErrorCodes.InsufficientPrivilege, error.SqlState);
        Assert.Equal(countBefore, await factory.WithDbAsync(db => db.StatusChanges.CountAsync()));
    }

    private async Task AssertSingleTransitionFromAwaitingAsync(Guid id)
    {
        var history = await _scenario.HistoryAsync(id);
        Assert.Single(history, c => c.FromStatus == ParcelStatus.AwaitingPickup);
    }

    private async Task<bool> ApplyAsync(Transition transition)
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<ParcelTransitions>().TryApplyAsync(transition);
    }

    private async Task<int> RunExpiryAsync()
    {
        using var scope = factory.Services.CreateScope();
        return await scope.ServiceProvider.GetRequiredService<StorageExpiry>().ReturnOverdueAsync();
    }

    private Task<int> ExecuteSqlAsync(string sql) =>
        factory.WithDbAsync(db => db.Database.ExecuteSqlRawAsync(sql));
}
