using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task AttackStepsUseTheirOwnTargetsAndCommitOrUndoTogether()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var sequence = new AttackSequence("Drei Angriffe",
            [ExampleSequences[0].Attacks[0], ExampleSequences[1].Attacks[0], ExampleSequences[0].Attacks[1]]);
        using var monsterCreated = await SendAsync(client, HttpMethod.Post, "/api/monsters",
            new { name = "Goblin", Statistics, attackSequences = new[] { sequence } }, csrf);
        monsterCreated.EnsureSuccessStatusCode();
        var monster = Assert.IsType<Template>(await monsterCreated.Content.ReadFromJsonAsync<Template>());
        var (_, firstCharacter, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        using var secondCreated = await SendAsync(client, HttpMethod.Post, "/api/characters",
            new { name = "Scout", statistics = Statistics with { ArmorClass = 21, TouchArmorClass = 13 } }, csrf);
        secondCreated.EnsureSuccessStatusCode();
        var secondCharacter = Assert.IsType<Template>(await secondCreated.Content.ReadFromJsonAsync<Template>());
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id }, prepared.Tag, csrf);
        foreach (var templateId in new[] { firstCharacter.Id, secondCharacter.Id, firstCharacter.Id })
        {
            prepared = await AddAsync(client, path, new { kind = "characters", templateId }, prepared.Tag, csrf);
        }

        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new
        {
            requestId = Guid.NewGuid(),
            participants = new[]
            {
                new { participantId = prepared.Detail.Participants[1].Id, currentHitPoints = 2, temporaryHitPoints = 3 },
                new { participantId = prepared.Detail.Participants[2].Id, currentHitPoints = 10, temporaryHitPoints = 1 }
            }
        }, csrf, prepared.Tag);
        var original = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{original.Id}";
        var previewPath = $"{combatPath}/attack-preview";
        var reviewPath = $"{combatPath}/attack-review";
        var commandPath = $"{combatPath}/turn-commands";
        var firstTarget = original.Participants[1].Id;
        var secondTarget = original.Participants[2].Id;
        var untargeted = original.Participants[3].Id;
        using var initiative = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(),
            characters = original.Participants.Skip(1).Select((participant, index) => new { combatantId = participant.Id, result = -100 - index })
        }, csrf, GetTag(started));
        initiative.EnsureSuccessStatusCode();
        var tag = GetTag(initiative);
        var request = new { sequenceIndex = 0, targetCombatantIds = new[] { firstTarget, secondTarget, firstTarget } };

        foreach (var invalidTargets in new Guid[][]
        {
            [firstTarget], [firstTarget, original.Participants[0].Id, firstTarget], [firstTarget, Guid.NewGuid(), firstTarget]
        })
        {
            using var invalid = await SendAsync(client, HttpMethod.Post, previewPath, request with { targetCombatantIds = invalidTargets }, csrf, tag);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }
        using var preview = await SendAsync(client, HttpMethod.Post, previewPath, request, csrf, tag);
        preview.EnsureSuccessStatusCode();
        var rolled = await preview.Content.ReadFromJsonAsync<JsonElement>();
        var attacks = rolled.GetProperty("attacks");
        Assert.Equal(request.targetCombatantIds, attacks.EnumerateArray().Select(attack => attack.GetProperty("targetId").GetGuid()));
        Assert.Equal(new[] { 17, 13, 17 }, attacks.EnumerateArray().Select(attack => attack.GetProperty("armorClass").GetInt32()));
        var previewToken = rolled.GetProperty("previewToken").GetString();
        using var changedTarget = await SendAsync(client, HttpMethod.Post, previewPath,
            new { request.sequenceIndex, targetCombatantIds = new[] { secondTarget, firstTarget, firstTarget }, previewToken }, csrf, tag);
        Assert.Equal(HttpStatusCode.BadRequest, changedTarget.StatusCode);
        using var adjusted = await SendAsync(client, HttpMethod.Post, previewPath, new
        {
            request.sequenceIndex, request.targetCombatantIds, previewToken, adjustments = new[] { new { attackIndex = 0, attackDie = 1 } }
        }, csrf, tag);
        adjusted.EnsureSuccessStatusCode();
        var corrected = await adjusted.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("miss", corrected.GetProperty("attacks")[0].GetProperty("outcome").GetString());
        Assert.Equal(attacks[1].GetRawText(), corrected.GetProperty("attacks")[1].GetRawText());

        var damageByTarget = new[] { new { targetId = firstTarget, amount = 8 }, new { targetId = secondTarget, amount = 4 } };
        var reviewRequest = new { previewToken = corrected.GetProperty("previewToken").GetString(), damageByTarget };
        foreach (var damages in new[]
        {
            new[] { damageByTarget[0] },
            new[] { damageByTarget[0], damageByTarget[0] },
            new[] { damageByTarget[0], damageByTarget[1] with { targetId = untargeted } },
            new[] { damageByTarget[0], damageByTarget[1] with { amount = -1 } }
        })
        {
            using var invalid = await SendAsync(client, HttpMethod.Post, reviewPath, reviewRequest with { damageByTarget = damages }, csrf, tag);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        using var reviewed = await SendAsync(client, HttpMethod.Post, reviewPath, reviewRequest, csrf, tag);
        reviewed.EnsureSuccessStatusCode();
        var review = await reviewed.Content.ReadFromJsonAsync<JsonElement>();
        var targets = review.GetProperty("targets");
        Assert.Equal(new[] { 0, 2 }, targets[0].GetProperty("attackIndices").EnumerateArray().Select(index => index.GetInt32()));
        Assert.Equal(-3, targets[0].GetProperty("hitPoints").GetProperty("afterCurrent").GetInt32());
        Assert.Equal(7, targets[1].GetProperty("hitPoints").GetProperty("afterCurrent").GetInt32());
        using var beforeConfirmation = await client.GetAsync(combatPath);
        Assert.Equal(tag, GetTag(beforeConfirmation));
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        Assert.Empty(log.GetProperty("entries").EnumerateArray());

        var command = new { requestId = Guid.NewGuid(), action = "npcAttack", confirmationToken = review.GetProperty("confirmationToken").GetString() };
        var responses = await Task.WhenAll(SendAsync(client, HttpMethod.Post, commandPath, command, csrf, tag),
            SendAsync(client, HttpMethod.Post, commandPath, command, csrf, tag));
        foreach (var response in responses)
        {
            using (response)
            {
                var saved = await ReadCombatAsync(response);
                Assert.Equal(new[] { (-3, 0), (7, 0), (24, 0) },
                    saved.Participants.Skip(1).Select(participant => (participant.CurrentHitPoints, participant.TemporaryHitPoints)));
            }
        }

        using var afterConfirmation = await client.GetAsync(combatPath);
        var savedTag = GetTag(afterConfirmation);
        using var reusedProof = await SendAsync(client, HttpMethod.Post, commandPath, command with { requestId = Guid.NewGuid() }, csrf, savedTag);
        Assert.Equal(HttpStatusCode.BadRequest, reusedProof.StatusCode);
        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entry = Assert.Single(log.GetProperty("entries").EnumerateArray());
        Assert.True(entry.GetProperty("canUndo").GetBoolean());
        Assert.True(JsonElement.DeepEquals(targets, entry.GetProperty("attackTargets")));
        var (undone, _) = await ApplyTurnAsync(client, commandPath,
            new { requestId = Guid.NewGuid(), action = "undo", undoSequence = entry.GetProperty("sequence").GetString() }, csrf, savedTag);
        Assert.Equal(new[] { (2, 3), (10, 1), (24, 0) },
            undone.Participants.Skip(1).Select(participant => (participant.CurrentHitPoints, participant.TemporaryHitPoints)));
        Assert.Equal(original.Participants[0].Id, undone.Turn!.ActiveCombatantId);
        log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        Assert.Equal(2, log.GetProperty("entries")[0].GetProperty("attackTargets").GetArrayLength());
    }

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
