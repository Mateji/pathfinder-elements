using System.Text.Json.Serialization;
using Microsoft.EntityFrameworkCore;
using PathfinderElements.Api.Persistence;

namespace PathfinderElements.Api.Combats;

internal static partial class CombatEndpoints
{
    private static async Task<IResult> PreviewNpcAttackAsync(Guid id, NpcAttackPreviewRequest request, HttpContext context,
        PathfinderDbContext database)
    {
        var combat = await OwnedCombat(id, context, database).AsNoTracking().SingleOrDefaultAsync(context.RequestAborted);
        if (combat is null)
        {
            return Results.NotFound();
        }
        if (CheckVersion(context, combat) is { } error)
        {
            return error;
        }
        if (combat.Status != CombatStatus.Active || combat.TurnState is null)
        {
            return Results.Conflict(new { code = "turnNotAvailable" });
        }

        var preview = combat.PreviewNpcAttack(request.SequenceIndex, request.TargetCombatantId);
        if (preview is null)
        {
            return Results.ValidationProblem(new Dictionary<string, string[]> { ["attack"] = ["invalidNpcAttackPreview"] });
        }
        context.Response.Headers.CacheControl = "no-store";
        return Results.Ok(preview);
    }

    [JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
    [JsonNumberHandling(JsonNumberHandling.Strict)]
    internal sealed record NpcAttackPreviewRequest([property: JsonRequired] int SequenceIndex, Guid TargetCombatantId);
}
