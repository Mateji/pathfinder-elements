using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    [PostgreSqlFact]
    public async Task PersistsWeaponDamageClassificationAndUsesItInTheCombatSnapshot()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var initialAttack = ExampleSequences[0].Attacks[0];
        var marked = initialAttack with
        {
            Damage = [initialAttack.Damage[0] with { IsWeaponDamage = true }, initialAttack.Damage[1] with { IsWeaponDamage = false }]
        };
        var sequence = new AttackSequence("Biss", [marked]);
        var request = new { name = "Goblin", Statistics, attackSequences = new[] { sequence } };
        using var duplicate = await SendAsync(client, HttpMethod.Post, "/api/monsters", request with
        {
            attackSequences = [sequence with { Attacks = [marked with { Damage = [marked.Damage[0], marked.Damage[1] with { IsWeaponDamage = true }] }] }]
        }, csrf);
        Assert.Equal(HttpStatusCode.BadRequest, duplicate.StatusCode);
        var errors = (await duplicate.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("errors");
        Assert.Equal("multipleWeaponDamageComponents", errors.GetProperty("attackSequences[0].attacks[0].damage")[0].GetString());

        using var created = await SendAsync(client, HttpMethod.Post, "/api/monsters", request, csrf);
        created.EnsureSuccessStatusCode();
        var monster = Assert.IsType<Template>(await created.Content.ReadFromJsonAsync<Template>());
        var monsterPath = $"/api/monsters/{monster.Id}";
        var stored = await client.GetFromJsonAsync<JsonElement>(monsterPath);
        var parts = stored.GetProperty("attackSequences")[0].GetProperty("attacks")[0].GetProperty("damage");
        Assert.True(parts[0].GetProperty("isWeaponDamage").GetBoolean());
        Assert.False(parts[1].GetProperty("isWeaponDamage").GetBoolean());

        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (path, prepared) = await CreateEncounterAsync(client, "Am Tor", csrf);
        prepared = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, prepared.Tag, csrf);
        prepared = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id }, prepared.Tag, csrf);
        using var started = await SendAsync(client, HttpMethod.Post, $"{path}/combats", new { requestId = Guid.NewGuid() }, csrf, prepared.Tag);
        var original = await ReadCombatAsync(started);
        using var changed = await SendAsync(client, HttpMethod.Put, monsterPath,
            request with { attackSequences = [sequence with { Attacks = [initialAttack] }] }, csrf, GetTag(created));
        changed.EnsureSuccessStatusCode();
        var combatPath = $"/api/combats/{original.Id}";
        var scout = original.Participants[0].Id;
        var goblin = original.Participants[1].Id;
        using var confirmed = await SendAsync(client, HttpMethod.Put, $"{combatPath}/initiative", new
        {
            requestId = Guid.NewGuid(), characters = new[] { new { combatantId = scout, result = 100 } }
        }, csrf, GetTag(started));
        confirmed.EnsureSuccessStatusCode();
        var commandPath = $"{combatPath}/turn-commands";
        var (_, affectedTag) = await ApplyTurnAsync(client, commandPath,
            new { requestId = Guid.NewGuid(), action = "playerAction", combatantId = goblin, condition = "sickened" }, csrf, GetTag(confirmed));
        var (_, turnTag) = await ApplyTurnAsync(client, commandPath, new { requestId = Guid.NewGuid(), action = "next" }, csrf, affectedTag);
        var previewPath = $"{combatPath}/attack-preview";
        using var rolled = await SendAsync(client, HttpMethod.Post, previewPath, new { sequenceIndex = 0, targetCombatantId = scout }, csrf, turnTag);
        rolled.EnsureSuccessStatusCode();
        var roll = await rolled.Content.ReadFromJsonAsync<JsonElement>();
        using var corrected = await SendAsync(client, HttpMethod.Post, previewPath, new
        {
            sequenceIndex = 0, targetCombatantId = scout, previewToken = roll.GetProperty("previewToken").GetString(),
            adjustments = new[] { new { attackIndex = 0, attackDie = 20, confirmationDie = 20 } }
        }, csrf, turnTag);
        corrected.EnsureSuccessStatusCode();
        var preview = await corrected.Content.ReadFromJsonAsync<JsonElement>();
        var step = preview.GetProperty("attacks")[0];
        var damage = step.GetProperty("damage");
        Assert.Equal("critical", step.GetProperty("outcome").GetString());
        Assert.Equal(-2, damage[0].GetProperty("weaponDamagePenalty").GetInt32());
        Assert.Equal(0, damage[1].GetProperty("weaponDamagePenalty").GetInt32());
        Assert.Equal(0, preview.GetProperty("manualWeaponDamagePenalty").GetInt32());
        using var reopened = await client.GetAsync(combatPath);
        Assert.Equal(turnTag, GetTag(reopened));
    }
}
