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
    public async Task PlayerDamageAndConditionAreAppliedAndUndoneTogether()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (_, monster, _) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new
        {
            requestId = Guid.NewGuid(),
            participants = new[] { new { participantId = prepared.Detail.Participants[1].Id, currentHitPoints = 2, temporaryHitPoints = 3 } }
        }, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var actor = combat.Participants[0].Id;
        var target = combat.Participants[1].Id;
        var combatPath = $"/api/combats/{combat.Id}";
        var commandUrl = $"{combatPath}/turn-commands";
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(), characters = new[] { new { combatantId = actor, result = 100 } }
        }, csrf, GetTag(started));
        confirmed.EnsureSuccessStatusCode();
        var initial = await confirmed.Content.ReadFromJsonAsync<JsonElement>();
        var kinds = initial.GetProperty("conditionKinds").EnumerateArray().Select(entry => entry.GetString()).ToHashSet();
        Assert.Equal(30, kinds.Count);
        Assert.Contains("stunned", kinds);
        Assert.Contains("broken", kinds);
        Assert.DoesNotContain("dead", kinds);
        var command = new { requestId = Guid.NewGuid(), action = "playerAction", combatantId = target, condition = "shaken", amount = 8 };
        var tag = GetTag(confirmed);
        using var invalid = await SendAsync(client, HttpMethod.Post, commandUrl, command with { condition = "unsupported" }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var badAmount = await SendAsync(client, HttpMethod.Post, commandUrl, command with { amount = -1 }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, badAmount.StatusCode);

        var responses = await Task.WhenAll(SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag),
            SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag));
        using var applied = responses[0];
        using var replayed = responses[1];
        Assert.Equal(HttpStatusCode.OK, applied.StatusCode);
        Assert.Equal(HttpStatusCode.OK, replayed.StatusCode);
        Assert.Equal(GetTag(applied), GetTag(replayed));

        using var reopened = await client.GetAsync(combatPath);
        var savedCombat = await reopened.Content.ReadFromJsonAsync<JsonElement>();
        var saved = savedCombat.GetProperty("participants")[1];
        Assert.Equal((-3, 0), (saved.GetProperty("currentHitPoints").GetInt32(), saved.GetProperty("temporaryHitPoints").GetInt32()));
        Assert.Equal("shaken", Assert.Single(saved.GetProperty("conditions").EnumerateArray()).GetProperty("kind").GetString());
        Assert.Equal(Statistics.FortitudeSave, saved.GetProperty("statistics").GetProperty("fortitudeSave").GetInt32());
        var effective = savedCombat.GetProperty("effectiveSavingThrows").GetProperty(target.ToString());
        Assert.Equal((Statistics.FortitudeSave - 2, Statistics.ReflexSave - 2, Statistics.WillSave - 2, -2),
            (effective.GetProperty("fortitudeSave").GetInt32(), effective.GetProperty("reflexSave").GetInt32(),
                effective.GetProperty("willSave").GetInt32(), effective.GetProperty("conditionPenalty").GetInt32()));
        using var duplicate = await SendAsync(client, HttpMethod.Post, commandUrl, command with { requestId = Guid.NewGuid() }, csrf, GetTag(reopened));
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entry = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.Equal("playerAction", entry.GetProperty("action").GetString());
        Assert.Equal(actor, entry.GetProperty("beforeCombatantId").GetGuid());
        Assert.Equal(target, entry.GetProperty("target").GetGuid());
        Assert.True(entry.GetProperty("condition").GetProperty("isApplied").GetBoolean());
        Assert.Equal(8, entry.GetProperty("hitPoints").GetProperty("amount").GetInt32());

        using var undone = await SendAsync(client, HttpMethod.Post, commandUrl, new
        {
            requestId = Guid.NewGuid(), action = "undo", undoSequence = entry.GetProperty("sequence").GetString()
        }, csrf, GetTag(reopened));
        Assert.Equal(HttpStatusCode.OK, undone.StatusCode);
        var restoredCombat = await undone.Content.ReadFromJsonAsync<JsonElement>();
        var restored = restoredCombat.GetProperty("participants")[1];
        Assert.Equal((2, 3), (restored.GetProperty("currentHitPoints").GetInt32(), restored.GetProperty("temporaryHitPoints").GetInt32()));
        Assert.Equal(JsonValueKind.Null, restored.GetProperty("conditions").ValueKind);
        Assert.Equal(0, restoredCombat.GetProperty("effectiveSavingThrows").GetProperty(target.ToString()).GetProperty("conditionPenalty").GetInt32());

        using var conditionOnly = await SendAsync(client, HttpMethod.Post, commandUrl, new
        {
            requestId = Guid.NewGuid(), action = "playerAction", combatantId = target, condition = "sickened"
        }, csrf, GetTag(undone));
        Assert.Equal(HttpStatusCode.OK, conditionOnly.StatusCode);
        var affected = (await conditionOnly.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("participants")[1];
        Assert.Equal("sickened", Assert.Single(affected.GetProperty("conditions").EnumerateArray()).GetProperty("kind").GetString());
        Assert.Equal((2, 3), (affected.GetProperty("currentHitPoints").GetInt32(), affected.GetProperty("temporaryHitPoints").GetInt32()));
    }

    [PostgreSqlFact]
    public async Task GmCanApplyAConditionToTheActiveFigureAndUndoTheArmorChange()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var target = combat.Participants[0];
        var combatPath = $"/api/combats/{combat.Id}";
        var commandUrl = $"{combatPath}/turn-commands";
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(), characters = new[] { new { combatantId = target.Id, result = 20 } }
        }, csrf, GetTag(started));
        var tag = GetTag(confirmed);
        var command = new { requestId = Guid.NewGuid(), action = "applyCondition", combatantId = target.Id, condition = "stunned" };
        using var rejected = await SendAsync(client, HttpMethod.Post, commandUrl, command with { condition = "dead" }, csrf, tag);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        using var applied = await SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag);
        applied.EnsureSuccessStatusCode();
        using var replayed = await SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag);
        Assert.Equal(GetTag(applied), GetTag(replayed));
        var saved = await client.GetFromJsonAsync<JsonElement>(combatPath);
        Assert.Equal(Statistics.FlatFootedArmorClass - 2, saved.GetProperty("effectiveArmorClass")
            .GetProperty(target.Id.ToString()).GetProperty("armorClass").GetInt64());
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entry = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.Equal("applyCondition", entry.GetProperty("action").GetString());
        using var undo = await SendAsync(client, HttpMethod.Post, commandUrl, new
        {
            requestId = Guid.NewGuid(), action = "undo", undoSequence = entry.GetProperty("sequence").GetString()
        }, csrf, GetTag(applied));
        undo.EnsureSuccessStatusCode();
        var restored = await undo.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(Statistics.ArmorClass, restored.GetProperty("effectiveArmorClass")
            .GetProperty(target.Id.ToString()).GetProperty("armorClass").GetInt64());
    }

    [PostgreSqlFact]
    public async Task RemovingAnExistingConditionCanBeUndoneWithoutChangingHitPoints()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var target = combat.Participants[0];
        var combatPath = $"/api/combats/{combat.Id}";
        var commandUrl = $"{combatPath}/turn-commands";
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(), characters = new[] { new { combatantId = target.Id, result = 20 } }
        }, csrf, GetTag(started));
        var tag = GetTag(confirmed);
        const string kind = "synthetic-condition";
        var command = new { requestId = Guid.NewGuid(), action = "removeCondition", combatantId = target.Id, condition = kind };
        using var missing = await SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag);
        Assert.Equal(HttpStatusCode.Conflict, missing.StatusCode);

        await using var scope = factory.Services.CreateAsyncScope();
        var database = scope.ServiceProvider.GetRequiredService<PathfinderDbContext>();
        var storedConditions = JsonSerializer.Serialize(new[] { new { kind } });
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            UPDATE combats SET participants = jsonb_set(participants, ARRAY['0', 'conditions'], CAST({storedConditions} AS jsonb))
            WHERE id = {combat.Id}
            """);
        using var removed = await SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag);
        Assert.Equal(HttpStatusCode.OK, removed.StatusCode);
        var saved = await removed.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Empty(saved.GetProperty("participants")[0].GetProperty("conditions").EnumerateArray());

        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var removal = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.Equal("removeCondition", removal.GetProperty("action").GetString());
        Assert.False(removal.GetProperty("condition").GetProperty("isApplied").GetBoolean());
        using var restored = await SendAsync(client, HttpMethod.Post, commandUrl, new
        {
            requestId = Guid.NewGuid(), action = "undo", undoSequence = removal.GetProperty("sequence").GetString()
        }, csrf, GetTag(removed));
        Assert.Equal(HttpStatusCode.OK, restored.StatusCode);
        var after = (await restored.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("participants")[0];
        Assert.Equal(kind, Assert.Single(after.GetProperty("conditions").EnumerateArray()).GetProperty("kind").GetString());
        Assert.Equal(target.CurrentHitPoints, after.GetProperty("currentHitPoints").GetInt32());
        Assert.Equal(target.TemporaryHitPoints, after.GetProperty("temporaryHitPoints").GetInt32());
    }
}
