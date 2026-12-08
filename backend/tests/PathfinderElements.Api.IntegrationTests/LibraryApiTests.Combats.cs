using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [Fact]
    public async Task CombatRoutesRequireAnAuthenticatedSession()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = CreateClient(factory);
        var encounters = $"{EncountersPath}/{Guid.NewGuid()}/combats";
        var combat = $"/api/combats/{Guid.NewGuid()}";
        foreach (var (method, path, body) in new (HttpMethod, string, object?)[]
        {
            (HttpMethod.Get, encounters, null),
            (HttpMethod.Post, encounters, new { requestId = Guid.NewGuid() }),
            (HttpMethod.Get, combat, null),
            (HttpMethod.Get, "/api/combats/active", null),
            (HttpMethod.Get, $"{combat}/log", null),
            (HttpMethod.Put, $"{combat}/status", new { status = "completed" }),
            (HttpMethod.Put, $"{combat}/initiative", new { requestId = Guid.NewGuid(), characters = Array.Empty<object>() }),
            (HttpMethod.Post, $"{combat}/attack-preview", new { sequenceIndex = 0, targetCombatantId = Guid.NewGuid() }),
            (HttpMethod.Post, $"{combat}/attack-review", new { previewToken = "invalid", amount = 1 }),
            (HttpMethod.Post, $"{combat}/turn-commands", new { requestId = Guid.NewGuid(), action = "next" })
        })
        {
            using var response = await SendAsync(client, method, path, body);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [PostgreSqlFact]
    public async Task CombatStartSnapshotsEffectiveValuesAndThePreparationCanBePlayedAgain()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var foreignCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        using var monsterCreated = await SendAsync(client, HttpMethod.Post, "/api/monsters",
            new { name = "Goblin", Statistics, attackSequences = ExampleSequences }, csrf);
        Assert.Equal(HttpStatusCode.Created, monsterCreated.StatusCode);
        var monster = Assert.IsType<Template>(await monsterCreated.Content.ReadFromJsonAsync<Template>());
        var monsterPath = $"/api/monsters/{monster.Id}";

        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id, quantity = 2 }, prepared.Tag, csrf);
        var selected = prepared.Detail.Participants[1];
        using var overridden = await SendAsync(client, HttpMethod.Put, $"{path}/participants/{selected.Id}/overrides",
            new { name = "Wache", maxHitPoints = 12 }, csrf, prepared.Tag);
        prepared = await ReadEncounterAsync(overridden);
        using var archived = await SendAsync(client, HttpMethod.Put, $"{monsterPath}/archive", new { isArchived = true }, csrf, GetTag(monsterCreated));
        archived.EnsureSuccessStatusCode();
        using var beforeStart = await client.GetAsync(path);
        prepared = await ReadEncounterAsync(beforeStart);

        var start = new
        {
            requestId = Guid.NewGuid(),
            participants = new[] { new { participantId = selected.Id, currentHitPoints = -2, temporaryHitPoints = 4 } }
        };
        var historyPath = $"{path}/combats";
        using var created = await SendAsync(client, HttpMethod.Post, historyPath, start, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        var first = await ReadCombatAsync(created);
        var combatPath = $"/api/combats/{first.Id}";
        Assert.EndsWith(combatPath, created.Headers.Location?.ToString());
        Assert.Equal((prepared.Detail.Id, "Am Tor", "active", null), (first.SourceEncounterId, first.Name, first.Status, first.ClosedAt));
        Assert.Equal(prepared.Detail.Participants.Select(entry => (entry.Id, entry.Number, entry.Color)),
            first.Participants.Select(entry => (entry.SourceParticipantId, entry.Number, entry.Color)));
        Assert.Empty(prepared.Detail.Participants.Select(entry => entry.Id).Intersect(first.Participants.Select(entry => entry.Id)));
        Assert.Equal(3, first.Participants.Select(entry => entry.Id).Distinct().Count());
        var firstGoblin = first.Participants[1];
        Assert.Equal(("Wache", monster.Id, -2, 12, 4),
            (firstGoblin.Name, firstGoblin.SourceTemplateId, firstGoblin.CurrentHitPoints, firstGoblin.Statistics.MaxHitPoints, firstGoblin.TemporaryHitPoints));
        Assert.Equal(Statistics.InitiativeModifier, firstGoblin.Statistics.InitiativeModifier);
        Assert.Equal(Statistics.ArmorClass, firstGoblin.Statistics.ArmorClass);
        Assert.Equal(JsonSerializer.Serialize(ExampleSequences), JsonSerializer.Serialize(firstGoblin.AttackSequences));
        Assert.All(new[] { first.Participants[0], first.Participants[2] }, entry =>
            Assert.Equal((24, 0), (entry.CurrentHitPoints, entry.TemporaryHitPoints)));

        using var foreignHistory = await otherClient.GetAsync(historyPath);
        Assert.Equal(HttpStatusCode.NotFound, foreignHistory.StatusCode);
        using var foreignRead = await otherClient.GetAsync(combatPath);
        Assert.Equal(HttpStatusCode.NotFound, foreignRead.StatusCode);
        using var foreignClose = await SendAsync(otherClient, HttpMethod.Put, $"{combatPath}/status",
            new { status = "completed" }, foreignCsrf, GetTag(created));
        Assert.Equal(HttpStatusCode.NotFound, foreignClose.StatusCode);
        using var foreignStart = await SendAsync(otherClient, HttpMethod.Post, historyPath, start, foreignCsrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreignStart.StatusCode);
        using var noCloseCsrf = await SendAsync(client, HttpMethod.Put, $"{combatPath}/status",
            new { status = "completed" }, etag: GetTag(created));
        Assert.Equal(HttpStatusCode.BadRequest, noCloseCsrf.StatusCode);

        var updatedStatistics = new CombatStatistics(9, -1, 21, 9, 18, 4, -2, 0);
        using var edited = await SendAsync(client, HttpMethod.Put, monsterPath,
            new { name = "Späher", statistics = updatedStatistics, attackSequences = Array.Empty<AttackSequence>() }, csrf, GetTag(archived));
        edited.EnsureSuccessStatusCode();
        using var refreshed = await client.GetAsync(path);
        prepared = await ReadEncounterAsync(refreshed);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(GetTag(created), GetTag(reopened));
        Assert.Equal(JsonSerializer.Serialize(first), JsonSerializer.Serialize(await ReadCombatAsync(reopened)));

        using var completed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/status", new { status = "completed" }, csrf, GetTag(reopened));
        var closed = await ReadCombatAsync(completed);
        Assert.Equal("completed", closed.Status);
        Assert.NotNull(closed.ClosedAt);
        using var replayed = await SendAsync(client, HttpMethod.Post, historyPath, start, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.OK, replayed.StatusCode);
        Assert.Equal(JsonSerializer.Serialize(closed), JsonSerializer.Serialize(await ReadCombatAsync(replayed)));
        using var reverse = await SendAsync(client, HttpMethod.Put, $"{combatPath}/status", new { status = "aborted" }, csrf, GetTag(completed));
        Assert.Equal(HttpStatusCode.Conflict, reverse.StatusCode);

        using var again = await SendAsync(client, HttpMethod.Post, historyPath, new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.Created, again.StatusCode);
        var second = await ReadCombatAsync(again);
        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(4, second.Participants.Length);
        Assert.Empty(first.Participants.Select(entry => entry.Id).Intersect(second.Participants.Select(entry => entry.Id)));
        Assert.Equal(("Wache", 12, 0), (second.Participants[1].Name, second.Participants[1].CurrentHitPoints, second.Participants[1].TemporaryHitPoints));
        Assert.Equal(("Späher", 9, 21), (second.Participants[2].Name, second.Participants[2].CurrentHitPoints, second.Participants[2].Statistics.ArmorClass));
        Assert.Empty(second.Participants[2].AttackSequences);
        using var aborted = await SendAsync(client, HttpMethod.Put, $"/api/combats/{second.Id}/status",
            new { status = "aborted" }, csrf, GetTag(again));
        Assert.Equal("aborted", (await ReadCombatAsync(aborted)).Status);

        using var thirdStart = await SendAsync(client, HttpMethod.Post, historyPath, new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.Created, thirdStart.StatusCode);
        var third = await ReadCombatAsync(thirdStart);
        var summaries = await client.GetFromJsonAsync<CombatSummary[]>(historyPath);
        Assert.Equal(3, summaries!.Length);
        Assert.Contains(new CombatSummary(first.Id, "completed"), summaries!);
        Assert.Contains(new CombatSummary(second.Id, "aborted"), summaries!);
        Assert.Contains(new CombatSummary(third.Id, "active"), summaries!);
    }

    [PostgreSqlFact]
    public async Task CombatStartRejectsInvalidInputAndSerializesConcurrentStarts()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "At the bridge", csrf);
        var startPath = $"{path}/combats";
        var start = new { requestId = Guid.NewGuid() };
        using var emptyEncounter = await SendAsync(client, HttpMethod.Post, startPath, start, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, emptyEncounter.StatusCode);
        var emptyTag = prepared.Tag;
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        var participantId = prepared.Detail.Participants[0].Id;
        using var noCsrf = await SendAsync(client, HttpMethod.Post, startPath, start, etag: prepared.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var stale = await SendAsync(client, HttpMethod.Post, startPath, start, csrf, emptyTag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var missingVersion = await SendAsync(client, HttpMethod.Post, startPath, start, csrf);
        Assert.Equal((HttpStatusCode)428, missingVersion.StatusCode);

        var selection = new { participantId, currentHitPoints = 1, temporaryHitPoints = 0 };
        foreach (var choices in new[]
        {
            new[] { selection, selection },
            new[] { selection with { participantId = Guid.NewGuid() } },
            new[] { selection with { currentHitPoints = 25 } },
            new[] { selection with { temporaryHitPoints = -1 } }
        })
        {
            using var invalid = await SendAsync(client, HttpMethod.Post, startPath,
                new { start.requestId, participants = choices }, csrf, prepared.Tag);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        Assert.Empty((await client.GetFromJsonAsync<CombatSummary[]>(startPath))!);

        var responses = await Task.WhenAll(
            SendAsync(client, HttpMethod.Post, startPath, start, csrf, prepared.Tag),
            SendAsync(client, HttpMethod.Post, startPath, new { requestId = Guid.NewGuid() }, csrf, prepared.Tag));
        using var created = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Created);
        using var conflict = Assert.Single(responses, response => response.StatusCode == HttpStatusCode.Conflict);
        var combat = await ReadCombatAsync(created);
        var running = Assert.IsType<ExistingCombat>(await conflict.Content.ReadFromJsonAsync<ExistingCombat>());
        Assert.Equal(new ExistingCombat("combatAlreadyStarted", combat.Id), running);
        Assert.Equal(new CombatSummary(combat.Id, "active"), Assert.Single((await client.GetFromJsonAsync<CombatSummary[]>(startPath))!));

        var statusPath = $"/api/combats/{combat.Id}/status";
        var changes = await Task.WhenAll(
            SendAsync(client, HttpMethod.Put, statusPath, new { status = "completed" }, csrf, GetTag(created)),
            SendAsync(client, HttpMethod.Put, statusPath, new { status = "aborted" }, csrf, GetTag(created)));
        using var successful = Assert.Single(changes, response => response.StatusCode == HttpStatusCode.OK);
        using var failed = Assert.Single(changes, response => response.StatusCode == HttpStatusCode.PreconditionFailed);
        Assert.Equal((await ReadCombatAsync(successful)).Status, Assert.Single((await client.GetFromJsonAsync<CombatSummary[]>(startPath))!).Status);
    }

    private static async Task<SavedCombat> ReadCombatAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        return Assert.IsType<SavedCombat>(await response.Content.ReadFromJsonAsync<SavedCombat>());
    }

    private sealed record SavedCombat(Guid Id, Guid SourceEncounterId, string Name, string Status, DateTimeOffset StartedAt,
        DateTimeOffset? ClosedAt, SavedCombatant[] Participants, SavedInitiative? Initiative, SavedTurn? Turn);
    private sealed record SavedTurn(int Round, Guid ActiveCombatantId, Guid[] Order, Guid[] EligibleCombatantIds, bool CanGoBack,
        Dictionary<Guid, WaitingTurn>? Waiting, Dictionary<Guid, long>? ChangedInitiative, bool IsInterrupting);
    private sealed record SavedInitiative(InitiativeEntry[] NpcRolls, DateTimeOffset? ConfirmedAt, InitiativeEntry[]? Order);
    private sealed record SavedCombatant(Guid Id, Guid SourceParticipantId, Guid SourceTemplateId, string Kind, int Number,
        string Color, string Name, CombatStatistics Statistics, int CurrentHitPoints, int TemporaryHitPoints, AttackSequence[] AttackSequences);
    private sealed record CombatSummary(Guid Id, string Status);
    private sealed record ExistingCombat(string Code, Guid CombatId);
}
