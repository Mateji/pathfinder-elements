import { ChangeDetectionStrategy, Component, computed, DOCUMENT, inject, type OnInit, signal } from '@angular/core';
import { FormsModule } from '@angular/forms';
import { ActivatedRoute, Router, RouterLink } from '@angular/router';
import { checkSessionOnReturn } from '../api/session-on-return';
import type { StartCombatRequest } from '../combats/combat-api';
import { I18nService } from '../i18n/i18n.service';
import type { TemplateKind } from '../library/library-model';
import { CombatStartForm } from './combat-start-form';
import type { EncounterParticipant } from './encounter-api';
import { EncounterStore } from './encounter-store';

@Component({
    selector: 'app-encounter-page',
    imports: [FormsModule, RouterLink, CombatStartForm],
    providers: [EncounterStore],
    templateUrl: './encounter-page.html',
    styleUrl: './encounter-page.css',
    changeDetection: ChangeDetectionStrategy.OnPush
})
export class EncounterPage implements OnInit {
    private readonly route = inject(ActivatedRoute);
    private readonly router = inject(Router);

    readonly i18n = inject(I18nService);
    readonly store = inject(EncounterStore);
    readonly secureOrigin = inject(DOCUMENT).location?.protocol === 'https:';
    readonly createName = signal('');
    readonly renameName = signal('');
    readonly copyName = signal<string | null>(null);
    readonly startOpen = signal(false);
    readonly kind = signal<TemplateKind>('characters');
    readonly templateId = signal('');
    readonly quantity = signal<number | null>(1);
    readonly colorEdit = signal<{ participantId: string; color: string } | null>(null);
    readonly overrideEdit = signal<{ participantId: string; name: string; maxHitPoints: string } | null>(null);
    readonly maximumQuantity = 100;
    readonly templates = computed(() => this.store.choices()[this.kind()]);
    readonly hasSelection = computed(() => this.templates().some((template) => template.id === this.templateId()));
    readonly validQuantity = computed(() => {
        const quantity = this.quantity();
        return this.kind() === 'characters' || (quantity !== null && Number.isInteger(quantity) && quantity >= 1 && quantity <= this.maximumQuantity);
    });
    readonly validOverrideHitPoints = computed(() => {
        const maxHitPoints = this.overrideEdit()?.maxHitPoints ?? '';
        return maxHitPoints === '' || (/^\d+$/.test(maxHitPoints) && Number(maxHitPoints) >= 1 && Number(maxHitPoints) <= 2147483647);
    });

    constructor() {
        checkSessionOnReturn(() => this.store.checkSession());
    }

    encounterToReopen(): string | null {
        return this.store.encounterToReopen() ?? this.route.snapshot.queryParamMap.get('encounter');
    }

    ngOnInit(): void {
        if (this.secureOrigin) {
            void this.initialize();
        }
    }

    private async initialize(): Promise<void> {
        await this.reload();
        const selected = this.route.snapshot.queryParamMap.get('encounter');
        if (selected && this.store.savedEncounters().some((entry) => entry.id === selected)) {
            await this.open(selected);
        }
    }

    async reload(): Promise<void> {
        if (await this.store.reload()) {
            this.renameName.set(this.store.encounter()?.name ?? '');
            if (!this.hasSelection()) {
                this.selectTemplate('');
            }
        }
    }

    async open(id: string): Promise<void> {
        if (await this.store.open(id)) {
            this.resetDetailForms();
        }
    }

    async create(): Promise<void> {
        if (this.createName().trim() && await this.store.create(this.createName())) {
            this.createName.set('');
            this.resetDetailForms();
        }
    }

    async copy(): Promise<void> {
        const name = this.copyName()?.trim();
        if (name && await this.store.copy(name)) {
            this.resetDetailForms();
        }
    }

    private resetDetailForms(): void {
        this.renameName.set(this.store.encounter()?.name ?? '');
        this.copyName.set(null);
        this.startOpen.set(false);
        this.selectTemplate('');
        this.colorEdit.set(null);
        this.overrideEdit.set(null);
    }

    async startCombat(request: StartCombatRequest): Promise<void> {
        const combatId = await this.store.startCombat(request);
        if (combatId) {
            this.startOpen.set(false);
            await this.router.navigate(['/combats', combatId]);
        }
    }

    async rename(): Promise<void> {
        if (this.renameName().trim() && await this.store.rename(this.renameName())) {
            this.renameName.set(this.store.encounter()?.name ?? '');
        }
    }

    selectKind(kind: TemplateKind): void {
        this.kind.set(kind);
        this.selectTemplate('');
    }

    selectTemplate(templateId: string): void {
        this.templateId.set(templateId);
        this.quantity.set(1);
    }

    async add(): Promise<void> {
        if (!this.hasSelection() || !this.validQuantity()) {
            return;
        }
        const kind = this.kind();
        const quantity = kind === 'monsters' ? this.quantity() ?? undefined : undefined;
        if (await this.store.add({ kind, templateId: this.templateId(), quantity })) {
            this.selectTemplate('');
        }
    }

    toggleColorEditor(participant: EncounterParticipant): void {
        const isOpen = this.colorEdit()?.participantId === participant.id;
        this.overrideEdit.set(null);
        this.colorEdit.set(isOpen ? null : { participantId: participant.id, color: participant.color.toLowerCase() });
    }

    setColorDraft(color: string): void {
        this.colorEdit.update((edit) => edit ? { ...edit, color } : null);
    }

    async saveColor(): Promise<void> {
        const edit = this.colorEdit();
        if (edit && await this.store.changeColor(edit.participantId, edit.color)) {
            this.colorEdit.set(null);
        }
    }

    toggleOverrideEditor(participant: EncounterParticipant): void {
        this.colorEdit.set(null);
        if (this.overrideEdit()?.participantId === participant.id) {
            this.overrideEdit.set(null);
            return;
        }
        this.overrideEdit.set({
            participantId: participant.id,
            name: participant.nameOverride ? participant.name : '',
            maxHitPoints: participant.maxHitPointsOverride ? String(participant.maxHitPoints) : ''
        });
    }

    editOverrides(field: 'name' | 'maxHitPoints', value: string): void {
        this.overrideEdit.update((edit) => edit ? { ...edit, [field]: value } : null);
    }

    async saveOverrides(): Promise<void> {
        const edit = this.overrideEdit();
        if (!edit || !this.validOverrideHitPoints()) {
            return;
        }
        const name = edit.name.trim() || null;
        const maxHitPoints = edit.maxHitPoints === '' ? null : Number(edit.maxHitPoints);
        if (await this.store.changeOverrides(edit.participantId, { name, maxHitPoints })) {
            this.overrideEdit.set(null);
        }
    }

    async remove(id: string): Promise<void> {
        if (!await this.store.remove(id)) {
            return;
        }
        if (this.colorEdit()?.participantId === id) {
            this.colorEdit.set(null);
        }
        if (this.overrideEdit()?.participantId === id) {
            this.overrideEdit.set(null);
        }
    }
}
