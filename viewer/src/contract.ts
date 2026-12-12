// Mirrors src/Waywo.Erd.Core/Viewer/ViewerContract.cs. Keep the two in step.
// `path` on save and export is for test automation only: the host ignores it unless its test mode is on.

export type FieldMode = 'keys' | 'standard' | 'all';
export type KeyKind = 'primary' | 'surrogate' | 'foreign' | 'none';

export interface Position { x: number; y: number; }

export interface ViewerOptions {
  fieldMode: FieldMode;
  ignoreStaging: boolean;
  ignoreSelfReferences: boolean;
  simplifyTypes: boolean;
  markMandatory: boolean;
}

export interface ViewerField {
  name: string;
  type?: string;
  key: KeyKind;
  mandatory: boolean;
  clustered: boolean;
  extension: boolean;
}

export interface ViewerTable {
  name: string;
  label?: string;
  description?: string;
  model?: string;
  properties: Record<string, string>;
  fields: ViewerField[];
  position?: Position;
}

export interface ViewerEnd { table: string; field: string; }

export interface ViewerRelation {
  name?: string;
  from: ViewerEnd;
  to: ViewerEnd;
  /** True when many `from` rows point at one `to` row. */
  many: boolean;
}

export interface Diagram {
  version: number;
  name: string;
  options: ViewerOptions;
  tables: ViewerTable[];
  relations: ViewerRelation[];
}

export interface Catalog {
  tables: string[];
  models: string[];
  /** Model name -> display name, where they differ. */
  modelLabels?: Record<string, string>;
}

export interface ThemeColors {
  background: string;
  foreground: string;
  accent: string;
  border: string;
  panel: string;
}

/** Host -> viewer. */
export type HostMessage =
  | { type: 'load'; diagram: Diagram }
  | { type: 'theme'; dark: boolean; colors: ThemeColors }
  | { type: 'status'; text: string; progress?: number }
  | { type: 'catalog'; catalog: Catalog }
  | { type: 'error'; text: string };

/** Viewer -> host. */
export type ViewerMessage =
  | { type: 'ready' }
  | { type: 'addTable'; table: string }
  | { type: 'addInward'; table: string }
  | { type: 'addOutward'; table: string }
  | { type: 'addRelated' }
  | { type: 'addModel'; model: string }
  | { type: 'remove'; tables: string[] }
  | { type: 'clear' }
  | { type: 'openInDesigner'; table: string }
  | { type: 'positionsChanged'; positions: Record<string, Position> }
  | { type: 'fieldModeChanged'; fieldMode: FieldMode }
  | { type: 'setOptions'; options: ViewerOptions }
  | { type: 'export'; format: 'svg' | 'png'; data: string; path?: string }
  | { type: 'requestExport'; format: 'dbml' | 'wiki' }
  | { type: 'save'; path?: string }
  | { type: 'saveAs'; path?: string }
  | { type: 'refresh' }
  | { type: 'log'; data: string };
