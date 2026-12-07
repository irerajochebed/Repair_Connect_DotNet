# RepairConnect

RepairConnect connects people who need something repaired with verified technicians who can fix it. A client posts a repair request, approved technicians apply, the client chooses one, and the job is tracked from booking to completion and review.

## Contents

- [Features](#features)
- [Tech stack](#tech-stack)
- [Project structure](#project-structure)
- [Getting started](#getting-started)
- [After pulling changes](#after-pulling-changes)
- [Two-factor authentication](#two-factor-authentication)
- [Activity log](#activity-log)
- [Running tests](#running-tests)
- [Database](#database)
- [Deployment](#deployment)
- [Troubleshooting](#troubleshooting)
- [More documentation](#more-documentation)

## Features

| Role | What they can do |
| --- | --- |
| **Client** | Sign up and sign in, post repair requests with a photo, compare technician applicants, book one, follow the job, and leave a review |
| **Technician** | Apply with a CV or certificates from the same account, browse the repair board, apply to requests, then start and complete booked jobs |
| **Administrator** | Review technician applications, manage users and their status, manage service categories, view all repairs, assign technicians, and read the activity log |
| **Everyone** | In-app notifications and optional two-factor authentication with Google Authenticator or any authenticator app |

## Tech stack

| Layer | Technology |
| --- | --- |
| Backend | C#, ASP.NET Core Web API on .NET 10 |
| Authentication | ASP.NET Core Identity with secure cookie sessions, CSRF protection, and TOTP two-factor authentication |
| Database | SQL Server with Entity Framework Core migrations |
| Frontend | React 19, Vite, React Router, Bootstrap 5 |
| API documentation | Swagger UI (Development only) |
| Tests | xUnit integration tests running against in-memory SQLite |
| Delivery | Docker images and GitHub Actions deployment |

## Project structure

| Path | Purpose |
| --- | --- |
| [Controllers/](Controllers/) | REST API endpoints under `/api/...` |
| [Services/](Services/) | Business logic used by the controllers |
| [Models/](Models/) | Database entities, enums, and request/response view models |
| [Data/](Data/) | `DbContext`, table configurations, user store, startup seeding, and migrations |
| [frontend/](frontend/) | React application: pages, components, API client, and styles |
| [RepairConnect.Tests/](RepairConnect.Tests/) | Integration and service tests |
| [Program.cs](Program.cs) | Application startup: database, Identity, cookies, security, and routing |
| [Dockerfile](Dockerfile) · [.github/workflows/](.github/workflows/) | Container build and deployment pipeline |

## Getting started

### Prerequisites

| Tool | Notes |
| --- | --- |
| [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0) | Check with `dotnet --list-sdks` |
| [Node.js 22.12 or newer](https://nodejs.org/) | Includes `npm`. Check with `node --version` |
| SQL Server | **Windows:** SQL Server LocalDB (installed with Visual Studio) or SQL Server Express. **macOS/Linux:** SQL Server in [Docker](https://www.docker.com/products/docker-desktop/) |
| IDE | JetBrains Rider, Visual Studio, or VS Code |

### 1. Clone and restore

```powershell
git clone https://github.com/irerajochebed/Repair_Connect_DotNet.git
cd Repair_Connect_DotNet
dotnet restore
dotnet tool restore
cd frontend
npm install
cd ..
```

`dotnet tool restore` installs the project's pinned `dotnet ef` tool. `npm install` downloads the frontend packages into `frontend/node_modules`.

### 2. Configure the database connection

The app reads the `DefaultConnection` connection string.

**Windows with LocalDB:** no setup needed. [appsettings.json](appsettings.json) already points to `(localdb)\MSSQLLocalDB` and the `RepairConnectDB` database.

**Any other SQL Server:** override the connection string on your machine with User Secrets, which stay outside Git. Run this in the project root:

```powershell
# SQL Server Express on Windows
dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost\SQLEXPRESS;Database=RepairConnect;Integrated Security=True;TrustServerCertificate=True"
```

**macOS/Linux with Docker:** start SQL Server once, choosing your own strong password:

```bash
docker run -d --name sqlserver -p 1433:1433 \
  -e ACCEPT_EULA=Y -e MSSQL_SA_PASSWORD='<your-strong-password>' \
  mcr.microsoft.com/mssql/server:2022-latest

dotnet user-secrets set "ConnectionStrings:DefaultConnection" "Server=localhost,1433;Database=RepairConnect;User Id=sa;Password=<your-strong-password>;TrustServerCertificate=True"
```

After a restart, start the container again with `docker start sqlserver`.

### 3. Create the first administrator

In Development, the app creates one administrator at startup if these values are set. It never overwrites an existing account.

```powershell
dotnet user-secrets set "SeedAdmin:DisplayName" "Your name"
dotnet user-secrets set "SeedAdmin:Email" "admin@example.com"
dotnet user-secrets set "SeedAdmin:Password" "<choose-a-password>"
```

### 4. Create the database tables

```powershell
dotnet ef database update -- --environment Development
```

This creates the database if needed and applies every migration.

### 5. Run the backend

```powershell
dotnet run --launch-profile http
```

The API runs at `http://localhost:5202`. Swagger UI is at [http://localhost:5202/swagger](http://localhost:5202/swagger).

### 6. Run the frontend

In a second terminal:

```powershell
cd frontend
npm run dev
```

Open **[http://localhost:5173](http://localhost:5173)**. Vite forwards every `/api` request to the backend on port 5202, so sign-in cookies work without extra setup.

## After pulling changes

Teammates add packages and database migrations regularly. **After every `git pull`**, run:

```powershell
dotnet restore
dotnet tool restore
dotnet ef database update -- --environment Development
cd frontend
npm install
cd ..
```

Then restart both the backend and the frontend.

| Command | Why |
| --- | --- |
| `dotnet restore` | Installs new NuGet packages |
| `dotnet tool restore` | Installs or updates the `dotnet ef` tool |
| `dotnet ef database update` | Applies new database migrations to your local database |
| `npm install` | Installs new frontend packages. Skipping it causes errors such as `Failed to resolve import "qrcode.react"` |

## Two-factor authentication

Two-factor authentication (2FA) is optional for each user.

**Turn it on**

1. Sign in and open **Account → Security (2FA)**.
2. Select **Set up authenticator app** and scan the QR code with Google Authenticator, Microsoft Authenticator, or another authenticator app.
3. Enter the 6-digit code the app shows.
4. Save the 10 recovery codes. Each code works once if the phone is lost.

**Sign in with it**

After the email and password are accepted, the sign-in card asks for the 6-digit code from the app, or a recovery code.

**Security rules**

- The code step expires after 5 minutes, and 5 wrong codes require signing in again.
- Recovery codes are stored hashed and are removed once used.
- Turning 2FA off or generating new recovery codes requires the account password.

The endpoints are listed in [docs/API.md](docs/API.md) and implemented in [Controllers/AuthController.cs](Controllers/AuthController.cs).

## Activity log

Every sign-in, failed sign-in, two-factor change and important action is saved in the `AuditLogs` table with the user, the action, the record it changed, the time and the IP address. Administrators read it in **My workspace → Activity log**, with search and an action filter.

- Security events (sign-in, failed sign-in, 2FA codes, 2FA on/off, sign-out) are logged in [Controllers/AuthController.cs](Controllers/AuthController.cs).
- Other changes are logged automatically: add `[AuditAction("Name", "EntityType")]` to an endpoint and [AuditActionFilter](Controllers/AuditActionFilter.cs) records each successful call.
- Logging never blocks the user's action; if it fails, the error goes to the server log.

## Running tests

```powershell
dotnet test RepairConnect.Tests/RepairConnect.Tests.csproj
```

The tests start the API in memory with a SQLite database, so they do not need SQL Server.

[The CI workflow](.github/workflows/ci.yml) runs the same tests, the frontend lint and the frontend build on every push and pull request.

## Sample data, load test and example requests

- **Synthetic demo data (optional):** set `DemoData:Enabled` = `true` and `DemoData:Password` in User Secrets, then start the backend in Development. It creates 200 technicians, 50 clients and 4,000 reviewed jobs, all with `@demo.repairconnect.test` addresses. See [docs/PERFORMANCE.md](docs/PERFORMANCE.md).
- **Load test:** `.\loadtests\run-before-after.ps1` (needs [k6](https://k6.io)). Results go to `docs/performance/results/`.
- **Example requests for the main workflow:** [docs/RepairWorkflow.http](docs/RepairWorkflow.http). The OpenAPI description is at `/swagger/v1/swagger.json` (Development).

## Database

| Table | Purpose |
| --- | --- |
| `Users` | Accounts, role flags (Client, Technician, Admin), status, and 2FA settings |
| `TechnicianProfiles` | Technician details and verification status, keyed by the user's ID |
| `TechnicianDocuments` | Uploaded CVs and certificates |
| `ServiceCategories` | Repair categories such as plumbing or electrical |
| `TechnicianCategories` | The categories each technician works in |
| `RepairRequests` | Repairs posted by clients |
| `RepairApplications` | Technicians applying to a repair request |
| `Bookings` | The technician a client chose for a request |
| `Reviews` | Client reviews of completed jobs |
| `Notifications` | In-app notifications |
| `AuditLogs` | Activity log: who did what, on which record, when and from which IP address |

Mappings are in [Data/RepairConnectDbContext.cs](Data/RepairConnectDbContext.cs) and [Data/Configurations/](Data/Configurations/). The original design is in the [database design PDF](output/pdf/RepairConnect_Database_Tables.pdf).

### Changing the database

1. Update the entity in [Models/](Models/) and its configuration in [Data/Configurations/](Data/Configurations/).
2. Create and apply a migration with a descriptive name:

   ```powershell
   dotnet ef migrations add AddBookingReference --output-dir Data/Migrations
   dotnet ef database update -- --environment Development
   ```

3. Review the generated migration, especially renames, deletions, and new required columns.
4. Commit the model change, the migration, and the updated model snapshot together.

Never edit or delete a migration that teammates have already applied.

## Deployment

Pushing to the `development` branch runs [the deployment workflow](.github/workflows/deploy.yml):

1. Builds the React app and the API into one Docker image, plus a migrator image.
2. Starts the image and checks that it responds.
3. Pushes both images to GitHub Container Registry.
4. Connects to the server over SSH, applies database migrations, and restarts the app with Docker Compose.

The workflow needs the `DEPLOY_HOST`, `DEPLOY_USER`, and `DEPLOY_SSH_KEY` secrets in the repository's `development` environment. On the server, set the production connection string as the `ConnectionStrings__DefaultConnection` environment variable; it overrides the LocalDB value in [appsettings.json](appsettings.json).

## Troubleshooting

| Problem | Fix |
| --- | --- |
| `Failed to resolve import "..."` in the browser | A frontend package is missing. Run `npm install` in `frontend`, then restart `npm run dev`. |
| `Invalid column name ...` or other SQL errors after pulling | Run `dotnet ef database update -- --environment Development`, then restart the backend. |
| `dotnet ef` is not found | Run `dotnet tool restore` in the project root. |
| `dotnet ef` asks for .NET 10 but only a newer .NET is installed | Install the .NET 10 SDK. As a temporary workaround, set the environment variable `DOTNET_ROLL_FORWARD=Major`. |
| `A compatible .NET SDK was not found` | Install the .NET 10 SDK and reopen the terminal. |
| Cannot connect to SQL Server | Check the SQL Server service or Docker container is running and that `DefaultConnection` matches it. On macOS/Linux, LocalDB is not available, so set the connection string from step 2. |
| `Login failed for user` | Check the user name, password, or Windows Authentication setting in your connection string. |
| The website shows Swagger instead of the app | Open the frontend at `http://localhost:5173`, not the API port. |
| Port 5202 or 5173 is already in use | Stop the other running copy of the backend or frontend, for example the one started from your IDE. |
| No administrator account exists | Set the `SeedAdmin` values from step 3 and restart the backend in Development. |
| Lost access to a 2FA account | Sign in with a recovery code. Without one, an administrator can clear `TwoFactorEnabled`, `AuthenticatorKey`, and `TwoFactorRecoveryCodes` for that user in the database. |

## More documentation

- [docs/API.md](docs/API.md): API endpoints, authentication rules, and administrator setup
- [docs/FRONTEND.md](docs/FRONTEND.md): screens and routes
- [docs/SECURITY.md](docs/SECURITY.md): risks, controls and how to verify each one
- [docs/PERFORMANCE.md](docs/PERFORMANCE.md): workload, bottleneck, optimisation and before/after results
- [docs/CONTRIBUTIONS.md](docs/CONTRIBUTIONS.md): who did what (commits, pull requests, tests, docs)
