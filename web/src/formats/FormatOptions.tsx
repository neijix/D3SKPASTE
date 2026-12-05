import { useId } from 'react';
import type { JiraFormat } from './api';

type Props = {
  title: string;
  format: JiraFormat;
  errors: ReadonlyMap<string, string>;
  onChange: (next: JiraFormat) => void;
};

type ColorKey = 'headerColor' | 'footerColor' | 'rowColor' | 'alternateRowColor';
type ToggleKey = 'footer' | 'icons' | 'statusColors';

const COLORS: readonly { key: ColorKey; label: string }[] = [
  { key: 'headerColor', label: 'Header color' },
  { key: 'footerColor', label: 'Footer color' },
  { key: 'rowColor', label: 'Row color' },
  { key: 'alternateRowColor', label: 'Alternate row color' },
];

const TOGGLES: readonly { key: ToggleKey; label: string }[] = [
  { key: 'footer', label: 'Show the footer' },
  { key: 'icons', label: 'Show issue-type icons' },
  { key: 'statusColors', label: 'Color the status' },
];

/** The format-wide options: icons and status colors for both kinds; header, footer and row colors and the footer only for a list. */
export function FormatOptions({ title, format, errors, onChange }: Props) {
  const list = format.kind === 'List';
  const id = useId();
  return (
    <>
      <h4>{title} {list ? 'colors and options' : 'options'}</h4>
      <div className="formats-options">
        {(list ? COLORS : []).map(({ key, label }) => {
          const error = errors.get(key);
          return (
            <div key={key} className="formats-label">
              <label htmlFor={`${id}-${key}`}>
                {label}
                <span className="formats-sr"> of {title}</span>
              </label>
              <input
                id={`${id}-${key}`}
                className="formats-input"
                value={format[key] ?? ''}
                placeholder="#0052CC"
                aria-invalid={error ? true : undefined}
                aria-describedby={error ? `${id}-${key}-error` : undefined}
                onChange={(e) => onChange({ ...format, [key]: e.target.value.trim() === '' ? null : e.target.value.trim() })}
              />
              {error ? (
                <span id={`${id}-${key}-error`} className="formats-error">
                  {error}
                </span>
              ) : null}
            </div>
          );
        })}
        {TOGGLES.filter(({ key }) => list || key !== 'footer').map(({ key, label }) => (
          <label key={key} className="formats-check">
            <input type="checkbox" checked={format[key]} onChange={(e) => onChange({ ...format, [key]: e.target.checked })} />
            {label}
            <span className="formats-sr"> in {title}</span>
          </label>
        ))}
      </div>
    </>
  );
}
