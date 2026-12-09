using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task PausesAndResumesTheSameCombatWithoutChangingGameplayOrUndo()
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
        var historyPath = $"{path}/combats";
        using var started = await SendAsync(client, HttpMethod.Post, historyPath, new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var initial = await ReadCombatAsync(started);
        var combatPath = $"/api/combats/{initial.Id}";
        var commandPath = $"{combatPath}/turn-commands";
        var pause = new { requestId = Guid.NewGuid(), action = "pause" };
        var resume = new { requestId = Guid.NewGuid(), action = "resume" };
        using var noCsrf = await SendAsync(client, HttpMethod.Post, commandPath, pause, etag: GetTag(started));
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var foreign = await SendAsync(otherClient, HttpMethod.Post, commandPath, pause, otherCsrf, GetTag(started));
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var missingVersion = await SendAsync(client, HttpMethod.Post, commandPath, pause, csrf);
        Assert.Equal((HttpStatusCode)428, missingVersion.StatusCode);

        var (pausedDraft, pausedDraftTag) = await ApplyTurnAsync(client, commandPath, pause, csrf, GetTag(started));
        Assert.Equal("paused", pausedDraft.Status);
        Assert.NotEqual(GetTag(started), pausedDraftTag);
        Assert.Null(pausedDraft.ClosedAt);
        Assert.Null(pausedDraft.Turn);
        Assert.Contains(new CombatSummary(initial.Id, "paused"),
            (await client.GetFromJsonAsync<CombatSummary[]>("/api/combats/active"))!);
        Assert.DoesNotContain(new CombatSummary(initial.Id, "paused"),
            (await otherClient.GetFromJsonAsync<CombatSummary[]>("/api/combats/active"))!);
        Assert.Equal(new CombatSummary(initial.Id, "paused"),
            Assert.Single((await client.GetFromJsonAsync<CombatSummary[]>(historyPath))!));
        using var blockedStart = await SendAsync(client, HttpMethod.Post, historyPath,
            new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.Conflict, blockedStart.StatusCode);
        Assert.Equal(new ExistingCombat("combatAlreadyStarted", initial.Id),
            await blockedStart.Content.ReadFromJsonAsync<ExistingCombat>());

        var first = initial.Participants[0].Id;
        var second = initial.Participants[1].Id;
        var initiative = new
        {
            requestId = Guid.NewGuid(),
            characters = new[] { new { combatantId = first, result = 20 }, new { combatantId = second, result = 10 } }
        };
        using var blockedInitiative = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", initiative, csrf, pausedDraftTag);
        Assert.Equal(HttpStatusCode.Conflict, blockedInitiative.StatusCode);
        var draftLog = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var draftPause = Assert.Single(draftLog.GetProperty("entries").EnumerateArray());
        Assert.Equal(JsonValueKind.Null, draftPause.GetProperty("beforeRound").ValueKind);

        var (_, resumedDraftTag) = await ApplyTurnAsync(client, commandPath, resume, csrf, pausedDraftTag);
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", initiative, csrf, resumedDraftTag);
        confirmed.EnsureSuccessStatusCode();
        var (_, readyTag) = await ApplyTurnAsync(client, commandPath, new
        {
            requestId = Guid.NewGuid(), action = "ready", actionDescription = "Move", trigger = "Door opens"
        }, csrf, GetTag(confirmed));
        var (_, interruptedTag) = await ApplyTurnAsync(client, commandPath, new
        {
            requestId = Guid.NewGuid(), action = "triggerReady", combatantId = first
        }, csrf, readyTag);
        var (beforePause, beforePauseTag) = await ApplyTurnAsync(client, commandPath, new
        {
            requestId = Guid.NewGuid(), action = "playerAction", combatantId = second, amount = 2, condition = "shaken"
        }, csrf, interruptedTag);
        Assert.True(beforePause.Turn!.IsInterrupting);
        var nextPause = pause with { requestId = Guid.NewGuid() };
        var pauses = await Task.WhenAll(
            ApplyTurnAsync(client, commandPath, nextPause, csrf, beforePauseTag),
            ApplyTurnAsync(client, commandPath, nextPause, csrf, beforePauseTag));
        var (paused, pausedTag) = pauses[0];
        Assert.Equal("paused", paused.Status);
        Assert.Equal(pausedTag, pauses[1].Item2);
        Assert.NotEqual(beforePauseTag, pausedTag);
        using var stale = await SendAsync(client, HttpMethod.Post, commandPath, resume with { requestId = Guid.NewGuid() }, csrf, beforePauseTag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var blockedTurn = await SendAsync(client, HttpMethod.Post, commandPath,
            new { requestId = Guid.NewGuid(), action = "next" }, csrf, pausedTag);
        Assert.Equal(HttpStatusCode.Conflict, blockedTurn.StatusCode);
        using var blockedPreview = await SendAsync(client, HttpMethod.Post, $"{combatPath}/attack-preview",
            new { sequenceIndex = 0, targetCombatantId = second }, csrf, pausedTag);
        Assert.Equal(HttpStatusCode.Conflict, blockedPreview.StatusCode);
        var pausedLog = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        Assert.All(pausedLog.GetProperty("entries").EnumerateArray(), entry => Assert.False(entry.GetProperty("canUndo").GetBoolean()));

        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(pausedTag, GetTag(reopened));
        Assert.Equal("paused", (await ReadCombatAsync(reopened)).Status);
        using var resumedResponse = await SendAsync(client, HttpMethod.Post, commandPath,
            resume with { requestId = Guid.NewGuid() }, csrf, pausedTag);
        var resumed = await ReadCombatAsync(resumedResponse);
        Assert.Equal("active", resumed.Status);
        Assert.Equal(JsonSerializer.Serialize(beforePause), JsonSerializer.Serialize(resumed));
        using var resumedSnapshot = JsonDocument.Parse(await resumedResponse.Content.ReadAsStringAsync());
        using var pausedSnapshot = JsonDocument.Parse(await reopened.Content.ReadAsStringAsync());
        var participants = resumedSnapshot.RootElement.GetProperty("participants");
        Assert.True(JsonElement.DeepEquals(pausedSnapshot.RootElement.GetProperty("participants"), participants));
        Assert.Equal("shaken", participants[1].GetProperty("conditions")[0].GetProperty("kind").GetString());
        var resumedTag = GetTag(resumedResponse);
        var (afterReplay, replayTag) = await ApplyTurnAsync(client, commandPath, nextPause, csrf, beforePauseTag);
        Assert.Equal("active", afterReplay.Status);
        Assert.Equal(resumedTag, replayTag);

        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entries = log.GetProperty("entries").EnumerateArray().ToArray();
        Assert.Equal(new[] { "resume", "pause", "playerAction", "triggerReady", "ready", "resume", "pause" },
            entries.Select(entry => entry.GetProperty("action").GetString()));
        var undoable = Assert.Single(entries, entry => entry.GetProperty("canUndo").GetBoolean());
        Assert.Equal("playerAction", undoable.GetProperty("action").GetString());
        var (_, undoneTag) = await ApplyTurnAsync(client, commandPath, new
        {
            requestId = Guid.NewGuid(), action = "undo", undoSequence = undoable.GetProperty("sequence").GetString()
        }, csrf, resumedTag);
        var (_, finalPauseTag) = await ApplyTurnAsync(client, commandPath, pause with { requestId = Guid.NewGuid() }, csrf, undoneTag);
        using var completed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/status", new { status = "completed" }, csrf, finalPauseTag);
        Assert.Equal("completed", (await ReadCombatAsync(completed)).Status);
        Assert.Empty((await client.GetFromJsonAsync<CombatSummary[]>("/api/combats/active"))!);
        using var lateResume = await SendAsync(client, HttpMethod.Post, commandPath,
            resume with { requestId = Guid.NewGuid() }, csrf, GetTag(completed));
        Assert.Equal(HttpStatusCode.Conflict, lateResume.StatusCode);
        using var newCombat = await SendAsync(client, HttpMethod.Post, historyPath, new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        Assert.Equal(HttpStatusCode.Created, newCombat.StatusCode);
    }
}
