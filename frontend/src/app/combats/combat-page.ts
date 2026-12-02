import { ChangeDetectionStrategy, Component, DestroyRef, DOCUMENT, inject, type OnInit, signal } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { ActivatedRoute, RouterLink } from '@angular/router';
import { I18nService } from '../i18n/i18n.service';
import type { ClosedCombatStatus } from './combat-api';
import { CombatStore } from './combat-store';

@Component({
    selector: 'app-combat-page',
    imports: [RouterLink],
    providers: [CombatStore],
    templateUrl: './combat-page.html',
    styleUrl: './combat-page.css',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class CombatPage implements OnInit {
    private readonly route = inject(ActivatedRoute);
    private readonly destroyRef = inject(DestroyRef);

    readonly i18n = inject(I18nService);
    readonly store = inject(CombatStore);
    readonly secureOrigin = inject(DOCUMENT).location?.protocol === 'https:';
    readonly closeConfirmation = signal<ClosedCombatStatus | null>(null);

    ngOnInit(): void {
        if (this.secureOrigin) {
            this.route.paramMap.pipe(takeUntilDestroyed(this.destroyRef)).subscribe(() => this.reload());
        }
    }

    reload(): void {
        const id = this.route.snapshot.paramMap.get('id');
        if (id) {
            this.closeConfirmation.set(null);
            void this.store.open(id);
        }
    }

    async close(): Promise<void> {
        const status = this.closeConfirmation();
        if (status && await this.store.close(status)) {
            this.closeConfirmation.set(null);
        }
    }
}
