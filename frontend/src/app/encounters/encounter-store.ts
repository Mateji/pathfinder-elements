import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom, forkJoin, type Observable } from 'rxjs';
import { CombatApi, type CombatSummary, type StartCombatRequest } from '../combats/combat-api';
import { LibraryApi } from '../library/library-api';
import type { LibraryTemplate } from '../library/library-model';
import { EncounterApi, type EncounterSummary, type ParticipantOverrides, type ParticipantSelection, type VersionedEncounter } from './encounter-api';

type SessionState = 'checking' | 'ready' | 'signedOut' | 'sessionExpired' | 'unavailable';
type Feedback = 'saved' | 'loadFailed' | 'saveFailed' | 'unavailableTemplate' | 'stale' | 'startFailed';

@Injectable()
export class EncounterStore {
    private readonly api = inject(EncounterApi);
    private readonly library = inject(LibraryApi);
    private readonly combatApi = inject(CombatApi);
    private readonly status = signal<SessionState>('checking');
    private readonly lastEncounterId = signal<string | null>(null);
    private readonly pending = signal(false);
    private readonly currentFeedback = signal<Feedback | null>(null);
    private readonly summaries = signal<EncounterSummary[]>([]);
    private readonly active = signal<VersionedEncounter | null>(null);
    private readonly combats = signal<CombatSummary[]>([]);
    private readonly ongoing = signal<CombatSummary[]>([]);
    private readonly characters = signal<LibraryTemplate[]>([]);
    private readonly monsters = signal<LibraryTemplate[]>([]);

    readonly encounter = computed(() => this.active()?.encounter ?? null);
    readonly openCombat = computed(() => this.combats().find((combat) => combat.closedAt === null));
    readonly openCombats = this.ongoing.asReadonly();
    readonly closedCombats = computed(() => this.combats().filter((combat) => combat.closedAt !== null));
    readonly savedEncounters = computed(() => [...this.summaries()].sort((left, right) => left.name.localeCompare(right.name)));
    readonly choices = computed(() => ({ characters: this.characters(), monsters: this.monsters() }));
    readonly session = this.status.asReadonly();
    readonly encounterToReopen = this.lastEncounterId.asReadonly();
    readonly busy = this.pending.asReadonly();
    readonly feedback = this.currentFeedback.asReadonly();

    async reload(): Promise<boolean> {
        return this.run('loadFailed', async () => {
            if (this.status() !== 'ready') {
                this.status.set('checking');
                await firstValueFrom(this.library.session());
                this.status.set('ready');
            }
            const currentId = this.encounter()?.id;
            const { summaries, characters, monsters, ongoing } = await firstValueFrom(forkJoin({
                summaries: this.api.list(),
                ongoing: this.combatApi.listActive(),
                characters: this.library.list('characters', false),
                monsters: this.library.list('monsters', false)
            }));
            const selection = currentId && summaries.some((summary) => summary.id === currentId)
                ? await this.loadSelection(currentId) : null;
            this.summaries.set(summaries);
            this.ongoing.set(ongoing);
            this.characters.set(characters);
            this.monsters.set(monsters);
            this.active.set(selection?.encounter ?? null);
            this.combats.set(selection?.combats ?? []);
        });
    }

    async open(id: string): Promise<boolean> {
        return this.run('loadFailed', async () => {
            const selected = await this.loadSelection(id);
            this.active.set(selected.encounter);
            this.combats.set(selected.combats);
        });
    }

    async checkSession(): Promise<void> {
        if (this.status() !== 'ready') {
            return;
        }
        try {
            await firstValueFrom(this.library.session());
        } catch (error) {
            if (this.status() === 'ready' && error instanceof HttpErrorResponse && error.status === 401) {
                this.reportFailure(error, 'loadFailed');
            }
        }
    }

    async startCombat(request: StartCombatRequest): Promise<string | null> {
        const saved = this.active();
        if (!saved) {
            return null;
        }

        let combatId: string | null = null;
        await this.run('startFailed', async () => {
            try {
                const { combat } = await firstValueFrom(this.combatApi.start(saved, request));
                combatId = combat.id;
            } catch (error) {
                if (error instanceof HttpErrorResponse && error.status === 409
                    && error.error?.code === 'combatAlreadyStarted' && typeof error.error?.combatId === 'string') {
                    combatId = error.error.combatId;
                    return;
                }
                throw error;
            }
        });
        return combatId;
    }

    private loadSelection(id: string): Promise<{ encounter: VersionedEncounter; combats: CombatSummary[] }> {
        return firstValueFrom(forkJoin({ encounter: this.api.get(id), combats: this.combatApi.list(id) }));
    }

    async create(name: string): Promise<boolean> {
        return this.save(this.api.create(name));
    }

    async copy(name: string): Promise<boolean> {
        const saved = this.active();
        return saved ? this.save(this.api.copy(saved, name)) : false;
    }

    async rename(name: string): Promise<boolean> {
        const saved = this.active();
        return saved ? this.save(this.api.rename(saved, name)) : false;
    }

    async add(selection: ParticipantSelection): Promise<boolean> {
        const saved = this.active();
        return saved ? this.save(this.api.add(saved, selection)) : false;
    }

    async changeColor(participantId: string, color: string): Promise<boolean> {
        const saved = this.active();
        return saved ? this.save(this.api.changeColor(saved, participantId, color)) : false;
    }

    async changeOverrides(participantId: string, overrides: ParticipantOverrides): Promise<boolean> {
        const saved = this.active();
        return saved ? this.save(this.api.changeOverrides(saved, participantId, overrides)) : false;
    }

    async remove(participantId: string): Promise<boolean> {
        const saved = this.active();
        return saved ? this.save(this.api.remove(saved, participantId)) : false;
    }

    private async save(request: Observable<VersionedEncounter>): Promise<boolean> {
        return this.run('saveFailed', async () => {
            const saved = await firstValueFrom(request);
            if (saved.encounter.id !== this.active()?.encounter.id) {
                this.combats.set([]);
            }
            this.active.set(saved);
            const { id, name, participants } = saved.encounter;
            this.summaries.update((summaries) => [...summaries.filter((summary) => summary.id !== id),
                { id, name, participantCount: participants.length }]);
            this.currentFeedback.set('saved');
        });
    }

    private async run(failure: Feedback, work: () => Promise<void>): Promise<boolean> {
        if (this.busy()) {
            return false;
        }
        this.pending.set(true);
        this.currentFeedback.set(null);
        try {
            await work();
            return true;
        } catch (error) {
            this.reportFailure(error, failure);
            return false;
        } finally {
            this.pending.set(false);
        }
    }

    private reportFailure(error: unknown, fallback: Feedback): void {
        if (error instanceof HttpErrorResponse && error.status === 401) {
            const wasReady = this.status() === 'ready' || this.status() === 'sessionExpired';
            this.lastEncounterId.set(this.active()?.encounter.id ?? this.lastEncounterId());
            this.active.set(null);
            this.combats.set([]);
            this.ongoing.set([]);
            this.summaries.set([]);
            this.characters.set([]);
            this.monsters.set([]);
            this.status.set(wasReady ? 'sessionExpired' : 'signedOut');
            return;
        }
        if (this.status() === 'checking') {
            this.status.set('unavailable');
        }
        if (error instanceof HttpErrorResponse && error.status === 412) {
            this.currentFeedback.set('stale');
        } else if (error instanceof HttpErrorResponse && error.status === 404 && error.error?.code === 'templateUnavailable') {
            this.currentFeedback.set('unavailableTemplate');
        } else {
            this.currentFeedback.set(fallback);
        }
    }
}
