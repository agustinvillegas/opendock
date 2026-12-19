import { useCallback, useEffect, useState } from 'react';
import WorkspacesEditor from './WorkspacesEditor';
import TasksPanel from './TasksPanel';
import CalendarPanel from './CalendarPanel';

interface Health {
  status: string;
  name: string;
  version: string;
  time: string;
}

interface Device {
  id: string;
  name: string;
  model: string | null;
  androidVersion: string | null;
  lastIp: string | null;
  revoked: boolean;
  connected: boolean;
  createdAt: string;
  lastSeenAt: string | null;
}

interface Pending {
  requestId: string;
  deviceName: string;
  deviceModel: string;
  androidVersion: string;
  appVersion: string;
  ip: string;
  requestedAt: string;
  state: 'requested' | 'awaiting_tablet';
}

async function api<T>(path: string, init?: RequestInit): Promise<T> {
  const res = await fetch(path, init);
  if (!res.ok) throw new Error(`HTTP ${res.status}`);
  return res.json() as Promise<T>;
}

function ago(iso: string | null): string {
  if (!iso) return '—';
  const seconds = Math.max(0, Math.floor((Date.now() - new Date(iso).getTime()) / 1000));
  if (seconds < 60) return `hace ${seconds}s`;
  if (seconds < 3600) return `hace ${Math.floor(seconds / 60)} min`;
  return new Date(iso).toLocaleString();
}

export default function App() {
  const [health, setHealth] = useState<Health | null>(null);
  const [pending, setPending] = useState<Pending[]>([]);
  const [devices, setDevices] = useState<Device[]>([]);
  const [error, setError] = useState<string | null>(null);
  const [busy, setBusy] = useState<string | null>(null);
  const [tab, setTab] = useState<'devices' | 'workspaces' | 'tasks' | 'calendar'>('devices');

  const refresh = useCallback(async () => {
    try {
      const [healthData, pendingData, deviceData] = await Promise.all([
        api<Health>('/health'),
        api<Pending[]>('/api/pairing/pending'),
        api<Device[]>('/api/devices'),
      ]);
      setHealth(healthData);
      setPending(pendingData);
      setDevices(deviceData);
      setError(null);
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    }
  }, []);

  useEffect(() => {
    void refresh();
    const id = window.setInterval(() => void refresh(), 1500);
    return () => window.clearInterval(id);
  }, [refresh]);

  async function act(key: string, path: string) {
    setBusy(key);
    try {
      await api(path, { method: 'POST' });
      await refresh();
    } catch (err) {
      setError(err instanceof Error ? err.message : String(err));
    } finally {
      setBusy(null);
    }
  }

  return (
    <main className="shell">
      <header className="top">
        <div>
          <h1>OpenDock</h1>
          <p className="subtitle">Panel de administración</p>
        </div>
        <div className={`pill ${health && !error ? 'pill-ok' : 'pill-bad'}`}>
          {health && !error ? `Host ${health.name} · v${health.version}` : `Host inaccesible${error ? `: ${error}` : ''}`}
        </div>
      </header>

      <nav className="tabs">
        <button className={tab === 'devices' ? 'active' : ''} onClick={() => setTab('devices')}>
          Dispositivos
        </button>
        <button className={tab === 'workspaces' ? 'active' : ''} onClick={() => setTab('workspaces')}>
          Workspaces
        </button>
        <button className={tab === 'tasks' ? 'active' : ''} onClick={() => setTab('tasks')}>
          Tareas
        </button>
        <button className={tab === 'calendar' ? 'active' : ''} onClick={() => setTab('calendar')}>
          Calendario
        </button>
      </nav>

      {tab === 'workspaces' ? (
        <section>
          <h2>Workspaces</h2>
          <WorkspacesEditor />
        </section>
      ) : tab === 'tasks' ? (
        <section>
          <h2>Tareas</h2>
          <TasksPanel />
        </section>
      ) : tab === 'calendar' ? (
        <section>
          <h2>Calendario</h2>
          <CalendarPanel />
        </section>
      ) : (
        <>
      <section>
        <h2>Solicitudes de emparejamiento</h2>
        {pending.length === 0 && <p className="empty">No hay solicitudes pendientes.</p>}
        {pending.map((item) => (
          <article key={item.requestId} className="card">
            <div className="card-main">
              <strong>{item.deviceName}</strong>
              <span className="meta">
                {item.deviceModel || 'Android'} · Android {item.androidVersion || '?'} · App {item.appVersion || '?'}
              </span>
              <span className="meta">
                {item.ip} · {ago(item.requestedAt)}
              </span>
            </div>
            {item.state === 'requested' ? (
              <div className="actions">
                <button disabled={busy !== null} onClick={() => void act(`approve-${item.requestId}`, `/api/pairing/pending/${item.requestId}/approve`)}>
                  Autorizar
                </button>
                <button className="danger" disabled={busy !== null} onClick={() => void act(`reject-${item.requestId}`, `/api/pairing/pending/${item.requestId}/reject`)}>
                  Rechazar
                </button>
              </div>
            ) : (
              <span className="badge badge-wait">Esperando confirmación en la tablet…</span>
            )}
          </article>
        ))}
      </section>

      <section>
        <h2>Dispositivos</h2>
        {devices.length === 0 && <p className="empty">Todavía no hay tablets emparejadas.</p>}
        {devices.map((device) => (
          <article key={device.id} className="card">
            <div className="card-main">
              <strong>
                {device.name}
                {device.connected && <span className="badge badge-ok">Conectada</span>}
                {device.revoked && <span className="badge badge-bad">Revocada</span>}
              </strong>
              <span className="meta">
                {device.model || 'Android'} · Android {device.androidVersion || '?'} · {device.lastIp || 'sin IP'}
              </span>
              <span className="meta">
                Última conexión: {ago(device.lastSeenAt)}
              </span>
            </div>
            <div className="actions">
              <button className="danger" disabled={busy !== null || device.revoked} onClick={() => void act(`revoke-${device.id}`, `/api/devices/${device.id}/revoke`)}>
                Revocar
              </button>
            </div>
          </article>
        ))}
      </section>
        </>
      )}
    </main>
  );
}
