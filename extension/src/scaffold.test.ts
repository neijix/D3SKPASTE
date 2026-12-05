describe('extension scaffold', () => {
  it('runs under jsdom with the chrome types available', () => {
    const el = document.createElement('table');
    // Type-level check only: the chrome global exists in the browser, not in jsdom.
    const manifestVersion: ReturnType<typeof chrome.runtime.getManifest>['manifest_version'] = 3;
    expect(el.tagName).toBe('TABLE');
    expect(manifestVersion).toBe(3);
  });
});
