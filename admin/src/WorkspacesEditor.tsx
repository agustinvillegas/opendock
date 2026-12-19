import { useEffect, useState, type FormEvent } from 'react';

interface WidgetConfig {
  label?: string;
  icon?: string;
  action?: { type?: string; params?: Record<string, unknown> };
  title?: string;
  filter?: string;
  category?: string;
  seconds?: number;
}

interface Widget {
  id: string;
  type: string;
  col: number;
  row: number;
  colSpan: number;
  rowSpan: number;
  config: WidgetConfig;
}

interface Workspace {
  id: string;
  name: string;
  order: number;
  cols: number;
  rows: number;
  widgets: Widget[];
}

interface SyncState {
  workspaces: Workspace[];
}

interface WidgetForm {
  widgetType: string;
  label: string;
  icon: string;
  actionType: string;
  title: string;
  taskFilter: string;
  category: string;
  timerMinutes: number;
  timerSeconds: number;
  volume: number;
  path: string;
  argsText: string;
  file: string;
  workingDir: string;
  detach: boolean;
  timeoutSeconds: number;
  col: number;
  row: number;
  colSpan: number;
  rowSpan: number;
}

const WIDGET_TYPES = [
  { value: 'command_button', label: 'Botón de comando' },
  { value: 'tasks', label: 'Lista de tareas' },
  { value: 'calendar', label: 'Calendario' },
  { value: 'timer', label: 'Temporizador' },
];

const ACTION_TYPES = [
  { value: 'system.lock', label: 'Bloquear PC' },
  { value: 'volume.set', label: 'Cambiar volumen' },
  { value: 'application.launch', label: 'Abrir aplicación' },
  { value: 'folder.open', label: 'Abrir carpeta' },
  { value: 'process.run', label: 'Ejecutar proceso' },
];

function clampInt(raw: string, min: number, max: number, fallback: number): number {
  const parsed = Number.parseInt(raw, 10);
  if (Number.isNaN(parsed)) return fallback;
  return Math.min(max, Math.max(min, parsed));
}

function firstFreeCell(workspace: Workspace): { col: number; row: number } {
  const occupied = new Set<string>();
  for (const widget of workspace.widgets) {
    for (let c = widget.col; c < widget.col + widget.colSpan; c++) {
      for (let r = widget.row; r < widget.row + widget.rowSpan; r++) {
        occupied.add(`${c},${r}`);
      }
    }
  }
  for (let r = 0; r < workspace.rows; r++) {
    for (let c = 0; c < workspace.cols; c++) {
      if (!occupied.has(`${c},${r}`)) return { col: c, row: r };
    }
  }
  return { col: 0, row: 0 };
}

function emptyForm(workspace: Workspace): WidgetForm {
  const cell = firstFreeCell(workspace);
  return {
    widgetType: 'command_button',
    label: 'Botón',
    icon: '',
    actionType: 'system.lock',
    title: '',
    taskFilter: 'pending',
    category: '',
    timerMinutes: 5,
    timerSeconds: 0,
    volume: 50,
    path: '',
    argsText: '',
    file: '',
    workingDir: '',
    detach: false,
    timeoutSeconds: 15,
    col: cell.col,
    row: cell.row,
    colSpan: 1,
    rowSpan: 1,
  };
}

function formFromWidget(widget: Widget): WidgetForm {
  const action = widget.config.action ?? {};
  const type = action.type ?? 'system.lock';
  const params = (action.params ?? {}) as Record<string, unknown>;
  const args = Array.isArray(params.args) ? params.args.map(String).join('\n') : '';
  const totalSeconds = typeof widget.config.seconds === 'number' ? widget.config.seconds : 300;
  return {
    widgetType: widget.type,
    label: widget.config.label ?? '',
    icon: widget.config.icon ?? '',
    actionType: type,
    title: widget.config.title ?? '',
    taskFilter: widget.config.filter === 'all' ? 'all' : 'pending',
    category: widget.config.category ?? '',
    timerMinutes: Math.floor(totalSeconds / 60),
    timerSeconds: totalSeconds % 60,
    volume: typeof params.value === 'number' ? params.value : 50,
    path: typeof params.path === 'string' ? params.path : '',
    argsText: type === 'application.launch' ? args : '',
    file: typeof params.file === 'string' ? params.file : '',
    workingDir: typeof params.workingDir === 'string' ? params.workingDir : '',
    detach: params.detach === true,
    timeoutSeconds: typeof params.timeoutSeconds === 'number' ? params.timeoutSeconds : 15,
    col: widget.col,
    row: widget.row,
    colSpan: widget.colSpan,
    rowSpan: widget.rowSpan,
  };
}

function buildConfig(form: WidgetForm): WidgetConfig {
  if (form.widgetType === 'tasks') {
    const config: WidgetConfig = { title: form.title.trim() || 'Tareas', filter: form.taskFilter };
    if (form.category.trim()) config.category = form.category.trim();
    return config;
  }

  if (form.widgetType === 'calendar') {
    return { title: form.title.trim() || 'Calendario' };
  }

  if (form.widgetType === 'timer') {
    const seconds = Math.max(1, form.timerMinutes * 60 + form.timerSeconds);
    return { label: form.label.trim() || 'Temporizador', seconds };
  }

  const action: { type: string; params?: Record<string, unknown> } = { type: form.actionType };
  const splitArgs = () =>
    form.argsText
      .split('\n')
      .map((line) => line.trim())
      .filter((line) => line.length > 0);

  switch (form.actionType) {
    case 'volume.set':
      action.params = { value: form.volume };
      break;
    case 'application.launch': {
      const args = splitArgs();
      action.params = args.length > 0 ? { path: form.path.trim(), args } : { path: form.path.trim() };
      break;
    }
    case 'folder.open':
      action.params = { path: form.path.trim() };
      break;
    case 'process.run': {
      const params: Record<string, unknown> = { file: form.file.trim() };
      const args = splitArgs();
      if (args.length > 0) params.args = args;
      if (form.workingDir.trim()) params.workingDir = form.workingDir.trim();
      if (form.detach) params.detach = true;
      if (form.timeoutSeconds !== 15) params.timeoutSeconds = form.timeoutSeconds;
      action.params = params;
      break;
    }
    default:
      break;
  }

  const config: WidgetConfig = { label: form.label.trim(), action };
  if (form.icon.trim()) config.icon = form.icon.trim();
  return config;
}

function widgetTitle(widget: Widget): string {
  if (widget.type === 'tasks') return widget.config.title || 'Tareas';
  if (widget.type === 'calendar') return widget.config.title || 'Calendario';
  if (widget.type === 'timer') return widget.config.label || 'Temporizador';
  return widget.config.label || 'Sin nombre';
}

function widgetSubtitle(widget: Widget): string {
  if (widget.type === 'tasks') return widget.config.filter === 'all' ? 'tasks · todas' : 'tasks · pendientes';
  if (widget.type === 'calendar') return 'calendar';
  if (widget.type === 'timer') {
    const total = typeof widget.config.seconds === 'number' ? widget.config.seconds : 300;
    const m = Math.floor(total / 60);
    const s = total % 60;
    return `timer · ${m}:${String(s).padStart(2, '0')}`;
  }
  return widget.config.action?.type || '?';
}

function jsonInit(method: string, body?: unknown): RequestInit {
  return {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  };
}

export default function WorkspacesEditor() {
  const [state, setState] = useState<SyncState>({ workspaces: [] });
  const [loaded, setLoaded] = useState(false);
  const [selectedId, setSelectedId] = useState<string | null>(null);
  const [draft, setDraft] = useState<{ name: string; cols: number; rows: number } | null>(null);
  const [editing, setEditing] = useState<{ id: string | null; form: WidgetForm } | null>(null);
  const [newName, setNewName] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const res = await fetch('/api/workspaces');
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        const data = (await res.json()) as SyncState;
        if (cancelled) return;
        const first = data.workspaces[0] ?? null;
        setState(data);
        setSelectedId(first ? first.id : null);
        setDraft(first ? { name: first.name, cols: first.cols, rows: first.rows } : null);
        setLoaded(true);
      } catch (err) {
        if (cancelled) return;
        setError(err instanceof Error ? err.message : String(err));
        setLoaded(true);
      }
    })();
    return () => {
      cancelled = true;
    };
  }, []);

  function applyState(next: SyncState, preferId?: string) {
    setState(next);
    const target = preferId ?? selectedId;
    const found = next.workspaces.find((workspace) => workspace.id === target) ?? next.workspaces[0] ?? null;
    setSelectedId(found ? found.id : null);
    setDraft(found ? { name: found.name, cols: found.cols, rows: found.rows } : null);
  }

  async function mutate(path: string, init: RequestInit, preferId?: string): Promise<SyncState | null> {
    setBusy(true);
    setError(null);
    setNotice(null);
    try {
      const res = await fetch(path, init);
      const data: unknown = await res.json().catch(() => null);
      if (!res.ok) {
        const message =
          data && typeof data === 'object' && 'error' in data
            ? String((data as { error: unknown }).error)
            : `HTTP ${res.status}`;
        setError(message);
        return null;
      }
      applyState(data as SyncState, preferId);
      return data as SyncState;
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
      return null;
    } finally {
      setBusy(false);
    }
  }

  const selected = state.workspaces.find((workspace) => workspace.id === selectedId) ?? null;

  function selectWorkspace(workspace: Workspace) {
    setSelectedId(workspace.id);
    setDraft({ name: workspace.name, cols: workspace.cols, rows: workspace.rows });
    setEditing(null);
    setError(null);
    setNotice(null);
  }

  async function createWorkspace(event: FormEvent) {
    event.preventDefault();
    const name = newName.trim();
    if (!name) return;
    const next = await mutate('/api/workspaces', jsonInit('POST', { name, cols: 4, rows: 4 }));
    if (next) {
      setNewName('');
      const created = next.workspaces[next.workspaces.length - 1];
      applyState(next, created?.id);
    }
  }

  async function saveWorkspace() {
    if (!selected || !draft) return;
    const next = await mutate(
      `/api/workspaces/${selected.id}`,
      jsonInit('PUT', { name: draft.name, cols: draft.cols, rows: draft.rows }),
      selected.id
    );
    if (next) setNotice('Workspace guardado.');
  }

  async function deleteWorkspace() {
    if (!selected) return;
    if (!window.confirm(`¿Eliminar el workspace «${selected.name}» y todos sus botones?`)) return;
    const next = await mutate(`/api/workspaces/${selected.id}`, jsonInit('DELETE'));
    if (next) {
      setEditing(null);
      setNotice('Workspace eliminado.');
    }
  }

  async function moveWorkspace(direction: 'up' | 'down') {
    if (!selected) return;
    await mutate(`/api/workspaces/${selected.id}/move`, jsonInit('POST', { direction }), selected.id);
  }

  function openAddWidget() {
    if (!selected) return;
    setError(null);
    setNotice(null);
    setEditing({ id: null, form: emptyForm(selected) });
  }

  function openEditWidget(widget: Widget) {
    setError(null);
    setNotice(null);
    setEditing({ id: widget.id, form: formFromWidget(widget) });
  }

  function updateForm(patch: Partial<WidgetForm>) {
    if (!editing) return;
    setEditing({ ...editing, form: { ...editing.form, ...patch } });
  }

  async function saveWidget() {
    if (!selected || !editing) return;
    const { form } = editing;
    const body = {
      type: form.widgetType,
      col: form.col,
      row: form.row,
      colSpan: form.colSpan,
      rowSpan: form.rowSpan,
      config: buildConfig(form),
    };
    const path = editing.id ? `/api/widgets/${editing.id}` : `/api/workspaces/${selected.id}/widgets`;
    const next = await mutate(path, jsonInit(editing.id ? 'PUT' : 'POST', body), selected.id);
    if (next) {
      setEditing(null);
      setNotice('Widget guardado.');
    }
  }

  async function deleteWidget() {
    if (!selected || !editing?.id) return;
    const next = await mutate(`/api/widgets/${editing.id}`, jsonInit('DELETE'), selected.id);
    if (next) {
      setEditing(null);
      setNotice('Widget eliminado.');
    }
  }

  const form = editing?.form ?? null;

  return (
    <div className="ws-layout">
      <aside className="ws-sidebar">
        <div className="ws-list">
          {state.workspaces.map((workspace) => (
            <button
              key={workspace.id}
              className={`ws-list-item${workspace.id === selectedId ? ' active' : ''}`}
              disabled={busy}
              onClick={() => selectWorkspace(workspace)}
            >
              <span>{workspace.name}</span>
              <span className="ws-list-meta">
                {workspace.cols}×{workspace.rows} · {workspace.widgets.length}
              </span>
            </button>
          ))}
          {loaded && state.workspaces.length === 0 && <p className="empty">No hay workspaces.</p>}
        </div>
        <form className="ws-new" onSubmit={(event) => void createWorkspace(event)}>
          <input
            value={newName}
            maxLength={40}
            placeholder="Nuevo workspace"
            onChange={(event) => setNewName(event.target.value)}
          />
          <button type="submit" disabled={busy || newName.trim().length === 0}>
            Crear
          </button>
        </form>
      </aside>

      <div className="ws-main">
        {error && <p className="ws-error">{error}</p>}
        {notice && <p className="ws-notice">{notice}</p>}

        {selected && draft ? (
          <>
            <div className="ws-toolbar">
              <input
                className="ws-name"
                value={draft.name}
                maxLength={40}
                onChange={(event) => setDraft({ ...draft, name: event.target.value })}
              />
              <label className="ws-inline">
                Cols
                <input
                  type="number"
                  min={1}
                  max={8}
                  value={draft.cols}
                  onChange={(event) => setDraft({ ...draft, cols: clampInt(event.target.value, 1, 8, draft.cols) })}
                />
              </label>
              <label className="ws-inline">
                Filas
                <input
                  type="number"
                  min={1}
                  max={8}
                  value={draft.rows}
                  onChange={(event) => setDraft({ ...draft, rows: clampInt(event.target.value, 1, 8, draft.rows) })}
                />
              </label>
              <button disabled={busy} onClick={() => void saveWorkspace()}>
                Guardar
              </button>
              <button disabled={busy} title="Subir" onClick={() => void moveWorkspace('up')}>
                ↑
              </button>
              <button disabled={busy} title="Bajar" onClick={() => void moveWorkspace('down')}>
                ↓
              </button>
              <button className="danger" disabled={busy} onClick={() => void deleteWorkspace()}>
                Eliminar
              </button>
            </div>

            <div
              className="ws-grid"
              style={{ gridTemplateColumns: `repeat(${selected.cols}, minmax(0, 1fr))` }}
            >
              {Array.from({ length: selected.cols * selected.rows }, (_, index) => {
                const col = index % selected.cols;
                const row = Math.floor(index / selected.cols);
                return (
                  <div
                    key={`cell-${col}-${row}`}
                    className="ws-cell"
                    style={{ gridColumn: col + 1, gridRow: row + 1 }}
                  />
                );
              })}
              {selected.widgets.map((widget) => (
                <button
                  key={widget.id}
                  className={`ws-widget${editing?.id === widget.id ? ' selected' : ''}`}
                  style={{
                    gridColumn: `${widget.col + 1} / span ${widget.colSpan}`,
                    gridRow: `${widget.row + 1} / span ${widget.rowSpan}`,
                  }}
                  onClick={() => openEditWidget(widget)}
                >
                    <span className="ws-widget-label">{widgetTitle(widget)}</span>
                  <span className="ws-widget-action">{widgetSubtitle(widget)}</span>
                </button>
              ))}
            </div>

            <div className="ws-grid-actions">
              <button disabled={busy} onClick={openAddWidget}>
                Agregar widget
              </button>
            </div>

            {editing && form && (
              <div className="ws-form">
                <h3>{editing.id ? 'Editar widget' : 'Nuevo widget'}</h3>
                <div className="ws-form-grid">
                  <label>
                    Tipo
                    <select
                      value={form.widgetType}
                      onChange={(event) => {
                        const nextType = event.target.value;
                        const patch: Partial<WidgetForm> = { widgetType: nextType };
                        if (nextType === 'calendar' || nextType === 'tasks') {
                          patch.colSpan = Math.min(2, Math.max(1, selected.cols - form.col));
                          patch.rowSpan = Math.min(2, Math.max(1, selected.rows - form.row));
                        } else if (nextType === 'timer') {
                          patch.colSpan = 1;
                          patch.rowSpan = 1;
                        }
                        updateForm(patch);
                      }}
                    >
                      {WIDGET_TYPES.map((item) => (
                        <option key={item.value} value={item.value}>
                          {item.label}
                        </option>
                      ))}
                    </select>
                  </label>

                  {form.widgetType === 'command_button' && (
                    <>
                      <label>
                        Texto
                        <input
                          value={form.label}
                          maxLength={40}
                          onChange={(event) => updateForm({ label: event.target.value })}
                        />
                      </label>
                      <label>
                        Icono (opcional)
                        <input
                          value={form.icon}
                          maxLength={32}
                          placeholder="lock, folder…"
                          onChange={(event) => updateForm({ icon: event.target.value })}
                        />
                      </label>
                      <label>
                        Acción
                        <select
                          value={form.actionType}
                          onChange={(event) => updateForm({ actionType: event.target.value })}
                        >
                          {ACTION_TYPES.map((action) => (
                            <option key={action.value} value={action.value}>
                              {action.label}
                            </option>
                          ))}
                        </select>
                      </label>

                      {form.actionType === 'volume.set' && (
                        <label>
                          Volumen (0–100)
                          <input
                            type="number"
                            min={0}
                            max={100}
                            value={form.volume}
                            onChange={(event) => updateForm({ volume: clampInt(event.target.value, 0, 100, form.volume) })}
                          />
                        </label>
                      )}

                      {(form.actionType === 'application.launch' || form.actionType === 'folder.open') && (
                        <label className="ws-wide">
                          {form.actionType === 'application.launch'
                            ? 'Ruta del ejecutable (ej. C:\\Windows\\System32\\notepad.exe)'
                            : 'Ruta de la carpeta (admite %USERPROFILE%)'}
                          <input
                            value={form.path}
                            onChange={(event) => updateForm({ path: event.target.value })}
                          />
                        </label>
                      )}

                      {(form.actionType === 'application.launch' || form.actionType === 'process.run') && (
                        <label className="ws-wide">
                          Argumentos (uno por línea, opcional)
                          <textarea
                            rows={2}
                            value={form.argsText}
                            onChange={(event) => updateForm({ argsText: event.target.value })}
                          />
                        </label>
                      )}

                      {form.actionType === 'process.run' && (
                        <>
                          <label className="ws-wide">
                            Ejecutable (ruta completa)
                            <input value={form.file} onChange={(event) => updateForm({ file: event.target.value })} />
                          </label>
                          <label className="ws-wide">
                            Directorio de trabajo (opcional)
                            <input
                              value={form.workingDir}
                              onChange={(event) => updateForm({ workingDir: event.target.value })}
                            />
                          </label>
                          <label>
                            Timeout (segundos, 1–120)
                            <input
                              type="number"
                              min={1}
                              max={120}
                              value={form.timeoutSeconds}
                              onChange={(event) =>
                                updateForm({
                                  timeoutSeconds: clampInt(event.target.value, 1, 120, form.timeoutSeconds),
                                })
                              }
                            />
                          </label>
                          <label className="ws-check">
                            <input
                              type="checkbox"
                              checked={form.detach}
                              onChange={(event) => updateForm({ detach: event.target.checked })}
                            />
                            Lanzar y no esperar salida
                          </label>
                        </>
                      )}
                    </>
                  )}

                  {(form.widgetType === 'tasks' || form.widgetType === 'calendar') && (
                    <label>
                      Título
                      <input
                        value={form.title}
                        maxLength={40}
                        placeholder={form.widgetType === 'tasks' ? 'Tareas' : 'Calendario'}
                        onChange={(event) => updateForm({ title: event.target.value })}
                      />
                    </label>
                  )}

                  {form.widgetType === 'tasks' && (
                    <>
                      <label>
                        Mostrar
                        <select
                          value={form.taskFilter}
                          onChange={(event) => updateForm({ taskFilter: event.target.value })}
                        >
                          <option value="pending">Pendientes</option>
                          <option value="all">Todas</option>
                        </select>
                      </label>
                      <label>
                        Categoría (opcional)
                        <input
                          value={form.category}
                          maxLength={40}
                          placeholder="sin filtro"
                          onChange={(event) => updateForm({ category: event.target.value })}
                        />
                      </label>
                    </>
                  )}

                  {form.widgetType === 'timer' && (
                    <>
                      <label>
                        Texto
                        <input
                          value={form.label}
                          maxLength={40}
                          placeholder="Temporizador"
                          onChange={(event) => updateForm({ label: event.target.value })}
                        />
                      </label>
                      <label>
                        Minutos (0–1440)
                        <input
                          type="number"
                          min={0}
                          max={1440}
                          value={form.timerMinutes}
                          onChange={(event) =>
                            updateForm({ timerMinutes: clampInt(event.target.value, 0, 1440, form.timerMinutes) })
                          }
                        />
                      </label>
                      <label>
                        Segundos (0–59)
                        <input
                          type="number"
                          min={0}
                          max={59}
                          value={form.timerSeconds}
                          onChange={(event) =>
                            updateForm({ timerSeconds: clampInt(event.target.value, 0, 59, form.timerSeconds) })
                          }
                        />
                      </label>
                    </>
                  )}

                  <label>
                    Columna (0–{Math.max(0, selected.cols - 1)})
                    <input
                      type="number"
                      min={0}
                      max={Math.max(0, selected.cols - 1)}
                      value={form.col}
                      onChange={(event) =>
                        updateForm({ col: clampInt(event.target.value, 0, Math.max(0, selected.cols - 1), form.col) })
                      }
                    />
                  </label>
                  <label>
                    Fila (0–{Math.max(0, selected.rows - 1)})
                    <input
                      type="number"
                      min={0}
                      max={Math.max(0, selected.rows - 1)}
                      value={form.row}
                      onChange={(event) =>
                        updateForm({ row: clampInt(event.target.value, 0, Math.max(0, selected.rows - 1), form.row) })
                      }
                    />
                  </label>
                  <label>
                    Ancho (columnas)
                    <input
                      type="number"
                      min={1}
                      max={Math.max(1, selected.cols - form.col)}
                      value={form.colSpan}
                      onChange={(event) =>
                        updateForm({
                          colSpan: clampInt(event.target.value, 1, Math.max(1, selected.cols - form.col), form.colSpan),
                        })
                      }
                    />
                  </label>
                  <label>
                    Alto (filas)
                    <input
                      type="number"
                      min={1}
                      max={Math.max(1, selected.rows - form.row)}
                      value={form.rowSpan}
                      onChange={(event) =>
                        updateForm({
                          rowSpan: clampInt(event.target.value, 1, Math.max(1, selected.rows - form.row), form.rowSpan),
                        })
                      }
                    />
                  </label>
                </div>
                <div className="ws-form-actions">
                  <button disabled={busy} onClick={() => void saveWidget()}>
                    {editing.id ? 'Guardar cambios' : 'Agregar'}
                  </button>
                  <button disabled={busy} onClick={() => setEditing(null)}>
                    Cancelar
                  </button>
                  {editing.id && (
                    <button className="danger" disabled={busy} onClick={() => void deleteWidget()}>
                      Eliminar widget
                    </button>
                  )}
                </div>
              </div>
            )}
          </>
        ) : loaded ? (
          <p className="empty">Creá un workspace para empezar.</p>
        ) : (
          <p className="empty">Cargando…</p>
        )}
      </div>
    </div>
  );
}
