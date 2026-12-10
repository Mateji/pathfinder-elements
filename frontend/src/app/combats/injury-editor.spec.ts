import { describe, expect, it } from 'vitest';
import { suggestInjury } from './injury-editor';

describe('PF1E injury suggestions', () => {
    it('uses the Constitution score and includes the exact death threshold', () => {
        expect([1, 0, -1, -9, -10, -11].map(hp => suggestInjury(hp, 10)))
            .toEqual(['none', 'disabled', 'dying', 'dying', 'dead', 'dead']);
    });

    it('distinguishes missing Constitution from a score reduced to zero', () => {
        expect(suggestInjury(-1, null)).toBeNull();
        expect(suggestInjury(0, null)).toBe('disabled');
        expect(suggestInjury(1, 0)).toBe('dead');
    });
});
