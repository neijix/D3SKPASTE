type Props = { label?: string };

/** The shared loading state: announced politely, with a spinner that stops under reduced motion. */
export function Loading({ label = 'Loading…' }: Props) {
  return (
    <div className="loading" role="status">
      <span className="loading-dot" aria-hidden="true" />
      <span>{label}</span>
    </div>
  );
}
