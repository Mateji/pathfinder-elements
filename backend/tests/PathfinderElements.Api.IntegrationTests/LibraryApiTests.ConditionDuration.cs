using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task ExpiresConditionsSeparatelyAtTurnStartAndTurnEndAndUndoesTheExpiry()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (_, monster, _) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var initial = await ReadCombatAsync(started);
        var first = initial.Participants[0].Id;
        var second = initial.Participants[1].Id;
        var target = initial.Participants[2].Id;
        var combatPath = $"/api/combats/{initial.Id}";
        var commands = $"{combatPath}/turn-commands";
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(),
            characters = new[] { new { combatantId = first, result = 100 }, new { combatantId = second, result = 90 } }
        }, csrf, GetTag(started));
        confirmed.EnsureSuccessStatusCode();
        var action = new
        {
            requestId = Guid.NewGuid(), action = "playerAction", combatantId = target, condition = "shaken",
            conditionDuration = new { rounds = 1, combatantId = first, boundary = "turnStart" }
        };
        foreach (var duration in new[]
        {
            action.conditionDuration with { rounds = 0 },
            action.conditionDuration with { rounds = int.MaxValue },
            action.conditionDuration with { combatantId = Guid.NewGuid() },
            action.conditionDuration with { boundary = "any" }
        })
        {
            using var invalid = await SendAsync(client, HttpMethod.Post, commands,
                action with { conditionDuration = duration }, csrf, GetTag(confirmed));
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        var (_, tag) = await ApplyTurnAsync(client, commands, action, csrf, GetTag(confirmed));
        (_, tag) = await ApplyTurnAsync(client, commands, action with
        {
            requestId = Guid.NewGuid(), condition = "sickened",
            conditionDuration = new { rounds = 1, combatantId = second, boundary = "turnEnd" }
        }, csrf, tag);
        (_, tag) = await ApplyTurnAsync(client, commands, new
        {
            requestId = Guid.NewGuid(), action = "playerAction", combatantId = second, condition = "shaken"
        }, csrf, tag);
        var snapshot = await client.GetFromJsonAsync<JsonElement>(combatPath);
        var applied = snapshot.GetProperty("participants")[2].GetProperty("conditions");
        var expiry = applied[0].GetProperty("expiry");
        Assert.Equal((2, first, "turnStart"), (expiry.GetProperty("earliestRound").GetInt32(),
            expiry.GetProperty("combatantId").GetGuid(), expiry.GetProperty("boundary").GetString()));

        (_, tag) = await ApplyTurnAsync(client, commands, new { requestId = Guid.NewGuid(), action = "next" }, csrf, tag);
        (_, tag) = await ApplyTurnAsync(client, commands, new { requestId = Guid.NewGuid(), action = "next" }, csrf, tag);
        var next = new { requestId = Guid.NewGuid(), action = "next" };
        var attempts = await Task.WhenAll(ApplyTurnAsync(client, commands, next, csrf, tag),
            ApplyTurnAsync(client, commands, next, csrf, tag));
        Assert.Equal(attempts[0].Tag, attempts[1].Tag);
        Assert.Equal((2, first), (attempts[0].Combat.Turn!.Round, attempts[0].Combat.Turn!.ActiveCombatantId));
        snapshot = await client.GetFromJsonAsync<JsonElement>(combatPath);
        Assert.Equal("sickened", Assert.Single(snapshot.GetProperty("participants")[2].GetProperty("conditions").EnumerateArray())
            .GetProperty("kind").GetString());
        Assert.Equal(-2, snapshot.GetProperty("effectiveSavingThrows").GetProperty(target.ToString()).GetProperty("conditionPenalty").GetInt32());
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var latest = log.GetProperty("entries")[0];
        Assert.Equal(target, latest.GetProperty("expiredConditions")[0].GetProperty("targetId").GetGuid());
        Assert.Equal("shaken", latest.GetProperty("expiredConditions")[0].GetProperty("conditions")[0].GetProperty("kind").GetString());
        var (restored, restoredTag) = await ApplyTurnAsync(client, commands, new
        {
            requestId = Guid.NewGuid(), action = "undo", undoSequence = latest.GetProperty("sequence").GetString()
        }, csrf, attempts[0].Tag);
        Assert.Equal((1, target), (restored.Turn!.Round, restored.Turn!.ActiveCombatantId));
        snapshot = await client.GetFromJsonAsync<JsonElement>(combatPath);
        Assert.True(JsonElement.DeepEquals(applied, snapshot.GetProperty("participants")[2].GetProperty("conditions")));

        (_, tag) = await ApplyTurnAsync(client, commands, next with { requestId = Guid.NewGuid() }, csrf, restoredTag);
        var jump = new { requestId = Guid.NewGuid(), action = "jump", combatantId = target };
        (_, tag) = await ApplyTurnAsync(client, commands, jump, csrf, tag);
        snapshot = await client.GetFromJsonAsync<JsonElement>(combatPath);
        Assert.Equal("sickened", Assert.Single(snapshot.GetProperty("participants")[2].GetProperty("conditions").EnumerateArray())
            .GetProperty("kind").GetString());
        (_, tag) = await ApplyTurnAsync(client, commands, jump with { requestId = Guid.NewGuid(), combatantId = second }, csrf, tag);
        snapshot = await client.GetFromJsonAsync<JsonElement>(combatPath);
        Assert.Equal("sickened", Assert.Single(snapshot.GetProperty("participants")[2].GetProperty("conditions").EnumerateArray())
            .GetProperty("kind").GetString());
        (_, tag) = await ApplyTurnAsync(client, commands, next with { requestId = Guid.NewGuid() }, csrf, tag);
        snapshot = await client.GetFromJsonAsync<JsonElement>(combatPath);
        Assert.Empty(snapshot.GetProperty("participants")[2].GetProperty("conditions").EnumerateArray());
        Assert.Equal("shaken", Assert.Single(snapshot.GetProperty("participants")[1].GetProperty("conditions").EnumerateArray())
            .GetProperty("kind").GetString());
    }
}
