import { ChangeDetectionStrategy, Component, computed, DestroyRef, DOCUMENT, inject, type OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { I18nService } from '../i18n/i18n.service';
import type { ClosedCombatStatus } from './combat-api';
import { CombatStore } from './combat-store';

@Component({
    selector: 'app-combat-page',
    imports: [FormsModule, RouterLink],
    providers: [CombatStore],
    templateUrl: './combat-page.html',
    styleUrl: './combat-page.css',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class CombatPage implements OnInit {
    private readonly route = inject(ActivatedRoute);
    private readonly destroyRef = inject(DestroyRef);
    private readonly initiativeResults = signal<Record<string, string>>({});
    private initiativeRequestId: string | null = null;
    private combatId: string | null = null;

    readonly i18n = inject(I18nService);
    readonly store = inject(CombatStore);
    readonly secureOrigin = inject(DOCUMENT).location?.protocol === 'https:';
    readonly closeConfirmation = signal<ClosedCombatStatus | null>(null);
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
        const participantsById = new Map(combat.participants.map((participant) => [participant.id, participant]));
        const participants = order?.map((entry) => participantsById.get(entry.combatantId))
            .filter((participant) => participant !== undefined) ?? combat.participants;
        const entries = new Map((order ?? combat.initiative?.npcRolls ?? []).map((entry) => [entry.combatantId, entry]));
        const drafts = this.initiativeResults();
        return participants.map((participant) => {
            const draft = drafts[participant.id] ?? '';
            return { participant, entry: entries.get(participant.id), draft, valid: /^-?\d+$/.test(draft) && Number.isSafeInteger(Number(draft)) };
        });
    });
    readonly playerRows = computed(() => this.roster().filter((row) => row.participant.kind === 'characters'));
    readonly validInitiative = computed(() => this.collectingInitiative() && this.playerRows().every((row) => row.valid));

    ngOnInit(): void {
        if (this.secureOrigin) {
            this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reload());
        }
    }

    reload(): void {
        const id = this.route.snapshot.paramMap.get('id');
        if (id) {
            if (id !== this.combatId) {
                this.combatId = id;
                this.initiativeResults.set({});
                this.initiativeRequestId = null;
            }
            this.closeConfirmation.set(null);
            void this.store.open(id);
        }
    }

    editInitiative(combatantId: string, value: string): void {
        this.initiativeResults.update((drafts) => ({ ...drafts, [combatantId]: value }));
    }

    async confirmInitiative(): Promise<void> {
        if (this.store.busy() || !this.validInitiative()) {
            return;
        }

        this.initiativeRequestId ??= crypto.randomUUID();
        await this.store.confirmInitiative({
            requestId: this.initiativeRequestId,
            characters: this.playerRows().map((row) => ({ combatantId: row.participant.id, result: Number(row.draft) }))
        });
    }

    async close(): Promise<void> {
        const status = this.closeConfirmation();
        if (status && await this.store.close(status)) {
            this.closeConfirmation.set(null);
        }
    }
}
