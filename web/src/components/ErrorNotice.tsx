import type { ApiProblem } from '../api/client';
import { ApiError } from '../api/client';

type Props = { error: unknown };

function problemOf(error: unknown): Pick<ApiProblem, 'message' | 'action'> & { settingsLink?: string | null } {
  if (error instanceof ApiError) return error.problem;
  return { message: 'Something went wrong.', action: 'Try again; if it keeps failing, restart the app.' };
}

/** The shared error block: what happened, what to do, and a link to settings when the server names one. */
export function ErrorNotice({ error }: Props) {
  const { message, action, settingsLink } = problemOf(error);
  return (
    <div className="notice" role="alert">
      <p>
        <strong>{message}</strong>
      </p>
      <p className="notice-action">{action}</p>
      {settingsLink ? (
        <p>
          <a href={settingsLink}>Open settings</a>
        </p>
      ) : null}
    </div>
  );
}
