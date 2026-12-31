# Insait Access

[![.NET 11](https://img.shields.io/badge/.NET-11.0-512BD4?logo=dotnet)](https://dotnet.microsoft.com/)
[![Native AOT](https://img.shields.io/badge/PublishAot-win--x64-ff6b00)](https://learn.microsoft.com/en-us/dotnet/core/deploying/native-aot/)
[![Release](https://img.shields.io/badge/Release-v1.0.1-6a0dad)](https://github.com/Developer3421/Insait-Access/releases/tag/v1.0.1)

**Insait Access** is a single-executable Windows user and access management application for an office or club, built with **ASP.NET Core Minimal Web API (.NET 11, Native AOT)** in C#.

> **Project Context:** Developed as part of the **InsaitApps** ecosystem and submitted as the capstone **User Management API** project for the *Back-End Development with .NET* specialization (covering RESTful User CRUD endpoints, AI/Copilot-assisted engineering and debugging, strict request validation, OpenAPI/Swagger documentation, and a production-grade ASP.NET Core middleware pipeline).

---

## Highlights

- **Single Native AOT Executable (`Insait Access.exe`)**:
  - Built on `WebApplication.CreateSlimBuilder`, `<PublishAot>true</PublishAot>`, and compile-time `System.Text.Json` source generation (`JsonSerializerContext`) with **0 AOT warnings** and no runtime reflection, SQL, SQLite, or Entity Framework Core dependencies.
  - Prebuilt standalone Windows x64 binary (**v1.0.1**) is available under [**GitHub Releases (`v1.0.1`)**](https://github.com/Developer3421/Insait-Access/releases/tag/v1.0.1).
- **Dual Mode in One Process (HTTP Server + Console Client)**:
  - Binds Kestrel strictly to `http://127.0.0.1:5000`.
  - Starts asynchronously via `app.StartAsync()`, runs an interactive console menu communicating exclusively over `HttpClient`, and shuts down cleanly via `app.StopAsync()`.
- **Embedded Insait Web Application (`GET /`)**:
  - Styled with the signature **Insait Orange-Purple Dark Theme**, generated purely in C# with `WebUtility.HtmlEncode` (zero external HTML/CSS/JS files, no Razor or Blazor).
  - Features a live member directory (`ID`, `Name`, `Role`) with search/role filters, **Access Pass Verification** (`POST /login`), and full **Admin CRUD** (`+ Add Member`, `Edit`, `Delete` via native `<dialog>` modals) unlocked with `X-API-Key`.
- **Thread-Safe Atomic Storage & Corruption Protection**:
  - Stores records as JSON inside `users.dat` next to the `.exe`.
  - Synchronizes reads/writes with `lock` and persists atomically via a temporary file (`FileOptions.WriteThrough` + `Flush(flushToDisk: true)` + `File.Move(..., overwrite: true)`).
  - **Never overwrites a damaged `users.dat`**: if corruption is detected at startup or on disk before a write, the store enters write-protected mode and `/health` reports `503 Service Unavailable` (`Unhealthy`).
- **Cryptographic Security**:
  - Passwords hashed with **PBKDF2-SHA256**, 16-byte cryptographic random salt, **600,000 iterations**, and verified with `CryptographicOperations.FixedTimeEquals` (including dummy PBKDF2 hashing for unknown emails to mitigate timing enumeration).
  - Passwords, hashes, salts, and API keys are never returned in HTTP responses and never written to logs.
  - `/users` routes are protected by a custom `AuthenticationHandler` (`ApiKeyAuthenticationHandler`) validating the `X-API-Key` header in constant time (`SHA-256` + `FixedTimeEquals`).

---

## Architecture & Middleware Pipeline

```mermaid
flowchart LR
    Browser["Web UI (/) & Swagger (/swagger)"] --> Kestrel["Kestrel (127.0.0.1:5000)"]
    Console["Console Menu (HttpClient)"] --> Kestrel
    Kestrel --> ExHandler["1. UseExceptionHandler"]
    ExHandler --> HttpLog["2. UseHttpLogging -> app.log"]
    HttpLog --> RateLim["3. UseRateLimiter (/login)"]
    RateLim --> AuthN["4. UseAuthentication (X-API-Key)"]
    AuthN --> AuthZ["5. UseAuthorization"]
    AuthZ --> Endpoints["Minimal API Endpoints"]
    Endpoints --> Store["FileUserStore (lock + atomic users.dat)"]
```

### Middleware Components Implemented

1. **`UseExceptionHandler`**: Catches unhandled exceptions and malformed JSON/route parameter binding errors (`BadHttpRequestException` → `400 Bad Request`, unexpected/corrupted file errors → `500 Internal Server Error`), returning AOT-safe JSON `ErrorResponse` payloads without leaking stack traces.
2. **`UseHttpLogging`**: Logs request method, path, protocol, status code, and duration to `app.log` next to the `.exe` — explicitly excluding request/response bodies, query strings, and secret headers (`X-API-Key`).
3. **`UseRateLimiter`**: Protects `POST /login` with a fixed-window rate limiter (5 attempts per minute per client), returning `429 Too Many Requests` with a `Retry-After` header.
4. **`UseAuthentication` & `UseAuthorization`**: Custom `ApiKeyAuthenticationHandler` enforcing `X-API-Key` authentication across the `/users` route group (`401 Unauthorized` on missing or invalid keys).
5. **Custom File Logger (`FileLoggerProvider`)**: Replaces console logging (`builder.Logging.ClearProviders()`) so background HTTP logs never corrupt the interactive console menu.

---

## API Endpoints & Status Codes

| Method | Route | Protection | Description | Status Codes |
| :--- | :--- | :--- | :--- | :--- |
| `GET` | `/` | Public | Embedded Insait Access web app & member directory | `200` |
| `GET` | `/health` | Public | Health check verifying `users.dat` readability & integrity | `200`, `503` |
| `GET` | `/swagger` | Public | Swagger UI with **Authorize** (`X-API-Key`) support | `200` |
| `GET` | `/openapi/v1.json` | Public | OpenAPI specification (`v1.0.1`) | `200` |
| `POST` | `/login` | Rate-limited | Verifies user email & password (`PBKDF2-SHA256`) | `200`, `400`, `401`, `429` |
| `GET` | `/users` | `X-API-Key` | Lists all users (excludes password, hash, and salt) | `200`, `401` |
| `GET` | `/users/{id}` | `X-API-Key` | Retrieves a single user by positive integer ID | `200`, `400`, `401`, `404` |
| `POST` | `/users` | `X-API-Key` | Creates a new validated user record | `201`, `400`, `401`, `409` |
| `PUT` | `/users/{id}` | `X-API-Key` | Updates user details and optionally rotates password | `200`, `400`, `401`, `404`, `409` |
| `DELETE` | `/users/{id}` | `X-API-Key` | Deletes a user by ID | `204`, `400`, `401`, `404` |

### Data Validation Rules (`UserValidator`)

- **Name**: Required, trimmed length between `2` and `100` characters.
- **Email**: Required, deterministic AOT-safe email format check (up to `254` characters, no control/whitespace characters, valid local and domain labels), case-insensitively unique across all users (`409 Conflict` if already registered).
- **Password**: Required on user creation (`8` to `128` characters). On `PUT /users/{id}`, omitting `password` (`null`) preserves the existing password hash; if provided, it must be `8` to `128` characters and generates a fresh random salt + hash.
- **Role**: Must match one of the allowed office/club roles (`Admin`, `Manager`, `Member`, `Guest`), normalized case-insensitively to canonical casing.

---

## AI / Copilot-Assisted Engineering & Debugging Summary

During development of this project across the API authoring, debugging, and middleware stages, AI-assisted coding and debugging workflows were used to identify and resolve subtle production edge cases:

- **Malformed Request & Route Binding Handling**: Prevented `BadHttpRequestException` (invalid JSON body or non-numeric `/users/abc` IDs) from bubbling up as `500 Internal Server Error` by mapping binding exceptions cleanly to `400 Bad Request` inside `UseExceptionHandler`.
- **Loopback Proxy & Piped UTF-8 BOM Fixes**: Configured `SocketsHttpHandler { UseProxy = false }` on the embedded console `HttpClient` so system/corporate `HTTP_PROXY` variables never intercept local `127.0.0.1:5000` calls, and sanitized leading UTF-8 BOM (`\uFEFF`) characters on piped standard input.
- **Zero-Reflection Native AOT Serialization**: Replaced reflection-based JSON serialization across Minimal API endpoints, health checks, rate-limiter responses, authentication challenges, and `users.dat` persistence with compile-time `AppJsonSerializerContext` and `StorageJsonSerializerContext`.
- **Constant-Time Verification & Timing-Attack Mitigation**: Added SHA-256 + `CryptographicOperations.FixedTimeEquals` for variable-length API key comparisons and dummy 600,000-iteration PBKDF2 hashing when `POST /login` receives an unregistered email.
- **Corrupted Data File Write-Protection**: Ensured `FileUserStore` validates `users.dat` both at startup and prior to atomic replacement so externally damaged files are never clobbered.

---

## Project Structure

```text
Insait Access/
├── .gitignore
├── Insait Access.slnx
├── README.md
└── Insait Access/
    ├── Insait Access.csproj
    ├── Insait Access.http
    ├── Program.cs
    ├── appsettings.json
    ├── appsettings.Development.json
    ├── Properties/
    │   └── launchSettings.json
    ├── Client/
    │   └── ConsoleMenuClient.cs
    ├── Logging/
    │   └── FileLoggerProvider.cs
    ├── Models/
    │   └── UserModels.cs
    ├── Security/
    │   ├── ApiKeyAuthentication.cs
    │   └── PasswordHasher.cs
    ├── Serialization/
    │   └── AppJsonSerializerContext.cs
    ├── Storage/
    │   └── FileUserStore.cs
    └── UI/
        └── HtmlPageRenderer.cs
```

---

## Getting Started

### 1. Download Prebuilt Release (`v1.0.1`)

Download `Insait-Access-v1.0.1-win-x64.exe` directly from [**Releases (`v1.0.1`)**](https://github.com/Developer3421/Insait-Access/releases/tag/v1.0.1) and run it on any 64-bit Windows machine — no .NET runtime installation required.

### 2. Run from Source

Required NuGet packages:

```powershell
dotnet add "Insait Access/Insait Access.csproj" package Microsoft.AspNetCore.OpenApi
dotnet add "Insait Access/Insait Access.csproj" package Swashbuckle.AspNetCore.SwaggerUI
```

Optional custom API key (if omitted, a random 256-bit hex key is generated at startup and printed in the console):

```powershell
$env:API_KEY = "your-custom-secret-api-key"
dotnet run --project "Insait Access/Insait Access.csproj"
```

### 3. Publish Native AOT (`win-x64`)

> **Windows Prerequisite:** Requires Visual Studio with the **Desktop development with C++** workload (`Microsoft.VisualStudio.Component.VC.Tools.x86.x64` and Windows 10/11 SDK).

```powershell
dotnet publish "Insait Access/Insait Access.csproj" -c Release -r win-x64
```

Output binary:

```text
Insait Access\bin\Release\net11.0\win-x64\publish\Insait Access.exe
```

---

## Author

**Oleh Kurylo** ([@Developer3421](https://github.com/Developer3421)) — InsaitApps
