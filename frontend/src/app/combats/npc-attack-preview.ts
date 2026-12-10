import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../i18n/i18n.service';
import type { CombatantSnapshot, NpcAttackAdjustment, NpcAttackPreview, NpcAttackReview } from './combat-api';
import { CombatStore } from './combat-store';

type AdjustmentField = 'attackDie' | 'confirmationDie' | 'attackBonus';

@Component({
    selector: 'app-npc-attack-preview',
    imports: [FormsModule],
    templateUrl: './npc-attack-preview.html',
    styles: [`
        .open-attack-preview { display: inline-flex; align-items: center; gap: 6px; }
        dialog { width: min(32rem, calc(100% - 24px)); padding: clamp(12px, 4vw, 24px); border: 1px solid var(--library-border);
            border-radius: 12px; overflow-wrap: anywhere; color: inherit; }
        dialog::backdrop { background: rgb(19 36 30 / 60%); }
        h2, h3, p { margin-block: 0 8px; }
        form { display: grid; gap: 12px; }
        select, input { min-width: 0; }
        .actions { display: flex; flex-wrap: wrap; gap: 8px 14px; }
        .adjustment-fields { display: grid; grid-template-columns: repeat(auto-fit, minmax(min(100%, 8rem), 1fr)); gap: 8px; }
        summary { cursor: pointer; min-height: 44px; padding-block: 10px; }
        .review { margin-block-start: 16px; }
        ol { padding-inline-start: 1.5rem; }
        ol > li { padding-block: 10px 6px; border-block-start: 1px solid var(--library-border); }
        .target-steps { margin: 0; }
        ul { padding-inline-start: 1.25rem; margin-block-end: 8px; }
    `],
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class NpcAttackPreviewDialog {
    readonly actor = input.required<CombatantSnapshot>();
    readonly participants = input.required<CombatantSnapshot[]>();
    readonly reloadCombat = output<void>();
    readonly i18n = inject(I18nService);
    readonly store = inject(CombatStore);
    readonly targetIds = signal<string[]>([]);
    readonly sequenceIndex = signal<number | null>(null);
    readonly selectedSequence = computed(() => {
        const index = this.sequenceIndex();
        return index === null ? undefined : this.actor().attackSequences[index];
    });
    readonly result = signal<NpcAttackPreview | null>(null);
    readonly damageAmounts = signal<ReadonlyMap<string, number | null>>(new Map());
    readonly review = signal<NpcAttackReview | null>(null);
    readonly confirming = signal(false);
    readonly adjustments = signal<ReadonlyMap<number, NpcAttackAdjustment>>(new Map());
    readonly adjustmentsPending = signal(false);
    readonly validAdjustments = computed(() => [...this.adjustments().values()].every((adjustment) =>
        this.isOptionalIntegerInRange(adjustment.attackDie, 1, 20) &&
        this.isOptionalIntegerInRange(adjustment.confirmationDie, 1, 20) &&
        this.isOptionalIntegerInRange(adjustment.attackBonus, -2147483648, 2147483647)
    ));
    readonly targets = computed(() => this.participants().filter((participant) => participant.id !== this.actor().id));
    readonly targetNames = computed(() => new Map(this.targets().map((target) => [target.id, `#${target.number} ${target.name}`])));
    readonly sharedTarget = computed(() => {
        const targetIds = this.targetIds();
        return targetIds.length && targetIds.every((targetId) => targetId === targetIds[0]) ? targetIds[0] : '';
    });
    readonly affectedFigures = computed(() => this.participants().filter(figure =>
        (figure.id === this.actor().id || this.targetIds().includes(figure.id)) &&
        (figure.conditions?.length || (figure.injury && figure.injury.status !== 'none'))));

    readonly validTargets = computed(() => this.targetIds().length > 0 && this.targetIds().every((id) => this.targetNames().has(id)));
    readonly validDamage = computed(() => this.damageAmounts().size > 0 &&
        [...this.damageAmounts().values()].every((amount) => amount !== null && this.isDamageAmount(amount)));

    open(dialog: HTMLDialogElement): void {
        this.selectSequence(null);
        this.store.dismissSaveError();
        dialog.showModal();
    }

    async roll(): Promise<void> {
        const sequenceIndex = this.sequenceIndex();
        if (sequenceIndex === null || !this.validTargets() || this.store.busy() || this.store.feedback() === 'stale') {
            return;
        }
        this.clearResult();
        const preview = await this.store.previewNpcAttack({ sequenceIndex, targetCombatantIds: this.targetIds() });
        if (preview) {
            this.showResult(preview);
        }
    }

    selectSequence(index: number | null): void {
        this.sequenceIndex.set(index);
        this.selectAllTargets('');
    }

    selectAllTargets(targetId: string): void {
        this.targetIds.set(this.selectedSequence()?.attacks.map(() => targetId) ?? []);
        this.clearResult();
    }

    selectStepTarget(index: number, targetId: string): void {
        this.targetIds.update((targets) => targets.map((target, targetIndex) => targetIndex === index ? targetId : target));
        this.clearResult();
    }

    private clearResult(): void {
        this.result.set(null);
        this.review.set(null);
        this.damageAmounts.set(new Map());
        this.adjustments.set(new Map());
        this.adjustmentsPending.set(false);
    }

    editAdjustment(attackIndex: number, field: AdjustmentField, value: number | null): void {
        this.adjustments.update((adjustments) => new Map(adjustments).set(attackIndex, {
            ...adjustments.get(attackIndex), attackIndex, [field]: value
        }));
        this.adjustmentsPending.set(true);
        this.review.set(null);
    }

    async recalculate(): Promise<void> {
        const preview = this.result();
        const sequenceIndex = this.sequenceIndex();
        if (!preview || sequenceIndex === null || !this.adjustmentsPending() || !this.validAdjustments() ||
            this.store.busy() || this.store.feedback() === 'stale') {
            return;
        }

        const revised = await this.store.previewNpcAttack({
            sequenceIndex, targetCombatantIds: this.targetIds(), previewToken: preview.previewToken,
            adjustments: [...this.adjustments().values()]
        });
        if (revised) {
            this.showResult(revised);
            this.adjustmentsPending.set(false);
        }
    }

    editDamage(targetId: string, amount: number | null): void {
        this.review.set(null);
        this.damageAmounts.update((amounts) => new Map(amounts).set(targetId, amount));
    }

    async reviewDamage(): Promise<void> {
        const preview = this.result();
        if (!preview || !this.validDamage() || this.adjustmentsPending() || this.store.busy() ||
            this.store.feedback() === 'stale') {
            return;
        }
        const damageByTarget = [...this.damageAmounts()].flatMap(([targetId, amount]) => amount === null ? [] : [{ targetId, amount }]);
        this.review.set(await this.store.reviewNpcAttack(preview.previewToken, damageByTarget));
    }

    async confirmAttack(dialog: HTMLDialogElement): Promise<void> {
        const review = this.review();
        if (!review || this.adjustmentsPending() || this.store.busy() || this.store.feedback() === 'stale') {
            return;
        }
        this.confirming.set(true);
        try {
            if (await this.store.changeTurn({ action: 'npcAttack', confirmationToken: review.confirmationToken })) {
                dialog.close();
            }
        } finally {
            this.confirming.set(false);
        }
    }

    private showResult(preview: NpcAttackPreview): void {
        const amounts = new Map<string, number>();
        for (const attack of preview.attacks) {
            amounts.set(attack.targetId, (amounts.get(attack.targetId) ?? 0) + attack.damageTotal);
        }
        this.damageAmounts.set(amounts);
        this.result.set(preview);
    }

    isDamageAmount(value: number): boolean {
        return Number.isInteger(value) && value >= 0 && value <= 2147483647;
    }

    private isOptionalIntegerInRange(value: number | null | undefined, minimum: number, maximum: number): boolean {
        return value === null || value === undefined || (Number.isInteger(value) && value >= minimum && value <= maximum);
    }
}
