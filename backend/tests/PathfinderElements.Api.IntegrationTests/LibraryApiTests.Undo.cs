using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using PathfinderElements.Api.Persistence;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task UndoesOnlyTheLatestCommandAndRestoresWaitingTurnsAndHitPointsExactly()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new
        {
            requestId = Guid.NewGuid(),
            participants = new[] { new { participantId = prepared.Detail.Participants[1].Id, currentHitPoints = 2, temporaryHitPoints = 3 } }
        }, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{combat.Id}";
        var commandUrl = $"{combatPath}/turn-commands";
        var first = combat.Participants[0].Id;
        var second = combat.Participants[1].Id;
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(),
            characters = new[] { new { combatantId = first, result = 20 }, new { combatantId = second, result = -2 } }
        }, csrf, GetTag(started));

        var ready = new { requestId = Guid.NewGuid(), action = "ready", actionDescription = "Move", trigger = "Door opens" };
        var (waiting, waitingTag) = await ApplyTurnAsync(client, commandUrl, ready, csrf, GetTag(confirmed));
        var trigger = new { requestId = Guid.NewGuid(), action = "triggerReady", combatantId = first };
        var (interrupted, interruptedTag) = await ApplyTurnAsync(client, commandUrl, trigger, csrf, waitingTag);
        Assert.True(interrupted.Turn!.IsInterrupting);
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var commands = log.GetProperty("entries").EnumerateArray().ToArray();
        Assert.True(commands[0].GetProperty("canUndo").GetBoolean());
        Assert.False(commands[1].GetProperty("canUndo").GetBoolean());
        var triggerSequence = commands[0].GetProperty("sequence").GetString()!;
        var readySequence = commands[1].GetProperty("sequence").GetString()!;
        var undo = new { requestId = Guid.NewGuid(), action = "undo", undoSequence = triggerSequence };

        using var foreign = await SendAsync(otherClient, HttpMethod.Post, commandUrl, undo, otherCsrf, interruptedTag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var stale = await SendAsync(client, HttpMethod.Post, commandUrl, undo, csrf, waitingTag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var olderCommand = await SendAsync(client, HttpMethod.Post, commandUrl, undo with { undoSequence = readySequence }, csrf, interruptedTag);
        Assert.Equal(HttpStatusCode.Conflict, olderCommand.StatusCode);

        var (restored, restoredTag) = await ApplyTurnAsync(client, commandUrl, undo, csrf, interruptedTag);
        Assert.Equal(JsonSerializer.Serialize(waiting.Turn), JsonSerializer.Serialize(restored.Turn));
        Assert.Equal(JsonSerializer.Serialize(waiting.Initiative), JsonSerializer.Serialize(restored.Initiative));
        using var repeatedUndo = await SendAsync(client, HttpMethod.Post, commandUrl,
            undo with { requestId = Guid.NewGuid(), undoSequence = readySequence }, csrf, restoredTag);
        Assert.Equal(HttpStatusCode.Conflict, repeatedUndo.StatusCode);
        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        Assert.All(log.GetProperty("entries").EnumerateArray(), entry => Assert.False(entry.GetProperty("canUndo").GetBoolean()));

        var (_, triggeredAgainTag) = await ApplyTurnAsync(client, commandUrl, trigger with { requestId = Guid.NewGuid() }, csrf, restoredTag);
        var damage = new { requestId = Guid.NewGuid(), action = "playerDamage", combatantId = second, amount = 8 };
        var (damaged, damagedTag) = await ApplyTurnAsync(client, commandUrl, damage, csrf, triggeredAgainTag);
        Assert.Equal((-3, 0), (damaged.Participants[1].CurrentHitPoints, damaged.Participants[1].TemporaryHitPoints));
        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var damageSequence = log.GetProperty("entries")[0].GetProperty("sequence").GetString()!;
        var undoDamage = undo with { requestId = Guid.NewGuid(), undoSequence = damageSequence };
        var responses = await Task.WhenAll(SendAsync(client, HttpMethod.Post, commandUrl, undoDamage, csrf, damagedTag),
            SendAsync(client, HttpMethod.Post, commandUrl, undoDamage, csrf, damagedTag));
        foreach (var response in responses)
        {
            using (response)
            {
                var saved = await ReadCombatAsync(response);
                Assert.Equal((2, 3), (saved.Participants[1].CurrentHitPoints, saved.Participants[1].TemporaryHitPoints));
                Assert.True(saved.Turn!.IsInterrupting);
            }
        }

        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        commands = log.GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(6, commands.Length);
        Assert.Equal("undo", commands[0].GetProperty("action").GetString());
        Assert.Equal(damageSequence, commands[0].GetProperty("undoneSequence").GetString());
        Assert.Equal(damageSequence, commands[1].GetProperty("sequence").GetString());
        var reversed = commands[0].GetProperty("hitPoints");
        Assert.Equal((-3, 0, 2, 3), (reversed.GetProperty("beforeCurrent").GetInt32(), reversed.GetProperty("beforeTemporary").GetInt32(),
            reversed.GetProperty("afterCurrent").GetInt32(), reversed.GetProperty("afterTemporary").GetInt32()));
        using var reopened = await client.GetAsync(combatPath);
        var (resumed, resumedTag) = await ApplyTurnAsync(client, commandUrl, new { requestId = Guid.NewGuid(), action = "next" }, csrf, GetTag(reopened));
        Assert.Equal(second, resumed.Turn!.ActiveCombatantId);

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PathfinderDbContext>();
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE combat_turn_commands SET "change" = "change" - 'beforeTurn'
            WHERE combat_id = {combat.Id}
                AND sequence = (SELECT MAX(sequence) FROM combat_turn_commands WHERE combat_id = {combat.Id})
            """);
        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var legacy = log.GetProperty("entries")[0];
        Assert.False(legacy.GetProperty("canUndo").GetBoolean());
        using var missingSnapshot = await SendAsync(client, HttpMethod.Post, commandUrl,
            undo with { requestId = Guid.NewGuid(), undoSequence = legacy.GetProperty("sequence").GetString()! }, csrf, resumedTag);
        Assert.Equal(HttpStatusCode.Conflict, missingSnapshot.StatusCode);
    }
}
