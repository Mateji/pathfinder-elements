using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task RecordsPlayerDamageForTheActiveCharacterAndSelectedTargetOnlyOnce()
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
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id, quantity = 2 }, prepared.Tag, csrf);
        var start = new
        {
            requestId = Guid.NewGuid(),
            participants = new[] { new { participantId = prepared.Detail.Participants[2].Id, currentHitPoints = 2, temporaryHitPoints = 3 } }
        };
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", start, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{combat.Id}";
        var url = $"{combatPath}/turn-commands";
        var actor = combat.Participants[0].Id;
        var target = combat.Participants[2].Id;
        var command = new { requestId = Guid.NewGuid(), action = "playerDamage", combatantId = target, amount = 8 };
        using var premature = await SendAsync(client, HttpMethod.Post, url, command, csrf, GetTag(started));
        Assert.Equal(HttpStatusCode.Conflict, premature.StatusCode);

        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative",
            new { requestId = Guid.NewGuid(), characters = new[] { new { combatantId = actor, result = 100 } } }, csrf, GetTag(started));
        var tag = GetTag(confirmed);
        using var foreign = await SendAsync(otherClient, HttpMethod.Post, url, command, otherCsrf, tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var noCsrf = await SendAsync(client, HttpMethod.Post, url, command, etag: tag);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        foreach (var invalid in new[]
        {
            command with { combatantId = Guid.NewGuid() },
            command with { combatantId = actor },
            command with { amount = 0 }
        })
        {
            using var rejected = await SendAsync(client, HttpMethod.Post, url, invalid, csrf, tag);
            Assert.Equal(HttpStatusCode.BadRequest, rejected.StatusCode);
        }

        var responses = await Task.WhenAll(SendAsync(client, HttpMethod.Post, url, command, csrf, tag),
            SendAsync(client, HttpMethod.Post, url, command, csrf, tag));
        foreach (var response in responses)
        {
            using (response)
            {
                var saved = await ReadCombatAsync(response);
                Assert.Equal(actor, saved.Turn!.ActiveCombatantId);
                Assert.Equal(1, saved.Turn.Round);
                Assert.Equal(combat.Participants[1].CurrentHitPoints, saved.Participants[1].CurrentHitPoints);
                Assert.Equal((-3, 0), (saved.Participants[2].CurrentHitPoints, saved.Participants[2].TemporaryHitPoints));
            }
        }
        using var stale = await SendAsync(client, HttpMethod.Post, url, command with { requestId = Guid.NewGuid() }, csrf, tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);

        using var loaded = await client.GetAsync(combatPath);
        var persistedTarget = (await ReadCombatAsync(loaded)).Participants[2];
        Assert.Equal((target, -3, 0), (persistedTarget.Id, persistedTarget.CurrentHitPoints, persistedTarget.TemporaryHitPoints));
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entry = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.Equal("playerDamage", entry.GetProperty("action").GetString());
        Assert.Equal(actor, entry.GetProperty("beforeCombatantId").GetGuid());
        Assert.Equal(target, entry.GetProperty("target").GetGuid());
        Assert.Equal(8, entry.GetProperty("hitPoints").GetProperty("amount").GetInt32());

        using var next = await SendAsync(client, HttpMethod.Post, url,
            new { requestId = Guid.NewGuid(), action = "next" }, csrf, GetTag(loaded));
        Assert.NotEqual(actor, (await ReadCombatAsync(next)).Turn!.ActiveCombatantId);
        using var npcAttempt = await SendAsync(client, HttpMethod.Post, url, command with
        {
            requestId = Guid.NewGuid(), combatantId = actor
        }, csrf, GetTag(next));
        Assert.Equal(HttpStatusCode.BadRequest, npcAttempt.StatusCode);
    }

    [PostgreSqlFact]
    public async Task PersistsConfirmedDamageOnceWithTheTargetAndBothHitPointPools()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, monster, _) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id, quantity = 2 }, prepared.Tag, csrf);
        var start = new { requestId = Guid.NewGuid(), participants = new[] {
            new { participantId = prepared.Detail.Participants[1].Id, currentHitPoints = 2, temporaryHitPoints = 3 }
        } };
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", start, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{combat.Id}";
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative",
            new { requestId = Guid.NewGuid(), characters = Array.Empty<object>() }, csrf, GetTag(started));
        var target = combat.Participants[1].Id;
        var command = new { requestId = Guid.NewGuid(), action = "hitPoints", combatantId = target, operation = "damage", amount = 8 };
        var url = $"{combatPath}/turn-commands";
        var tag = GetTag(confirmed);
        var responses = await Task.WhenAll(SendAsync(client, HttpMethod.Post, url, command, csrf, tag),
            SendAsync(client, HttpMethod.Post, url, command, csrf, tag));
        foreach (var response in responses)
        {
            using (response)
            {
                var saved = await ReadCombatAsync(response);
                Assert.Equal(-3, saved.Participants[1].CurrentHitPoints);
            }
        }
        using var stale = await SendAsync(client, HttpMethod.Post, url, command with { requestId = Guid.NewGuid() }, csrf, tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var loaded = await client.GetAsync(combatPath);
        var participants = (await ReadCombatAsync(loaded)).Participants;
        Assert.Equal((target, -3, 0), (participants[1].Id, participants[1].CurrentHitPoints, participants[1].TemporaryHitPoints));
        Assert.Equal(combat.Participants[0].CurrentHitPoints, participants[0].CurrentHitPoints);
        using var invalid = await SendAsync(client, HttpMethod.Post, url,
            command with { requestId = Guid.NewGuid(), amount = -1 }, csrf, GetTag(loaded));
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entry = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.Equal(target, entry.GetProperty("target").GetGuid());
        var change = entry.GetProperty("hitPoints");
        Assert.Equal((2, 3, -3, 0), (change.GetProperty("beforeCurrent").GetInt32(), change.GetProperty("beforeTemporary").GetInt32(),
            change.GetProperty("afterCurrent").GetInt32(), change.GetProperty("afterTemporary").GetInt32()));
    }
}
