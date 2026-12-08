using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task AttackReviewLeavesTheOwnedSnapshotUnchangedUntilTheReviewedDamageIsConfirmedOnce()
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
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new
        {
            requestId = Guid.NewGuid(),
            participants = new[] { new { participantId = prepared.Detail.Participants[1].Id, currentHitPoints = 2, temporaryHitPoints = 3 } }
        }, csrf, prepared.Tag);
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
        var previewToken = result.GetProperty("previewToken").GetString()!;
        var correction = new
        {
            request.sequenceIndex, request.targetCombatantId, previewToken,
            adjustments = new[] { new { attackIndex = 0, attackDie = 1, attackBonus = 100 } }
        };
        using var changedSequence = await SendAsync(client, HttpMethod.Post, url, correction with { sequenceIndex = 1 }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, changedSequence.StatusCode);
        using var adjusted = await SendAsync(client, HttpMethod.Post, url, correction, csrf, tag);
        Assert.Equal(HttpStatusCode.OK, adjusted.StatusCode);
        var adjustedResult = await adjusted.Content.ReadFromJsonAsync<JsonElement>();
        var adjustedSteps = adjustedResult.GetProperty("attacks");
        Assert.Equal("miss", adjustedSteps[0].GetProperty("outcome").GetString());
        Assert.Equal(100, adjustedSteps[0].GetProperty("attackBonus").GetInt32());
        Assert.Equal(result.GetProperty("attacks")[1].GetRawText(), adjustedSteps[1].GetRawText());
        var adjustedToken = adjustedResult.GetProperty("previewToken").GetString()!;

        var reviewUrl = $"{combatPath}/attack-review";
        var commandUrl = $"{combatPath}/turn-commands";
        using var noReview = await SendAsync(client, HttpMethod.Post, commandUrl,
            new { requestId = Guid.NewGuid(), action = "npcAttack", confirmationToken = previewToken }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, noReview.StatusCode);
        using var invalidReview = await SendAsync(client, HttpMethod.Post, reviewUrl, new { previewToken, amount = -1 }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, invalidReview.StatusCode);
        using var reviewed = await SendAsync(client, HttpMethod.Post, reviewUrl, new { previewToken = adjustedToken, amount = 8 }, csrf, tag);
        Assert.Equal(HttpStatusCode.OK, reviewed.StatusCode);
        var review = await reviewed.Content.ReadFromJsonAsync<JsonElement>();
        var projected = review.GetProperty("hitPoints");
        Assert.Equal((2, 3, -3, 0), (projected.GetProperty("beforeCurrent").GetInt32(), projected.GetProperty("beforeTemporary").GetInt32(),
            projected.GetProperty("afterCurrent").GetInt32(), projected.GetProperty("afterTemporary").GetInt32()));

        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(tag, GetTag(reopened));
        var reloaded = await ReadCombatAsync(reopened);
        Assert.Equal(attacker, reloaded.Turn!.ActiveCombatantId);
        Assert.Equal(combat.Participants[1].CurrentHitPoints, reloaded.Participants[1].CurrentHitPoints);
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        Assert.Empty(log.GetProperty("entries").EnumerateArray());

        var command = new { requestId = Guid.NewGuid(), action = "npcAttack", confirmationToken = review.GetProperty("confirmationToken").GetString() };
        var responses = await Task.WhenAll(SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag),
            SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag));
        foreach (var response in responses)
        {
            using (response)
            {
                var saved = await ReadCombatAsync(response);
                Assert.Equal((-3, 0), (saved.Participants[1].CurrentHitPoints, saved.Participants[1].TemporaryHitPoints));
                Assert.Equal(attacker, saved.Turn!.ActiveCombatantId);
            }
        }

        using var applied = await client.GetAsync(combatPath);
        var appliedTag = GetTag(applied);
        Assert.NotEqual(tag, appliedTag);
        using var reusedProof = await SendAsync(client, HttpMethod.Post, commandUrl, command with { requestId = Guid.NewGuid() }, csrf, appliedTag);
        Assert.Equal(HttpStatusCode.BadRequest, reusedProof.StatusCode);
        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entry = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.Equal("npcAttack", entry.GetProperty("action").GetString());
        Assert.Equal(attacker, entry.GetProperty("beforeCombatantId").GetGuid());
        Assert.Equal(target, entry.GetProperty("target").GetGuid());
        Assert.Equal(ExampleSequences[0].Name, entry.GetProperty("attackSequenceName").GetString());
        Assert.Equal(8, entry.GetProperty("hitPoints").GetProperty("amount").GetInt32());
        Assert.False(entry.TryGetProperty("attacks", out _));
    }
}
