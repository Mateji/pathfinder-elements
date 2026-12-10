using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task ConfirmedInjurySurvivesReloadAndCanBeCorrectedAndUndone()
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
        var command = new { requestId = Guid.NewGuid(), action = "injury", combatantId = target.Id,
            injury = new { constitution = 12, status = "stable" } };
        using var rejected = await SendAsync(client, HttpMethod.Post, commandUrl,
            command with { injury = command.injury with { constitution = -1 } }, csrf, tag);
        Assert.Equal(HttpStatusCode.Conflict, rejected.StatusCode);
        using var applied = await SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag);
        applied.EnsureSuccessStatusCode();
        using var repeated = await SendAsync(client, HttpMethod.Post, commandUrl, command, csrf, tag);
        Assert.Equal(GetTag(applied), GetTag(repeated));

        var saved = await client.GetFromJsonAsync<JsonElement>(combatPath);
        var participant = saved.GetProperty("participants")[0];
        Assert.Equal(12, participant.GetProperty("injury").GetProperty("constitution").GetInt32());
        Assert.Equal("stable", participant.GetProperty("injury").GetProperty("status").GetString());
        var correction = command with { requestId = Guid.NewGuid(), injury = new { constitution = 10, status = "disabled" } };
        using var corrected = await SendAsync(client, HttpMethod.Post, commandUrl, correction, csrf, GetTag(applied));
        corrected.EnsureSuccessStatusCode();
        var log = await client.GetFromJsonAsync<JsonElement>($"{combatPath}/log");
        var entries = log.GetProperty("entries");
        Assert.Equal(2, entries.GetArrayLength());
        Assert.Equal("injury", entries[0].GetProperty("action").GetString());
        Assert.Equal(target.Id, entries[0].GetProperty("target").GetGuid());
        Assert.Equal("disabled", entries[0].GetProperty("injury").GetProperty("after").GetProperty("status").GetString());
        using var undone = await SendAsync(client, HttpMethod.Post, commandUrl, new
        {
            requestId = Guid.NewGuid(), action = "undo", undoSequence = entries[0].GetProperty("sequence").GetString()
        }, csrf, GetTag(corrected));
        undone.EnsureSuccessStatusCode();
        var restored = (await undone.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("participants")[0];
        Assert.Equal(participant.GetRawText(), restored.GetRawText());
    }
}
