import { api, unwrap } from '../api/client';
import type { components } from '../api/schema';

export type JiraFormat = components['schemas']['JiraFormat'];
export type FormatField = components['schemas']['FormatField'];
export type FormatSet = components['schemas']['FormatSet'];
export type FormatKind = components['schemas']['FormatKind'];
export type FormatsState = components['schemas']['FormatsState'];
export type FieldDefinition = components['schemas']['FieldDefinition'];
export type RenderedResult = components['schemas']['RenderedResult'];

export const readFormats = async (): Promise<FormatsState> => unwrap(await api.GET('/api/formats'));

export const readFieldDefinitions = async (): Promise<FieldDefinition[]> =>
  unwrap(await api.GET('/api/formats/fields'));

export const saveFormats = async (formats: FormatSet): Promise<FormatsState> =>
  unwrap(await api.PUT('/api/formats', { body: formats }));

export const resetFormat = async (kind: FormatKind): Promise<FormatsState> =>
  unwrap(await api.POST('/api/formats/{kind}/reset', { params: { path: { kind } } }));

export const renderSample = async (format: JiraFormat): Promise<RenderedResult> =>
  unwrap(await api.POST('/api/formats/sample', { body: { format } }));

export type KeptPreviewRender = components['schemas']['KeptPreviewRender'];

export const renderKept = async (id: string, format: JiraFormat): Promise<KeptPreviewRender> =>
  unwrap(await api.POST('/api/previews/{id}/render', { params: { path: { id } }, body: { format } }));
