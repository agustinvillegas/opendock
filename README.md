# OpenDock

## Project Overview

OpenDock is a secondary-device interface that turns an old Android tablet into an interactive control panel for a Windows 11 PC. The tablet acts as an extension of the user's Windows desktop, providing quick access to everyday actions, tasks, calendar events, and customizable workspaces.

## Target User

- Owns an old Android tablet (API 21-25, 1-2 GB RAM)
- Uses Windows 11 as primary desktop
- Wants to repurpose existing hardware
- Values quick access to common desktop actions
- Needs a convenient interface for managing tasks and calendar events

## Architecture

The system follows a client-server architecture:

- **Windows PC (Host)**: Runs the backend services, manages persistent data, executes authorized actions, and provides a web-based administration interface
- **Android Tablet (Client)**: Runs a native application that communicates with the PC over the local Wi-Fi network
<<<<<<< HEAD
- 
=======

```
                  LOCAL WI-FI NETWORK

┌─────────────────────────┐
│      Android Tablet     │
│  Native Android App     │
│                       │
│  ├── Workspace UI       │
│  ├── Calendar UI        │
│  ├── Tasks UI           │
│  └── WebSocket Client   │
└────────────┬────────────┘
             │
             │ WebSocket / HTTP
             │ JSON Protocol
             │
┌────────────▼────────────┐
│       Windows PC        │
│                       │
│   Dock Host (Kestrel)   │
│                       │
│  ├── HTTP Server        │
│  ├── WebSocket Server   │
│  ├── Command Engine     │
│  ├── Calendar Module    │
│  ├── Task Module        │
│  ├── Workspace Manager │
│  └── SQLite Database    │
│                       │
│  Web Administration UI  │
└─────────────────────────┘
```

## Core Features

>>>>>>> 08c90d2ba9afb91b65b2dd34eef6d675856c8c14
### Workspaces

The tablet interface is organized into independent workspaces. Users can switch between workspaces without navigating through multiple application screens.

Initial workspace examples:
- **Calendar**: Monthly and weekly views, upcoming events
- **Tasks**: Create/edit tasks, mark as completed, priorities, due dates
- **Commands**: Customizable grid of buttons that execute actions on the Windows PC

### Command System

Users can configure buttons on the tablet to execute predefined actions on Windows:
- Set system volume
- Open an application
- Open a folder
- Lock the PC

### Administration

Customization is primarily performed from the Windows PC via a web-based administration interface. Allows users to:
- Create and delete workspaces
- Add and remove widgets
- Reorder widgets
- Configure workspace layouts
- Customize command buttons
- Manage calendar and task categories

## Technology Stack

### Windows Backend
<<<<<<< HEAD
- **Language**: C# .net 10.0
- **Framework**: ASP.NET Core / Kestrel
- **Database**: sqlite
- **Communication**: webSockets (primary), http (configuration or health checks)

### client
- **Language**: Kotlin
- **ui**: Traditional Android Views with XML layouts
- **min sdk**: 21 (android 5.0)
- **target sdk**: 35

### Administration Interface
- **Framework**:react with typescript/vite
## Installation

### host

1. ensure .net 10.0 sdk is installed
2. run: `dotnet build OpenDock.slnx`
3. run the host: `OpenDock.Host.exe` (or headless: `--headless`)
4. default port: 5123 (bind 0.0.0.0)

### client

1. enable usb debugging or set up Wi-Fi adb
2. install the debug apk: `.\gradlew.bat -q assembleDebug`
3. install via: `adb install app-debug.apk`
4. connect to the same wifi network as the pc
=======
- **Language**: C# .NET 10.0-windows
- **Framework**: ASP.NET Core / Kestrel
- **Database**: SQLite
- **Communication**: WebSockets (primary), HTTP (configuration/health checks)

### Android Client
- **Language**: Kotlin
- **UI**: Traditional Android Views with XML layouts
- **Min SDK**: 21 (Android 5.0)
- **Target SDK**: 35

### Administration Interface
- **Framework**: React with TypeScript/Vite
- **Build**: `npm run build`

## Installation

### Windows Host

1. Ensure .NET 10.0 SDK is installed
2. Run: `dotnet build OpenDock.slnx`
3. Run the host: `OpenDock.Host.exe` (or headless: `--headless`)
4. Default port: 5123 (bind 0.0.0.0)

### Android Tablet

1. Enable USB debugging or set up Wi-Fi ADB
2. Install the debug APK: `.\gradlew.bat -q assembleDebug`
3. Install via: `adb install app-debug.apk`
4. Connect to the same Wi-Fi network as the PC
>>>>>>> 08c90d2ba9afb91b65b2dd34eef6d675856c8c14

### Administration Interface

1. Navigate to `http://<PC-IP>:5123/`
2. Use the web interface to configure workspaces, widgets, and commands

## Development

### Prerequisites
- .NET 10.0 SDK
- Node.js 24+ and npm
- JDK 21, Gradle 8.9, AGP 8.7.3, Kotlin 2.0.x
- Android SDK (API 21-35)

### Building
- **Host**: `dotnet build OpenDock.slnx` or `dotnet build -o <output-path>`
- **Admin**: `cd admin && npm run build`
- **Android**: `.\gradlew.bat -q assembleDebug`

### Running the Host
```bash
# Normal startup
Start-Process "C:\dev\opendock\host\OpenDock.Host\bin\Debug\net10.0-windows\OpenDock.Host.exe" -ArgumentList '--headless' -WindowStyle Hidden

# Or with the solution
dotnet run --project OpenDock.slnx
```

## Security

- Local network access only by default
- Device pairing and authentication via WS protocol
- Token-based authentication for WS connections
- Explicitly registered actions (no arbitrary PowerShell/CMD execution)
- Parameter validation on all action requests

<<<<<<< HEAD
## filetree

```
C:\dev\opendock\
├── host/                 
│   ├── OpenDock.Host/     
│   ├── CustomWidgets/     
│   ├── Actions/          
│   ├── Data/            
│   ├── Realtime/        
│   └── Endpoints/        
│
├── admin/                 
│   ├── src/              
│   └── package.json      
│
├── android/              
│   ├── app/              
│   └── gradlew.bat        
│
├── examples/              
│   └── widgets/           
│
└── docs/                  
=======
## Project Structure

```
C:\dev\opendock\
├── host/                  # Windows backend (C#)
│   ├── OpenDock.Host/     # Main host application
│   ├── CustomWidgets/     # Custom widget support (F5)
│   ├── Actions/           # Action executors (volume, lock, etc.)
│   ├── Data/              # SQLite database & EF Core
│   ├── Realtime/          # WebSocket hub (DockHub)
│   └── Endpoints/         # API endpoints
│
├── admin/                 # Web administration interface (React TS)
│   ├── src/               # Source files
│   └── package.json       # Dependencies and build scripts
│
├── android/               # Android native client (Kotlin)
│   ├── app/               # Application source
│   └── gradlew.bat        # Build wrapper
│
├── examples/              # Example widgets and configs
│   └── widgets/           # Example widget definitions
│
└── docs/                  # Documentation (protocol.md removed per user)
>>>>>>> 08c90d2ba9afb91b65b2dd34eef6d675856c8c14
```

## API Endpoints (Selected)

- `GET /health` - Host status
- `GET /api/workspaces` - List workspaces
- `POST /api/workspaces` - Create workspace
- `GET /api/custom-widgets` - List custom widgets (F5)
- `POST /api/custom-widgets/reload` - Reload custom widgets (F5)
- `GET /api/tasks` - List tasks
- `POST /api/tasks` - Create task
- WS `/ws` - WebSocket for real-time updates

## Acknowledgments

- Repurposes old Android tablets into useful desktop companions
- Prioritizes interaction and accessibility over passive information display
- Local-first design (no cloud dependency required)
