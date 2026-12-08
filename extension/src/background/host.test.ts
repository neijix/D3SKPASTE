import { readFileSync } from 'node:fs';
import { describe, expect, it } from 'vitest';
import { DEV_HOST, DEV_ID, INSTALLED_HOST, INSTALLED_ID, LEGACY_INSTALLED_IDS, nativeHostName } from './host';

const read = (rel: string): string => readFileSync(new URL(rel, import.meta.url), 'utf8');

describe('nativeHostName', () => {
  it('maps each identity and refuses an unknown id', () => {
    expect(nativeHostName(INSTALLED_ID)).toBe(INSTALLED_HOST);
    expect(nativeHostName(DEV_ID)).toBe(DEV_HOST);
    for (const id of LEGACY_INSTALLED_IDS) expect(nativeHostName(id)).toBe(INSTALLED_HOST);
    expect(() => nativeHostName('abcdefghijklmnopabcdefghijklmnop')).toThrow(/Unknown extension id/);
  });

  it('equals the ids of the identity fixture and the host names of Identity.cs', () => {
    const keys = JSON.parse(read('../../../tests/fixtures/identity/extension-keys.json')) as Record<string, { id: string; legacyIds?: string[] }>;
    expect(keys['installed']?.id).toBe(INSTALLED_ID);
    expect(keys['installed']?.legacyIds).toEqual(LEGACY_INSTALLED_IDS);
    expect(keys['dev']?.id).toBe(DEV_ID);
    const source = read('../../../src/D3skPaste.Core/Identity.cs');
    expect(source).toContain(`"${INSTALLED_HOST}"`);
    expect(source).toContain(`"${DEV_HOST}"`);
  });
});
