using System.Collections.Immutable;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using PathfinderElements.Api.Encounters;
using PathfinderElements.Api.Library;

namespace PathfinderElements.Api.Combats;

internal sealed class Combat
{
    private Combat()
    {
    }

    private Combat(PreparedEncounter encounter, Guid startRequestId, DateTimeOffset startedAt,
        ImmutableArray<CombatantSnapshot> participants)
    {
        Id = Guid.NewGuid();
        OwnerUserId = encounter.OwnerUserId;
        SourceEncounterId = encounter.Id;
        StartRequestId = startRequestId;
        Name = encounter.Name;
        StartedAt = startedAt;
        Version = Guid.NewGuid();
        Participants = participants;
        Initiative = CombatInitiative.RollNpcs(participants, RollD20);
    }

    public Guid Id { get; private set; }
    public string OwnerUserId { get; private set; } = null!;
    public Guid SourceEncounterId { get; private set; }
    public Guid StartRequestId { get; private set; }
    public string Name { get; private set; } = null!;
    public DateTimeOffset StartedAt { get; private set; }
    public DateTimeOffset? ClosedAt { get; private set; }
    public CombatStatus Status { get; private set; } = CombatStatus.Active;
    public Guid Version { get; private set; }
    public ImmutableArray<CombatantSnapshot> Participants { get; private set; }
    public CombatInitiative? Initiative { get; private set; }
    public CombatTurnState? TurnState { get; private set; }

    internal static (Combat? Combat, string? Error) Start(PreparedEncounter encounter, Guid requestId,
        IReadOnlyDictionary<Guid, StartingHitPoints> requestedHitPoints, DateTimeOffset startedAt)
    {
        if (encounter.Participants.Count == 0)
        {
            return (null, "encounterEmpty");
        }

        var knownParticipants = encounter.Participants.Select(participant => participant.Id).ToHashSet();
        if (requestedHitPoints.Keys.Any(id => !knownParticipants.Contains(id)))
        {
            return (null, "unknownParticipant");
        }

        var participants = ImmutableArray.CreateBuilder<CombatantSnapshot>(encounter.Participants.Count);
        foreach (var participant in encounter.Participants.OrderBy(participant => participant.Number))
        {
            var monster = participant.MonsterTemplate;
            var character = participant.CharacterTemplate;
            var templateStatistics = monster?.Statistics ?? character!.Statistics;
            var statistics = participant.MaxHitPointsOverride is int maximum
                ? templateStatistics.WithMaxHitPoints(maximum)
                : templateStatistics;
            requestedHitPoints.TryGetValue(participant.Id, out var requested);
            var current = requested.Current ?? statistics.MaxHitPoints;
            var temporary = requested.Temporary ?? 0;
            if (current > statistics.MaxHitPoints || temporary < 0)
            {
                return (null, "invalidStartingHitPoints");
            }

            participants.Add(new CombatantSnapshot(
                Guid.NewGuid(), participant.Id, (participant.CharacterTemplateId ?? participant.MonsterTemplateId)!.Value,
                monster is null ? "characters" : "monsters", participant.Number, participant.Color,
                participant.NameOverride ?? monster?.Name ?? character!.Name, statistics, current, temporary, monster?.AttackSequences ?? []));
        }

        return (new Combat(encounter, requestId, startedAt, participants.MoveToImmutable()), null);
    }

    internal void Close(CombatStatus status, DateTimeOffset closedAt)
    {
        if (ClosedAt is not null || status is not (CombatStatus.Completed or CombatStatus.Aborted))
        {
            throw new InvalidOperationException("Only an open combat can be completed or aborted.");
        }

        Status = status;
        ClosedAt = closedAt;
        Version = Guid.NewGuid();
    }

    internal CombatTurnCommand? ChangePause(Guid requestId, DateTimeOffset executedAt, CombatTurnAction action)
    {
        var status = (Status, action) switch
        {
            (CombatStatus.Active, CombatTurnAction.Pause) => CombatStatus.Paused,
            (CombatStatus.Paused, CombatTurnAction.Resume) => CombatStatus.Active,
            _ => (CombatStatus?)null
        };
        if (status is null)
        {
            return null;
        }

        Status = status.Value;
        Version = Guid.NewGuid();
        return new CombatTurnCommand(Id, requestId, action, executedAt, TurnState, TurnState, null, null, null);
    }

    internal void ConfirmInitiative(Guid requestId, DateTimeOffset confirmedAt, IReadOnlyDictionary<Guid, long> playerResults,
        ImmutableArray<Guid> awareCombatants)
    {
        if (Status != CombatStatus.Active || Initiative?.Confirmation is not null)
        {
            throw new InvalidOperationException("Only an active combat with an open initiative can be confirmed.");
        }

        var initiative = Initiative ?? CombatInitiative.RollNpcs(Participants, RollD20);
        Initiative = initiative.Confirm(Participants, playerResults, requestId, confirmedAt, RollD20);
        TurnState = CombatTurnState.Start(Initiative.Confirmation!.Order.Select(entry => entry.CombatantId).ToImmutableArray(), awareCombatants);
        Version = Guid.NewGuid();
    }

    internal bool HasValidSurpriseSelection(ImmutableArray<Guid> awareCombatants)
    {
        var combatantIds = Participants.Select(combatant => combatant.Id).ToHashSet();
        return awareCombatants.Distinct().Count() == awareCombatants.Length && awareCombatants.All(combatantIds.Contains);
    }

    internal CombatTurnCommand? ChangeTurn(Guid requestId, DateTimeOffset executedAt, CombatTurnAction action,
        Guid? combatantId, ImmutableArray<Guid> order, string? actionDescription = null, string? trigger = null)
    {
        if (Status != CombatStatus.Active || TurnState is not { } before)
        {
            return null;
        }
        var initialOrder = Initiative!.Confirmation!.Order;
        var activeInitiative = before.ChangedInitiative is { } counts && counts.TryGetValue(before.ActiveCombatantId, out var current)
            ? current : initialOrder.First(entry => entry.CombatantId == before.ActiveCombatantId).Result;
        if (before.Apply(action, combatantId, order, activeInitiative, actionDescription, trigger) is not { } after)
        {
            return null;
        }

        var originalIds = initialOrder.Select(entry => entry.CombatantId);
        after = after with
        {
            ManualOrder = action == CombatTurnAction.Reorder
                ? !after.Order.SequenceEqual(originalIds)
                : before.ManualOrder ?? !before.Order.SequenceEqual(originalIds)
        };
        var expiredConditions = ExpireConditions(before.CrossedBoundaries(action, after));
        TurnState = after;
        Version = Guid.NewGuid();
        return new CombatTurnCommand(Id, requestId, action, executedAt, before, after, combatantId, actionDescription, trigger,
            expiredConditions: expiredConditions);
    }

    internal CombatTurnCommand? ChangeHitPoints(Guid requestId, DateTimeOffset executedAt, Guid target,
        string operation, int amount)
    {
        if (Status != CombatStatus.Active || TurnState is not { } turn)
        {
            return null;
        }
        var participant = Participants.FirstOrDefault(entry => entry.Id == target);
        if (participant is null || HitPointChange.Calculate(operation, amount, participant.CurrentHitPoints,
            participant.TemporaryHitPoints, participant.Statistics.MaxHitPoints) is not { } change)
        {
            return null;
        }

        ApplyHitPointChange(participant, change);
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.HitPoints, executedAt, turn, turn, target, null, null, change);
    }

    internal CombatTurnCommand? ApplyPlayerAction(Guid requestId, DateTimeOffset executedAt, Guid target, int? amount, string? kind,
        ConditionDuration? duration = null)
    {
        if (Status != CombatStatus.Active || TurnState is not { } turn || target == turn.ActiveCombatantId ||
            !Participants.Any(entry => entry.Id == turn.ActiveCombatantId && entry.Kind == "characters"))
        {
            return null;
        }
        var participant = Participants.FirstOrDefault(entry => entry.Id == target);
        if (participant is null || (kind is null && (amount is null || duration is not null)))
        {
            return null;
        }

        var updated = participant;
        CombatConditionChange? condition = null;
        if (kind is not null)
        {
            condition = AddCondition(participant, kind, duration, turn.Round);
            if (condition is null)
            {
                return null;
            }
            updated = updated with { Conditions = condition.After };
        }

        HitPointChange? hitPoints = null;
        if (amount is int damage)
        {
            hitPoints = HitPointChange.Calculate("damage", damage, participant.CurrentHitPoints,
                participant.TemporaryHitPoints, participant.Statistics.MaxHitPoints);
            if (hitPoints is null)
            {
                return null;
            }
            updated = WithHitPointChange(updated, hitPoints);
        }

        ReplaceParticipant(participant, updated);
        var action = condition is null ? CombatTurnAction.PlayerDamage : CombatTurnAction.PlayerAction;
        return new CombatTurnCommand(Id, requestId, action, executedAt, turn, turn, target, null, null, hitPoints, condition: condition);
    }

    internal CombatTurnCommand? ApplyCondition(Guid requestId, DateTimeOffset executedAt, Guid target, string kind,
        ConditionDuration? duration)
    {
        var participant = Participants.FirstOrDefault(entry => entry.Id == target);
        if (Status != CombatStatus.Active || TurnState is not { } turn || participant is null ||
            AddCondition(participant, kind, duration, turn.Round) is not { } change)
        {
            return null;
        }
        ReplaceParticipant(participant, participant with { Conditions = change.After });
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.ApplyCondition, executedAt, turn, turn, target,
            null, null, condition: change);
    }

    private CombatConditionChange? AddCondition(CombatantSnapshot participant, string kind, ConditionDuration? duration, int round)
    {
        var conditions = participant.Conditions ?? [];
        if (!CombatConditionCatalog.Kinds.Contains(kind) || conditions.Any(entry => entry.Kind == kind))
        {
            return null;
        }
        ConditionExpiry? expiry = null;
        if (duration is not null)
        {
            if (duration.Rounds < 1 || duration.Rounds > int.MaxValue - round ||
                duration.Boundary is not ("turnStart" or "turnEnd") ||
                !Participants.Any(entry => entry.Id == duration.CombatantId))
            {
                return null;
            }
            expiry = new ConditionExpiry(round + duration.Rounds, duration.CombatantId, duration.Boundary);
        }
        return new CombatConditionChange(kind, participant.Conditions, conditions.Add(new AppliedCondition(kind, expiry)));
    }

    internal CombatTurnCommand? ConfirmInjury(Guid requestId, DateTimeOffset executedAt, Guid target, InjuryAssessment assessment)
    {
        var participant = Participants.FirstOrDefault(entry => entry.Id == target);
        if (Status != CombatStatus.Active || TurnState is not { } turn || participant is null ||
            assessment.Constitution is < 0 || assessment.Status is not ("none" or "disabled" or "dying" or "stable" or "dead"))
        {
            return null;
        }
        if (participant.Injury == assessment)
        {
            return null;
        }
        ReplaceParticipant(participant, participant with { Injury = assessment });
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.Injury, executedAt, turn, turn, target,
            null, null, injury: new InjuryChange(participant.Injury, assessment));
    }

    internal CombatTurnCommand? RemoveCondition(Guid requestId, DateTimeOffset executedAt, Guid target, string kind)
    {
        if (Status != CombatStatus.Active || TurnState is not { } turn)
        {
            return null;
        }
        var participant = Participants.FirstOrDefault(entry => entry.Id == target);
        if (participant?.Conditions is not { } conditions || conditions.FirstOrDefault(entry => entry.Kind == kind) is not { } active)
        {
            return null;
        }

        var change = new CombatConditionChange(kind, conditions, conditions.Remove(active));
        ReplaceParticipant(participant, participant with { Conditions = change.After });
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.RemoveCondition, executedAt, turn, turn,
            target, null, null, condition: change);
    }

    private ImmutableArray<ExpiredConditions>? ExpireConditions(IReadOnlyList<(int Round, Guid CombatantId, string Boundary)> boundaries)
    {
        if (boundaries.Count == 0)
        {
            return null;
        }

        var changes = ImmutableArray.CreateBuilder<ExpiredConditions>();
        var updated = Participants;
        for (var index = 0; index < Participants.Length; index++)
        {
            var participant = Participants[index];
            if (participant.Conditions is not { IsDefaultOrEmpty: false } before)
            {
                continue;
            }
            var after = before.RemoveAll(condition => condition.Expiry is { } expiry && boundaries.Any(boundary =>
                boundary.Round >= expiry.EarliestRound && boundary.CombatantId == expiry.CombatantId && boundary.Boundary == expiry.Boundary));
            if (before.Length != after.Length)
            {
                updated = updated.SetItem(index, participant with { Conditions = after });
                changes.Add(new ExpiredConditions(participant.Id, before, after));
            }
        }

        Participants = updated;
        return changes.Count == 0 ? null : changes.ToImmutable();
    }

    private bool RestoreExpiredConditions(ImmutableArray<ExpiredConditions> expirations)
    {
        var updated = Participants;
        foreach (var expiration in expirations)
        {
            var participant = updated.FirstOrDefault(entry => entry.Id == expiration.TargetId);
            if (participant is null || !(participant.Conditions ?? []).SequenceEqual(expiration.After))
            {
                return false;
            }
            updated = updated.Replace(participant, participant with { Conditions = expiration.Before });
        }
        Participants = updated;
        Version = Guid.NewGuid();
        return true;
    }

    internal NpcAttackPreview? PreviewNpcAttack(int sequenceIndex, NpcAttackTargeting targeting, int seed,
        IReadOnlyList<NpcAttackAdjustment?> adjustments)
    {
        if (SelectNpcAttack(sequenceIndex, targeting) is not { } selection)
        {
            return null;
        }

        return NpcAttackPreview.RollFromSeed(selection.Attacker, selection.Targets, selection.Sequence, seed, adjustments);
    }

    internal ImmutableArray<NpcAttackTargetResult>? ReviewNpcAttack(int sequenceIndex, NpcAttackTargeting targeting,
        int? amount, IReadOnlyList<NpcAttackTargetDamage?>? damageByTarget)
    {
        return SelectNpcAttack(sequenceIndex, targeting) is { } selection
            ? ProjectNpcAttackDamage(selection.Targets, amount, damageByTarget)
            : null;
    }

    internal CombatTurnCommand? ConfirmNpcAttack(Guid requestId, DateTimeOffset executedAt, int sequenceIndex,
        NpcAttackTargeting targeting, int? amount, IReadOnlyList<NpcAttackTargetDamage?>? damageByTarget)
    {
        if (TurnState is not { } turn || SelectNpcAttack(sequenceIndex, targeting) is not { } selection ||
            ProjectNpcAttackDamage(selection.Targets, amount, damageByTarget) is not { } changes ||
            !ApplyNpcAttackResults(changes))
        {
            return null;
        }

        return new CombatTurnCommand(Id, requestId, CombatTurnAction.NpcAttack, executedAt, turn, turn,
            null, null, null, attackSequenceName: selection.Sequence.Name, attackTargets: changes);
    }

    private (CombatantSnapshot Attacker, ImmutableArray<CombatantSnapshot> Targets, AttackSequence Sequence)? SelectNpcAttack(
        int sequenceIndex, NpcAttackTargeting targeting)
    {
        if (Status != CombatStatus.Active || TurnState is not { } turn)
        {
            return null;
        }

        var attacker = Participants.FirstOrDefault(entry => entry.Id == turn.ActiveCombatantId && entry.Kind == "monsters");
        if (attacker is null || attacker.AttackSequences.IsDefaultOrEmpty ||
            sequenceIndex < 0 || sequenceIndex >= attacker.AttackSequences.Length)
        {
            return null;
        }

        var sequence = attacker.AttackSequences[sequenceIndex];
        if (targeting.SharedTarget.HasValue == (targeting.StepTargets is not null) ||
            targeting.StepTargets is { } steps && steps.Count != sequence.Attacks.Length)
        {
            return null;
        }

        var targetIds = targeting.StepTargets ?? Enumerable.Repeat(targeting.SharedTarget!.Value, sequence.Attacks.Length).ToArray();
        var targets = ImmutableArray.CreateBuilder<CombatantSnapshot>(targetIds.Count);
        foreach (var targetId in targetIds)
        {
            var target = Participants.FirstOrDefault(entry => entry.Id == targetId);
            if (target is null || target.Id == attacker.Id)
            {
                return null;
            }
            targets.Add(target);
        }
        return (attacker, targets.MoveToImmutable(), sequence);
    }

    private static ImmutableArray<NpcAttackTargetResult>? ProjectNpcAttackDamage(ImmutableArray<CombatantSnapshot> targets,
        int? amount, IReadOnlyList<NpcAttackTargetDamage?>? damageByTarget)
    {
        var groups = targets.Select((target, index) => (Target: target, Index: index)).GroupBy(step => step.Target.Id).ToArray();
        var amounts = new Dictionary<Guid, int>();
        if (amount is int sharedAmount && damageByTarget is null && groups.Length == 1)
        {
            amounts.Add(groups[0].Key, sharedAmount);
        }
        else if (amount is null && damageByTarget?.Count == groups.Length)
        {
            foreach (var damage in damageByTarget)
            {
                if (damage is null || !amounts.TryAdd(damage.TargetId, damage.Amount))
                {
                    return null;
                }
            }
        }
        else
        {
            return null;
        }

        var results = ImmutableArray.CreateBuilder<NpcAttackTargetResult>(groups.Length);
        foreach (var group in groups)
        {
            if (!amounts.TryGetValue(group.Key, out var damage) ||
                CalculateNpcAttackDamage(group.First().Target, damage) is not { } hitPoints)
            {
                return null;
            }
            results.Add(new NpcAttackTargetResult(group.Key, hitPoints, group.Select(step => step.Index).ToImmutableArray()));
        }
        return results.MoveToImmutable();
    }

    private bool ApplyNpcAttackResults(ImmutableArray<NpcAttackTargetResult> changes)
    {
        var updated = Participants;
        foreach (var change in changes)
        {
            var target = updated.FirstOrDefault(participant => participant.Id == change.TargetId);
            if (target is null || target.CurrentHitPoints != change.HitPoints.BeforeCurrent ||
                target.TemporaryHitPoints != change.HitPoints.BeforeTemporary)
            {
                return false;
            }
            updated = updated.Replace(target, WithHitPointChange(target, change.HitPoints));
        }

        Participants = updated;
        Version = Guid.NewGuid();
        return true;
    }

    internal CombatTurnCommand? UndoTurnCommand(Guid requestId, DateTimeOffset executedAt, CombatTurnCommand command)
    {
        var original = command.Change;
        if (Status != CombatStatus.Active || TurnState is not { } turn || command.CombatId != Id || !command.CanUndo ||
            turn.Round != original.AfterRound || turn.ActiveCombatantId != original.AfterCombatantId)
        {
            return null;
        }

        HitPointChange? reversed = null;
        CombatConditionChange? reversedCondition = null;
        ImmutableArray<NpcAttackTargetResult>? reversedTargets = null;
        InjuryChange? reversedInjury = null;
        if (original.Injury is { } injury)
        {
            var participant = Participants.FirstOrDefault(entry => entry.Id == original.Target);
            if (participant is null || participant.Injury != injury.After)
            {
                return null;
            }
            reversedInjury = new InjuryChange(injury.After, injury.Before);
            ReplaceParticipant(participant, participant with { Injury = injury.Before });
        }
        else if (original.AttackTargets is { IsDefaultOrEmpty: false } attackTargets)
        {
            reversedTargets = attackTargets.Select(target => target with { HitPoints = ReverseHitPoints(target.HitPoints) }).ToImmutableArray();
            if (!ApplyNpcAttackResults(reversedTargets.Value))
            {
                return null;
            }
        }
        else if (original.HitPoints is not null || original.Condition is not null)
        {
            var participant = Participants.FirstOrDefault(entry => entry.Id == original.Target);
            if (participant is null)
            {
                return null;
            }
            var restoredParticipant = participant;
            if (original.HitPoints is { } hitPoints)
            {
                if (participant.CurrentHitPoints != hitPoints.AfterCurrent || participant.TemporaryHitPoints != hitPoints.AfterTemporary)
                {
                    return null;
                }
                reversed = ReverseHitPoints(hitPoints);
                restoredParticipant = WithHitPointChange(restoredParticipant, reversed);
            }
            if (original.Condition is { } condition)
            {
                if (!(participant.Conditions ?? []).SequenceEqual(condition.After ?? []))
                {
                    return null;
                }
                reversedCondition = condition with { Before = condition.After, After = condition.Before };
                restoredParticipant = restoredParticipant with { Conditions = reversedCondition.After };
            }
            ReplaceParticipant(participant, restoredParticipant);
        }
        else if (original.ExpiredConditions is { IsDefaultOrEmpty: false } expirations)
        {
            if (!RestoreExpiredConditions(expirations))
            {
                return null;
            }
        }
        else
        {
            Version = Guid.NewGuid();
        }

        var restoredTurn = original.BeforeTurn ?? turn;
        TurnState = restoredTurn;
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.Undo, executedAt, turn, restoredTurn,
            original.Target, null, null, reversed, undoneSequence: command.Sequence, condition: reversedCondition,
            attackTargets: reversedTargets, expiredConditions: original.ExpiredConditions, injury: reversedInjury);
    }

    private static HitPointChange ReverseHitPoints(HitPointChange hitPoints)
    {
        return hitPoints with
        {
            BeforeCurrent = hitPoints.AfterCurrent,
            BeforeTemporary = hitPoints.AfterTemporary,
            AfterCurrent = hitPoints.BeforeCurrent,
            AfterTemporary = hitPoints.BeforeTemporary
        };
    }

    private static HitPointChange? CalculateNpcAttackDamage(CombatantSnapshot target, int amount)
    {
        if (amount == 0)
        {
            return new HitPointChange("damage", 0, target.CurrentHitPoints, target.TemporaryHitPoints,
                target.CurrentHitPoints, target.TemporaryHitPoints);
        }

        return HitPointChange.Calculate("damage", amount, target.CurrentHitPoints, target.TemporaryHitPoints,
            target.Statistics.MaxHitPoints);
    }

    private void ApplyHitPointChange(CombatantSnapshot participant, HitPointChange change)
    {
        ReplaceParticipant(participant, WithHitPointChange(participant, change));
    }

    private static CombatantSnapshot WithHitPointChange(CombatantSnapshot participant, HitPointChange change)
    {
        return participant with
        {
            CurrentHitPoints = change.AfterCurrent,
            TemporaryHitPoints = change.AfterTemporary
        };
    }

    private void ReplaceParticipant(CombatantSnapshot previous, CombatantSnapshot updated)
    {
        Participants = Participants.Replace(previous, updated);
        Version = Guid.NewGuid();
    }

    private static int RollD20()
    {
        return RandomNumberGenerator.GetInt32(1, 21);
    }
}

[JsonConverter(typeof(JsonStringEnumConverter<CombatStatus>))]
internal enum CombatStatus
{
    [JsonStringEnumMemberName("active")]
    Active,
    [JsonStringEnumMemberName("completed")]
    Completed,
    [JsonStringEnumMemberName("aborted")]
    Aborted,
    [JsonStringEnumMemberName("paused")]
    Paused
}

internal readonly record struct StartingHitPoints(int? Current, int? Temporary);

internal sealed record CombatantSnapshot(Guid Id, Guid SourceParticipantId, Guid SourceTemplateId, string Kind,
    int Number, string Color, string Name, CombatStatistics Statistics, int CurrentHitPoints, int TemporaryHitPoints,
    ImmutableArray<AttackSequence> AttackSequences, ImmutableArray<AppliedCondition>? Conditions = null,
    InjuryAssessment? Injury = null);

internal sealed record InjuryAssessment(int? Constitution, string Status);
internal sealed record InjuryChange(InjuryAssessment? Before, InjuryAssessment? After);
