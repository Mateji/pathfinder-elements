import { DestroyRef, DOCUMENT, inject } from '@angular/core';
import { takeUntilDestroyed } from '@angular/core/rxjs-interop';
import { filter, fromEvent, merge } from 'rxjs';

export function checkSessionOnReturn(checkSession: () => Promise<void>): void {
    const document = inject(DOCUMENT);
    const destroyRef = inject(DestroyRef);
    const window = document.defaultView;
    if (!window || window.location.protocol !== 'https:') {
        return;
    }

    merge(
        fromEvent(document, 'visibilitychange').pipe(filter(() => document.visibilityState === 'visible')),
        fromEvent<PageTransitionEvent>(window, 'pageshow').pipe(filter((event) => event.persisted))
    ).pipe(takeUntilDestroyed(destroyRef)).subscribe(() => {
        void checkSession();
    });
}
