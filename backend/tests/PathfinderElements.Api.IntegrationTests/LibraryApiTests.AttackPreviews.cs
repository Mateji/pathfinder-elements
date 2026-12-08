using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task AttackPreviewUsesTheOwnedSnapshotAndLeavesItUnchanged()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        using var monsterCreated = await SendAsync(client, HttpMethod.Post, "/api/monsters",
            new { name = "Goblin", Statistics, attackSequences = ExampleSequences }, csrf);
        Assert.Equal(HttpStatusCode.Created, monsterCreated.StatusCode);
        var monster = Assert.IsType<Template>(await monsterCreated.Content.ReadFromJsonAsync<Template>());
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var combat = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{combat.Id}";
        var url = $"{combatPath}/attack-preview";
        var attacker = combat.Participants[0].Id;
        var target = combat.Participants[1].Id;
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(), characters = new[] { new { combatantId = target, result = -100 } }
        }, csrf, GetTag(started));
        var tag = GetTag(confirmed);
        var request = new { sequenceIndex = 0, targetCombatantId = target };

        using var foreign = await SendAsync(otherClient, HttpMethod.Post, url, request, otherCsrf, tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var missingCsrf = await SendAsync(client, HttpMethod.Post, url, request, etag: tag);
        Assert.Equal(HttpStatusCode.BadRequest, missingCsrf.StatusCode);
        using var stale = await SendAsync(client, HttpMethod.Post, url, request, csrf, GetTag(started));
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var invalid = await SendAsync(client, HttpMethod.Post, url, request with { sequenceIndex = int.MaxValue }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);

        using var preview = await SendAsync(client, HttpMethod.Post, url, request, csrf, tag);
        Assert.Equal(HttpStatusCode.OK, preview.StatusCode);
        var result = await preview.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(attacker, result.GetProperty("attackerId").GetGuid());
        Assert.Equal(target, result.GetProperty("targetId").GetGuid());
        Assert.Equal(ExampleSequences[0].Attacks.Select(step => step.Name),
            result.GetProperty("attacks").EnumerateArray().Select(step => step.GetProperty("name").GetString()!));

        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(tag, GetTag(reopened));
        var reloaded = await ReadCombatAsync(reopened);
        Assert.Equal(attacker, reloaded.Turn!.ActiveCombatantId);
        Assert.Equal(combat.Participants[1].CurrentHitPoints, reloaded.Participants[1].CurrentHitPoints);
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        Assert.Empty(log.GetProperty("entries").EnumerateArray());
    }
}
