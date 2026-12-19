# SE-Group-Project — HR, Attendance, Leave & Payroll Management System

A full-stack web application for managing employees, attendance, leave, and Sri Lankan payroll (EPF/ETF).

- **Frontend**: Next.js 16 (App Router), React 19, TypeScript, Tailwind CSS 4 — Geist font bundled locally
- **Backend**: ASP.NET Core Web API (.NET 8, C#)
- **Database**: Microsoft SQL Server (`GroupProject`, schema `dbo`)

## What the system covers

| Area | Main features |
| :--- | :--- |
| Security & Admin | Login, role-based access (one active role per user), user overrides, audit trail, system settings |
| HR | Employees (auto Employee Number, EPF Number), departments, designations, job levels, hierarchy, holidays (weekly, custom, CBSL), work shifts |
| Attendance | Daily attendance, local biometric log table, correction requests and approvals |
| Leave | Leave types, balances, apply / approve / cancel workflow |
| Payroll | Payroll settings, salary components, employee salaries, payroll periods, calculation, EPF/ETF contributions, payslips |
| Reports | Reports portal (leave, attendance, HR, payroll) with CSV / Excel / PDF exports |
| Notifications | In-app notifications, admin notification settings and templates |

## Project structure

```
SE-Group-Project/
├── frontend/        Next.js app (src/app pages, src/components, src/utils)
├── backend/
│   ├── Controllers/ API controllers (every endpoint has a plain-English comment)
│   ├── Services/    Notification, audit, session and report services
│   ├── Model/       Request and response DTOs
│   ├── SQL/         Table setup scripts, stored procedures, seeds (see DEPLOYMENT_GUIDE.md)
│   └── Program.cs   Middleware, CORS, authentication
└── docs/            ER diagram, wireframes, schedule workbooks, handoff notes
```

## Quick start

### 1. Prerequisites
- Node.js 18+ and npm
- .NET SDK 8.0+
- SQL Server (for example the `mcr.microsoft.com/mssql/server` Docker image on port `1433`)

### 2. Database
Create the `GroupProject` database, then run the SQL scripts in the order given in
[`backend/SQL/DEPLOYMENT_GUIDE.md`](backend/SQL/DEPLOYMENT_GUIDE.md).
Put the connection string in `backend/appsettings.json` or, preferably, in `dotnet user-secrets`.
Never commit real passwords.

> If the backend logs `Could not open a connection to SQL Server`, the database container is not running. Start it (for example `docker start mssql-container`) and restart the backend.

### 3. Backend
```bash
cd backend
dotnet run
```
- API: `http://localhost:5038`
- Swagger: `http://localhost:5038/swagger`
- Health check: `http://localhost:5038/api/health`

### 4. Frontend
```bash
cd frontend
npm install
npm run dev
```
- App: `http://localhost:3000`
- Set `NEXT_PUBLIC_API_URL=http://localhost:5038` in `frontend/.env.local`.
- When opening the app from another device (for example `192.168.x.x:3000`), add that address to `Cors:AllowedOrigins` in `backend/appsettings.json`.

## Build and check commands

| Task | Command |
| :--- | :--- |
| Build backend | `cd backend && dotnet build` |
| Type-check frontend | `cd frontend && npx tsc --noEmit` |
| Lint frontend | `cd frontend && npm run lint` |
| Build frontend | `cd frontend && npm run build` |

## Documentation

- [`GEMINI.md`](GEMINI.md) — full project context, architecture, and change history
- [`docs/SESSION_HANDOFF.md`](docs/SESSION_HANDOFF.md) — current environment notes and latest changes
- [`docs/ER_DIAGRAM.md`](docs/ER_DIAGRAM.md) — verified entity-relationship diagram
- [`docs/wireframes/`](docs/wireframes) — Figma-style screen wireframes
- [`backend/SQL/DEPLOYMENT_GUIDE.md`](backend/SQL/DEPLOYMENT_GUIDE.md) — SQL script groups, build order, upgrade plan
- `docs/Project_Time_Management_HR_Payroll.xlsx` — project schedule (04-Jan-2027 to 31-Mar-2027)
