import { ChangeDetectionStrategy, Component, computed, inject, input, linkedSignal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { I18nService } from '../i18n/i18n.service';
import type { CombatantSnapshot, InjuryStatus } from './combat-api';
import { CombatStore } from './combat-store';

export function suggestInjury(currentHitPoints: number, constitution: number | null): InjuryStatus | null {
    if (constitution === 0) {
        return 'dead';
    }
    if (currentHitPoints > 0) {
        return 'none';
    }
    if (currentHitPoints === 0) {
        return 'disabled';
    }
    if (constitution === null) {
        return null;
    }
    return currentHitPoints <= -constitution ? 'dead' : 'dying';
}

@Component({
    selector: 'app-injury-editor',
    imports: [FormsModule],
    changeDetection: ChangeDetectionStrategy.OnPush,
    templateUrl: './injury-editor.html',
    styles: [`
        :host { display: block; min-width: 0; }
        summary { cursor: pointer; padding-block: .6rem; }
        fieldset { display: grid; gap: .5rem; min-width: 0; }
        label { display: grid; gap: .25rem; }
        input, select { min-width: 0; width: 100%; box-sizing: border-box; }
    `]
})
export class InjuryEditor {
    readonly participant = input.required<CombatantSnapshot>();
    readonly editable = input.required<boolean>();
    readonly store = inject(CombatStore);
    readonly i18n = inject(I18nService);
    readonly statuses: InjuryStatus[] = ['none', 'disabled', 'dying', 'stable', 'dead'];
    readonly needsReview = computed(() => this.participant().currentHitPoints <= 0);
    readonly constitution = linkedSignal(() => this.participant().injury?.constitution ?? null);
    readonly valid = computed(() => {
        const value = this.constitution();
        return value === null || (Number.isInteger(value) && value >= 0 && value <= 2147483647);
    });
    readonly suggestion = computed(() => this.valid() ? suggestInjury(this.participant().currentHitPoints, this.constitution()) : null);
    readonly choice = linkedSignal(() => this.suggestion() ?? this.participant().injury?.status ?? null);
    readonly changed = computed(() => {
        const saved = this.participant().injury;
        return saved?.constitution !== this.constitution() || saved?.status !== this.choice();
    });

    async confirm(panel: HTMLDetailsElement): Promise<void> {
        const status = this.choice();
        if (this.valid() && status && this.changed() && await this.store.changeTurn({
            action: 'injury', combatantId: this.participant().id, injury: { constitution: this.constitution(), status }
        })) {
            panel.open = false;
        }
    }

    reset(): void {
        this.constitution.set(this.participant().injury?.constitution ?? null);
        this.choice.set(this.suggestion() ?? this.participant().injury?.status ?? null);
    }
}
