import { afterEach, describe, expect, it } from 'vitest';
import { showToast } from './toast';

afterEach(() => document.getElementById('d3skpaste-toast')?.remove());

describe('showToast', () => {
  it('shows a success as a status with title and message', () => {
    showToast('D3SKPASTE', 'Copied to the clipboard.', false);
    const box = document.getElementById('d3skpaste-toast');
    expect(box?.getAttribute('role')).toBe('status');
    expect(box?.textContent).toBe('D3SKPASTECopied to the clipboard.');
  });

  it('shows an error as an alert and replaces the previous toast', () => {
    showToast('D3SKPASTE', 'first', false);
    showToast('D3SKPASTE', 'Token refused.', true);
    expect(document.querySelectorAll('#d3skpaste-toast')).toHaveLength(1);
    expect(document.getElementById('d3skpaste-toast')?.getAttribute('role')).toBe('alert');
  });

  it('keeps markup in a message as text', () => {
    showToast('<b>t</b>', '<img src=x onerror=alert(1)>', true);
    const box = document.getElementById('d3skpaste-toast');
    expect(box?.querySelector('img')).toBeNull();
    expect(box?.querySelector('b')).toBeNull();
    expect(box?.textContent).toContain('<img src=x onerror=alert(1)>');
  });
});
