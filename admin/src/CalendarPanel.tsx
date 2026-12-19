import { useEffect, useState, type FormEvent } from 'react';

interface CalEvent {
  id: string;
  title: string;
  date: string;
  startTime: string | null;
  endTime: string | null;
  notes: string | null;
  createdAt: string;
}

interface CalendarState {
  events: CalEvent[];
}

interface Cell {
  date: string;
  day: number;
  inMonth: boolean;
}

const MONTHS = [
  'enero',
  'febrero',
  'marzo',
  'abril',
  'mayo',
  'junio',
  'julio',
  'agosto',
  'septiembre',
  'octubre',
  'noviembre',
  'diciembre',
];

const WEEKDAYS = ['Lun', 'Mar', 'Mié', 'Jue', 'Vie', 'Sáb', 'Dom'];

function pad(value: number): string {
  return String(value).padStart(2, '0');
}

function toIso(date: Date): string {
  return `${date.getFullYear()}-${pad(date.getMonth() + 1)}-${pad(date.getDate())}`;
}

function buildCells(year: number, month: number): Cell[] {
  const first = new Date(year, month, 1);
  const offset = (first.getDay() + 6) % 7;
  const daysInMonth = new Date(year, month + 1, 0).getDate();
  const total = Math.ceil((offset + daysInMonth) / 7) * 7;
  const cells: Cell[] = [];
  for (let i = 0; i < total; i++) {
    const date = new Date(year, month, 1 - offset + i);
    cells.push({ date: toIso(date), day: date.getDate(), inMonth: date.getMonth() === month });
  }
  return cells;
}

function jsonInit(method: string, body?: unknown): RequestInit {
  return {
    method,
    headers: body === undefined ? undefined : { 'Content-Type': 'application/json' },
    body: body === undefined ? undefined : JSON.stringify(body),
  };
}

function emptyForm(date: string) {
  return { title: '', date, startTime: '', endTime: '', notes: '' };
}

export default function CalendarPanel() {
  const today = new Date();
  const todayIso = toIso(today);
  const [events, setEvents] = useState<CalEvent[]>([]);
  const [loaded, setLoaded] = useState(false);
  const [view, setView] = useState({ year: today.getFullYear(), month: today.getMonth() });
  const [selectedDate, setSelectedDate] = useState(todayIso);
  const [form, setForm] = useState(emptyForm(todayIso));
  const [editingId, setEditingId] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    let cancelled = false;
    (async () => {
      try {
        const res = await fetch('/api/calendar');
        if (!res.ok) throw new Error(`HTTP ${res.status}`);
        const data = (await res.json()) as CalendarState;
        if (cancelled) return;
        setEvents(data.events);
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

  async function mutate(path: string, init: RequestInit): Promise<CalendarState | null> {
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
      const state = data as CalendarState;
      setEvents(state.events);
      return state;
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
      return null;
    } finally {
      setBusy(false);
    }
  }

  function resetForm(date = selectedDate) {
    setForm(emptyForm(date));
    setEditingId(null);
  }

  function shiftMonth(delta: number) {
    setView((current) => {
      const date = new Date(current.year, current.month + delta, 1);
      return { year: date.getFullYear(), month: date.getMonth() };
    });
  }

  function goToday() {
    const now = new Date();
    setView({ year: now.getFullYear(), month: now.getMonth() });
    setSelectedDate(todayIso);
    if (!editingId) setForm((current) => ({ ...current, date: todayIso }));
  }

  function selectDay(cell: Cell) {
    setSelectedDate(cell.date);
    if (!editingId) {
      setForm((current) => ({ ...current, date: cell.date }));
    }
  }

  function startEdit(calendarEvent: CalEvent) {
    setError(null);
    setNotice(null);
    setEditingId(calendarEvent.id);
    setSelectedDate(calendarEvent.date);
    setForm({
      title: calendarEvent.title,
      date: calendarEvent.date,
      startTime: calendarEvent.startTime ?? '',
      endTime: calendarEvent.endTime ?? '',
      notes: calendarEvent.notes ?? '',
    });
    const [year, month] = calendarEvent.date.split('-').map(Number);
    if (year && month) setView({ year, month: month - 1 });
  }

  async function saveEvent(event: FormEvent) {
    event.preventDefault();
    if (!form.title.trim()) {
      setError('El título es obligatorio.');
      return;
    }
    if (!form.date) {
      setError('La fecha es obligatoria.');
      return;
    }
    const body = {
      title: form.title,
      date: form.date,
      startTime: form.startTime,
      endTime: form.endTime,
      notes: form.notes,
    };
    const path = editingId ? `/api/calendar/${editingId}` : '/api/calendar';
    const state = await mutate(path, jsonInit(editingId ? 'PUT' : 'POST', body));
    if (state) {
      setNotice(editingId ? 'Actividad actualizada.' : 'Actividad agregada.');
      setEditingId(null);
      const [year, month] = form.date.split('-').map(Number);
      if (year && month) setView({ year, month: month - 1 });
      setSelectedDate(form.date);
      setForm(emptyForm(form.date));
    }
  }

  async function removeEvent() {
    if (!editingId) return;
    if (!window.confirm(`¿Eliminar la actividad «${form.title}»?`)) return;
    const state = await mutate(`/api/calendar/${editingId}`, jsonInit('DELETE'));
    if (state) {
      setNotice('Actividad eliminada.');
      setEditingId(null);
      setForm(emptyForm(selectedDate));
    }
  }

  const eventsByDate = new Map<string, CalEvent[]>();
  for (const calendarEvent of events) {
    const list = eventsByDate.get(calendarEvent.date) ?? [];
    list.push(calendarEvent);
    eventsByDate.set(calendarEvent.date, list);
  }
  const cells = buildCells(view.year, view.month);

  return (
    <div>
      {error && <p className="ws-error">{error}</p>}
      {notice && <p className="ws-notice">{notice}</p>}

      <div className="cal-toolbar">
        <button disabled={busy} aria-label="Mes anterior" onClick={() => shiftMonth(-1)}>
          ‹
        </button>
        <strong className="cal-month">
          {MONTHS[view.month]} {view.year}
        </strong>
        <button disabled={busy} aria-label="Mes siguiente" onClick={() => shiftMonth(1)}>
          ›
        </button>
        <button disabled={busy} onClick={goToday}>
          Hoy
        </button>
      </div>

      <div className="cal-grid">
        {WEEKDAYS.map((weekday) => (
          <div key={weekday} className="cal-weekday">
            {weekday}
          </div>
        ))}
        {cells.map((cell) => {
          const dayEvents = eventsByDate.get(cell.date) ?? [];
          return (
            <div
              key={cell.date}
              className={`cal-cell${cell.inMonth ? '' : ' out'}${cell.date === todayIso ? ' today' : ''}${
                cell.date === selectedDate ? ' selected' : ''
              }`}
              onClick={() => selectDay(cell)}
            >
              <span className="cal-day">{cell.day}</span>
              <div className="cal-events">
                {dayEvents.map((calendarEvent) => (
                  <button
                    key={calendarEvent.id}
                    className={`cal-event${editingId === calendarEvent.id ? ' active' : ''}`}
                    title={calendarEvent.title}
                    onClick={(clickEvent) => {
                      clickEvent.stopPropagation();
                      startEdit(calendarEvent);
                    }}
                  >
                    {calendarEvent.startTime ? `${calendarEvent.startTime} ` : ''}
                    {calendarEvent.title}
                  </button>
                ))}
              </div>
            </div>
          );
        })}
      </div>

      <form className="editor-form" onSubmit={(event) => void saveEvent(event)}>
        <h3>{editingId ? 'Editar actividad' : 'Nueva actividad'}</h3>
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
            Fecha
            <input type="date" value={form.date} onChange={(event) => setForm({ ...form, date: event.target.value })} />
          </label>
          <label>
            Inicio (opcional)
            <input type="time" value={form.startTime} onChange={(event) => setForm({ ...form, startTime: event.target.value })} />
          </label>
          <label>
            Fin (opcional)
            <input type="time" value={form.endTime} onChange={(event) => setForm({ ...form, endTime: event.target.value })} />
          </label>
          <label className="span-2">
            Notas (opcional)
            <textarea rows={2} value={form.notes} maxLength={500} onChange={(event) => setForm({ ...form, notes: event.target.value })} />
          </label>
        </div>
        <div className="form-actions">
          <button type="submit" disabled={busy}>
            {editingId ? 'Guardar cambios' : 'Agregar actividad'}
          </button>
          {editingId && (
            <>
              <button type="button" disabled={busy} onClick={() => resetForm()}>
                Cancelar
              </button>
              <button type="button" className="danger" disabled={busy} onClick={() => void removeEvent()}>
                Eliminar actividad
              </button>
            </>
          )}
        </div>
      </form>

      {loaded && events.length === 0 && (
        <p className="empty">No hay actividades. Tocá un día y agregá una desde el formulario.</p>
      )}
    </div>
  );
}
