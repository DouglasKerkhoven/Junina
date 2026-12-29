using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using curitibano.microservico.junina.Infra;
using Junina.SecurityAudit;
using Microsoft.Extensions.DependencyInjection;
using Xunit;
using static Junina.SecurityAudit.SecurityAuditEventType;

namespace Junina.Tests;

public sealed class SecurityAuditTests
{
    private sealed class FixedTime : TimeProvider
    {
        public DateTimeOffset Now = DateTimeOffset.FromUnixTimeSeconds(1800000000);
        public override DateTimeOffset GetUtcNow() => Now;
    }
    private static SecurityAuditContext Context() => SecurityAuditContext.Create(AuditSource.CommercialApi,
        AuditActor.Human("https://issuer.test", "private-subject"));
    private static (MemorySecurityAuditStore Store, SecurityAuditWriter Writer) Setup(AuditLimits? limits = null, TimeProvider? time = null)
    {
        var store = new MemorySecurityAuditStore(limits ?? new());
        return (store, new(store, time ?? TimeProvider.System));
    }

    [Fact] public void ValidEventIsVersionedPseudonymizedAndCorrelated()
    {
        var (store, writer) = Setup();
        var context = Context() with { ResourceId = "42", Metadata = new Dictionary<string, int> { ["count"] = 2 } };
        var first = writer.Write(ItemCreated, context);
        var second = writer.Write(AuthorizationGranted, context);
        Assert.NotEqual(Guid.Empty, first.EventId);
        Assert.NotEqual(first.EventId, second.EventId);
        Assert.Equal(first.CorrelationId, second.CorrelationId);
        Assert.Equal(1, first.SchemaVersion);
        Assert.Equal("commercial.item.created", first.EventType);
        Assert.Equal(64, first.ActorSubject!.Length);
        Assert.DoesNotContain("private-subject", JsonSerializer.Serialize(first));
        Assert.Equal(first.EventHash, second.PreviousHash);
        Assert.True(AuditIntegrity.Verify(store.Snapshot(), store.Checkpoint()));
    }

    [Theory] [InlineData("issuer")] [InlineData("metadata")] [InlineData("resource")] [InlineData("correlation")]
    [InlineData("trace")] [InlineData("future")] [InlineData("event")]
    public void RejectsInvalidAndInjectedFields(string field)
    {
        var (store, writer) = Setup();
        var c = Context();
        c = field switch
        {
            "issuer" => c with { Actor = AuditActor.Human("https://issuer.test/\r\nforged", "s") },
            "metadata" => c with { Metadata = new Dictionary<string, int> { ["Authorization"] = 1 } },
            "resource" => c with { ResourceId = "token\nforged" },
            "correlation" => c with { CorrelationId = Guid.Empty },
            "trace" => c with { TraceId = new string('0', 32) },
            "future" => c with { OccurredAtUtc = DateTimeOffset.UtcNow.AddHours(1) },
            _ => c
        };
        Assert.Throws<ArgumentException>(() => writer.Write(field == "event" ? (SecurityAuditEventType)999 : ItemCreated, c));
        Assert.Empty(store.Snapshot());
    }

    [Fact] public void OccurrenceAndReceiptAreDistinct()
    {
        var time = new FixedTime();
        var (_, writer) = Setup(time: time);
        var e = writer.Write(OfflineTrustUpdated, Context() with { OccurredAtUtc = time.Now.AddMinutes(-3) });
        Assert.Equal(time.Now, e.RecordedAtUtc);
        Assert.Equal(time.Now.AddMinutes(-3), e.OccurredAtUtc);
    }

    [Fact] public void DetectsTamperingRemovalInsertionReorderingDuplicatesAndTruncationWithCheckpoint()
    {
        var (store, writer) = Setup();
        var c = Context();
        for (int i = 0; i < 4; i++) writer.Write(ItemUpdated, c with { ResourceId = (i + 1).ToString() });
        var events = store.Snapshot().ToArray();
        var checkpoint = store.Checkpoint();
        Assert.True(AuditIntegrity.Verify(events, checkpoint));
        var altered = events.ToArray(); altered[1] = altered[1] with { ResourceId = "999" };
        Assert.False(AuditIntegrity.Verify(altered, checkpoint));
        Assert.False(AuditIntegrity.Verify(events.Where((_, i) => i != 1).ToArray(), checkpoint));
        Assert.False(AuditIntegrity.Verify([events[0], events[2], events[1], events[3]], checkpoint));
        Assert.False(AuditIntegrity.Verify([events[0], events[1], events[1], events[2], events[3]], checkpoint));
        Assert.False(AuditIntegrity.Verify([events[0], events[1], events[2] with { EventId = Guid.NewGuid() }, events[3]], checkpoint));
        Assert.True(AuditIntegrity.Verify(events[..^1])); // A missing tail needs an external checkpoint.
        Assert.False(AuditIntegrity.Verify(events[..^1], checkpoint));
    }

    [Fact] public void ConcurrentWritersProduceOneContinuousChain()
    {
        var (store, writer) = Setup(new() { MaxConcurrentWriters = 256, MaxWait = TimeSpan.FromSeconds(10) });
        Parallel.For(0, 200, _ => writer.Write(AuthorizationGranted, Context()));
        var events = store.Snapshot();
        Assert.Equal(200, events.Count);
        Assert.Equal(200, events.Select(e => e.EventId).Distinct().Count());
        Assert.True(AuditIntegrity.Verify(events, store.Checkpoint()));
    }

    [Fact] public void CapacityAndStorageFailureAreObservableWithoutRecursion()
    {
        var (store, writer) = Setup(new() { MaxEvents = 1 });
        writer.Write(ItemCreated, Context());
        var reports = new List<AuditReason>();
        var recorder = new SecurityAuditRecorder(writer, r => { reports.Add(r); throw new IOException(); });
        Assert.False(recorder.TryWrite(ItemUpdated, Context()));
        Assert.False(recorder.TryWrite(ItemUpdated, Context()));
        Assert.Equal(2, recorder.FailureCount);
        Assert.All(reports, r => Assert.Equal(AuditReason.CapacityExceeded, r));
        Assert.Single(store.Snapshot());
        var broken = new MemorySecurityAuditStore(new(), _ => throw new IOException());
        var failed = new SecurityAuditRecorder(new SecurityAuditWriter(broken, TimeProvider.System));
        Assert.False(failed.TryWrite(ItemCreated, Context()));
        Assert.Empty(broken.Snapshot());
        Assert.Equal(1, failed.FailureCount);
    }

    [Fact] public void RetentionAndSizeRefuseWritesWithoutOverwriting()
    {
        var time = new FixedTime();
        var (store, writer) = Setup(new() { ExperimentalRetention = TimeSpan.FromMinutes(1) }, time);
        writer.Write(ItemCreated, Context());
        time.Now = time.Now.AddMinutes(2);
        Assert.Equal(AuditReason.CapacityExceeded, Assert.Throws<AuditException>(() => writer.Write(ItemUpdated, Context())).Reason);
        Assert.Single(store.Snapshot());
        var (_, small) = Setup(new() { MaxEventBytes = 512 });
        var large = Context() with { Actor = AuditActor.Human("https://issuer.test/" + new string('x', 170), "subject") };
        Assert.Equal(AuditReason.CapacityExceeded, Assert.Throws<AuditException>(() => small.Write(ItemCreated, large)).Reason);
    }

    [Fact] public async Task CommercialEventsFollowCommitReplayAndTrustedIdentity()
    {
        using var factory = new curitibano.microservico.junina.Tests.ApiAuthenticationTests.AuthFactory();
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JuninaDbContext>().Database.EnsureCreatedAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        client.DefaultRequestHeaders.Add("X-Actor-Id", "forged");
        client.DefaultRequestHeaders.Add("X-Correlation-Id", "forged");
        var created = await client.PostAsJsonAsync("/api/item", new { descricao = "Synthetic", valor = 3, quantidade = 10 });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        var item = await created.Content.ReadFromJsonAsync<JsonElement>();
        int id = item.GetProperty("id").GetInt32();
        var update = await client.PatchAsJsonAsync("/api/item/id/" + id, new { id, descricao = "Synthetic", valor = 4, quantidade = 10 });
        Assert.Equal(HttpStatusCode.OK, update.StatusCode);
        var body = new { formaId = 2, itens = new[] { new { itemId = id, quantidade = 2 } } };
        var key = Guid.NewGuid().ToString();
        async Task<HttpResponseMessage> Sale(object payload, string k)
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/vendas") { Content = JsonContent.Create(payload) };
            req.Headers.Add("Idempotency-Key", k);
            return await client.SendAsync(req);
        }
        var first = await Sale(body, key);
        var replay = await Sale(body, key);
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await replay.Content.ReadAsStringAsync());
        var correlation = Guid.Parse(first.Headers.GetValues("X-Correlation-Id").Single());
        var rejected = await Sale(new { formaId = 2, itens = new[] { new { itemId = id, quantidade = 999 } } }, Guid.NewGuid().ToString());
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        var legacy = await client.PatchAsJsonAsync("/api/item/baixa", new { itemId = id, qtdVendida = 1, formaId = 2 });
        Assert.Equal(HttpStatusCode.OK, legacy.StatusCode);
        var deactivate = await client.DeleteAsync("/api/item/id/" + id);
        Assert.Equal(HttpStatusCode.OK, deactivate.StatusCode);
        await client.DeleteAsync("/api/item/id/" + id);
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "forged-token");
        Assert.Equal(HttpStatusCode.Unauthorized, (await client.GetAsync("/api/item")).StatusCode);
        var store = factory.Services.GetRequiredService<ISecurityAuditStore>();
        var events = store.Snapshot();
        Assert.True(AuditIntegrity.Verify(events, store.Checkpoint()));
        Assert.Single(events, e => e.EventType == "commercial.sale.created" && e.CorrelationId == correlation);
        Assert.Single(events, e => e.EventType == "commercial.sale.idempotent_replay");
        Assert.Single(events, e => e.EventType == "commercial.item.deactivated");
        Assert.Contains(events, e => e.EventType == "commercial.sale.rejected");
        Assert.Contains(events, e => e.EventType == "commercial.stock.debited");
        Assert.Contains(events, e => e.EventType == "authentication.token.rejected" && e.ActorType == AuditActorType.Anonymous && e.ActorSubject is null);
        Assert.All(events.Where(e => e.ActorType == AuditActorType.Human),
            e => Assert.Equal(AuditActor.Human("https://issuer.test", "test-user").Subject, e.ActorSubject));
        Assert.DoesNotContain(events, e => e.CorrelationId.ToString() == "forged");
        Assert.DoesNotContain(key, JsonSerializer.Serialize(events));
    }

    private sealed class BrokenStore : ISecurityAuditStore
    {
        public SecurityAuditEvent Append(Func<AuditCheckpoint, SecurityAuditEvent> create) => throw new IOException();
        public IReadOnlyList<SecurityAuditEvent> Snapshot() => [];
        public AuditCheckpoint Checkpoint() => new(Guid.Empty, 0, null);
    }

    [Fact] public async Task AuditFailureCannotTurnCommittedSaleIntoFailureOrDuplicate()
    {
        using var factory = new curitibano.microservico.junina.Tests.ApiAuthenticationTests.AuthFactory(auditStore: new BrokenStore());
        using var client = factory.CreateClient();
        using (var scope = factory.Services.CreateScope())
            await scope.ServiceProvider.GetRequiredService<JuninaDbContext>().Database.EnsureCreatedAsync();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", factory.Token());
        var created = await client.PostAsJsonAsync("/api/item", new { descricao = "Synthetic", valor = 2, quantidade = 5 });
        Assert.Equal(HttpStatusCode.OK, created.StatusCode);
        int id = (await created.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetInt32();
        var key = Guid.NewGuid().ToString();
        async Task<HttpResponseMessage> Sale()
        {
            var req = new HttpRequestMessage(HttpMethod.Post, "/api/vendas")
            { Content = JsonContent.Create(new { formaId = 2, itens = new[] { new { itemId = id, quantidade = 2 } } }) };
            req.Headers.Add("Idempotency-Key", key);
            return await client.SendAsync(req);
        }
        var first = await Sale(); var retry = await Sale();
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, retry.StatusCode);
        Assert.Equal(await first.Content.ReadAsStringAsync(), await retry.Content.ReadAsStringAsync());
        Assert.True(factory.Services.GetRequiredService<SecurityAuditRecorder>().FailureCount > 0);
        using var dbScope = factory.Services.CreateScope();
        var db = dbScope.ServiceProvider.GetRequiredService<JuninaDbContext>();
        Assert.Single(db.Venda);
        Assert.Equal(3, db.Itens.Single().Quantidade);
    }
}
