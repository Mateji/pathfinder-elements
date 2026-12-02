using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Persistence;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task PersistsRoundsSurpriseAndManualOrderAndAppliesEachCommandOnce()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Wache", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        for (var index = 0; index < 4; index++)
        {
            prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        }

        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var initial = await ReadCombatAsync(started);
        Assert.Null(initial.Turn);
        var combatPath = $"/api/combats/{initial.Id}";
        var url = $"{combatPath}/turn-commands";
        var next = new { requestId = Guid.NewGuid(), action = "next" };
        using var noInitiative = await SendAsync(client, HttpMethod.Post, url, next, csrf, GetTag(started));
        Assert.Equal(HttpStatusCode.Conflict, noInitiative.StatusCode);

        var participants = initial.Participants.Select(participant => participant.Id).ToArray();
        var characters = participants.Select((combatantId, index) => new { combatantId, result = 30 - 10 * index }).ToArray();
        var confirmation = new { requestId = Guid.NewGuid(), characters, awareCombatantIds = new[] { participants[3], participants[1] } };
        using var invalidSurprise = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative",
            confirmation with { awareCombatantIds = [participants[0], participants[0]] }, csrf, GetTag(started));
        Assert.Equal(HttpStatusCode.BadRequest, invalidSurprise.StatusCode);
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", confirmation, csrf, GetTag(started));
        var current = await ReadCombatAsync(confirmed);
        var originalInitiative = JsonSerializer.Serialize(current.Initiative);
        var turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((0, participants[1], false), (turn.Round, turn.ActiveCombatantId, turn.CanGoBack));
        Assert.Equal(new[] { participants[1], participants[3] }, turn.EligibleCombatantIds);

        var tag = GetTag(confirmed);
        using var foreign = await SendAsync(otherClient, HttpMethod.Post, url, next, otherCsrf, tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var foreignLog = await otherClient.GetAsync($"{combatPath}/log");
        Assert.Equal(HttpStatusCode.NotFound, foreignLog.StatusCode);
        Assert.Empty((await otherClient.GetFromJsonAsync<CombatSummary[]>("/api/combats/active"))!);
        Assert.Contains(new CombatSummary(initial.Id, "active"), (await client.GetFromJsonAsync<CombatSummary[]>("/api/combats/active"))!);
        using var noCsrf = await SendAsync(client, HttpMethod.Post, url, next, etag: tag);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var missingVersion = await SendAsync(client, HttpMethod.Post, url, next, csrf);
        Assert.Equal((HttpStatusCode)428, missingVersion.StatusCode);
        using var excludedJump = await SendAsync(client, HttpMethod.Post, url,
            new { requestId = Guid.NewGuid(), action = "jump", combatantId = participants[2] }, csrf, tag);
        Assert.Equal(HttpStatusCode.Conflict, excludedJump.StatusCode);

        var requests = await Task.WhenAll(SendAsync(client, HttpMethod.Post, url, next, csrf, tag),
            SendAsync(client, HttpMethod.Post, url, next, csrf, tag));
        using var first = requests[0];
        using var replay = requests[1];
        Assert.Equal(HttpStatusCode.OK, first.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replay.StatusCode);
        Assert.Equal(GetTag(first), GetTag(replay));
        turn = Assert.IsType<SavedTurn>((await ReadCombatAsync(first)).Turn);
        Assert.Equal((0, participants[3]), (turn.Round, turn.ActiveCombatantId));
        using var stale = await SendAsync(client, HttpMethod.Post, url, next with { requestId = Guid.NewGuid() }, csrf, tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        (current, tag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "next" }, csrf, GetTag(first));
        turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((1, participants[0]), (turn.Round, turn.ActiveCombatantId));
        Assert.Equal(participants, turn.EligibleCombatantIds);
        (current, tag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "previous" }, csrf, tag);
        turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((0, participants[3]), (turn.Round, turn.ActiveCombatantId));
        (current, tag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "next" }, csrf, tag);
        (current, tag) = await ApplyTurnAsync(client, url,
            new { requestId = Guid.NewGuid(), action = "jump", combatantId = participants[3] }, csrf, tag);
        turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((1, participants[3]), (turn.Round, turn.ActiveCombatantId));
        (current, tag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "next" }, csrf, tag);
        turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((2, participants[0]), (turn.Round, turn.ActiveCombatantId));

        var changedOrder = new[] { participants[2], participants[3], participants[1], participants[0] };
        var reorder = new { requestId = Guid.NewGuid(), action = "reorder", order = changedOrder };
        using var invalidOrder = await SendAsync(client, HttpMethod.Post, url, reorder with { order = [.. participants.Take(3), participants[2]] }, csrf, tag);
        Assert.Equal(HttpStatusCode.Conflict, invalidOrder.StatusCode);
        (current, tag) = await ApplyTurnAsync(client, url, reorder, csrf, tag);
        turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((2, participants[0]), (turn.Round, turn.ActiveCombatantId));
        Assert.Equal(changedOrder, turn.Order);
        Assert.Equal(originalInitiative, JsonSerializer.Serialize(current.Initiative));
        (current, tag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "previous" }, csrf, tag);
        turn = Assert.IsType<SavedTurn>(current.Turn);
        Assert.Equal((2, participants[1]), (turn.Round, turn.ActiveCombatantId));
        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(tag, GetTag(reopened));
        Assert.Equal(JsonSerializer.Serialize(current), JsonSerializer.Serialize(await ReadCombatAsync(reopened)));

        using var closed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/status", new { status = "completed" }, csrf, tag);
        closed.EnsureSuccessStatusCode();
        using var afterClose = await SendAsync(client, HttpMethod.Post, url, next with { requestId = Guid.NewGuid() }, csrf, GetTag(closed));
        Assert.Equal(HttpStatusCode.Conflict, afterClose.StatusCode);
        using var replayAfterClose = await SendAsync(client, HttpMethod.Post, url, next, csrf, GetTag(first));
        Assert.Equal("completed", (await ReadCombatAsync(replayAfterClose)).Status);
        Assert.DoesNotContain(new CombatSummary(initial.Id, "active"), (await client.GetFromJsonAsync<CombatSummary[]>("/api/combats/active"))!);

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PathfinderDbContext>();
        var log = await database.CombatTurnCommands.Where(command => command.CombatId == initial.Id)
            .OrderBy(command => command.Sequence).ToArrayAsync();
        Assert.Equal(new[]
        {
            CombatTurnAction.Next, CombatTurnAction.Next, CombatTurnAction.Previous, CombatTurnAction.Next,
            CombatTurnAction.Jump, CombatTurnAction.Next, CombatTurnAction.Reorder, CombatTurnAction.Previous
        }, log.Select(command => command.Action));
        Assert.Equal((0, participants[1], 0, participants[3]),
            (log[0].Change.BeforeRound, log[0].Change.BeforeCombatantId, log[0].Change.AfterRound, log[0].Change.AfterCombatantId));
        Assert.Equal(participants, log[6].Change.BeforeOrder!.Value);
        Assert.Equal(changedOrder, log[6].Change.AfterOrder!.Value);
    }

    [PostgreSqlFact]
    public async Task PersistsReadyTriggerAndResumesTheInterruptedTurnAfterReload()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{combat.Id}";
        var url = $"{combatPath}/turn-commands";
        var first = combat.Participants[0].Id;
        var second = combat.Participants[1].Id;
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(),
            characters = new[] { new { combatantId = first, result = 20 }, new { combatantId = second, result = -2 } }
        }, csrf, GetTag(started));
        var originalInitiative = JsonSerializer.Serialize((await ReadCombatAsync(confirmed)).Initiative);
        using var invalid = await SendAsync(client, HttpMethod.Post, url, new { requestId = Guid.NewGuid(), action = "ready" }, csrf, GetTag(confirmed));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        var ready = new { requestId = Guid.NewGuid(), action = "ready", actionDescription = "Move", trigger = "Door opens" };
        var (armed, armedTag) = await ApplyTurnAsync(client, url, ready, csrf, GetTag(confirmed));
        Assert.Equal("Door opens", armed.Turn!.Waiting![first].Trigger);
        var trigger = new { requestId = Guid.NewGuid(), action = "triggerReady", combatantId = first };
        var (interrupted, interruptedTag) = await ApplyTurnAsync(client, url, trigger, csrf, armedTag);
        Assert.True(interrupted.Turn!.IsInterrupting);
        Assert.Equal(first, interrupted.Turn.ActiveCombatantId);
        Assert.Equal(-2, interrupted.Turn.ChangedInitiative![first]);
        using var reloaded = await client.GetAsync(combatPath);
        Assert.Equal(interruptedTag, GetTag(reloaded));
        Assert.True((await ReadCombatAsync(reloaded)).Turn!.IsInterrupting);
        var (resumed, resumedTag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "next" }, csrf, GetTag(reloaded));
        Assert.False(resumed.Turn!.IsInterrupting);
        Assert.Equal((1, second), (resumed.Turn.Round, resumed.Turn.ActiveCombatantId));
        Assert.Equal(originalInitiative, JsonSerializer.Serialize(resumed.Initiative));
        using var replayed = await SendAsync(client, HttpMethod.Post, url, trigger, csrf, armedTag);
        Assert.Equal(resumedTag, GetTag(replayed));
        Assert.Equal(second, (await ReadCombatAsync(replayed)).Turn!.ActiveCombatantId);

        for (var index = 0; index < 29; index++)
        {
            (_, resumedTag) = await ApplyTurnAsync(client, url, new { requestId = Guid.NewGuid(), action = "next" }, csrf, resumedTag);
        }
        var log = Assert.IsType<LogPage>(await client.GetFromJsonAsync<LogPage>($"{combatPath}/log"));
        Assert.Equal(30, log.Entries.Length);
        Assert.Equal(log.Entries[^1].Sequence, log.NextBefore);
        var older = Assert.IsType<LogPage>(await client.GetFromJsonAsync<LogPage>($"{combatPath}/log?before={log.NextBefore}"));
        Assert.Null(older.NextBefore);
        Assert.Equal(new[] { "triggerReady", "ready" }, older.Entries.Select(entry => entry.Action));
        Assert.Equal(-2, older.Entries[0].Initiative);
        Assert.Equal("Door opens", older.Entries[1].Trigger);
        Assert.Equal(32, log.Entries.Concat(older.Entries).Select(entry => entry.Sequence).Distinct().Count());
    }

    private static async Task<(SavedCombat Combat, string Tag)> ApplyTurnAsync(
        HttpClient client, string path, object command, string csrf, string etag)
    {
        using var response = await SendAsync(client, HttpMethod.Post, path, command, csrf, etag);
        var combat = await ReadCombatAsync(response);
        return (combat, GetTag(response));
    }

    private sealed record LogPage(LogEntry[] Entries, string? NextBefore);
    private sealed record LogEntry(string Sequence, string Action, string? Trigger, long? Initiative);
}
