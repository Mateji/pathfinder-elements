import { HttpErrorResponse } from '@angular/common/http';
import { computed, inject, Injectable, signal } from '@angular/core';
import { firstValueFrom, type Observable } from 'rxjs';
import { LibraryApi } from '../library/library-api';
import {
    CombatApi, type ClosedCombatStatus, type CombatLogPage, type CombatTurnChange, type ConfirmInitiativeRequest,
    type NpcAttackPreview, type NpcAttackPreviewRequest, type NpcAttackReview, type NpcAttackTargetDamage, type VersionedCombat
} from './combat-api';

type State = 'loading' | 'ready' | 'missing' | 'signedOut' | 'sessionExpired' | 'loadFailed';
type Feedback = 'saveFailed' | 'saveUnconfirmed' | 'initiativeSaveFailed' | 'turnSaveFailed' | 'attackPreviewFailed'
    | 'attackReviewFailed' | 'undoFailed' | 'stale';

@Injectable()
export class CombatStore {
    private readonly api = inject(CombatApi);
    private readonly libraryApi = inject(LibraryApi);
    private readonly active = signal<VersionedCombat | null>(null);
    private readonly state = signal<State>('loading');
    private readonly pending = signal(false);
    private readonly currentFeedback = signal<Feedback | null>(null);
    private loadNumber = 0;
    private turnRetry: { key: string; requestId: string } | null = null;

    readonly combat = computed(() => this.active()?.combat ?? null);
    readonly status = this.state.asReadonly();
    readonly busy = this.pending.asReadonly();
    readonly feedback = this.currentFeedback.asReadonly();

    dismissSaveError(): void {
        if (this.currentFeedback() !== 'stale') {
            this.currentFeedback.set(null);
        }
    }

    async open(id: string): Promise<void> {
        const wasOpen = this.active()?.combat.id === id;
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
                this.reportLoadFailure(error, wasOpen);
            }
        }
    }

    async checkSession(): Promise<void> {
        if (!this.active()) {
            return;
        }
        const requestNumber = this.loadNumber;
        try {
            await firstValueFrom(this.libraryApi.session());
        } catch (error) {
            if (requestNumber === this.loadNumber && error instanceof HttpErrorResponse && error.status === 401) {
                this.endSession(true);
            }
        }
    }

    async loadLog(id: string, before?: string): Promise<CombatLogPage> {
        const requestNumber = this.loadNumber;
        try {
            return await firstValueFrom(this.api.log(id, before));
        } catch (error) {
            if (requestNumber === this.loadNumber && this.active()?.combat.id === id &&
                error instanceof HttpErrorResponse && error.status === 401) {
                this.endSession(true);
            }
            throw error;
        }
    }

    async close(status: ClosedCombatStatus): Promise<boolean> {
        const saved = this.active();
        if (!saved || saved.combat.closedAt !== null || this.busy()) {
            return false;
        }
        return this.save(saved, this.api.close(saved, status), 'saveFailed');
    }

    async confirmInitiative(request: ConfirmInitiativeRequest): Promise<boolean> {
        const saved = this.active();
        if (!saved || saved.combat.status !== 'active' || saved.combat.initiative?.order || this.busy()) {
            return false;
        }
        return this.save(saved, this.api.confirmInitiative(saved, request), 'initiativeSaveFailed');
    }

    async changeTurn(change: CombatTurnChange): Promise<boolean> {
        const saved = this.active();
        if (!saved || this.busy()) {
            return false;
        }

        const action = change.action;
        const canApply = action === 'pause' ? saved.combat.status === 'active' :
            action === 'resume' ? saved.combat.status === 'paused' :
            saved.combat.status === 'active' && saved.combat.turn !== null;
        if (!canApply) {
            return false;
        }

        const key = JSON.stringify([saved.combat.id, saved.etag, change]);
        const requestId = this.turnRetry?.key === key ? this.turnRetry.requestId : crypto.randomUUID();
        this.turnRetry = { key, requestId };
        const changesCombatant = change.action === 'hitPoints' || change.action === 'playerDamage' || change.action === 'npcAttack' ||
            change.action === 'applyCondition' || change.action === 'injury' || change.action === 'removeCondition' || change.action === 'playerAction';
        const fallback = change.action === 'undo' ? 'undoFailed' :
            changesCombatant || action === 'pause' || action === 'resume' ? 'saveFailed' : 'turnSaveFailed';
        const applied = await this.save(saved, this.api.changeTurn(saved, requestId, change), fallback);
        if (applied) {
            this.turnRetry = null;
        }
        return applied;
    }

    previewNpcAttack(request: NpcAttackPreviewRequest): Promise<NpcAttackPreview | null> {
        return this.prepareNpcAttack((saved) => this.api.previewNpcAttack(saved, request), 'attackPreviewFailed');
    }

    reviewNpcAttack(previewToken: string, damageByTarget: NpcAttackTargetDamage[]): Promise<NpcAttackReview | null> {
        return this.prepareNpcAttack((saved) => this.api.reviewNpcAttack(saved, previewToken, damageByTarget), 'attackReviewFailed');
    }

    private async prepareNpcAttack<T>(request: (saved: VersionedCombat) => Observable<T>, fallback: Feedback): Promise<T | null> {
        const saved = this.active();
        if (!saved || saved.combat.status !== 'active' || !saved.combat.turn || this.busy()) {
            return null;
        }

        this.pending.set(true);
        this.currentFeedback.set(null);
        try {
            const draft = await firstValueFrom(request(saved));
            return this.active() === saved ? draft : null;
        } catch (error) {
            if (this.active() === saved) {
                this.reportSaveFailure(error, fallback);
            }
            return null;
        } finally {
            this.pending.set(false);
        }
    }

    private async save(saved: VersionedCombat, request: Observable<VersionedCombat>, fallback: Feedback): Promise<boolean> {
        this.pending.set(true);
        this.currentFeedback.set(null);
        try {
            const updated = await firstValueFrom(request);
            if (this.active() === saved) {
                this.active.set(updated);
            }
            return true;
        } catch (error) {
            if (this.active() === saved) {
                const unconfirmed = error instanceof HttpErrorResponse && (error.status === 0 || error.status >= 500);
                this.reportSaveFailure(error, unconfirmed ? 'saveUnconfirmed' : fallback);
            }
            return false;
        } finally {
            this.pending.set(false);
        }
    }

    private endSession(wasOpen: boolean): void {
        ++this.loadNumber;
        this.active.set(null);
        this.turnRetry = null;
        this.currentFeedback.set(null);
        this.state.set(wasOpen ? 'sessionExpired' : 'signedOut');
    }

    private reportLoadFailure(error: unknown, wasOpen: boolean): void {
        if (error instanceof HttpErrorResponse && error.status === 401) {
            this.endSession(wasOpen);
        } else if (error instanceof HttpErrorResponse && error.status === 404) {
            this.state.set('missing');
        } else {
            this.state.set('loadFailed');
        }
    }

    private reportSaveFailure(error: unknown, fallback: Feedback): void {
        if (error instanceof HttpErrorResponse && [401, 404].includes(error.status)) {
            this.active.set(null);
            this.reportLoadFailure(error, true);
            return;
        }
        this.currentFeedback.set(error instanceof HttpErrorResponse && [409, 412].includes(error.status) ? 'stale' : fallback);
    }
}
