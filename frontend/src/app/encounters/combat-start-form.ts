import { ChangeDetectionStrategy, Component, computed, inject, input, output, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import type { StartCombatRequest } from '../combats/combat-api';
import { I18nService } from '../i18n/i18n.service';
import type { EncounterParticipant } from './encounter-api';

type HitPointDraft = { current: string; temporary: string };
const emptyDraft: HitPointDraft = { current: '', temporary: '' };
const minimumHitPoints = -2147483648;
const maximumHitPoints = 2147483647;

function isValid(value: string, minimum: number, maximum: number): boolean {
    const number = Number(value);
    return value === '' || (/^-?\d+$/.test(value) && number >= minimum && number <= maximum);
}

@Component({
    selector: 'app-combat-start-form',
    imports: [FormsModule],
    templateUrl: './combat-start-form.html',
    styleUrl: './combat-start-form.css',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class CombatStartForm {
    private readonly requestId = crypto.randomUUID();
    private readonly drafts = signal<Record<string, HitPointDraft>>({});

    readonly i18n = inject(I18nService);
    readonly participants = input.required<EncounterParticipant[]>();
    readonly busy = input.required<boolean>();
    readonly confirm = output<StartCombatRequest>();
    readonly cancel = output();
    readonly rows = computed(() => this.participants().map((participant) => {
        const draft = this.drafts()[participant.id] ?? emptyDraft;
        return {
            participant,
            draft,
            validCurrent: isValid(draft.current, minimumHitPoints, participant.maxHitPoints),
            validTemporary: isValid(draft.temporary, 0, maximumHitPoints)
        };
    }));
    readonly valid = computed(() => this.rows().length > 0 && this.rows().every((row) => row.validCurrent && row.validTemporary));

    update(participantId: string, field: keyof HitPointDraft, value: string): void {
        this.drafts.update((drafts) => ({
            ...drafts,
            [participantId]: { ...(drafts[participantId] ?? emptyDraft), [field]: value }
        }));
    }

    submit(): void {
        if (this.busy() || !this.valid()) {
            return;
        }
        this.confirm.emit({
            requestId: this.requestId,
            participants: this.rows().filter(({ draft }) => draft.current !== '' || draft.temporary !== '')
                .map(({ participant, draft }) => ({
                    participantId: participant.id,
                    currentHitPoints: draft.current === '' ? null : Number(draft.current),
                    temporaryHitPoints: draft.temporary === '' ? null : Number(draft.temporary)
                }))
        });
    }
}
