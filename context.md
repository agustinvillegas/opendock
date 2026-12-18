# Project Specification — Desktop Companion Dock

## 1. Project Overview

Desktop Companion Dock is a secondary-device interface that turns an old Android tablet into an interactive control panel for a Windows 11 PC.

The goal is to repurpose unused Android tablets into useful desktop companions, providing quick access to everyday actions, tasks, calendar events, and customizable workspaces.

This is **not an alternative operating system, a desktop environment replacement, or an informational dashboard**.

The tablet acts as an extension of the user's Windows desktop. It should prioritize interaction and accessibility over passive information display.

The Windows PC hosts the backend services, manages persistent data, executes authorized actions, and provides a web-based administration interface. The Android tablet runs a native application that communicates with the PC over the local Wi-Fi network.

---

## 2. Target User

The ideal user is someone who:

- Owns an old Android tablet that is no longer used regularly.
- Wants to repurpose existing hardware instead of purchasing a dedicated control panel.
- Uses Windows 11 as their primary desktop operating system.
- Wants quick access to common desktop actions.
- Needs a convenient interface for managing tasks and calendar events.
- Values customization and modularity.
- Prefers a simple, accessible, touch-oriented interface.

The application should be usable without requiring advanced technical knowledge.

The project should also remain approachable for users with limited hardware resources.

### Target Hardware

**Primary PC:**
- Windows 11.
- Runs the backend and administration interface.
- Connected to the same local Wi-Fi network as the tablet.

**Target tablet:**
- Android 5–7 (API 21–25).
- ARM architecture.
- 1–2 GB RAM.
- Touchscreen.
- Wi-Fi connectivity.

Android 5–7 compatibility is an important design constraint, not an assumption that every device in this range will work identically.

Actual hardware testing is required.

---

## 3. Core Product Concept: Workspaces

The tablet interface is organized into independent workspaces, similar to virtual desktops on a PC.

Users can switch between workspaces without navigating through multiple application screens.

Initial workspace examples:

### Calendar
- Monthly and weekly views.
- Upcoming events.
- Event creation and editing.
- Event dates and times.
- Basic reminders.

### Tasks
- Create and edit tasks.
- Mark tasks as completed.
- Priorities.
- Due dates.
- Basic categorization.

### Commands
A customizable grid of buttons that execute actions on the Windows PC.

Example actions:
- Set system volume.
- Open an application.
- Open a folder.
- Lock the PC.
- Execute an authorized predefined action.

### Custom Workspaces
Users should eventually be able to create additional workspaces and configure their contents.

The workspace system should be modular enough to accommodate future widget types.

However, a fully extensible plugin ecosystem is explicitly outside the initial MVP scope.

---

## 4. Customization and Administration

Customization is primarily performed from the Windows PC.

The project should provide a web-based administration interface accessible locally from the PC.

The administration interface allows users to:

- Create and delete workspaces.
- Add and remove widgets.
- Reorder widgets.
- Configure workspace layouts.
- Customize command buttons.
- Configure widget settings.
- Manage calendar and task categories.
- Customize appearance and themes.

The Android tablet is primarily an interaction surface, not the main configuration environment.

However, common operations must remain accessible from the tablet.

For example:
- Creating calendar events.
- Adding tasks.
- Editing task details.
- Completing tasks.
- Executing commands.

Users should not need to return to the PC for routine actions.

### Two Distinct Interfaces

**Windows Administration Interface**
- Web-based.
- Intended for configuration and management.
- Can use modern frontend technologies.

**Android Client**
- Native application.
- Intended for daily interaction.
- Optimized for touchscreen usage and limited hardware.

These interfaces share the same backend and data model.

---

## 5. System Architecture

The system follows a client-server architecture.

The Windows PC acts as the server, while the Android tablet acts as the client.

```text
                  LOCAL WI-FI NETWORK

┌─────────────────────────┐
│      Android Tablet     │
│                         │
│  Native Android Client  │
│                         │
│  ├── Workspace UI       │
│  ├── Calendar UI        │
│  ├── Tasks UI           │
│  ├── Commands UI        │
│  └── WebSocket Client   │
└────────────┬────────────┘
             │
             │ WebSocket / HTTP
             │ JSON Protocol
             │
┌────────────▼────────────┐
│       Windows PC        │
│                         │
│       Dock Host         │
│                         │
│  ├── HTTP Server        │
│  ├── WebSocket Server   │
│  ├── Command Engine     │
│  ├── Calendar Module    │
│  ├── Task Module        │
│  ├── Workspace Manager │
│  └── SQLite Database    │
│                         │
│  Web Administration UI  │
└─────────────────────────┘
```

### Windows Host Responsibilities

The Windows host is responsible for:

- Managing persistent data.
- Handling tablet connections.
- Broadcasting state updates.
- Processing calendar and task operations.
- Executing authorized desktop actions.
- Managing workspace configurations.
- Providing the administration interface.

The host should run independently of the administration browser window.

Ideally, it starts with Windows and runs in the background, optionally exposing a system tray icon for management.

### Android Client Responsibilities

The Android application is responsible for:

- Rendering workspaces.
- Handling touchscreen interactions.
- Sending commands and requests.
- Receiving real-time updates.
- Maintaining the connection when possible.
- Reconnecting after temporary network interruptions.

The client should not need to implement the actual Windows functionality.

---

## 6. Technology Stack

### Windows Backend

**Language:** C#

Responsibilities:
- HTTP server.
- WebSocket communication.
- Command execution.
- Application logic.
- Data persistence.

Suggested technologies:
- ASP.NET Core / Kestrel.
- WebSockets.
- SQLite.
- Windows APIs where necessary.

The backend should be modular and independent of the frontend implementation.

### Windows Administration Interface

**Language:** TypeScript / JavaScript.

**Framework:** React is acceptable.

The administration interface does not need to meet the same hardware constraints as the Android client.

It should communicate with the Windows host through HTTP and WebSockets.

### Android Client

**Language:** Kotlin.

**UI:** Traditional Android Views with XML layouts.

The choice of native Android development is intentional.

Reasons:
- Better compatibility with Android 5–7.
- Direct access to Android APIs.
- No dependency on an outdated browser.
- Native touchscreen interaction.
- Better control over the application's lifecycle.

Jetpack Compose is not the initial choice because compatibility with the target Android versions is a priority.

Rust GUI frameworks such as Iced and Slint were considered but are not currently selected due to Android compatibility and integration concerns.

### Database

**SQLite**, hosted on the Windows PC.

The Android client should not independently maintain the authoritative application database.

---

## 7. Communication Protocol

The tablet and PC communicate over the local Wi-Fi network.

WebSockets are the primary communication mechanism.

HTTP can be used for initial configuration, health checks, and other request-response operations.

The communication protocol should use JSON messages.

Example command request:

```json
{
  "type": "execute_action",
  "id": "action_001",
  "action": "volume.set",
  "parameters": {
    "value": 50
  }
}
```

Example response:

```json
{
  "type": "action_result",
  "id": "action_001",
  "status": "success"
}
```

The protocol must support:

- Bidirectional communication.
- Request identifiers.
- Action results.
- Connection status.
- State synchronization.
- Server-originated events.
- Reconnection handling.

The protocol must remain independent of the Android UI implementation.

This allows alternative clients to be developed in the future without changing the Windows backend.

### Security

The server must not expose unrestricted command execution over the network.

Requirements:
- Local network access only by default.
- Device pairing and authentication.
- Token-based authentication.
- Explicitly registered actions.
- Parameter validation.
- No arbitrary PowerShell or CMD execution through unauthenticated requests.

The administration interface should also have appropriate access controls.

---

## 8. Calendar and Task Management

### Initial Approach: Local Data

Calendar events and tasks are initially stored locally in SQLite.

Google Calendar integration is not required for the MVP.

Reasons:
- Simpler implementation.
- No external authentication requirements.
- No dependency on third-party services.
- Offline data availability.
- Full control over the data model.

### Future Integrations

The architecture should allow external calendar providers to be added later.

Potential integrations:
- Google Calendar.
- Microsoft Outlook Calendar.

The internal calendar model should not depend directly on Google's API or another external provider.

Future bidirectional synchronization will require conflict resolution, external identifiers, and synchronization state management.

This is outside the initial scope.

---

## 9. Command System

The command system is one of the project's central features.

Users can configure buttons on the tablet to execute predefined actions on Windows.

An action should have:

- Unique identifier.
- Display name.
- Icon.
- Category.
- Action type.
- Parameters.
- Validation rules.

Example action types:

```text
volume.set
application.launch
folder.open
system.lock
```

The initial implementation should prioritize predefined, validated actions.

Arbitrary user-defined scripts (PowerShell, Python, etc.) are not part of the initial MVP.

The architecture should allow more advanced actions to be introduced later.

---

## 10. Performance and Compatibility Requirements

The application targets old Android hardware.

Performance must be considered throughout development.

Important constraints:
- Avoid unnecessary background processing.
- Avoid excessive animations.
- Minimize memory allocations where practical.
- Keep workspace rendering lightweight.
- Avoid unnecessarily large image assets.
- Avoid maintaining unnecessary application state.
- Handle unreliable Wi-Fi connections.
- Reconnect without requiring manual application restarts.

The application should remain responsive during normal interactions on devices with 1 GB RAM.

This is a target to validate through testing, not a guaranteed performance claim.

Testing should include:
- Application startup time.
- Idle memory usage.
- Memory usage during workspace transitions.
- CPU usage.
- UI responsiveness.
- Long-running connection stability.
- Recovery after Wi-Fi disconnection.

Android 5, 6, and 7 must be tested individually where possible.

---

## 11. MVP Scope

The initial MVP should prove that an old Android tablet can function as a useful, interactive Windows companion.

### Phase 1 — Connectivity
- Windows host.
- Android native application.
- WebSocket connection.
- JSON communication.
- Connection status.
- Basic reconnection.

### Phase 2 — Command System
- Action registry.
- Command execution.
- Action responses.
- Basic command buttons.
- Windows system actions.

### Phase 3 — Workspaces
- Workspace switching.
- Workspace configuration.
- Basic widget placement.
- Persistent workspace settings.

### Phase 4 — Calendar and Tasks
- Local calendar.
- Event creation and editing.
- Task management.
- Due dates and priorities.
- Synchronization between devices.

### Phase 5 — Administration
- Web administration interface.
- Workspace management.
- Widget management.
- Command customization.
- Appearance configuration.

The exact implementation order can be adjusted based on architectural dependencies.

---

## 12. Explicitly Out of Scope

The following features should not be implemented during the initial MVP:

- Replacing Android or Windows.
- Creating a custom operating system.
- Cloud-hosted infrastructure.
- Remote access over the internet.
- Multi-user cloud synchronization.
- Full Google Calendar integration.
- Full Outlook integration.
- Arbitrary script execution.
- Public plugin marketplace.
- Complex automation workflows.
- Advanced notification mirroring.
- Multiple tablet management.

These features may be considered in future versions.

---

## 13. Important Design Principles

1. **Reuse existing hardware:** The application should make old tablets useful again.
2. **Interaction over information:** The tablet is primarily a control surface.
3. **Native Android experience:** Avoid browser dependencies on the target device.
4. **Low resource consumption:** Optimize for old ARM hardware.
5. **Modular architecture:** Widgets and workspaces should be independently manageable.
6. **Backend independence:** The communication protocol must not depend on a particular UI framework.
7. **Local-first:** Core functionality should not require external services.
8. **Simple administration:** Configuration should primarily happen on the Windows PC.
9. **Touch-first design:** All frequently used tablet interactions should be comfortable on a touchscreen.
10. **Security by design:** Network-accessible commands must be explicitly authorized and validated.

---

## 14. Current Decisions and Open Questions

### Decisions Already Made

- Windows 11 is the primary desktop platform.
- Android is the tablet platform.
- Communication happens over local Wi-Fi.
- The Windows PC hosts the backend.
- The Android client is native.
- Kotlin + Android Views is the preferred Android stack.
- C# is the preferred Windows backend language.
- SQLite is the initial persistence layer.
- WebSockets are the primary communication mechanism.
- Calendar and tasks are initially local.
- Configuration primarily happens through a web interface on Windows.

### Still To Be Determined

- Workspace layout and widget sizing system.
- Calendar recurrence and reminder requirements.
- Offline behavior and local caching.
- Windows host installation and update mechanism.
- Exact authentication and network security implementations

---

## 15. Development Guidance

Do not attempt to implement the entire application at once.

Start with a minimal proof of concept:

1. A C# server running on Windows.
2. A Kotlin Android application.
3. A successful WebSocket connection over local Wi-Fi.
4. A simple command request and response.
5. A basic workspace interface.

Validate connectivity, compatibility, and resource consumption on an actual old Android tablet before expanding the project.

Prioritize a working, maintainable foundation over premature abstraction.

**The primary objective is not to build a complicated dashboard. It is to build a lightweight, extensible, native Android control surface for a Windows PC.**
