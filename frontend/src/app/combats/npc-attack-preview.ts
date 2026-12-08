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
    readonly targetId = signal('');
    readonly sequenceIndex = signal<number | null>(null);
    readonly result = signal<NpcAttackPreview | null>(null);
    readonly damageAmount = signal<number | null>(null);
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
    readonly selectedTarget = computed(() => this.targets().find((participant) => participant.id === this.targetId()));
    readonly validDamage = computed(() => {
        const amount = this.damageAmount();
        return amount !== null && Number.isInteger(amount) && amount >= 0 && amount <= 2147483647;
    });

    open(dialog: HTMLDialogElement): void {
        this.targetId.set('');
        this.sequenceIndex.set(null);
        this.clearResult();
        this.store.dismissSaveError();
        dialog.showModal();
    }

    async roll(): Promise<void> {
        const sequenceIndex = this.sequenceIndex();
        const target = this.selectedTarget();
        if (sequenceIndex === null || !target || !this.actor().attackSequences[sequenceIndex] || this.store.feedback() === 'stale') {
            return;
        }
        this.clearResult();
        const preview = await this.store.previewNpcAttack({ sequenceIndex, targetCombatantId: target.id });
        if (preview) {
            this.showResult(preview);
        }
    }

    clearResult(): void {
        this.result.set(null);
        this.review.set(null);
        this.damageAmount.set(null);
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
            sequenceIndex, targetCombatantId: preview.targetId, previewToken: preview.previewToken,
            adjustments: [...this.adjustments().values()]
        });
        if (revised) {
            this.showResult(revised);
            this.adjustmentsPending.set(false);
        }
    }

    editDamage(amount: number | null): void {
        this.review.set(null);
        this.damageAmount.set(amount);
    }

    async reviewDamage(): Promise<void> {
        const preview = this.result();
        const amount = this.damageAmount();
        if (!preview || amount === null || !this.validDamage() || this.adjustmentsPending() || this.store.busy() ||
            this.store.feedback() === 'stale') {
            return;
        }
        this.review.set(await this.store.reviewNpcAttack(preview.previewToken, amount));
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
        this.damageAmount.set(preview.attacks.reduce((total, attack) => total + attack.damageTotal, 0));
        this.result.set(preview);
    }

    private isOptionalIntegerInRange(value: number | null | undefined, minimum: number, maximum: number): boolean {
        return value === null || value === undefined || (Number.isInteger(value) && value >= minimum && value <= maximum);
    }
}
