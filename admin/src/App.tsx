import { useEffect, useState } from 'react';

interface Health {
  status: string;
  name: string;
  version: string;
  time: string;
}

export default function App() {
  const [health, setHealth] = useState<Health | null>(null);
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    fetch('/health')
      .then((res) => (res.ok ? res.json() : Promise.reject(new Error(`HTTP ${res.status}`))))
      .then((data: Health) => setHealth(data))
      .catch((err: unknown) => setError(err instanceof Error ? err.message : String(err)));
  }, []);

  return (
    <main className="shell">
      <h1>OpenDock Admin</h1>
      <p className="subtitle">Host status</p>
      <div className="status">
        {error && <span className="bad">Host unreachable: {error}</span>}
        {!error && !health && <span>Checking…</span>}
        {health && (
          <span className="ok">
            {health.name} {health.version} — {health.status}
          </span>
        )}
      </div>
    </main>
  );
}
