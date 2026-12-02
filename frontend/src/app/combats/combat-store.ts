import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom } from 'rxjs';
import { CombatApi, type ClosedCombatStatus, type VersionedCombat } from './combat-api';

type State = 'loading' | 'ready' | 'missing' | 'signedOut' | 'loadFailed';
type Feedback = 'saveFailed' | 'stale';

@Injectable()
export class CombatStore {
    private readonly api = inject(CombatApi);
    private readonly active = signal<VersionedCombat | null>(null);
    private readonly state = signal<State>('loading');
    private readonly pending = signal(false);
    private readonly currentFeedback = signal<Feedback | null>(null);
    private loadNumber = 0;

    readonly combat = computed(() => this.active()?.combat ?? null);
    readonly status = this.state.asReadonly();
    readonly busy = this.pending.asReadonly();
    readonly feedback = this.currentFeedback.asReadonly();

    async open(id: string): Promise<void> {
        const requestNumber = ++this.loadNumber;
        this.active.set(null);
        this.state.set('loading');
        this.currentFeedback.set(null);
        try {
            const saved = await firstValueFrom(this.api.get(id));
            if (requestNumber === this.loadNumber) {
                this.active.set(saved);
                this.state.set('ready');
            }
        } catch (error) {
            if (requestNumber === this.loadNumber) {
                this.reportLoadFailure(error);
            }
        }
    }

    async close(status: ClosedCombatStatus): Promise<boolean> {
        const saved = this.active();
        if (!saved || saved.combat.status !== 'active' || this.busy()) {
            return false;
        }

        this.pending.set(true);
        this.currentFeedback.set(null);
        try {
            const updated = await firstValueFrom(this.api.close(saved, status));
            if (this.active() === saved) {
                this.active.set(updated);
            }
            return true;
        } catch (error) {
            if (this.active() === saved) {
                this.reportCloseFailure(error);
            }
            return false;
        } finally {
            this.pending.set(false);
        }
    }

    private reportLoadFailure(error: unknown): void {
        if (error instanceof HttpErrorResponse && error.status === 401) {
            this.state.set('signedOut');
        } else if (error instanceof HttpErrorResponse && error.status === 404) {
            this.state.set('missing');
        } else {
            this.state.set('loadFailed');
        }
    }

    private reportCloseFailure(error: unknown): void {
        if (error instanceof HttpErrorResponse && [401, 404].includes(error.status)) {
            this.active.set(null);
            this.reportLoadFailure(error);
            return;
        }
        this.currentFeedback.set(error instanceof HttpErrorResponse && [409, 412].includes(error.status) ? 'stale' : 'saveFailed');
    }
}
