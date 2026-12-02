using System.Net;
using System.Net.Http.Json;
using Microsoft.AspNetCore.Mvc.Testing;
using PathfinderElements.Api.Library;
using Xunit;

namespace PathfinderElements.Api.IntegrationTests;

public sealed partial class LibraryApiTests
{
    private const string EncountersPath = "/api/encounters";

    [Fact]
    public async Task AllEncounterRoutesRequireAnAuthenticatedSession()
    {
        await using var factory = new WebApplicationFactory<Program>();
        using var client = CreateClient(factory);
        var detail = $"{EncountersPath}/{Guid.NewGuid()}";
        var requests = new (HttpMethod Method, string Path, object? Body)[]
        {
            (HttpMethod.Get, EncountersPath, null),
            (HttpMethod.Get, detail, null),
            (HttpMethod.Post, EncountersPath, new { name = "Private" }),
            (HttpMethod.Post, $"{detail}/copy", new { name = "Copy" }),
            (HttpMethod.Put, detail, new { name = "Private" }),
            (HttpMethod.Post, $"{detail}/participants", new { kind = "monsters", templateId = Guid.NewGuid() }),
            (HttpMethod.Put, $"{detail}/participants/{Guid.NewGuid()}/color", new { color = "#0057D9" }),
            (HttpMethod.Put, $"{detail}/participants/{Guid.NewGuid()}/overrides", new { name = "Private", maxHitPoints = 12 }),
            (HttpMethod.Delete, $"{detail}/participants/{Guid.NewGuid()}", null)
        };
        foreach (var (method, path, body) in requests)
        {
            using var response = await SendAsync(client, method, path, body);
            Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
        }
    }

    [PostgreSqlFact]
    public async Task EncounterKeepsIndividualParticipantsAndRestrictsDeletingTheirTemplates()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, _) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var (path, saved) = await CreateEncounterAsync(client, "  Am Tor  ", csrf);
        Assert.Equal("Am Tor", saved.Detail.Name);

        foreach (var name in new[] { "PC 1", "PC 2", "PC 3" })
        {
            var (_, template, _) = await CreateTemplateAsync(client, "/api/characters", name, csrf);
            saved = await AddAsync(client, path, new { kind = "characters", templateId = template.Id }, saved.Tag, csrf);
        }

        var (goblinPath, goblin, goblinTag) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (orcPath, orc, orcTag) = await CreateTemplateAsync(client, "/api/monsters", "Ork", csrf);
        saved = await AddAsync(client, path, new { kind = "monsters", templateId = goblin.Id, quantity = 4 }, saved.Tag, csrf);
        saved = await AddAsync(client, path, new { kind = "monsters", templateId = orc.Id }, saved.Tag, csrf);
        var roster = saved.Detail.Participants;
        Assert.Equal(8, roster.Length);
        Assert.Equal(8, roster.Select(entry => entry.Id).Distinct().Count());
        Assert.Equal(3, roster.Count(entry => entry.Kind == "characters"));
        Assert.Equal(4, roster.Count(entry => entry.TemplateId == goblin.Id));
        Assert.Equal(Enumerable.Range(1, 8), roster.Select(entry => entry.Number));
        Assert.Equal(new[] { "#C8192F", "#0057D9", "#FFC400", "#007A3D", "#7231B8", "#E86000", "#008EA1", "#C20876" },
            roster.Select(entry => entry.Color));
        var orcEntry = Assert.Single(roster, entry => entry.TemplateId == orc.Id);

        var markedGoblin = roster.Single(entry => entry.Number == 4);
        var colorPath = $"{path}/participants/{markedGoblin.Id}/color";
        using var noColorCsrf = await SendAsync(client, HttpMethod.Put, colorPath, new { color = "#443322" }, etag: saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, noColorCsrf.StatusCode);
        using var invalidColor = await SendAsync(client, HttpMethod.Put, colorPath, new { color = "red" }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, invalidColor.StatusCode);
        var oldTag = saved.Tag;
        using var recolored = await SendAsync(client, HttpMethod.Put, colorPath, new { color = "#123aef" }, csrf, oldTag);
        saved = await ReadEncounterAsync(recolored);
        Assert.Equal(roster.Select(entry => entry.Id == markedGoblin.Id ? entry with { Color = "#123AEF" } : entry), saved.Detail.Participants);
        using var staleColor = await SendAsync(client, HttpMethod.Put, colorPath, new { color = "#443322" }, csrf, oldTag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, staleColor.StatusCode);
        roster = saved.Detail.Participants;

        using var renamed = await SendAsync(client, HttpMethod.Put, path, new { name = "Am Nordtor" }, csrf, saved.Tag);
        saved = await ReadEncounterAsync(renamed);
        Assert.Equal("Am Nordtor", saved.Detail.Name);
        Assert.Equal(roster, saved.Detail.Participants);

        var updatedStatistics = new CombatStatistics(9, -1, 17, 9, 18, 4, -2, 0);
        using var updatedTemplate = await SendAsync(client, HttpMethod.Put, goblinPath,
            new { name = "Goblin-Späher", statistics = updatedStatistics }, csrf, goblinTag);
        updatedTemplate.EnsureSuccessStatusCode();
        using var archived = await SendAsync(client, HttpMethod.Put, $"{goblinPath}/archive",
            new { isArchived = true }, csrf, GetTag(updatedTemplate));
        archived.EnsureSuccessStatusCode();
        using var stale = await SendAsync(client, HttpMethod.Put, path, new { name = "Stale" }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var reopened = await client.GetAsync(path);
        Assert.True(reopened.Headers.CacheControl?.NoStore);
        saved = await ReadEncounterAsync(reopened);
        Assert.Equal(roster.Select(entry => entry.Id), saved.Detail.Participants.Select(entry => entry.Id));
        Assert.Equal(roster.Select(entry => (entry.Number, entry.Color)), saved.Detail.Participants.Select(entry => (entry.Number, entry.Color)));
        Assert.All(saved.Detail.Participants.Where(entry => entry.TemplateId == goblin.Id), entry =>
        {
            Assert.True(entry.IsArchived);
            Assert.Equal("Goblin-Späher", entry.Name);
            Assert.Equal(9, entry.MaxHitPoints);
        });
        using var addArchived = await SendAsync(client, HttpMethod.Post, $"{path}/participants",
            new { kind = "monsters", templateId = goblin.Id }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.NotFound, addArchived.StatusCode);

        using var deleteGoblin = await SendAsync(client, HttpMethod.Delete, goblinPath, csrf: csrf, etag: GetTag(archived));
        Assert.Equal(HttpStatusCode.Conflict, deleteGoblin.StatusCode);
        using var deleteOrc = await SendAsync(client, HttpMethod.Delete, orcPath, csrf: csrf, etag: orcTag);
        Assert.Equal(HttpStatusCode.Conflict, deleteOrc.StatusCode);
        using var remove = await SendAsync(client, HttpMethod.Delete, $"{path}/participants/{orcEntry.Id}", csrf: csrf, etag: saved.Tag);
        saved = await ReadEncounterAsync(remove);
        Assert.Equal(roster.Where(entry => entry.Id != orcEntry.Id).Select(entry => entry.Id), saved.Detail.Participants.Select(entry => entry.Id));
        using var deleteAfterRemoval = await SendAsync(client, HttpMethod.Delete, orcPath, csrf: csrf, etag: orcTag);
        Assert.Equal(HttpStatusCode.NoContent, deleteAfterRemoval.StatusCode);

        var removedGoblin = saved.Detail.Participants.Where(entry => entry.TemplateId == goblin.Id).ElementAt(1);
        var remaining = saved.Detail.Participants.Where(entry => entry.Id != removedGoblin.Id).ToArray();
        using var removeGoblin = await SendAsync(client, HttpMethod.Delete, $"{path}/participants/{removedGoblin.Id}",
            csrf: csrf, etag: saved.Tag);
        saved = await ReadEncounterAsync(removeGoblin);
        Assert.Equal(remaining, saved.Detail.Participants);
        Assert.Equal(3, saved.Detail.Participants.Count(entry => entry.TemplateId == goblin.Id));
        using var stillReferenced = await SendAsync(client, HttpMethod.Delete, goblinPath, csrf: csrf, etag: GetTag(archived));
        Assert.Equal(HttpStatusCode.Conflict, stillReferenced.StatusCode);

        using var restored = await SendAsync(client, HttpMethod.Put, $"{goblinPath}/archive", new { isArchived = false }, csrf, GetTag(archived));
        restored.EnsureSuccessStatusCode();
        using var refreshed = await client.GetAsync(path);
        saved = await ReadEncounterAsync(refreshed);
        saved = await AddAsync(client, path, new { kind = "monsters", templateId = goblin.Id }, saved.Tag, csrf);
        Assert.Equal(new[] { 1, 2, 3, 4, 6, 7, 9 }, saved.Detail.Participants.Select(entry => entry.Number));
        var newGoblin = saved.Detail.Participants[^1];
        Assert.Equal("#C8192F", newGoblin.Color);
        Assert.DoesNotContain(roster, entry => entry.Id == newGoblin.Id);

        var summaries = await client.GetFromJsonAsync<EncounterSummary[]>(EncountersPath);
        Assert.Equal(new EncounterSummary(saved.Detail.Id, "Am Nordtor", 7), Assert.Single(summaries!));
    }

    [PostgreSqlFact]
    public async Task EncounterCopyKeepsLibraryReferencesAndCreatesAnIndependentRoster()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (_, character, _) = await CreateTemplateAsync(client, "/api/characters", "Scout", csrf);
        var (monsterPath, monster, monsterTag) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (path, source) = await CreateEncounterAsync(client, "Village", csrf);
        source = await AddAsync(client, path, new { kind = "characters", templateId = character.Id }, source.Tag, csrf);
        source = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id, quantity = 2 }, source.Tag, csrf);
        var removed = source.Detail.Participants[1];
        var goblin = source.Detail.Participants[2];
        using var remove = await SendAsync(client, HttpMethod.Delete, $"{path}/participants/{removed.Id}", csrf: csrf, etag: source.Tag);
        source = await ReadEncounterAsync(remove);
        var staleTag = source.Tag;
        using var recolor = await SendAsync(client, HttpMethod.Put, $"{path}/participants/{goblin.Id}/color",
            new { color = "#123ABC" }, csrf, source.Tag);
        source = await ReadEncounterAsync(recolor);
        using var archive = await SendAsync(client, HttpMethod.Put, $"{monsterPath}/archive", new { isArchived = true }, csrf, monsterTag);
        archive.EnsureSuccessStatusCode();
        using var refresh = await client.GetAsync(path);
        source = await ReadEncounterAsync(refresh);

        var copyRoute = $"{path}/copy";
        var request = new { name = "  Village again  " };
        using var foreign = await SendAsync(otherClient, HttpMethod.Post, copyRoute, request, otherCsrf, source.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var noCsrf = await SendAsync(client, HttpMethod.Post, copyRoute, request, etag: source.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var invalid = await SendAsync(client, HttpMethod.Post, copyRoute, new { name = " " }, csrf, source.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        using var noTag = await SendAsync(client, HttpMethod.Post, copyRoute, request, csrf);
        Assert.Equal((HttpStatusCode)428, noTag.StatusCode);
        using var stale = await SendAsync(client, HttpMethod.Post, copyRoute, request, csrf, staleTag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        Assert.Single((await client.GetFromJsonAsync<EncounterSummary[]>(EncountersPath))!);

        using var response = await SendAsync(client, HttpMethod.Post, copyRoute, request, csrf, source.Tag);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var copy = await ReadEncounterAsync(response);
        var copyPath = $"{EncountersPath}/{copy.Detail.Id}";
        Assert.EndsWith(copyPath, response.Headers.Location?.ToString());
        Assert.NotEqual(source.Detail.Id, copy.Detail.Id);
        Assert.NotEqual(source.Tag, copy.Tag);
        Assert.Equal("Village again", copy.Detail.Name);
        Assert.Equal(new[] { 1, 3 }, copy.Detail.Participants.Select(entry => entry.Number));
        Assert.Equal("#123ABC", copy.Detail.Participants[1].Color);
        Assert.True(copy.Detail.Participants[1].IsArchived);
        var (sourceParticipants, copyParticipants) = (source.Detail.Participants, copy.Detail.Participants);
        Assert.Empty(sourceParticipants.Select(entry => entry.Id).Intersect(copyParticipants.Select(entry => entry.Id)));
        Assert.Equal(sourceParticipants.Zip(copyParticipants).Select(pair => pair.First with { Id = pair.Second.Id }), copyParticipants);

        var updatedStatistics = new CombatStatistics(11, -1, 17, 9, 18, 4, -2, 0);
        using var update = await SendAsync(client, HttpMethod.Put, monsterPath,
            new { name = "Goblin scout", statistics = updatedStatistics }, csrf, GetTag(archive));
        update.EnsureSuccessStatusCode();
        using var reopen = await client.GetAsync(copyPath);
        copy = await ReadEncounterAsync(reopen);
        Assert.Equal("Goblin scout", copy.Detail.Participants[1].Name);
        Assert.Equal(11, copy.Detail.Participants[1].MaxHitPoints);
        copy = await AddAsync(client, copyPath, new { kind = "characters", templateId = character.Id }, copy.Tag, csrf);
        Assert.Equal(new[] { 1, 3, 4 }, copy.Detail.Participants.Select(entry => entry.Number));
        using var original = await client.GetAsync(path);
        source = await ReadEncounterAsync(original);
        Assert.Equal("Village", source.Detail.Name);
        Assert.Equal(sourceParticipants.Select(entry => entry.Id), source.Detail.Participants.Select(entry => entry.Id));
        Assert.Equal(11, source.Detail.Participants[1].MaxHitPoints);
    }

    [PostgreSqlFact]
    public async Task EncounterOverridesFollowLibraryChangesPerFieldAndSurviveCopying()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (monsterPath, monster, monsterTag) = await CreateTemplateAsync(client, "/api/monsters", "Goblin", csrf);
        var (path, saved) = await CreateEncounterAsync(client, "Village", csrf);
        saved = await AddAsync(client, path, new { kind = "monsters", templateId = monster.Id, quantity = 2 }, saved.Tag, csrf);
        var originalParticipant = saved.Detail.Participants[0];
        var overridesPath = $"{path}/participants/{originalParticipant.Id}/overrides";
        var initialOverrides = new { name = (string?)null, maxHitPoints = 12 };
        using var foreign = await SendAsync(otherClient, HttpMethod.Put, overridesPath, initialOverrides, otherCsrf, saved.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreign.StatusCode);
        using var noCsrf = await SendAsync(client, HttpMethod.Put, overridesPath, initialOverrides, etag: saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var tooLow = await SendAsync(client, HttpMethod.Put, overridesPath, new { name = "Ignored", maxHitPoints = 0 }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, tooLow.StatusCode);
        using var missing = await SendAsync(client, HttpMethod.Put, overridesPath, new { maxHitPoints = 12 }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, missing.StatusCode);
        using var invalidName = await SendAsync(client, HttpMethod.Put, overridesPath, new { name = " ", maxHitPoints = 12 }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, invalidName.StatusCode);
        using var changed = await SendAsync(client, HttpMethod.Put, overridesPath, initialOverrides, csrf, saved.Tag);
        saved = await ReadEncounterAsync(changed);
        Assert.Equal(originalParticipant with { MaxHitPoints = 12, MaxHitPointsOverride = new(monster.Statistics.MaxHitPoints, false) },
            saved.Detail.Participants[0]);

        var updatedStatistics = new CombatStatistics(8, -1, 17, 9, 18, 4, -2, 0);
        using var changedTemplate = await SendAsync(client, HttpMethod.Put, monsterPath,
            new { name = "Goblin scout", statistics = updatedStatistics }, csrf, monsterTag);
        changedTemplate.EnsureSuccessStatusCode();
        using var stale = await SendAsync(client, HttpMethod.Put, overridesPath, initialOverrides, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.PreconditionFailed, stale.StatusCode);
        using var reopened = await client.GetAsync(path);
        saved = await ReadEncounterAsync(reopened);
        Assert.Equal(("Goblin scout", 12), (saved.Detail.Participants[0].Name, saved.Detail.Participants[0].MaxHitPoints));
        Assert.Equal(new FieldOverride<int>(8, true), saved.Detail.Participants[0].MaxHitPointsOverride);
        Assert.Null(saved.Detail.Participants[0].NameOverride);
        Assert.Equal(("Goblin scout", 8), (saved.Detail.Participants[1].Name, saved.Detail.Participants[1].MaxHitPoints));
        Assert.Null(saved.Detail.Participants[1].MaxHitPointsOverride);

        using var localName = await SendAsync(client, HttpMethod.Put, overridesPath, new { name = "  Lookout  ", maxHitPoints = 12 }, csrf, saved.Tag);
        saved = await ReadEncounterAsync(localName);
        Assert.Equal("Lookout", saved.Detail.Participants[0].Name);
        Assert.Equal(new FieldOverride<string>("Goblin scout", false), saved.Detail.Participants[0].NameOverride);
        Assert.Equal(new FieldOverride<int>(8, true), saved.Detail.Participants[0].MaxHitPointsOverride);

        using var renamedTemplate = await SendAsync(client, HttpMethod.Put, monsterPath,
            new { name = "Goblin guard", statistics = updatedStatistics }, csrf, GetTag(changedTemplate));
        renamedTemplate.EnsureSuccessStatusCode();
        using var refreshed = await client.GetAsync(path);
        saved = await ReadEncounterAsync(refreshed);
        Assert.Equal(new FieldOverride<string>("Goblin guard", true), saved.Detail.Participants[0].NameOverride);
        using var copyResponse = await SendAsync(client, HttpMethod.Post, $"{path}/copy", new { name = "Again" }, csrf, saved.Tag);
        var copy = await ReadEncounterAsync(copyResponse);
        var copiedParticipant = copy.Detail.Participants[0];
        Assert.Equal(saved.Detail.Participants[0] with { Id = copiedParticipant.Id }, copiedParticipant);
        using var reset = await SendAsync(client, HttpMethod.Put, $"{EncountersPath}/{copy.Detail.Id}/participants/{copiedParticipant.Id}/overrides",
            new { name = (string?)null, maxHitPoints = (int?)null }, csrf, copy.Tag);
        copy = await ReadEncounterAsync(reset);
        Assert.Equal(("Goblin guard", 8), (copy.Detail.Participants[0].Name, copy.Detail.Participants[0].MaxHitPoints));
        Assert.Null(copy.Detail.Participants[0].NameOverride);
        Assert.Null(copy.Detail.Participants[0].MaxHitPointsOverride);
        using var source = await client.GetAsync(path);
        Assert.Equal(saved.Detail.Participants, (await ReadEncounterAsync(source)).Detail.Participants);
    }

    [PostgreSqlFact]
    public async Task EncounterRejectsForeignReferencesAndOnlyCommitsOneConcurrentChange()
    {
        await using var factory = new LibraryApiFactory();
        var (owner, otherOwner) = await SeedUsersAsync(factory);
        using var client = CreateClient(factory);
        using var otherClient = CreateClient(factory);
        var csrf = await SignInAsync(client, owner.UserName!);
        var otherCsrf = await SignInAsync(otherClient, otherOwner.UserName!);
        var (_, monster, _) = await CreateTemplateAsync(client, "/api/monsters", "Owned", csrf);
        var (_, otherMonster, _) = await CreateTemplateAsync(otherClient, "/api/monsters", "Foreign", otherCsrf);

        using var noCsrf = await SendAsync(client, HttpMethod.Post, EncountersPath, new { name = "Missing CSRF" });
        Assert.Equal(HttpStatusCode.BadRequest, noCsrf.StatusCode);
        using var blankName = await SendAsync(client, HttpMethod.Post, EncountersPath, new { name = "  " }, csrf);
        Assert.Equal(HttpStatusCode.BadRequest, blankName.StatusCode);
        var (path, saved) = await CreateEncounterAsync(client, "Owned encounter", csrf);
        Assert.Empty((await otherClient.GetFromJsonAsync<EncounterSummary[]>(EncountersPath))!);
        using var foreignRead = await otherClient.GetAsync(path);
        Assert.Equal(HttpStatusCode.NotFound, foreignRead.StatusCode);
        using var foreignRename = await SendAsync(otherClient, HttpMethod.Put, path, new { name = "Foreign" }, otherCsrf, saved.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreignRename.StatusCode);

        var participants = $"{path}/participants";
        var selection = new { kind = "monsters", templateId = monster.Id, quantity = 4 };
        using var foreignAdd = await SendAsync(otherClient, HttpMethod.Post, participants, selection, otherCsrf, saved.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreignAdd.StatusCode);
        using var foreignTemplate = await SendAsync(client, HttpMethod.Post, participants,
            new { kind = "monsters", templateId = otherMonster.Id }, csrf, saved.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreignTemplate.StatusCode);
        using var noWriteCsrf = await SendAsync(client, HttpMethod.Post, participants, selection, etag: saved.Tag);
        Assert.Equal(HttpStatusCode.BadRequest, noWriteCsrf.StatusCode);
        using var noVersion = await SendAsync(client, HttpMethod.Post, participants, selection, csrf);
        Assert.Equal((HttpStatusCode)428, noVersion.StatusCode);
        foreach (var quantity in new[] { 0, 101 })
        {
            using var invalid = await SendAsync(client, HttpMethod.Post, participants, selection with { quantity = quantity }, csrf, saved.Tag);
            Assert.Equal(HttpStatusCode.BadRequest, invalid.StatusCode);
        }

        var results = await Task.WhenAll(Enumerable.Range(0, 2).Select(_ =>
            SendAsync(client, HttpMethod.Post, participants, selection, csrf, saved.Tag)));
        using var first = results[0];
        using var second = results[1];
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.PreconditionFailed);
        using var reopened = await client.GetAsync(path);
        saved = await ReadEncounterAsync(reopened);
        Assert.Equal(4, saved.Detail.Participants.Length);
        Assert.Equal(Enumerable.Range(1, 4), saved.Detail.Participants.Select(entry => entry.Number));
        var colorPath = $"{participants}/{saved.Detail.Participants[0].Id}/color";
        using var foreignColor = await SendAsync(otherClient, HttpMethod.Put, colorPath, new { color = "#202020" }, otherCsrf, saved.Tag);
        Assert.Equal(HttpStatusCode.NotFound, foreignColor.StatusCode);
    }

    private static async Task<(string Path, VersionedPreparedEncounter Saved)> CreateEncounterAsync(
        HttpClient client, string name, string csrf)
    {
        using var response = await SendAsync(client, HttpMethod.Post, EncountersPath, new { name }, csrf);
        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        var saved = await ReadEncounterAsync(response);
        var path = $"{EncountersPath}/{saved.Detail.Id}";
        Assert.EndsWith(path, response.Headers.Location?.ToString());
        return (path, saved);
    }

    private static async Task<VersionedPreparedEncounter> AddAsync(HttpClient client, string path, object selection,
        string tag, string csrf)
    {
        using var response = await SendAsync(client, HttpMethod.Post, $"{path}/participants", selection, csrf, tag);
        return await ReadEncounterAsync(response);
    }

    private static async Task<VersionedPreparedEncounter> ReadEncounterAsync(HttpResponseMessage response)
    {
        Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        var detail = Assert.IsType<EncounterDetail>(await response.Content.ReadFromJsonAsync<EncounterDetail>());
        return new VersionedPreparedEncounter(detail, GetTag(response));
    }

    private sealed record EncounterSummary(Guid Id, string Name, int ParticipantCount);
    private sealed record EncounterDetail(Guid Id, string Name, EncounterParticipant[] Participants);
    private sealed record EncounterParticipant(Guid Id, int Number, string Color, string Kind, Guid TemplateId, string Name,
        int MaxHitPoints, bool IsArchived, FieldOverride<string>? NameOverride, FieldOverride<int>? MaxHitPointsOverride);
    private sealed record FieldOverride<T>(T TemplateValue, bool TemplateChanged);
    private sealed record VersionedPreparedEncounter(EncounterDetail Detail, string Tag);
}
