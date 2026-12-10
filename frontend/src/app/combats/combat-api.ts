import { HttpClient, type HttpResponse } from '@angular/common/http';
import { inject, Injectable } from '@angular/core';
import { map, type Observable, switchMap } from 'rxjs';
import { loadCsrfHeaders } from '../api/csrf-headers';
import type { VersionedEncounter } from '../encounters/encounter-api';
import type { AttackSequence, CombatStatistics, TemplateKind } from '../library/library-model';

export type CombatStatus = 'active' | 'paused' | ClosedCombatStatus;
export type ClosedCombatStatus = 'completed' | 'aborted';

export interface CombatSummary {
    id: string;
    name: string;
    status: CombatStatus;
    startedAt: string;
    closedAt: string | null;
}

export type InjuryStatus = 'none' | 'disabled' | 'dying' | 'stable' | 'dead';

export interface InjuryAssessment {
    constitution: number | null;
    status: InjuryStatus;
}

export interface CombatantSnapshot {
    id: string;
    sourceParticipantId: string;
    sourceTemplateId: string;
    kind: TemplateKind;
    number: number;
    color: string;
    name: string;
    statistics: CombatStatistics;
    currentHitPoints: number;
    temporaryHitPoints: number;
    attackSequences: AttackSequence[];
    injury?: InjuryAssessment | null;
    conditions?: AppliedCondition[] | null;
}

export type ConditionBoundary = 'turnStart' | 'turnEnd';

export interface ConditionDuration {
    rounds: number;
    combatantId: string;
    boundary: ConditionBoundary;
}

interface ConditionExpiry {
    earliestRound: number;
    combatantId: string;
    boundary: ConditionBoundary;
}

interface AppliedCondition {
    kind: string;
    expiry?: ConditionExpiry | null;
}

export interface CombatDetail extends CombatSummary {
    sourceEncounterId: string;
    participants: CombatantSnapshot[];
    conditionKinds?: string[];
    effectiveArmorClass?: Record<string, Pick<CombatStatistics, 'armorClass' | 'touchArmorClass' | 'flatFootedArmorClass'>>;
    effectiveSavingThrows?: Record<string, EffectiveSavingThrows>;
    initiative: CombatInitiative | null;
    turn: CombatTurn | null;
}

export interface EffectiveSavingThrows {
    fortitudeSave: number;
    reflexSave: number;
    willSave: number;
    conditionPenalty: number;
}

export interface CombatTurn {
    round: number;
    activeCombatantId: string;
    order: string[];
    eligibleCombatantIds: string[];
    canGoBack: boolean;
    waiting?: Record<string, { isReady: boolean; actionDescription: string | null; trigger: string | null }> | null;
    changedInitiative?: Record<string, number> | null;
    manualOrder?: boolean | null;
    isInterrupting?: boolean;
}

export interface CombatInitiative {
    npcRolls: InitiativeEntry[];
    confirmedAt: string | null;
    order: InitiativeEntry[] | null;
}

export interface InitiativeEntry {
    combatantId: string;
    result: number;
    modifier: number;
    dieRoll: number | null;
    decidingRolls: number[];
}

export interface ConfirmInitiativeRequest {
    requestId: string;
    characters: { combatantId: string; result: number }[];
    awareCombatantIds?: string[];
}

export type HitPointOperation = 'damage' | 'heal' | 'addTemporary' | 'removeTemporary' | 'setCurrent';

export type CombatTurnChange =
    | { action: 'injury'; combatantId: string; injury: InjuryAssessment }
    | { action: 'hitPoints'; combatantId: string; operation: HitPointOperation; amount: number }
    | { action: 'playerDamage'; combatantId: string; amount: number }
    | { action: 'playerAction'; combatantId: string; condition: string; amount?: number; conditionDuration?: ConditionDuration }
    | { action: 'applyCondition'; combatantId: string; condition: string; conditionDuration?: ConditionDuration }
    | { action: 'removeCondition'; combatantId: string; condition: string }
    | { action: 'npcAttack'; confirmationToken: string }
    | { action: 'undo'; undoSequence: string }
    | { action: 'pause' | 'resume' }
    | { action: 'next' | 'previous' | 'delay' }
    | { action: 'jump' | 'resumeDelay' | 'triggerReady'; combatantId: string }
    | { action: 'ready'; actionDescription: string; trigger: string }
    | { action: 'reorder'; order: string[] };

export interface VersionedCombat {
    combat: CombatDetail;
    etag: string;
}

export interface NpcAttackPreviewRequest {
    sequenceIndex: number;
    targetCombatantIds: string[];
    previewToken?: string;
    adjustments?: NpcAttackAdjustment[];
}

export interface NpcAttackAdjustment {
    attackIndex: number;
    attackDie?: number | null;
    confirmationDie?: number | null;
    attackBonus?: number | null;
}

interface AttackRoll {
    die: number;
    total: number;
    hits: boolean;
}

export interface NpcAttackPreview {
    attackerId: string;
    sequenceName: string;
    previewToken: string;
    conditionAttackPenalty?: number;
    manualWeaponDamagePenalty?: number;
    attacks: {
        targetId: string;
        name: string;
        notes: string | null;
        attackBonus: number;
        armorClass: number;
        targetsTouchArmorClass: boolean;
        roll: AttackRoll;
        confirmation: AttackRoll | null;
        outcome: 'miss' | 'hit' | 'critical';
        damage: { damageType: string; modifier: number; rollTotals: number[]; weaponDamagePenalty?: number }[];
        manualWeaponDamagePenalty?: number;
        damageTotal: number;
        nonlethalMinimum: boolean;
    }[];
}

export interface HitPointChange {
    operation: HitPointOperation;
    amount: number;
    beforeCurrent: number;
    afterCurrent: number;
    beforeTemporary: number;
    afterTemporary: number;
}

export interface NpcAttackReview {
    targets: NpcAttackTargetResult[];
    confirmationToken: string;
}

export interface NpcAttackTargetDamage {
    targetId: string;
    amount: number;
}

interface NpcAttackTargetResult {
    targetId: string;
    hitPoints: HitPointChange;
    attackIndices: number[];
}

export interface CombatLogEntry {
    sequence: string;
    action: CombatTurnChange['action'];
    executedAt: string;
    beforeRound: number | null;
    beforeCombatantId: string | null;
    afterRound: number | null;
    afterCombatantId: string | null;
    actionDescription: string | null;
    trigger: string | null;
    afterOrder: string[] | null;
    target?: string | null;
    hitPoints?: HitPointChange | null;
    attackTargets?: NpcAttackTargetResult[] | null;
    condition?: { kind: string; isApplied: boolean; expiry?: ConditionExpiry | null } | null;
    expiredConditions?: { targetId: string; conditions: AppliedCondition[] }[] | null;
    attackSequenceName?: string | null;
    injury?: { before: InjuryAssessment | null; after: InjuryAssessment | null } | null;
    undoneSequence?: string | null;
    canUndo?: boolean;
    initiative: number | null;
}

export interface CombatLogPage {
    entries: CombatLogEntry[];
    nextBefore: string | null;
}

export interface StartCombatRequest {
    requestId: string;
    participants: { participantId: string; currentHitPoints: number | null; temporaryHitPoints: number | null }[];
}

function versioned(response: HttpResponse<CombatDetail>): VersionedCombat {
    const etag = response.headers.get('ETag');
    if (!etag || !response.body) {
        throw new Error('Incomplete combat response');
    }
    return { etag, combat: response.body };
}

@Injectable({ providedIn: 'root' })
export class CombatApi {
    private readonly http = inject(HttpClient);

    list(encounterId: string): Observable<CombatSummary[]> {
        return this.http.get<CombatSummary[]>(this.listPath(encounterId));
    }

    get(id: string): Observable<VersionedCombat> {
        return this.http.get<CombatDetail>(this.detailPath(id), { observe: 'response' }).pipe(map(versioned));
    }

    listActive(): Observable<CombatSummary[]> {
        return this.http.get<CombatSummary[]>('/api/combats/active');
    }

    log(id: string, before?: string): Observable<CombatLogPage> {
        return this.http.get<CombatLogPage>(`${this.detailPath(id)}/log`, { params: before ? { before } : {} });
    }

    start(saved: VersionedEncounter, request: StartCombatRequest): Observable<VersionedCombat> {
        return this.write('POST', this.listPath(saved.encounter.id), request, saved.etag);
    }

    close(saved: VersionedCombat, status: ClosedCombatStatus): Observable<VersionedCombat> {
        return this.write('PUT', `${this.detailPath(saved.combat.id)}/status`, { status }, saved.etag);
    }

    confirmInitiative(saved: VersionedCombat, request: ConfirmInitiativeRequest): Observable<VersionedCombat> {
        return this.write('PUT', `${this.detailPath(saved.combat.id)}/initiative`, request, saved.etag);
    }

    changeTurn(saved: VersionedCombat, requestId: string, change: CombatTurnChange): Observable<VersionedCombat> {
        return this.write('POST', `${this.detailPath(saved.combat.id)}/turn-commands`, { requestId, ...change }, saved.etag);
    }

    previewNpcAttack(saved: VersionedCombat, request: NpcAttackPreviewRequest): Observable<NpcAttackPreview> {
        return this.requestAttackDraft<NpcAttackPreview>(saved, 'attack-preview', request);
    }

    reviewNpcAttack(saved: VersionedCombat, previewToken: string, damageByTarget: NpcAttackTargetDamage[]): Observable<NpcAttackReview> {
        return this.requestAttackDraft<NpcAttackReview>(saved, 'attack-review', { previewToken, damageByTarget });
    }

    private requestAttackDraft<T>(saved: VersionedCombat, operation: 'attack-preview' | 'attack-review', request: object): Observable<T> {
        return loadCsrfHeaders(this.http, saved.etag).pipe(switchMap((headers) => {
            return this.http.post<T>(`${this.detailPath(saved.combat.id)}/${operation}`, request, { headers });
        }));
    }

    private write(method: string, path: string, body: object, etag: string): Observable<VersionedCombat> {
        return loadCsrfHeaders(this.http, etag).pipe(switchMap((headers) => {
            return this.http.request<CombatDetail>(method, path, { body, headers, observe: 'response' });
        }), map(versioned));
    }

    private listPath(encounterId: string): string {
        return `/api/encounters/${encodeURIComponent(encounterId)}/combats`;
    }

    private detailPath(id: string): string {
        return `/api/combats/${encodeURIComponent(id)}`;
    }
}
