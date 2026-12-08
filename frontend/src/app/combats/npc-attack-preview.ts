import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../i18n/i18n.service';
import type { CombatantSnapshot, NpcAttackPreview } from './combat-api';
import { CombatStore } from './combat-store';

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
        select { min-width: 0; }
        .actions { display: flex; flex-wrap: wrap; gap: 8px 14px; }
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
    readonly targets = computed(() => this.participants().filter((participant) => participant.id !== this.actor().id));
    readonly selectedTarget = computed(() => this.targets().find((participant) => participant.id === this.targetId()));

    open(dialog: HTMLDialogElement): void {
        this.targetId.set('');
        this.sequenceIndex.set(null);
        this.result.set(null);
        this.store.dismissSaveError();
        dialog.showModal();
    }

    async roll(): Promise<void> {
        const sequenceIndex = this.sequenceIndex();
        const target = this.selectedTarget();
        if (sequenceIndex === null || !target || !this.actor().attackSequences[sequenceIndex] || this.store.feedback() === 'stale') {
            return;
        }
        this.result.set(null);
        this.result.set(await this.store.previewNpcAttack({ sequenceIndex, targetCombatantId: target.id }));
    }
}
