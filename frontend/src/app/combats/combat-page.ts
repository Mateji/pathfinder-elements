import { ChangeDetectionStrategy, Component, computed, DestroyRef, DOCUMENT, inject, type OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule, type NgModel } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { checkSessionOnReturn } from '../api/session-on-return';
import { I18nService } from '../i18n/i18n.service';
import type { ClosedCombatStatus, CombatantSnapshot, CombatTurnChange, ConditionBoundary, HitPointOperation } from './combat-api';
import { InjuryEditor } from './injury-editor';
import { CombatLog } from './combat-log';
import { CombatStore } from './combat-store';
import { NpcAttackPreviewDialog } from './npc-attack-preview';

@Component({
    selector: 'app-combat-page',
    imports: [FormsModule, RouterLink, CombatLog, NpcAttackPreviewDialog, InjuryEditor],
    providers: [CombatStore],
    templateUrl: './combat-page.html',
    styleUrl: './combat-page.css',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class CombatPage implements OnInit {
    private readonly route = inject(ActivatedRoute);
    private readonly destroyRef = inject(DestroyRef);
    private readonly initiativeResults = signal<Record<string, string>>({});
    private readonly awareCombatants = signal<ReadonlySet<string>>(new Set());
    private initiativeRequestId: string | null = null;
    private combatId: string | null = null;

    readonly i18n = inject(I18nService);
    readonly store = inject(CombatStore);
    readonly secureOrigin = inject(DOCUMENT).location?.protocol === 'https:';
    readonly closeConfirmation = signal<ClosedCombatStatus | null>(null);
    readonly hpOperations: readonly HitPointOperation[] = ['damage', 'heal', 'addTemporary', 'removeTemporary', 'setCurrent'];
    readonly hpTarget = signal<string | null>(null);
    readonly hpOperation = signal<HitPointOperation>('damage');
    readonly hpAmount = signal<number | null>(null);
    readonly damageTarget = signal('');
    readonly damageAmount = signal<number | null>(null);
    readonly conditionSelection = signal('');
    readonly conditionRounds = signal<number | null>(null);
    readonly conditionReference = signal('');
    readonly conditionBoundary = signal<ConditionBoundary>('turnStart');
    readonly combatantNames = computed(() => new Map(this.store.combat()?.participants.map((participant) =>
        [participant.id, `#${participant.number} ${participant.name}`])));
    readonly maximumConditionRounds = computed(() => 2147483647 - (this.store.combat()?.turn?.round ?? 0));
    readonly conditionKinds = computed(() => {
        const labels = this.i18n.messages().combats.conditions.names;
        return [...this.store.combat()?.conditionKinds ?? []].sort((first, second) =>
            (labels[first] ?? first).localeCompare(labels[second] ?? second, this.i18n.language()));
    });
    readonly validHitPoints = computed(() => {
        const amount = this.hpAmount();
        const target = this.store.combat()?.participants.find((participant) => participant.id === this.hpTarget());
        if (!target || amount === null || !Number.isInteger(amount) || amount < -2147483648 || amount > 2147483647) {
            return false;
        }
        return this.hpOperation() === 'setCurrent' ? amount <= target.statistics.maxHitPoints : amount > 0;
    });
    readonly orderDraft = signal<string[] | null>(null);
    readonly readyDraft = signal<{ actionDescription: string; trigger: string } | null>(null);
    readonly collectingInitiative = computed(() => {
        const combat = this.store.combat();
        return combat?.status === 'active' && !combat.initiative?.order;
    });
    readonly roster = computed(() => {
        const combat = this.store.combat();
        if (!combat) {
            return [];
        }

        const order = combat.initiative?.order;
        const draftOrder = combat.status === 'active' ? this.orderDraft() : null;
        const combatantOrder = draftOrder ?? combat.turn?.order ?? order?.map((entry) => entry.combatantId);
        const participantsById = new Map(combat.participants.map((participant) => [participant.id, participant]));
        const participants = combatantOrder?.map((combatantId) => participantsById.get(combatantId))
            .filter((participant) => participant !== undefined) ?? combat.participants;
        const entries = new Map((order ?? combat.initiative?.npcRolls ?? []).map((entry) => [entry.combatantId, entry]));
        const eligible = new Set(combat.turn?.eligibleCombatantIds);
        const drafts = this.initiativeResults();
        return participants.map((participant) => {
            const draft = drafts[participant.id] ?? '';
            return {
                participant, entry: entries.get(participant.id), draft,
                valid: /^-?\d+$/.test(draft) && Number.isSafeInteger(Number(draft)),
                eligible: eligible.has(participant.id),
                waiting: combat.turn?.waiting?.[participant.id],
                changedInitiative: combat.turn?.changedInitiative?.[participant.id]
            };
        });
    });
    readonly playerRows = computed(() => this.roster().filter((row) => row.participant.kind === 'characters'));
    readonly validInitiative = computed(() => this.collectingInitiative() && this.playerRows().every((row) => row.valid));
    readonly activeCombatant = computed(() => {
        const combat = this.store.combat();
        return combat?.participants.find((participant) => participant.id === combat.turn?.activeCombatantId);
    });
    readonly damageTargets = computed(() => {
        const combat = this.store.combat();
        const active = this.activeCombatant();
        if (combat?.status !== 'active' || active?.kind !== 'characters') {
            return [];
        }
        return combat.participants.filter((participant) => participant.id !== active.id);
    });
    readonly selectedDamageTarget = computed(() => this.damageTargets().find((target) => target.id === this.damageTarget()));
    readonly availableConditions = computed(() => {
        const target = this.selectedDamageTarget();
        if (!target) {
            return [];
        }
        return this.conditionKinds().filter((kind) => !target.conditions?.some((condition) => condition.kind === kind));
    });
    readonly playerAction = computed<CombatTurnChange | null>(() => {
        const target = this.selectedDamageTarget();
        const amount = this.damageAmount();
        const condition = this.conditionSelection();
        if (!target || (amount !== null && (!Number.isInteger(amount) || amount < 1 || amount > 2147483647))) {
            return null;
        }
        if (condition) {
            if (!this.availableConditions().includes(condition)) {
                return null;
            }
            const rounds = this.conditionRounds();
            const combatantId = this.conditionReference();
            if (rounds !== null && (!Number.isInteger(rounds) || rounds < 1 || rounds > this.maximumConditionRounds() ||
                !this.combatantNames().has(combatantId))) {
                return null;
            }
            const change = {
                action: 'playerAction' as const, combatantId: target.id, condition,
                conditionDuration: rounds === null ? undefined : { rounds, combatantId, boundary: this.conditionBoundary() }
            };
            return amount === null ? change : { ...change, amount };
        }
        return amount === null ? null : { action: 'playerDamage', combatantId: target.id, amount };
    });
    readonly manuallyOrdered = computed(() => {
        const combat = this.store.combat();
        return combat?.turn?.manualOrder
            ?? !!combat?.turn?.order.some((combatantId, index) => combat.initiative?.order?.[index]?.combatantId !== combatantId);
    });
    readonly orderChanged = computed(() => {
        const order = this.store.combat()?.turn?.order;
        return !!this.orderDraft()?.some((combatantId, index) => order?.[index] !== combatantId);
    });

    constructor() {
        checkSessionOnReturn(() => this.store.checkSession());
    }

    combatToReopen(): string | null {
        return this.route.snapshot.paramMap.get('id');
    }

    ngOnInit(): void {
        if (this.secureOrigin) {
            this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reload());
        }
    }

    reload(): void {
        const id = this.combatToReopen();
        if (id) {
            if (id !== this.combatId) {
                this.combatId = id;
                this.initiativeResults.set({});
                this.awareCombatants.set(new Set());
                this.initiativeRequestId = null;
                this.orderDraft.set(null);
            }
            this.hpTarget.set(null);
            this.closeConfirmation.set(null);
            this.readyDraft.set(null);
            void this.store.open(id);
        }
    }

    editInitiative(combatantId: string, value: string): void {
        this.initiativeResults.update((drafts) => ({ ...drafts, [combatantId]: value }));
    }

    isAware(combatantId: string): boolean {
        return this.awareCombatants().has(combatantId);
    }

    setAware(combatantId: string, aware: boolean): void {
        const selected = new Set(this.awareCombatants());
        if (aware) {
            selected.add(combatantId);
        } else {
            selected.delete(combatantId);
        }
        this.awareCombatants.set(selected);
    }

    async confirmInitiative(): Promise<void> {
        if (this.store.busy() || !this.validInitiative()) {
            return;
        }

        this.initiativeRequestId ??= crypto.randomUUID();
        await this.store.confirmInitiative({
            requestId: this.initiativeRequestId,
            characters: this.playerRows().map((row) => ({ combatantId: row.participant.id, result: Number(row.draft) })),
            awareCombatantIds: [...this.awareCombatants()]
        });
    }

    async changeTurn(change: CombatTurnChange): Promise<void> {
        await this.store.changeTurn(change);
    }

    hasCondition(participant: CombatantSnapshot, kind: string): boolean {
        return participant.conditions?.some(condition => condition.kind === kind) ?? false;
    }

    async addCondition(combatantId: string, select: NgModel): Promise<void> {
        if (await this.store.changeTurn({ action: 'applyCondition', combatantId, condition: select.value })) {
            select.reset('');
        }
    }

    editHitPoints(combatantId: string): void {
        this.hpOperation.set('damage');
        this.hpAmount.set(null);
        this.hpTarget.set(combatantId);
    }

    async applyHitPoints(): Promise<void> {
        const combatantId = this.hpTarget();
        const amount = this.hpAmount();
        if (combatantId && amount !== null && this.validHitPoints() && await this.store.changeTurn({
            action: 'hitPoints', combatantId, operation: this.hpOperation(), amount
        })) {
            this.hpTarget.set(null);
        }
    }

    openPlayerAction(dialog: HTMLDialogElement): void {
        this.selectDamageTarget('');
        this.damageAmount.set(null);
        this.store.dismissSaveError();
        dialog.showModal();
    }

    selectDamageTarget(combatantId: string): void {
        this.damageTarget.set(combatantId);
        this.conditionSelection.set('');
        this.conditionRounds.set(null);
        this.conditionReference.set(this.activeCombatant()?.id ?? '');
        this.conditionBoundary.set('turnStart');
    }

    async applyPlayerAction(dialog: HTMLDialogElement): Promise<void> {
        const change = this.playerAction();
        if (change && this.store.feedback() !== 'stale' && await this.store.changeTurn(change)) {
            dialog.close();
        }
    }

    editReady(field: 'actionDescription' | 'trigger', value: string): void {
        this.readyDraft.update((draft) => draft ? { ...draft, [field]: value } : null);
    }

    async saveReady(): Promise<void> {
        const draft = this.readyDraft();
        if (draft?.actionDescription.trim() && draft.trigger.trim() &&
            await this.store.changeTurn({ action: 'ready', actionDescription: draft.actionDescription.trim(), trigger: draft.trigger.trim() })) {
            this.readyDraft.set(null);
        }
    }

    editOrder(): void {
        const order = this.store.combat()?.turn?.order;
        if (order) {
            this.orderDraft.set([...order]);
        }
    }

    moveInOrder(index: number, offset: -1 | 1): void {
        const order = this.orderDraft();
        const target = index + offset;
        if (!order || target < 0 || target >= order.length) {
            return;
        }

        const revised = [...order];
        [revised[index], revised[target]] = [revised[target], revised[index]];
        this.orderDraft.set(revised);
    }

    async saveOrder(): Promise<void> {
        const order = this.orderDraft();
        if (order && this.orderChanged() && await this.store.changeTurn({ action: 'reorder', order })) {
            this.orderDraft.set(null);
        }
    }

    async close(): Promise<void> {
        const status = this.closeConfirmation();
        if (status && await this.store.close(status)) {
            this.closeConfirmation.set(null);
        }
    }
}
