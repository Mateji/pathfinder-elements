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
