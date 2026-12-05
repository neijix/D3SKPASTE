import { useEffect, useId, useRef, useState, type DragEvent } from 'react';
import { AddField } from './AddField';
import type { FieldDefinition, FormatField, JiraFormat } from './api';
import { FieldRow } from './FieldRow';
import { FormatOptions } from './FormatOptions';
import { moveItem } from './reorder';

type Props = {
  title: string;
  format: JiraFormat;
  definitions: readonly FieldDefinition[];
  errors: ReadonlyMap<string, string>;
  onChange: (next: JiraFormat) => void;
};

type Focus = { index: number; direction: 'up' | 'down' };

/** Reordering state: the move itself, the focus that follows it, the announcement and the drag source. */
function useReorder(format: JiraFormat, labelOf: (id: string) => string, setFields: (f: FormatField[]) => void) {
  const [announcement, setAnnouncement] = useState('');
  const [dragFrom, setDragFrom] = useState<number | null>(null);
  const [focus, setFocus] = useState<Focus | null>(null);
  const listRef = useRef<HTMLUListElement>(null);

  // The reordered row keeps keyboard focus: its node is moved by the browser, which may drop focus.
  useEffect(() => {
    if (focus === null) return;
    const row = listRef.current?.children.item(focus.index);
    const wanted = row?.querySelector<HTMLButtonElement>(`button[data-move="${focus.direction}"]:not(:disabled)`);
    (wanted ?? row?.querySelector<HTMLButtonElement>('button[data-move]:not(:disabled)'))?.focus();
  }, [focus]);

  const move = (from: number, to: number, direction: 'up' | 'down') => {
    if (to === from) return;
    setFields(moveItem(format.fields, from, to));
    setFocus({ index: to, direction });
    setAnnouncement(`${labelOf(format.fields[from]?.field ?? '')} moved to position ${to + 1} of ${format.fields.length}.`);
  };
  const dropOn = (event: DragEvent<HTMLElement>, to: number) => {
    event.preventDefault();
    if (dragFrom !== null) move(dragFrom, to, to < dragFrom ? 'up' : 'down');
    setDragFrom(null);
  };
  return { announcement, dragFrom, setDragFrom, listRef, move, dropOn };
}

/** Every option of one format: fields (chosen, ordered, styled), colors, footer, icons and status colors. */
export function FormatEditor({ title, format, definitions, errors, onChange }: Props) {
  const id = useId();
  const labelOf = (fieldId: string) => definitions.find((d) => d.id === fieldId)?.label ?? fieldId;
  const setFields = (fields: FormatField[]) => onChange({ ...format, fields });
  const { announcement, dragFrom, setDragFrom, listRef, move, dropOn } = useReorder(format, labelOf, setFields);
  const chosen = new Set(format.fields.map((f) => f.field));
  const listError = errors.get('fields');
  return (
    <div>
      <h4 id={`${id}-fields`}>{title} fields</h4>
      <p className="formats-sr" role="status">
        {announcement}
      </p>
      {listError ? (
        <p className="formats-error" role="alert">
          {listError}
        </p>
      ) : null}
      <ul ref={listRef} className="formats-field-list" aria-labelledby={`${id}-fields`}>
        {format.fields.map((field, index) => (
          <FieldRow
            key={`${field.field}#${format.fields.slice(0, index).filter((f) => f.field === field.field).length}`}
            index={index}
            count={format.fields.length}
            label={labelOf(field.field)}
            field={field}
            errors={errors}
            dragging={dragFrom === index}
            list={format.kind === 'List'}
            onChange={(patch) => setFields(format.fields.map((f, i) => (i === index ? { ...f, ...patch } : f)))}
            onMove={(to) => move(index, to, to < index ? 'up' : 'down')}
            onRemove={() => setFields(format.fields.filter((_, i) => i !== index))}
            onDragStart={(event) => {
              setDragFrom(index);
              if (event.dataTransfer) event.dataTransfer.effectAllowed = 'move';
            }}
            onDragEnd={() => setDragFrom(null)}
            onDragOver={(event) => {
              if (dragFrom !== null) event.preventDefault();
            }}
            onDrop={(event) => dropOn(event, index)}
          />
        ))}
      </ul>
      <AddField
        title={title}
        available={definitions.filter((d) => !chosen.has(d.id))}
        onAdd={(field) => setFields([...format.fields, field])}
      />
      <FormatOptions title={title} format={format} errors={errors} onChange={onChange} />
    </div>
  );
}
