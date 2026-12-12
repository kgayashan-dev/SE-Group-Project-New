# SE-Group-Project

Full-stack web application featuring a **Next.js 15 Frontend** and an **ASP.NET Core (.NET 8) Web API Backend**.

## Project Architecture

```
SE-Group-Project/
├── frontend/             # Next.js 15 (React 19, TypeScript, Tailwind CSS)
│   ├── src/
│   │   ├── app/          # App Router pages and styling
│   │   └── lib/          # API client service helper (api.ts)
│   ├── .env.local        # Frontend environment variables
│   └── package.json
│
└── backend/              # ASP.NET Core (.NET 8.0) Web API
    ├── Controllers/      # C# API Controllers (HealthController, etc.)
    ├── Program.cs        # Middleware & CORS configuration
    └── backend.csproj    # .NET project definition
```

---

## Quick Start Guide

### 1. Prerequisites

- **Node.js**: v18.x or higher
- **.NET SDK**: 8.0 or higher (`dotnet --version`)

---

### 2. Running the Backend (.NET 8 Web API)

Navigate to the `backend/` directory and start the server:

```bash
cd backend
dotnet run
```

- **HTTP API Base URL**: `http://localhost:5038`
- **Swagger Documentation**: [http://localhost:5038/swagger](http://localhost:5038/swagger)
- **Health Check Endpoint**: [http://localhost:5038/api/health](http://localhost:5038/api/health)

---

### 3. Running the Frontend (Next.js)

Navigate to the `frontend/` directory and start the development server:

```bash
cd frontend
npm run dev
```

- **Frontend URL**: [http://localhost:3000](http://localhost:3000)

---

## API Endpoints Summary

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `GET` | `/api/health` | Health check & system status JSON |
| `GET` | `/api/health/features` | Full-stack feature capabilities list |
| `GET` | `/swagger` | Interactive Swagger OpenAPI UI |

---

## Verification & Build Commands

- **Build Backend**: `cd backend && dotnet build`
- **Build Frontend**: `cd frontend && npm run build`
- **Lint Frontend**: `cd frontend && npm run lint`

<!-- 26 satureday sep -->
-**Log trail  need to do**