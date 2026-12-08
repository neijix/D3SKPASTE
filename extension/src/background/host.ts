// Which native host an extension id talks to. No side effect on import: the options page uses it too.
// The ids and host names equal the ones of Identity.cs (host.test.ts pins both).

export const INSTALLED_ID = 'bpcfachjcohagmdpfegklmcllhodmjfi';
/** The installed id up to 0.1.2 (loaded unpacked, throwaway key): an old copy still reaches the installed host. */
export const LEGACY_INSTALLED_IDS: readonly string[] = ['flhihkibakofafoafkncfdnicjpgphjp'];
export const DEV_ID = 'bddjgfohfdinmnlpeemkmkpdhgmikhab';
export const INSTALLED_HOST = 'io.d3skpaste.host';
export const DEV_HOST = 'io.d3skpaste.host.dev';

/** The host name of an extension id; an id that is neither identity's throws, it never falls back to dev. */
export function nativeHostName(id: string = chrome.runtime.id): string {
  if (id === INSTALLED_ID || LEGACY_INSTALLED_IDS.includes(id)) return INSTALLED_HOST;
  if (id === DEV_ID) return DEV_HOST;
  throw new Error(`Unknown extension id "${id}": no D3SKPASTE native host belongs to it.`);
}
