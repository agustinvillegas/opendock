# OpenDock Protocol v0

F1 scope: connectivity, discovery and device pairing. Transport is plain HTTP + WebSocket on the LAN (TLS deferred).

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
| GET | `/api/pairing/pending` | Pending pairing requests |
| POST | `/api/pairing/pending/{requestId}/approve` | Approve on PC; asks tablet to confirm |
| POST | `/api/pairing/pending/{requestId}/reject` | Reject request |
| POST | `/api/devices/{deviceId}/revoke` | Revoke device and disconnect it |

## Storage

- Tokens: 32 random bytes, base64url; only SHA-256 hex hash stored in SQLite.
- Pending pairings live in memory and expire when the socket disconnects.
- Re-pairing reuses the device row matched by `installId` and rotates the token.
