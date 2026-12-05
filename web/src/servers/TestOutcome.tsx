import type { TestResult } from './useServers';

/** The Test result: the signed-in account on success, else the typed error's message and action. */
export function TestOutcome({ result }: { result: TestResult }) {
  if (result.succeeded) {
    return (
      <p className="test-result ok" role="status">
        Connected{result.account ? ` as ${result.account}` : ''}.
      </p>
    );
  }
  return (
    <div className="test-result bad" role="alert">
      <p>
        <strong>{result.error?.message ?? 'The connection test failed.'}</strong>
      </p>
      {result.error?.action ? <p className="notice-action">{result.error.action}</p> : null}
    </div>
  );
}
