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
        TurnState = after;
        Version = Guid.NewGuid();
        return new CombatTurnCommand(Id, requestId, action, executedAt, before, after, combatantId, actionDescription, trigger);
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

    internal CombatTurnCommand? ApplyPlayerAction(Guid requestId, DateTimeOffset executedAt, Guid target, int? amount, string? kind)
    {
        if (Status != CombatStatus.Active || TurnState is not { } turn || target == turn.ActiveCombatantId ||
            !Participants.Any(entry => entry.Id == turn.ActiveCombatantId && entry.Kind == "characters"))
        {
            return null;
        }
        var participant = Participants.FirstOrDefault(entry => entry.Id == target);
        if (participant is null || (amount is null && kind is null))
        {
            return null;
        }

        var updated = participant;
        CombatConditionChange? condition = null;
        if (kind is not null)
        {
            var conditions = participant.Conditions ?? [];
            if (!CombatConditionCatalog.Kinds.Contains(kind) || conditions.Any(entry => entry.Kind == kind))
            {
                return null;
            }
            condition = new CombatConditionChange(kind, participant.Conditions, conditions.Add(new AppliedCondition(kind)));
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

    internal NpcAttackPreview? PreviewNpcAttack(int sequenceIndex, Guid targetCombatantId, int seed, IReadOnlyList<NpcAttackAdjustment?> adjustments)
    {
        if (SelectNpcAttack(sequenceIndex, targetCombatantId) is not { } selection)
        {
            return null;
        }

        return NpcAttackPreview.RollFromSeed(selection.Attacker, selection.Target, selection.Sequence, seed, adjustments);
    }

    internal HitPointChange? ReviewNpcAttack(int sequenceIndex, Guid targetCombatantId, int amount)
    {
        return SelectNpcAttack(sequenceIndex, targetCombatantId) is { } selection
            ? CalculateNpcAttackDamage(selection.Target, amount)
            : null;
    }

    internal CombatTurnCommand? ConfirmNpcAttack(Guid requestId, DateTimeOffset executedAt, int sequenceIndex,
        Guid targetCombatantId, int amount)
    {
        if (TurnState is not { } turn || SelectNpcAttack(sequenceIndex, targetCombatantId) is not { } selection ||
            CalculateNpcAttackDamage(selection.Target, amount) is not { } change)
        {
            return null;
        }

        ApplyHitPointChange(selection.Target, change);
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.NpcAttack, executedAt, turn, turn,
            targetCombatantId, null, null, change, selection.Sequence.Name);
    }

    private (CombatantSnapshot Attacker, CombatantSnapshot Target, AttackSequence Sequence)? SelectNpcAttack(
        int sequenceIndex, Guid targetCombatantId)
    {
        if (Status != CombatStatus.Active || TurnState is not { } turn || targetCombatantId == turn.ActiveCombatantId)
        {
            return null;
        }

        var attacker = Participants.FirstOrDefault(entry => entry.Id == turn.ActiveCombatantId && entry.Kind == "monsters");
        var target = Participants.FirstOrDefault(entry => entry.Id == targetCombatantId);
        if (attacker is null || target is null || attacker.AttackSequences.IsDefaultOrEmpty ||
            sequenceIndex < 0 || sequenceIndex >= attacker.AttackSequences.Length)
        {
            return null;
        }

        return (attacker, target, attacker.AttackSequences[sequenceIndex]);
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
        if (original.HitPoints is not null || original.Condition is not null)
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
                reversed = hitPoints with
                {
                    BeforeCurrent = hitPoints.AfterCurrent,
                    BeforeTemporary = hitPoints.AfterTemporary,
                    AfterCurrent = hitPoints.BeforeCurrent,
                    AfterTemporary = hitPoints.BeforeTemporary
                };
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
        else
        {
            Version = Guid.NewGuid();
        }

        var restoredTurn = original.BeforeTurn ?? turn;
        TurnState = restoredTurn;
        return new CombatTurnCommand(Id, requestId, CombatTurnAction.Undo, executedAt, turn, restoredTurn,
            original.Target, null, null, reversed, undoneSequence: command.Sequence, condition: reversedCondition);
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
    ImmutableArray<AttackSequence> AttackSequences, ImmutableArray<AppliedCondition>? Conditions = null);
