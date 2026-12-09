import { ChangeDetectionStrategy, Component, computed, effect, inject, input, signal, untracked } from '@angular/core';
import { I18nService } from '../i18n/i18n.service';
import type { CombatDetail, CombatLogEntry } from './combat-api';
import { CombatStore } from './combat-store';

@Component({
    selector: 'app-combat-log',
    templateUrl: './combat-log.html',
    styles: [`
        details { margin-block: 16px; }
        summary { cursor: pointer; min-height: 44px; padding-block: 12px; font-weight: 650; }
        ul { list-style: none; padding: 0; }
        li { padding-block: 8px; border-block-start: 1px solid var(--library-border); overflow-wrap: anywhere; }
        p { margin-block: 4px; }
        time { color: var(--library-muted); }
        .undo-actions { display: flex; flex-wrap: wrap; gap: 8px; margin-block: 8px; }
    `],
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class CombatLog {
    private requestNumber = 0;
    readonly combat = input.required<CombatDetail>();
    readonly i18n = inject(I18nService);
    readonly store = inject(CombatStore);
    readonly opened = signal(false);
    readonly entries = signal<CombatLogEntry[]>([]);
    readonly nextBefore = signal<string | null>(null);
    readonly loading = signal(false);
    readonly failed = signal(false);
    readonly loaded = signal(false);
    readonly undoDraft = signal<string | null>(null);
    readonly firstPreInitiativeEntry = computed(() => this.entries().find((entry) => entry.beforeRound === null)?.sequence);
    readonly names = computed(() => new Map(this.combat().participants.map((participant) => [
        participant.id, `#${participant.number} ${participant.name}`
    ])));

    constructor() {
        effect(() => {
            const combatId = this.combat().id;
            if (this.opened()) {
                untracked(() => this.reload(combatId));
            }
        });
    }

    stepNumbers(indices: number[]): string {
        return indices.map((index) => index + 1).join(', ');
    }

    reload(combatId = this.combat().id): void {
        this.undoDraft.set(null);
        this.entries.set([]);
        this.nextBefore.set(null);
        this.loaded.set(false);
        void this.load(combatId);
    }

    older(): void {
        const before = this.nextBefore();
        if (before && !this.loading()) {
            void this.load(this.combat().id, before);
        }
    }

    async undo(): Promise<void> {
        const entry = this.entries().find((item) => item.canUndo && item.sequence === this.undoDraft());
        if (entry && this.store.feedback() !== 'stale' &&
            await this.store.changeTurn({ action: 'undo', undoSequence: entry.sequence })) {
            this.undoDraft.set(null);
        }
    }

    private async load(combatId: string, before?: string): Promise<void> {
        const current = ++this.requestNumber;
        this.loading.set(true);
        this.failed.set(false);
        try {
            const page = await this.store.loadLog(combatId, before);
            if (current === this.requestNumber) {
                this.entries.update((entries) => [...entries, ...page.entries]);
                this.nextBefore.set(page.nextBefore);
                this.loaded.set(true);
            }
        } catch {
            if (current === this.requestNumber) {
                this.failed.set(true);
            }
        } finally {
            if (current === this.requestNumber) {
                this.loading.set(false);
            }
        }
    }
}
