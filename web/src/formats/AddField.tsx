import { useId, useState } from 'react';
import type { FieldDefinition, FormatField } from './api';

type Props = { title: string; available: readonly FieldDefinition[]; onAdd: (field: FormatField) => void };

/** Picks one of the fields not yet in the format and appends it. */
export function AddField({ title, available, onAdd }: Props) {
  const id = useId();
  const [chosen, setChosen] = useState('');
  const addId = chosen !== '' && available.some((d) => d.id === chosen) ? chosen : (available[0]?.id ?? '');
  return (
    <div className="formats-actions">
      <label htmlFor={id}>Field to add to {title}</label>
      <select
        id={id}
        className="formats-input"
        value={addId}
        disabled={available.length === 0}
        onChange={(e) => setChosen(e.target.value)}
      >
        {available.map((d) => (
          <option key={d.id} value={d.id}>
            {d.label}
          </option>
        ))}
      </select>
      <button
        type="button"
        disabled={addId === ''}
        onClick={() => onAdd({ field: addId, bold: false, italic: false, textBefore: '', textAfter: '', columnName: '' })}
      >
        Add field{' '}
        <span className="formats-sr">to {title}</span>
      </button>
    </div>
  );
}
