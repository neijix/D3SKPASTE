import { beforeEach, describe, expect, it } from 'vitest';
import type { CaptureAnswer } from '../internal';
import { createResponder, trackRightClick, type Sender } from './frames';

const own: Sender = { id: 'me' };

function ask(respond: ReturnType<typeof createResponder>, message: unknown, sender: Sender = own): Promise<unknown> {
  return new Promise((resolveAnswer) => {
    const kept = respond(message, sender, (a) => resolveAnswer(a));
    if (!kept) resolveAnswer('no answer');
  });
}

describe('frame capture', () => {
  beforeEach(() => {
    document.body.innerHTML = '<table id="t"><tr><td id="c">A</td></tr></table><p id="p">x</p>';
  });

  const rightClick = (id: string) =>
    document.getElementById(id)!.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, composed: true }));

  it('answers with its own origin, rightClicked and the table under the click', async () => {
    const last = trackRightClick(document);
    rightClick('c');
    const answer = (await ask(createResponder('me', last, window), { type: 'capture-request', requestId: 'r1' })) as CaptureAnswer;
    expect(answer).toMatchObject({ type: 'capture-answer', requestId: 'r1', origin: window.location.origin, rightClicked: true, error: null });
    expect(answer.table?.rows).toHaveLength(1);
  });

  it('says rightClicked false before any right-click', async () => {
    const last = trackRightClick(document);
    const answer = (await ask(createResponder('me', last, window), { type: 'capture-request', requestId: 'r2' })) as CaptureAnswer;
    expect(answer).toMatchObject({ rightClicked: false, table: null, requestId: 'r2' });
  });

  it('reports NoTable for a click outside a table', async () => {
    const last = trackRightClick(document);
    rightClick('p');
    const answer = (await ask(createResponder('me', last, window), { type: 'capture-request', requestId: 'r3' })) as CaptureAnswer;
    expect(answer.rightClicked).toBe(true);
    expect(answer.error).toMatchObject({ code: 'NoTable' });
  });

  it('finds the table from a click inside a shadow root in a cell', async () => {
    const host = document.createElement('span');
    document.getElementById('c')!.append(host);
    const inner = host.attachShadow({ mode: 'open' }).appendChild(document.createElement('b'));
    inner.textContent = 'WAITING';
    const last = trackRightClick(document);
    inner.dispatchEvent(new MouseEvent('contextmenu', { bubbles: true, composed: true }));
    const answer = (await ask(createResponder('me', last, window), { type: 'capture-request', requestId: 'r5' })) as CaptureAnswer;
    expect(answer.error).toBeNull();
    expect(answer.table?.rows).toHaveLength(1);
  });

  it('looks under an overlay that took the click', async () => {
    const overlay = document.getElementById('p')!;
    const cell = document.getElementById('c')!;
    const original = document.elementsFromPoint;
    document.elementsFromPoint = () => [overlay, cell, document.body];
    try {
      const last = trackRightClick(document);
      rightClick('p');
      const answer = (await ask(createResponder('me', last, window), { type: 'capture-request', requestId: 'r6' })) as CaptureAnswer;
      expect(answer.error).toBeNull();
      expect(answer.table?.rows).toHaveLength(1);
    } finally {
      document.elementsFromPoint = original;
    }
  });

  it('never answers a sender that is not this extension', async () => {
    const last = trackRightClick(document);
    rightClick('c');
    const respond = createResponder('me', last, window);
    const req = { type: 'capture-request', requestId: 'r4' };
    expect(await ask(respond, req, { id: 'other' })).toBe('no answer');
    expect(await ask(respond, req, {})).toBe('no answer');
    expect(await ask(respond, req, { id: 'me', tab: {} })).toBe('no answer');
  });

  it('ignores messages that are not capture requests', async () => {
    const respond = createResponder('me', trackRightClick(document), window);
    expect(await ask(respond, { type: 'grant-origin', origin: 'https://a.example.com' })).toBe('no answer');
    expect(await ask(respond, 'hello')).toBe('no answer');
  });
});
