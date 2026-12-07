using System.Net;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PathfinderElements.Api.Persistence;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task InitiativePersistsNpcRollsAndOnlyOneConfirmation()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (_, monster, _) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id, quantity = 2 }, prepared.Tag, csrf);
        var startBody = new { requestId = Guid.NewGuid() };
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", startBody, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{combat.Id}";
        var url = $"{combatPath}/initiative";
        var tag = GetTag(started);
        var draft = Assert.IsType<SavedInitiative>(combat.Initiative);
        Assert.Null(draft.Order);
        Assert.Null(draft.ConfirmedAt);
        Assert.Equal(combat.Participants.Skip(2).Select(participant => participant.Id), draft.NpcRolls.Select(entry => entry.CombatantId));
        Assert.All(draft.NpcRolls, entry =>
        {
            var dieRoll = Assert.IsType<int>(entry.DieRoll);
            Assert.InRange(dieRoll, 1, 20);
            Assert.Equal(Statistics.InitiativeModifier, entry.Modifier);
            Assert.Equal(dieRoll + entry.Modifier, entry.Result);
        });

        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(tag, GetTag(reopened));
        Assert.Equal(JsonSerializer.Serialize(draft), JsonSerializer.Serialize((await ReadCombatAsync(reopened)).Initiative));
        using var replayedStart = await SendAsync(client, HttpMethod.Post, $"{path}/combats", startBody, csrf, prepared.Tag);
        Assert.Equal(JsonSerializer.Serialize(draft), JsonSerializer.Serialize((await ReadCombatAsync(replayedStart)).Initiative));

        var characters = combat.Participants.Take(2).Select(participant => new { combatantId = participant.Id, result = -3 }).ToArray();
        var command = new { requestId = Guid.NewGuid(), characters };
        using var foreign = await SendAsync(otherClient, HttpMethod.Put, url, command, otherCsrf, tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var noCsrf = await SendAsync(client, HttpMethod.Put, url, command, etag: tag);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var noTag = await SendAsync(client, HttpMethod.Put, url, command, csrf);
        Assert.Equal((HttpStatusCode)428, noTag.StatusCode);

        foreach (var invalid in new[]
        {
            characters[..1],
            new[] { characters[0], characters[0] },
            new[] { characters[0], characters[1] with { combatantId = combat.Participants[2].Id } }
        })
        {
            using var invalidResponse = await SendAsync(client, HttpMethod.Put, url, command with { characters = invalid }, csrf, tag);
            Assert.Equal(HttpStatusCode.BadRequest, invalidResponse.StatusCode);
        }
        using var missingResult = await SendAsync(client, HttpMethod.Put, url,
            new { command.requestId, characters = characters.Select(character => new { character.combatantId }) }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, missingResult.StatusCode);

        var responses = await Task.WhenAll(
            SendAsync(client, HttpMethod.Put, url, command, csrf, tag),
            SendAsync(client, HttpMethod.Put, url, command, csrf, tag));
        using var first = responses[0];
        using var second = responses[1];
        var confirmed = Assert.IsType<SavedInitiative>((await ReadCombatAsync(first)).Initiative);
        Assert.NotEqual(tag, GetTag(first));
        Assert.Equal(GetTag(first), GetTag(second));
        Assert.Equal(JsonSerializer.Serialize(confirmed), JsonSerializer.Serialize((await ReadCombatAsync(second)).Initiative));
        Assert.NotNull(confirmed.ConfirmedAt);
        var order = Assert.IsType<Combats.InitiativeEntry[]>(confirmed.Order);
        Assert.Equal(4, order.Select(entry => entry.CombatantId).Distinct().Count());
        Assert.Equal(draft.NpcRolls.Select(entry => (entry.CombatantId, entry.DieRoll, entry.Result)).OrderBy(entry => entry.CombatantId),
            order.Take(2).Select(entry => (entry.CombatantId, entry.DieRoll, entry.Result)).OrderBy(entry => entry.CombatantId));
        Assert.All(order.Skip(2), entry =>
        {
            Assert.Equal(-3, entry.Result);
            Assert.Null(entry.DieRoll);
            Assert.NotEmpty(entry.DecidingRolls);
        });

        var competingCommand = command with { requestId = Guid.NewGuid() };
        using var stale = await SendAsync(client, HttpMethod.Put, url, competingCommand, csrf, tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var overwrite = await SendAsync(client, HttpMethod.Put, url, competingCommand, csrf, GetTag(first));
        Assert.Equal(HttpStatusCode.Conflict, overwrite.StatusCode);

        using var closed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/status", new { status = "completed" }, csrf, GetTag(first));
        Assert.Equal(JsonSerializer.Serialize(confirmed), JsonSerializer.Serialize((await ReadCombatAsync(closed)).Initiative));
        using var fresh = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var newCombat = await ReadCombatAsync(fresh);
        var newState = Assert.IsType<SavedInitiative>(newCombat.Initiative);
        Assert.Null(newState.Order);
        Assert.Empty(newState.NpcRolls.Select(entry => entry.CombatantId).Intersect(draft.NpcRolls.Select(entry => entry.CombatantId)));

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PathfinderDbContext>();
        await database.Database.ExecuteSqlInterpolatedAsync($"UPDATE combats SET initiative = NULL WHERE id = {newCombat.Id}");
        using var legacy = await client.GetAsync($"/api/combats/{newCombat.Id}");
        Assert.Null((await ReadCombatAsync(legacy)).Initiative);
        using var initialized = await SendAsync(client, HttpMethod.Put, $"/api/combats/{newCombat.Id}/initiative", new
        {
            requestId = Guid.NewGuid(),
            characters = newCombat.Participants.Take(2).Select(participant => new { combatantId = participant.Id, result = 0 }).ToArray()
        }, csrf, GetTag(legacy));
        var initializedState = Assert.IsType<SavedInitiative>((await ReadCombatAsync(initialized)).Initiative);
        Assert.Equal(2, initializedState.NpcRolls.Length);
        Assert.Equal(4, initializedState.Order!.Length);
    }
}
