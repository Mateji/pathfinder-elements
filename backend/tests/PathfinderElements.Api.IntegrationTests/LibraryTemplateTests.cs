using System.Text.Json;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Npgsql;
using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Library;
using PathfinderElements.Api.Persistence;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed class LibraryTemplateTests
{
    [PostgreSqlFact]
    public async Task RoundTripsLibraryTemplatesInPostgreSql()
    {
        var options = new DbContextOptionsBuilder<PathfinderDbContext>()
            .UseNpgsql(PostgreSqlTestDatabase.ConnectionString()).Options;
        var characterStatistics = new CombatStatistics(24, -1, 17, 9, 18, 4, -2, 0);
        var monsterStatistics = new CombatStatistics(1, 3, 13, 12, 11, 0, 4, -1);

        await using var writer = new PathfinderDbContext(options);
        var owner = await writer.Users.SingleAsync(user => user.NormalizedUserName == "BACKUP-TEST");
        var character = new CharacterTemplate(owner.Id, "Testfigur", characterStatistics);
        var monster = new MonsterTemplate(owner.Id, "Testfigur", monsterStatistics,
            [new("Einzelangriff", [new("Klaue", AttackMode.Melee, true, 3, false, 20, 2, [new(1, 4, 1, "slashing", true)], null)])]);
        writer.CharacterTemplates.Add(character);
        writer.MonsterTemplates.Add(monster);
        await writer.SaveChangesAsync();

        await using var reader = new PathfinderDbContext(options);
        var storedCharacter = await reader.CharacterTemplates.SingleAsync();
        var storedMonster = await reader.MonsterTemplates.SingleAsync();
        Assert.NotEqual(Guid.Empty, storedCharacter.Id);
        Assert.NotEqual(Guid.Empty, storedMonster.Id);
        Assert.NotEqual(storedCharacter.Id, storedMonster.Id);
        Assert.Equal(character.Id, storedCharacter.Id);
        Assert.Equal(monster.Id, storedMonster.Id);
        Assert.Equal(owner.Id, storedCharacter.OwnerUserId);
        Assert.Equal(owner.Id, storedMonster.OwnerUserId);
        Assert.Equal(character.Name, storedCharacter.Name);
        Assert.Equal(monster.Name, storedMonster.Name);
        Assert.Equal(characterStatistics, storedCharacter.Statistics);
        Assert.Equal(monsterStatistics, storedMonster.Statistics);
        var attack = Assert.Single(Assert.Single(storedMonster.AttackSequences).Attacks);
        Assert.Equal(AttackMode.Melee, attack.Mode);
        Assert.Equal(new AttackDamage(1, 4, 1, "slashing", true), Assert.Single(attack.Damage));

        var missingOwnerUserId = Guid.NewGuid().ToString();
        var invalidOwner = await Assert.ThrowsAsync<PostgresException>(() => reader.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE character_templates SET owner_user_id = {missingOwnerUserId} WHERE id = {storedCharacter.Id}"));
        Assert.Equal(PostgresErrorCodes.ForeignKeyViolation, invalidOwner.SqlState);

        var invalidHitPoints = await Assert.ThrowsAsync<PostgresException>(() => reader.Database.ExecuteSqlInterpolatedAsync(
            $"UPDATE monster_templates SET max_hit_points = 0 WHERE id = {storedMonster.Id}"));
        Assert.Equal(PostgresErrorCodes.CheckViolation, invalidHitPoints.SqlState);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void RejectsNonPositiveMaximumHitPoints(int maxHitPoints)
    {
        var exception = Assert.Throws<ArgumentOutOfRangeException>(() => new CombatStatistics(maxHitPoints, 0, 10, 10, 10, 0, 0, 0));

        Assert.Equal("maxHitPoints", exception.ParamName);
    }

    [Theory]
    [InlineData(" ", "Testfigur", "ownerUserId")]
    [InlineData("test-owner", " ", "name")]
    public void BothTemplateTypesRequireAnOwnerAndName(string ownerUserId, string name, string parameterName)
    {
        var statistics = new CombatStatistics(1, 0, 10, 10, 10, 0, 0, 0);

        Assert.Equal(parameterName, Assert.Throws<ArgumentException>(() => new CharacterTemplate(ownerUserId, name, statistics)).ParamName);
        Assert.Equal(parameterName, Assert.Throws<ArgumentException>(() => new MonsterTemplate(ownerUserId, name, statistics)).ParamName);
    }

    [Fact]
    public void PostgreSqlModelMatchesTheLatestMigration()
    {
        var options = new DbContextOptionsBuilder<PathfinderDbContext>().UseNpgsql().Options;
        using var database = new PathfinderDbContext(options);

        Assert.False(database.Database.HasPendingModelChanges());
    }

    [PostgreSqlFact]
    public async Task ExistingTemplatesRemainActiveAndVersionChecksReachPostgreSql()
    {
        var options = new DbContextOptionsBuilder<PathfinderDbContext>()
            .UseNpgsql(PostgreSqlTestDatabase.ConnectionString("pathfinder_upgrade_tests")).Options;
        var owner = new IdentityUser("upgrade-test");
        var characterId = Guid.NewGuid();
        var monsterId = Guid.NewGuid();
        var encounterId = Guid.NewGuid();
        var emptyEncounterId = Guid.NewGuid();
        var characterParticipantId = Guid.NewGuid();
        var monsterParticipantId = Guid.NewGuid();
        var statistics = new CombatStatistics(24, -1, 17, 9, 18, 4, -2, 0);
        await using var database = new PathfinderDbContext(options);
        await database.GetService<IMigrator>().MigrateAsync("AddLibraryTemplates");
        database.Users.Add(owner);
        await database.SaveChangesAsync();
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO character_templates (id, owner_user_id, name, max_hit_points, initiative_modifier, armor_class,
                touch_armor_class, flat_footed_armor_class, fortitude_save, reflex_save, will_save)
            VALUES ({characterId}, {owner.Id}, 'Vorhandener PC', 24, -1, 17, 9, 18, 4, -2, 0);
            INSERT INTO monster_templates (id, owner_user_id, name, max_hit_points, initiative_modifier, armor_class,
                touch_armor_class, flat_footed_armor_class, fortitude_save, reflex_save, will_save)
            VALUES ({monsterId}, {owner.Id}, 'Vorhandenes Monster', 24, -1, 17, 9, 18, 4, -2, 0);
            """);

        await database.GetService<IMigrator>().MigrateAsync("AddPreparedEncounters");
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO prepared_encounters (id, owner_user_id, name, version)
            VALUES ({encounterId}, {owner.Id}, 'Vorhandener Encounter', gen_random_uuid()),
                ({emptyEncounterId}, {owner.Id}, 'Leerer Encounter', gen_random_uuid());
            INSERT INTO encounter_participants (id, encounter_id, character_template_id, monster_template_id)
            VALUES ({monsterParticipantId}, {encounterId}, NULL, {monsterId}),
                ({characterParticipantId}, {encounterId}, {characterId}, NULL);
            """);
        await database.GetService<IMigrator>().MigrateAsync("AddCombatInitiative");
        var oldActiveCombatId = Guid.NewGuid();
        var oldCompletedCombatId = Guid.NewGuid();
        var oldCombatVersion = Guid.NewGuid();
        var earlierCharacterId = Guid.NewGuid();
        var earlierMonsterId = Guid.NewGuid();
        var json = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        CombatantSnapshot[] roster =
        [
            new(earlierCharacterId, characterParticipantId, characterId, "characters", 1, "#C8192F", "Vorhandener PC", statistics, 24, 0, []),
            new(earlierMonsterId, monsterParticipantId, monsterId, "monsters", 2, "#0057D9", "Vorhandenes Monster", statistics, 24, 0, [])
        ];
        var monsterRoll = new InitiativeEntry(earlierMonsterId, 15, -1, 16, []);
        var initiative = new CombatInitiative([monsterRoll], new InitiativeConfirmation(Guid.NewGuid(), DateTimeOffset.UtcNow,
            [monsterRoll, new InitiativeEntry(earlierCharacterId, 9, -1, null, [])]));
        var serializedRoster = JsonSerializer.Serialize(roster, json);
        var serializedInitiative = JsonSerializer.Serialize(initiative, json);
        await database.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO combats (id, owner_user_id, source_encounter_id, start_request_id, name, started_at, closed_at,
                status, version, participants, initiative)
            VALUES ({oldActiveCombatId}, {owner.Id}, {encounterId}, gen_random_uuid(), 'Laufender Kampf', now(), NULL,
                'Active', {oldCombatVersion}, {serializedRoster}::jsonb, {serializedInitiative}::jsonb),
                ({oldCompletedCombatId}, {owner.Id}, {encounterId}, gen_random_uuid(), 'Beendeter Kampf', now(), now(),
                'Completed', {oldCombatVersion}, {serializedRoster}::jsonb, {serializedInitiative}::jsonb);
            """);
        await database.Database.MigrateAsync();
        var oldActiveCombat = await database.Combats.SingleAsync(combat => combat.Id == oldActiveCombatId);
        var initialTurns = Assert.IsType<CombatTurnState>(oldActiveCombat.TurnState);
        Assert.Equal((1, earlierMonsterId), (initialTurns.Round, initialTurns.ActiveCombatantId));
        Assert.Equal(new[] { earlierMonsterId, earlierCharacterId }, initialTurns.Order);
        Assert.Empty(initialTurns.SurpriseCombatantIds);
        Assert.NotEqual(oldCombatVersion, oldActiveCombat.Version);
        Assert.Equal(serializedInitiative, JsonSerializer.Serialize(oldActiveCombat.Initiative, json));
        var oldCompletedCombat = await database.Combats.SingleAsync(combat => combat.Id == oldCompletedCombatId);
        Assert.Null(oldCompletedCombat.TurnState);
        Assert.Equal(oldCombatVersion, oldCompletedCombat.Version);

        var markers = await database.Database.SqlQuery<string>($"""
            SELECT concat_ws(':', id, COALESCE(character_template_id, monster_template_id), number, color)
            FROM encounter_participants WHERE encounter_id = {encounterId} ORDER BY number
            """).ToArrayAsync();
        Assert.Equal(new[] { $"{characterParticipantId}:{characterId}:1:#C8192F", $"{monsterParticipantId}:{monsterId}:2:#0057D9" }, markers);
        var nextParticipantNumbers = await database.Database.SqlQuery<int>($"""
            SELECT next_participant_number FROM prepared_encounters
            WHERE id IN ({encounterId}, {emptyEncounterId}) ORDER BY next_participant_number
            """).ToArrayAsync();
        Assert.Equal(new[] { 1, 3 }, nextParticipantNumbers);
        var inheritedParticipants = await database.Database.SqlQuery<int>($"""
            SELECT COUNT(*)::integer FROM encounter_participants WHERE encounter_id = {encounterId}
                AND name_override IS NULL AND name_baseline IS NULL
                AND max_hit_points_override IS NULL AND max_hit_points_baseline IS NULL
            """).ToArrayAsync();
        Assert.Equal(2, Assert.Single(inheritedParticipants));

        var character = await database.CharacterTemplates.SingleAsync();
        var monster = await database.MonsterTemplates.SingleAsync();
        Assert.Equal((characterId, owner.Id, "Vorhandener PC", statistics, false),
            (character.Id, character.OwnerUserId, character.Name, character.Statistics, character.IsArchived));
        Assert.Equal((monsterId, owner.Id, "Vorhandenes Monster", statistics, false),
            (monster.Id, monster.OwnerUserId, monster.Name, monster.Statistics, monster.IsArchived));
        Assert.NotEqual(Guid.Empty, character.Version);
        Assert.NotEqual(Guid.Empty, monster.Version);
        Assert.Empty(monster.AttackSequences);

        await using var concurrentDatabase = new PathfinderDbContext(options);
        var staleCharacter = await concurrentDatabase.CharacterTemplates.SingleAsync();
        Assert.Equal(character.Version, staleCharacter.Version);
        character.Update("Erste Änderung", statistics);
        staleCharacter.SetArchived(true);
        await database.SaveChangesAsync();
        await Assert.ThrowsAsync<DbUpdateConcurrencyException>(() => concurrentDatabase.SaveChangesAsync());
    }
}
