// The options page: the app's configured Jira origins, each with its own "Grant access" button.
import { canonicalOrigin, hasGrant, reconcile, requestGrant, type GrantDeps, type GrantOutcome } from '../origins/grants';

export interface OptionsDeps extends GrantDeps {
  /** The app's configured origins; rejects with a readable message when the app cannot be reached. */
  loadOrigins(): Promise<string[]>;
}

const REASONS: Record<NonNullable<GrantOutcome['reason']>, string> = {
  invalid: 'Not a valid origin.',
  'not-configured': 'This origin is not a server configured in D3SKPASTE.',
  declined: 'Access was not granted.',
  'not-verified': 'The browser did not confirm the grant.',
};

const el = <K extends keyof HTMLElementTagNameMap>(tag: K, text?: string): HTMLElementTagNameMap[K] => {
  const e = document.createElement(tag);
  if (text !== undefined) e.textContent = text;
  return e;
};

/** Draws the page into `root`. One origin is asked per click; a grant is rechecked in code. */
export async function renderOptions(root: HTMLElement, deps: OptionsDeps): Promise<void> {
  // The extension's own icon, beside the title; alt is empty because the heading already names the app.
  const icon = el('img');
  icon.src = 'icons/icon-48.png';
  icon.alt = '';
  icon.width = 32;
  icon.height = 32;
  icon.style.verticalAlign = 'middle';
  icon.style.marginRight = '0.5rem';
  const heading = el('h1');
  heading.append(icon, 'D3SKPASTE: Jira access');
  root.replaceChildren(heading);
  const note = el('p');
  note.setAttribute('role', 'status');
  const list = el('ul');
  root.append(
    el('p', 'The extension reads a page only on a Jira server you configured in D3SKPASTE and allowed here, one server at a time.'),
    list,
    note,
  );

  let origins: string[];
  try {
    origins = (await deps.loadOrigins()).map((o) => canonicalOrigin(o)).filter((o): o is string => o !== null);
  } catch (e) {
    note.textContent = e instanceof Error ? e.message : 'The app could not be reached.';
    return;
  }
  await reconcile(origins, deps);
  if (origins.length === 0) note.textContent = 'No server is configured yet. Add one in the D3SKPASTE settings.';

  for (const origin of origins) {
    const item = el('li');
    const state = el('span', (await hasGrant(origin, deps)) ? ' (allowed)' : ' (not allowed)');
    const button = el('button', 'Grant access');
    button.type = 'button';
    // The request must start inside the click, with nothing awaited before it.
    button.addEventListener('click', () => {
      button.disabled = true;
      void requestGrant(origin, origins, deps).then((r) => {
        state.textContent = r.granted ? ' (allowed)' : ' (not allowed)';
        note.textContent = r.granted ? `Access granted to ${origin}.` : `${origin}: ${REASONS[r.reason ?? 'declined']}`;
        button.disabled = r.granted;
      });
    });
    item.append(el('code', origin), state, ' ', button);
    list.append(item);
  }
}
