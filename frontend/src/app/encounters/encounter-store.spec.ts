import { HttpHeaders, provideHttpClient } from '@angular/common/http';
import { HttpTestingController, provideHttpClientTesting } from '@angular/common/http/testing';
import { TestBed } from '@angular/core/testing';
import { of } from 'rxjs';
import { LibraryApi } from '../library/library-api';
import type { PreparedEncounter } from './encounter-api';
import { EncounterStore } from './encounter-store';

const source: PreparedEncounter = {
    id: 'source',
    name: 'At the gate',
    participants: [{
        id: 'source-goblin', number: 1, color: '#C8192F', kind: 'monsters', templateId: 'goblin',
        name: 'Lookout', maxHitPoints: 12, isArchived: false,
        nameOverride: { templateValue: 'Goblin', templateChanged: false }, maxHitPointsOverride: null
    }]
};
const copy: PreparedEncounter = {
    id: 'copy',
    name: 'At the gate again',
    participants: [{ ...source.participants[0], id: 'copy-goblin' }]
};

describe('EncounterStore', () => {
    it('hides private data after the session check is rejected and retains the encounter to reopen', async () => {
        TestBed.configureTestingModule({ providers: [EncounterStore, provideHttpClient(), provideHttpClientTesting()] });
        const store = TestBed.inject(EncounterStore);
        const http = TestBed.inject(HttpTestingController);
        const loaded = store.reload();
        http.expectOne('/api/auth/session').flush({ userId: 'owner', username: 'gm' });
        await Promise.resolve();
        http.expectOne('/api/encounters').flush([{ id: source.id, name: source.name, participantCount: 1 }]);
        http.expectOne('/api/combats/active').flush([]);
        for (const kind of ['characters', 'monsters']) {
            http.expectOne(`/api/${kind}?includeArchived=false`).flush([]);
        }
        expect(await loaded).toBe(true);

        const opened = store.open(source.id);
        http.expectOne('/api/encounters/source').flush(source, { headers: new HttpHeaders().set('ETag', '"source"') });
        http.expectOne('/api/encounters/source/combats').flush([]);
        await opened;

        const unavailable = store.checkSession();
        http.expectOne('/api/auth/session').flush(null, { status: 503, statusText: 'Service Unavailable' });
        await unavailable;
        expect(store.encounter()).toEqual(source);

        const rejected = store.checkSession();
        http.expectOne('/api/auth/session').flush(null, { status: 401, statusText: 'Unauthorized' });
        await rejected;
        expect(store.session()).toBe('sessionExpired');
        expect(store.encounterToReopen()).toBe(source.id);
        expect(store.encounter()).toBeNull();
        expect(store.savedEncounters()).toEqual([]);
        http.verify();
    });

    it('opens the saved copy and uses its version when resetting a local value', async () => {
        TestBed.configureTestingModule({
            providers: [
                EncounterStore,
                provideHttpClient(),
                provideHttpClientTesting(),
                { provide: LibraryApi, useValue: { session: () => of({ userId: 'owner', username: 'gm' }), list: () => of([]) } }
            ]
        });
        const store = TestBed.inject(EncounterStore);
        const http = TestBed.inject(HttpTestingController);
        const loaded = store.reload();
        await Promise.resolve();
        http.expectOne('/api/encounters').flush([{ id: source.id, name: source.name, participantCount: 1 }]);
        http.expectOne('/api/combats/active').flush([]);
        expect(await loaded).toBe(true);

        const opened = store.open(source.id);
        const sourceHeaders = new HttpHeaders().set('ETag', '"source-version"');
        http.expectOne('/api/encounters/source').flush(source, { headers: sourceHeaders });
        http.expectOne('/api/encounters/source/combats').flush([]);
        expect(await opened).toBe(true);

        const rejected = store.copy(copy.name);
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const staleRequest = http.expectOne({ method: 'POST', url: '/api/encounters/source/copy' });
        expect(staleRequest.request.headers.get('If-Match')).toBe('"source-version"');
        staleRequest.flush(null, { status: 412, statusText: 'Precondition Failed' });
        expect(await rejected).toBe(false);
        expect(store.encounter()).toEqual(source);
        expect(store.savedEncounters()).toHaveLength(1);
        expect(store.feedback()).toBe('stale');

        const copied = store.copy(copy.name);
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const copyRequest = http.expectOne({ method: 'POST', url: '/api/encounters/source/copy' });
        expect(copyRequest.request.headers.get('X-CSRF-TOKEN')).toBe('csrf-token');
        expect(copyRequest.request.body).toEqual({ name: copy.name });
        copyRequest.flush(copy, { headers: new HttpHeaders().set('ETag', '"copy-version"') });
        expect(await copied).toBe(true);
        expect(store.encounter()).toEqual(copy);
        expect(store.savedEncounters().map((entry) => entry.id)).toEqual([source.id, copy.id]);

        const changed = store.changeOverrides('copy-goblin', { name: null, maxHitPoints: 8 });
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const changeRequest = http.expectOne({ method: 'PUT', url: '/api/encounters/copy/participants/copy-goblin/overrides' });
        expect(changeRequest.request.headers.get('If-Match')).toBe('"copy-version"');
        expect(changeRequest.request.body).toEqual({ name: null, maxHitPoints: 8 });
        const updatedParticipant = {
            ...copy.participants[0], name: 'Goblin', nameOverride: null, maxHitPoints: 8,
            maxHitPointsOverride: { templateValue: 12, templateChanged: false }
        };
        changeRequest.flush({ ...copy, participants: [updatedParticipant] }, { headers: new HttpHeaders().set('ETag', '"next-version"') });
        expect(await changed).toBe(true);
        expect(store.encounter()?.participants).toEqual([updatedParticipant]);
        http.verify();
    });

    it('sends independent starting HP and opens the combat already started in a second tab', async () => {
        TestBed.configureTestingModule({
            providers: [EncounterStore, provideHttpClient(), provideHttpClientTesting()]
        });
        const store = TestBed.inject(EncounterStore);
        const http = TestBed.inject(HttpTestingController);
        const opened = store.open(source.id);
        http.expectOne('/api/encounters/source').flush(source, { headers: new HttpHeaders().set('ETag', '"source-version"') });
        http.expectOne('/api/encounters/source/combats').flush([]);
        expect(await opened).toBe(true);

        const request = {
            requestId: 'frontend-request-id',
            participants: [{ participantId: 'source-goblin', currentHitPoints: -2, temporaryHitPoints: 4 }]
        };
        const started = store.startCombat(request);
        http.expectOne('/api/auth/csrf').flush({ token: 'csrf-token' });
        const startRequest = http.expectOne({ method: 'POST', url: '/api/encounters/source/combats' });
        expect(startRequest.request.headers.get('If-Match')).toBe('"source-version"');
        expect(startRequest.request.headers.get('X-CSRF-TOKEN')).toBe('csrf-token');
        expect(startRequest.request.body).toEqual(request);
        startRequest.flush({ code: 'combatAlreadyStarted', combatId: 'running-combat' }, { status: 409, statusText: 'Conflict' });

        expect(await started).toBe('running-combat');
        expect(store.encounter()).toEqual(source);
        expect(store.feedback()).toBeNull();
        http.verify();
    });
});
