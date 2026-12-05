import { useId, type DragEvent } from 'react';
import type { FormatField } from './api';

type Props = {
  index: number;
  count: number;
  label: string;
  field: FormatField;
  errors: ReadonlyMap<string, string>;
  dragging: boolean;
  list: boolean;
  onChange: (patch: Partial<FormatField>) => void;
  onMove: (to: number) => void;
  onRemove: () => void;
  onDragStart: (event: DragEvent<HTMLElement>) => void;
  onDragEnd: () => void;
  onDragOver: (event: DragEvent<HTMLElement>) => void;
  onDrop: (event: DragEvent<HTMLElement>) => void;
};

type TextOptionProps = { id: string; text: string; value: string; onChange: (value: string) => void };

function TextOption({ id, text, value, onChange }: TextOptionProps) {
  return (
    <div className="formats-label">
      <label htmlFor={id}>{text}</label>
      <input id={id} className="formats-input" value={value} onChange={(e) => onChange(e.target.value)} />
    </div>
  );
}

type OptionsProps = Pick<Props, 'label' | 'field' | 'onChange'> & { colorError: string | undefined; list: boolean };

/** The styling options of one field: bold, italic, color, text around it, and (list only) its column name. */
function FieldOptions({ label, field, onChange, colorError, list }: OptionsProps) {
  const id = useId();
  return (
    <div className="formats-options">
      <label className="formats-check">
        <input type="checkbox" checked={field.bold} onChange={(e) => onChange({ bold: e.target.checked })} />
        Bold<span className="formats-sr"> {label}</span>
      </label>
      <label className="formats-check">
        <input type="checkbox" checked={field.italic} onChange={(e) => onChange({ italic: e.target.checked })} />
        Italic<span className="formats-sr"> {label}</span>
      </label>
      <div className="formats-label">
        <label htmlFor={`${id}-color`}>Color of {label}</label>
        <input
          id={`${id}-color`}
          className="formats-input"
          value={field.color ?? ''}
          placeholder="#0052CC"
          aria-invalid={colorError ? true : undefined}
          aria-describedby={colorError ? `${id}-color-error` : undefined}
          onChange={(e) => onChange({ color: e.target.value.trim() === '' ? null : e.target.value.trim() })}
        />
        {colorError ? (
          <span id={`${id}-color-error`} className="formats-error">
            {colorError}
          </span>
        ) : null}
      </div>
      <TextOption id={`${id}-before`} text={`Text before ${label}`} value={field.textBefore} onChange={(v) => onChange({ textBefore: v })} />
      <TextOption id={`${id}-after`} text={`Text after ${label}`} value={field.textAfter} onChange={(v) => onChange({ textAfter: v })} />
      {list ? (
        <TextOption id={`${id}-column`} text={`Column name of ${label}`} value={field.columnName} onChange={(v) => onChange({ columnName: v })} />
      ) : null}
    </div>
  );
}

type HeadProps = Pick<Props, 'index' | 'count' | 'label' | 'onMove' | 'onRemove'> &
  Pick<Props, 'onDragStart' | 'onDragEnd'>;

/** The row's header: drag grip, name, and the keyboard-operable move and remove buttons. */
function FieldHead({ index, count, label, onMove, onRemove, onDragStart, onDragEnd }: HeadProps) {
  return (
    <div className="formats-field-head">
      <span
        className="formats-grip"
        aria-hidden="true"
        data-testid={`grip-${index}`}
        draggable
        onDragStart={onDragStart}
        onDragEnd={onDragEnd}
      >
        ⋮⋮
      </span>
      <span className="formats-field-name">{label}</span>
      <button type="button" data-move="up" disabled={index === 0} onClick={() => onMove(index - 1)}>
        <span aria-hidden="true">↑</span>
        <span className="formats-sr">Move {label} up</span>
      </button>
      <button type="button" data-move="down" disabled={index === count - 1} onClick={() => onMove(index + 1)}>
        <span aria-hidden="true">↓</span>
        <span className="formats-sr">Move {label} down</span>
      </button>
      <button type="button" onClick={onRemove}>
        <span aria-hidden="true">✕</span>
        <span className="formats-sr">Remove {label}</span>
      </button>
    </div>
  );
}

/** One chosen field: its place in the order and every option of the format record for it. */
export function FieldRow({ index, errors, dragging, list, field, label, onChange, onDragOver, onDrop, ...head }: Props) {
  const path = `fields[${index}]`;
  const fieldError = errors.get(`${path}.field`);
  return (
    <li className="formats-field-row" data-dragging={dragging} data-field={field.field} onDragOver={onDragOver} onDrop={onDrop}>
      <FieldHead index={index} label={label} {...head} />
      {fieldError ? <p className="formats-error">{fieldError}</p> : null}
      <FieldOptions label={label} field={field} list={list} onChange={onChange} colorError={errors.get(`${path}.color`)} />
    </li>
  );
}
