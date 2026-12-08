import { describe, expect, it, vi } from 'vitest';
import { renderOptions, type OptionsDeps } from './page';

const flush = () => new Promise((r) => setTimeout(r, 0));

function deps(origins: string[] | Error, granted: string[] = []): OptionsDeps {
  return {
    loadOrigins: async () => {
      if (origins instanceof Error) throw origins;
      return origins;
    },
    permissions: {
      request: vi.fn(async (p) => (granted.push(...p.origins), true)),
      remove: vi.fn(async (p) => (granted.splice(0, granted.length, ...granted.filter((g) => !p.origins.includes(g))), true)),
      getAll: async () => ({ origins: [...granted] }),
    },
    scripts: { register: vi.fn(async () => undefined), unregister: vi.fn(async () => undefined), getRegistered: async () => [] },
  };
}

describe('options page', () => {
  it('lists each configured origin with its own button and grants only the clicked one', async () => {
    const root = document.createElement('div');
    const d = deps(['https://a.example.com', 'https://b.example.com:8443']);
    await renderOptions(root, d);
    const buttons = root.querySelectorAll('button');
    expect(root.querySelectorAll('li code')[1]?.textContent).toBe('https://b.example.com:8443');
    expect(buttons).toHaveLength(2);
    buttons[1]?.click();
    await flush();
    expect(d.permissions.request).toHaveBeenCalledExactlyOnceWith({ origins: ['https://b.example.com:8443/*'] });
    expect(root.querySelector('[role=status]')?.textContent).toContain('Access granted');
  });

  it('shows the app error and offers no button', async () => {
    const root = document.createElement('div');
    await renderOptions(root, deps(new Error('Start the app.')));
    expect(root.querySelector('[role=status]')?.textContent).toBe('Start the app.');
    expect(root.querySelector('button')).toBeNull();
  });

  it('drops the grant of a server the app no longer lists', async () => {
    const root = document.createElement('div');
    const d = deps(['https://a.example.com'], ['https://gone.example.com:443/*']);
    await renderOptions(root, d);
    expect(d.permissions.remove).toHaveBeenCalledWith({ origins: ['https://gone.example.com:443/*'] });
  });

  it('writes origin text as text, never as markup', async () => {
    const root = document.createElement('div');
    await renderOptions(root, deps(['https://a.example.com']));
    // The only picture is the heading's icon: no origin text turned into markup.
    expect([...root.querySelectorAll('img')].map((i) => i.getAttribute('src'))).toEqual(['icons/icon-48.png']);
  });
});
