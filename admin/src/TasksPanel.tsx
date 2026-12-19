import { useEffect, useState, type FormEvent } from 'react';

interface Task {
  id: string;
  title: string;
  notes: string | null;
  dueDate: string | null;
  priority: string;
  category: string | null;
  done: boolean;
  completedAt: string | null;
}

interface TasksState {
  tasks: Task[];
}

const PRIORITY_LABELS: Record<string, string> = { high: 'Alta', normal: 'Normal', low: 'Baja' };

const EMPTY_FORM = { title: '', dueDate: '', priority: 'normal', category: '', notes: '' };

function jsonInit(method: string, body?: unknown): RequestInit {
  return {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  };
}

export default function TasksPanel() {
  const [tasks, setTasks] = useState<Task[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [form, setForm] = useState(EMPTY_FORM);
  const [editingId, setEditingId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const res = await fetch('/api/tasks');
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        const data = (await res.json()) as TasksState;
        if (cancelled) return;
        setTasks(data.tasks);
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

  async function mutate(path: string, init: RequestInit): Promise<TasksState | null> {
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
      const state = data as TasksState;
      setTasks(state.tasks);
      return state;
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
      return null;
    } finally {
      setBusy(false);
    }
  }

  function resetForm() {
    setForm(EMPTY_FORM);
    setEditingId(null);
  }

  async function saveTask(event: FormEvent) {
    event.preventDefault();
    if (!form.title.trim()) {
      setError('El título es obligatorio.');
      return;
    }
    const body = {
      title: form.title,
      notes: form.notes,
      dueDate: form.dueDate,
      priority: form.priority,
      category: form.category,
    };
    const path = editingId ? `/api/tasks/${editingId}` : '/api/tasks';
    const state = await mutate(path, jsonInit(editingId ? 'PUT' : 'POST', body));
    if (state) {
      setNotice(editingId ? 'Tarea actualizada.' : 'Tarea agregada.');
      resetForm();
    }
  }

  function startEdit(task: Task) {
    setError(null);
    setNotice(null);
    setEditingId(task.id);
    setForm({
      title: task.title,
      dueDate: task.dueDate ?? '',
      priority: task.priority,
      category: task.category ?? '',
      notes: task.notes ?? '',
    });
  }

  async function toggleDone(task: Task) {
    await mutate(`/api/tasks/${task.id}/done`, jsonInit('POST', { done: !task.done }));
  }

  async function remove(task: Task) {
    if (!window.confirm(`¿Eliminar la tarea «${task.title}»?`)) return;
    const state = await mutate(`/api/tasks/${task.id}`, jsonInit('DELETE'));
    if (state) {
      if (editingId === task.id) resetForm();
      setNotice('Tarea eliminada.');
    }
  }

  return (
    <div>
      {error && <p className="ws-error">{error}</p>}
      {notice && <p className="ws-notice">{notice}</p>}

      <form className="editor-form" onSubmit={(event) => void saveTask(event)}>
        <h3>{editingId ? 'Editar tarea' : 'Nueva tarea'}</h3>
        <div className="form-grid">
          <label className="span-2">
            Título
            <input
              value={form.title}
              maxLength={80}
              onChange={(event) => setForm({ ...form, title: event.target.value })}
            />
          </label>
          <label>
            Vence (opcional)
            <input type="date" value={form.dueDate} onChange={(event) => setForm({ ...form, dueDate: event.target.value })} />
          </label>
          <label>
            Prioridad
            <select value={form.priority} onChange={(event) => setForm({ ...form, priority: event.target.value })}>
              <option value="low">Baja</option>
              <option value="normal">Normal</option>
              <option value="high">Alta</option>
            </select>
          </label>
          <label>
            Categoría (opcional)
            <input
              value={form.category}
              maxLength={40}
              onChange={(event) => setForm({ ...form, category: event.target.value })}
            />
          </label>
          <label className="span-2">
            Notas (opcional)
            <textarea rows={2} value={form.notes} maxLength={500} onChange={(event) => setForm({ ...form, notes: event.target.value })} />
          </label>
        </div>
        <div className="form-actions">
          <button type="submit" disabled={busy}>
            {editingId ? 'Guardar cambios' : 'Agregar tarea'}
          </button>
          {editingId && (
            <button type="button" disabled={busy} onClick={resetForm}>
              Cancelar
            </button>
          )}
        </div>
      </form>

      <h2>Tareas</h2>
      {loaded && tasks.length === 0 && <p className="empty">No hay tareas. Agregá una desde el formulario de arriba.</p>}
      {tasks.map((task) => (
        <article key={task.id} className={`card task-card${task.done ? ' done' : ''}`}>
          <input
            type="checkbox"
            className="task-check"
            checked={task.done}
            disabled={busy}
            aria-label={task.done ? 'Marcar como pendiente' : 'Marcar como hecha'}
            onChange={() => void toggleDone(task)}
          />
          <div className="card-main">
            <strong>
              {task.title}
              {task.priority !== 'normal' && (
                <span className={`badge ${task.priority === 'high' ? 'badge-bad' : 'badge-wait'}`}>
                  {PRIORITY_LABELS[task.priority] ?? task.priority}
                </span>
              )}
              {task.done && <span className="badge badge-ok">Hecha</span>}
            </strong>
            <span className="meta">
              {[task.dueDate ? `Vence ${task.dueDate}` : null, task.category, task.notes].filter(Boolean).join(' · ') ||
                'Sin fecha ni categoría'}
            </span>
          </div>
          <div className="actions">
            <button disabled={busy} onClick={() => startEdit(task)}>
              Editar
            </button>
            <button className="danger" disabled={busy} onClick={() => void remove(task)}>
              Eliminar
            </button>
          </div>
        </article>
      ))}
    </div>
  );
}
