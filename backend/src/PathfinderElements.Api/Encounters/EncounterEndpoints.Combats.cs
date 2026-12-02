using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PathfinderElements.Api.Combats;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Encounters;

internal static partial class EncounterEndpoints
{
    private static async Task<IResult> ListCombatsAsync(Guid id, HttpContext context, PathfinderDbContext database)
    {
        var cancellationToken = context.RequestAborted;
        if (!await OwnedEncounters(context, database).AnyAsync(encounter => encounter.Id == id, cancellationToken))
        {
            return Results.NotFound();
        }

        var summaries = await EncounterCombats(id, context, database)
            .OrderByDescending(combat => combat.StartedAt)
            .ThenBy(combat => combat.Id)
            .Select(combat => new { combat.Id, combat.Name, combat.Status, combat.StartedAt, combat.ClosedAt })
            .ToListAsync(cancellationToken);
        return Results.Ok(summaries);
    }

    private static async Task<IResult> StartCombatAsync(Guid id, StartCombatRequest request, HttpContext context,
        PathfinderDbContext database)
    {
        if (request.RequestId == Guid.Empty)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["requestId"] = ["required"] });
        }

        var requestedHitPoints = new Dictionary<Guid, StartingHitPoints>();
        foreach (var entry in request.Participants ?? [])
        {
            if (entry is null || entry.ParticipantId == Guid.Empty ||
                !requestedHitPoints.TryAdd(entry.ParticipantId, new StartingHitPoints(entry.CurrentHitPoints, entry.TemporaryHitPoints)))
            {
                return InvalidParticipants("invalidParticipantSelection");
            }
        }

        var cancellationToken = context.RequestAborted;
        var ownerId = OwnerId(context);
        await using var transaction = await database.Database.BeginTransactionAsync(cancellationToken);
        // Serialize starts for this preparation and prevent changes to its roster while building the snapshot.
        var sourceIds = await database.Database.SqlQuery<Guid>($"""
            SELECT id FROM prepared_encounters WHERE id = {id} AND owner_user_id = {ownerId} FOR UPDATE
            """).ToListAsync(cancellationToken);
        if (sourceIds.Count == 0)
        {
            return Results.NotFound();
        }

        var combats = EncounterCombats(id, context, database).AsNoTracking();
        var previous = await combats.SingleOrDefaultAsync(combat => combat.StartRequestId == request.RequestId, cancellationToken);
        if (previous is not null)
        {
            return CombatEndpoints.ToResult(context, previous);
        }

        var activeId = await combats.Where(combat => combat.ClosedAt == null)
            .Select(combat => (Guid?)combat.Id).SingleOrDefaultAsync(cancellationToken);
        if (activeId is Guid combatId)
        {
            return Results.Conflict(new { code = "combatAlreadyStarted", combatId });
        }

        // Read and validate the preparation against the same template values that will enter the combat.
        await LockCombatTemplatesAsync(id, database, cancellationToken);
        var representation = await ReadAsync(id, context, database);
        if (CheckVersion(context, representation!) is { } versionError)
        {
            return versionError;
        }

        var source = await OwnedEncounters(context, database).AsNoTracking()
            .Include(encounter => encounter.Participants).ThenInclude(participant => participant.CharacterTemplate)
            .Include(encounter => encounter.Participants).ThenInclude(participant => participant.MonsterTemplate)
            .SingleAsync(encounter => encounter.Id == id, cancellationToken);
        var (combat, error) = Combat.Start(source, request.RequestId, requestedHitPoints, CombatEndpoints.UtcNow());
        if (combat is null)
        {
            return InvalidParticipants(error!);
        }

        database.Combats.Add(combat);
        await database.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        return CombatEndpoints.ToResult(context, combat, created: true);
    }

    private static IQueryable<Combat> EncounterCombats(Guid id, HttpContext context, PathfinderDbContext database)
    {
        var ownerId = OwnerId(context);
        return database.Combats.Where(combat => combat.SourceEncounterId == id && combat.OwnerUserId == ownerId);
    }

    private static async Task LockCombatTemplatesAsync(Guid encounterId, PathfinderDbContext database, CancellationToken cancellationToken)
    {
        await database.Database.SqlQuery<Guid>($"""
            SELECT id FROM character_templates
            WHERE id IN (SELECT character_template_id FROM encounter_participants WHERE encounter_id = {encounterId})
            ORDER BY id FOR SHARE
            """).ToListAsync(cancellationToken);
        await database.Database.SqlQuery<Guid>($"""
            SELECT id FROM monster_templates
            WHERE id IN (SELECT monster_template_id FROM encounter_participants WHERE encounter_id = {encounterId})
            ORDER BY id FOR SHARE
            """).ToListAsync(cancellationToken);
    }

    private static IResult InvalidParticipants(string code)
    {
        return Results.ValidationProblem(new Dictionary<string, string[]> { ["participants"] = [code] });
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    internal sealed record StartCombatRequest(Guid RequestId, StartParticipantRequest?[]? Participants);

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    internal sealed record StartParticipantRequest(Guid ParticipantId, int? CurrentHitPoints, int? TemporaryHitPoints);
}
