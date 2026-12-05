// The user-visible result: a small toast in the top frame of the clicked tab (the manifest has no
// notifications permission). It runs inside the page, so it is self-contained and uses textContent only.

export function showToast(title: string, message: string, isError: boolean): void {
  const id = 'd3skpaste-toast';
  document.getElementById(id)?.remove();
  const box = document.createElement('div');
  box.id = id;
  box.setAttribute('role', isError ? 'alert' : 'status');
  box.style.cssText =
    'all:initial;position:fixed;z-index:2147483647;right:16px;bottom:16px;max-width:360px;padding:10px 14px;' +
    'font:13px/1.4 system-ui,sans-serif;color:#fff;border-radius:6px;box-shadow:0 2px 8px rgba(0,0,0,.35);' +
    'background:' + (isError ? '#b3261e' : '#1b5e20') + ';';
  const head = document.createElement('strong');
  head.textContent = title;
  const body = document.createElement('div');
  body.textContent = message;
  box.append(head, body);
  document.documentElement.append(box);
  setTimeout(() => box.remove(), isError ? 10000 : 4000);
}
