# OpenDock Protocol v0

F4 scope: connectivity, discovery, pairing, workspace/command editor, workspace sync, command actions, and local tasks/calendar widgets. Transport is plain HTTP + WebSocket on the LAN (TLS deferred).

## Endpoints

| Endpoint | Access | Purpose |
| --- | --- | --- |
| `GET /health` | loopback only | Host liveness |
| `/` + static assets | loopback only | Admin UI |
| `/api/*` | loopback only | Admin UI API |
| `GET /ws` (Upgrade) | LAN | Tablet WebSocket |
| UDP 5124 | LAN | Discovery responder |

Non-loopback HTTP requests to anything other than `/ws` get `403`.

## Discovery

Tablet sends the UDP datagram `OPENDOCK_DISCOVER_V1` to broadcast `255.255.255.255:5124`.

Host replies unicast JSON:

```json
{ "type": "opendock_host", "name": "MY-PC", "port": 5123, "protocol": 1 }
```

Manual host entry (`ip` or `ip:port`) is always available.

## WebSocket envelope

All frames are JSON text:

```json
{ "type": "message_type", "id": "optional-request-id", "payload": { } }
```

`id` is optional; server responses echo the `id` of the message they answer.

## Pairing flow

1. Tablet connects to `ws://<host>:5123/ws` and sends `pairing_request`.
2. Host replies `pairing_pending` with `requestId`; the request appears in the admin UI.
3. User clicks **Autorizar** in the admin UI; host sends `pairing_prompt` to the tablet.
4. Tablet shows a confirmation dialog. User accepts -> tablet sends `pairing_confirm` (`accept: true`).
   If the tablet rejects (`accept: false`), host replies `pairing_rejected`.
5. Host creates or updates the device, issues a token (shown once), marks the socket authenticated, and replies `pairing_accepted`.
6. Tablet stores `host_ip`, `host_port`, `token`, `device_id`, `server_name` and is now connected.

Unpaired sockets are allowed only `pairing_request`, `pairing_confirm`, `auth` and `ping`.
Authenticated-only messages: `sync_request`, `execute_action`, `tasks_request`, `calendar_request`, `task_set_done`, `task_delete`, `event_delete`; otherwise the host replies `error` with code `unauthenticated`.

### Client -> server

`pairing_request`
```json
{ "type": "pairing_request", "id": "1", "payload": {
  "installId": "uuid", "deviceName": "Lenovo TB-7104F", "deviceModel": "TB-7104F",
  "androidVersion": "6.0", "appVersion": "0.1.0"
} }
```

`pairing_confirm`
```json
{ "type": "pairing_confirm", "id": "2", "payload": { "requestId": "abc", "accept": true } }
```

`auth`
```json
{ "type": "auth", "id": "3", "payload": { "token": "<token>" } }
```

`ping`
```json
{ "type": "ping", "id": "4", "payload": { "ts": 1234567890 } }
```

`sync_request`
```json
{ "type": "sync_request", "id": "5", "payload": {} }
```

`execute_action`
```json
{ "type": "execute_action", "id": "6", "payload": { "widgetId": "widget-id" } }
```
The host resolves the widget by id and runs its configured action; the tablet never sends raw action parameters.

`tasks_request`
```json
{ "type": "tasks_request", "id": "7", "payload": {} }
```

`calendar_request`
```json
{ "type": "calendar_request", "id": "8", "payload": {} }
```

`task_set_done`
```json
{ "type": "task_set_done", "id": "9", "payload": { "taskId": "task-id", "done": true } }
```

`task_delete`
```json
{ "type": "task_delete", "id": "10", "payload": { "taskId": "task-id" } }
```

`event_delete`
```json
{ "type": "event_delete", "id": "11", "payload": { "eventId": "event-id" } }
```

Task and event creation/editing is done only from the admin UI; the tablet only toggles completion, deletes and reads. The three mutation messages validate ids on the host and broadcast the full updated state to every authenticated tablet. Missing ids reply `error` with `bad_request`; unknown ids reply `error` with `not_found`. The mutations do not send a direct reply on success (the broadcast is the confirmation).

### Server -> client

`pairing_pending`
```json
{ "type": "pairing_pending", "id": "1", "payload": { "requestId": "abc" } }
```

`pairing_prompt`
```json
{ "type": "pairing_prompt", "id": null, "payload": { "requestId": "abc", "serverName": "MY-PC" } }
```

`pairing_accepted`
```json
{ "type": "pairing_accepted", "id": "2", "payload": {
  "deviceId": "abc", "token": "<token>", "serverName": "MY-PC", "protocol": 1
} }
```

`pairing_rejected`
```json
{ "type": "pairing_rejected", "id": "2", "payload": { "reason": "rejected_by_tablet" } }
```

`auth_ok`
```json
{ "type": "auth_ok", "id": "3", "payload": { "deviceId": "abc", "serverName": "MY-PC", "protocol": 1 } }
```

`auth_error`
```json
{ "type": "auth_error", "id": "3", "payload": { "reason": "invalid_token" } }
```
Reasons: `invalid_token`, `revoked`.

`pong`
```json
{ "type": "pong", "id": "4", "payload": { "ts": 1234567890 } }
```

`sync_state`
Sent in reply to `sync_request` (with the request `id`) and also pushed unsolicited (with `id: null`) to every authenticated tablet after any workspace or widget change made through the admin API.
```json
{ "type": "sync_state", "id": "5", "payload": { "workspaces": [ {
  "id": "ws-id", "name": "Principal", "order": 0, "cols": 4, "rows": 4,
  "widgets": [ {
    "id": "w-id", "type": "command_button", "col": 0, "row": 0, "colSpan": 1, "rowSpan": 1,
    "config": { "label": "Hostname", "icon": "terminal", "action": { "type": "process.run", "params": { "file": "C:\\Windows\\System32\\hostname.exe" } } }
  } ]
} ] } }
```
Grid positions are 0-based cells; `col + colSpan <= cols`, `row + rowSpan <= rows`. Unknown widget types must be ignored by clients.

Widget types and `config`:

| Type | Config | Tablet behavior |
| --- | --- | --- |
| `command_button` | `label` (required, ≤40), `icon?` (≤32), `action` | Tap executes the host action |
| `tasks` | `title?` (≤40, default "Tareas"), `filter?` (`pending` default, or `all`), `category?` (≤40, case-insensitive match) | Tap checkbox toggles `done`; tap `×` confirms delete |
| `calendar` | `title?` (≤40, default "Calendario") | `‹`/`›` change month, tap a day to list its events, tap an event and confirm to delete it |
| `timer` | `label?` (≤40, default "Temporizador"), `seconds` (required int 1..86400) | Tap starts/pauses/restarts, long-press resets; vibrates when finished |

`tasks_state`
Sent in reply to `tasks_request` (with the request `id`) and pushed unsolicited (`id: null`) after any task mutation (admin API or tablet WebSocket).
```json
{ "type": "tasks_state", "id": "7", "payload": { "tasks": [ {
  "id": "task-id", "title": "Comprar pan", "notes": null, "dueDate": "2026-12-20",
  "priority": "high", "category": "Casa", "done": false, "createdAt": "2026-12-18T22:00:00+00:00", "completedAt": null
} ] } }
```
Ordering: pending first, then tasks with a due date, due date ascending, priority (`high`, `normal`, `low`), creation time. `priority` is `low`, `normal` or `high`.

`calendar_state`
Sent in reply to `calendar_request` (with the request `id`) and pushed unsolicited (`id: null`) after any event mutation.
```json
{ "type": "calendar_state", "id": "8", "payload": { "events": [ {
  "id": "event-id", "title": "Dentista", "date": "2026-12-22",
  "startTime": "10:30", "endTime": "11:15", "notes": null, "createdAt": "2026-12-18T22:00:00+00:00"
} ] } }
```
Ordering: `date` ascending, then `startTime` (all-day events first). `startTime`/`endTime` use `HH:mm` and are optional.

`action_result`
```json
{ "type": "action_result", "id": "6", "payload": {
  "widgetId": "w-id", "status": "success", "message": null, "output": "MY-PC", "exitCode": 0
} }
```
`status` is `success` or `error`. `message`, `output` and `exitCode` may be absent. `action_result` is sent asynchronously with the `id` of the originating `execute_action`. Widgets that do not exist or cannot execute actions also return `action_result` with `status: "error"`.

`revoked`
```json
{ "type": "revoked", "payload": {} }
```
Sent when a device is revoked from the admin UI; the socket is closed afterwards.

`error`
```json
{ "type": "error", "id": "optional", "payload": { "code": "bad_json", "message": "Invalid JSON" } }
```

## Reconnection

- Tablet reconnects with `auth` using its stored token.
- Backoff: 1s, 2s, 4s, 8s, 16s, capped at 30s; reset on `auth_ok` / `pairing_accepted`.
- OkHttp WebSocket ping interval: 20s (transport liveness).
- `auth_error` with `revoked`/`invalid_token` clears the stored pairing on the tablet.

## Admin HTTP API (loopback only)

| Method | Path | Purpose |
| --- | --- | --- |
| GET | `/api/status` | Host name, port, version |
| GET | `/api/devices` | Paired devices |
| GET | `/api/workspaces` | Workspaces, widgets and configs (same payload as `sync_state`) |
| POST | `/api/workspaces` | Create workspace `{name, cols, rows}`; appended at end |
| PUT | `/api/workspaces/{workspaceId}` | Update workspace `{name, cols, rows}`; rejects shrinking below existing widgets |
| DELETE | `/api/workspaces/{workspaceId}` | Delete workspace and its widgets; remaining orders are renumbered |
| POST | `/api/workspaces/{workspaceId}/move` | Reorder `{direction: "up" | "down"}` |
| POST | `/api/workspaces/{workspaceId}/widgets` | Create widget `{type, col, row, colSpan, rowSpan, config}` |
| PUT | `/api/widgets/{widgetId}` | Update widget (same body as create) |
| DELETE | `/api/widgets/{widgetId}` | Delete widget |
| GET | `/api/tasks` | Tasks (same payload as `tasks_state`) |
| POST | `/api/tasks` | Create task `{title, dueDate?, priority?, category?, notes?}` |
| PUT | `/api/tasks/{taskId}` | Update task (same body as create) |
| POST | `/api/tasks/{taskId}/done` | Set completion `{done: bool}` |
| DELETE | `/api/tasks/{taskId}` | Delete task |
| GET | `/api/calendar` | Calendar events (same payload as `calendar_state`) |
| POST | `/api/calendar` | Create event `{title, date, startTime?, endTime?, notes?}` |
| PUT | `/api/calendar/{eventId}` | Update event (same body as create) |
| DELETE | `/api/calendar/{eventId}` | Delete event |
| GET | `/api/pairing/pending` | Pending pairing requests |
| POST | `/api/pairing/pending/{requestId}/approve` | Approve on PC; asks tablet to confirm |
| POST | `/api/pairing/pending/{requestId}/reject` | Reject request |
| POST | `/api/devices/{deviceId}/revoke` | Revoke device and disconnect it |

Every successful workspace/widget mutation returns the full state (same shape as `sync_state`) and broadcasts `sync_state` to connected tablets. Task and event mutations return the full `tasks_state` / `calendar_state` payload and broadcast it to connected tablets. Errors return `{ "error": "message" }` with `400` (validation) or `404` (missing id).

Workspace/widget validation rules: workspace name 1–40 chars; `cols`/`rows` 1–8; widget type `command_button`, `tasks`, `calendar` or `timer`; spans >= 1; widget must fit inside the grid and must not overlap another widget in the same workspace; for `command_button`, `config.label` required (max 40 chars), `config.icon` optional string (max 32 chars), `config.action.type` must be a known action and its params are validated on save with the same rules used at execution time; for other types see the widget config table above.

Planner validation rules: task `title` 1–80 chars, `notes` ≤500, `dueDate` optional `yyyy-MM-dd`, `priority` `low`/`normal`/`high` (default `normal`), `category` ≤40. Event `title` 1–80 chars, `date` required `yyyy-MM-dd`, `startTime`/`endTime` optional `HH:mm` with `endTime >= startTime`, `notes` ≤500.

## Storage

- Tokens: 32 random bytes, base64url; only SHA-256 hex hash stored in SQLite.
- Pending pairings live in memory and expire when the socket disconnects.
- Re-pairing reuses the device row matched by `installId` and rotates the token.
- Workspaces/Widgets/Tasks/CalendarEvents tables are created with `CREATE TABLE IF NOT EXISTS` on startup so existing databases are preserved; the default "Principal" 4×4 workspace is seeded only when none exists.
- Tasks and calendar events live in SQLite on the host only; the tablet receives full snapshots and holds no local database.

## Actions

Each `command_button` widget stores `config.action = { "type": ..., "params": { ... } }`. Params are validated on the host.

| Type | Params | Behavior |
| --- | --- | --- |
| `system.lock` | none | Calls `LockWorkStation()` |
| `volume.set` | `value` int 0..100 | Sets default playback device master volume |
| `application.launch` | `path` string, `args?` string[] | Starts executable; if no args, launched via shell |
| `folder.open` | `path` string | Opens folder with `explorer.exe` |
| `process.run` | `file` string, `args?` string[], `workingDir?` string, `detach?` bool, `timeoutSeconds?` 1..120 (default 15) | Starts process without a shell; captures stdout/stderr (truncated to 4000 chars); kills process tree on timeout. Non-zero exit code returns `status: "error"` with `exitCode` |

Paths support `%ENV%` expansion. No arbitrary shell interpretation is performed.
