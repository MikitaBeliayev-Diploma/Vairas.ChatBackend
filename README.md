# Vairas Chat Backend

School-scoped assistant conversations (ASP.NET Core 10 minimal API, PostgreSQL, EF Core/Npgsql). It keeps
conversation history, runs the model adapter with bounded tool calls through the MCP server, produces action
previews and, when the confirmed-lesson-actions profile is enabled, records the exact user confirmation and
dispatches the confirmed write. Real personal data is never sent to a model; a local Azure OpenAI wire double is
used in the e2e stack.

## Projects

| Project | Responsibility |
|---|---|
| `Vairas.ChatBackend` | HTTP API: controllers with their requests and responses, `Program.cs` with `DependencyInjection.AddApi`, `Configuration/*Configuration`, middleware, typed clients of the owners, the tool server and the model (`Integrations/`), the recovery worker (`Workers/`), startup commands |
| `Vairas.ChatBackend.Business` | Services by subject (conversations, messages, previews, lesson executions, audit), commands and DTOs, interfaces of the repositories and of the outside world |
| `Vairas.ChatBackend.Domain` | Entities, failure reasons and the exception of each kind of refusal |
| `Vairas.ChatBackend.Persistence` | `ChatDbContext`, repositories, unit of work, migrations |
| `Vairas.ChatBackend.Domain.Tests` | Unit tests of the entities |
| `Vairas.ChatBackend.Business.Tests` | Unit tests of the services on Moq doubles; needs no Docker |
| `Vairas.ChatBackend.Tests` | Integration tests: the API over HTTP (`Api/`) and the database rules (`Database/`) on PostgreSQL in a container; unit tests of the API project's own classes (`Integrations/`, `Configuration/`) |
| `Vairas.ChatBackend.ServiceTests` | Chat with the real neighbour services, each on its own database |

## Dependencies

PostgreSQL 17, Authentication, School Management, the MCP server and (optionally) an Azure OpenAI deployment.
Local origin `https://localhost:7800`.

## Essential configuration

Options are bound and validated at startup (`Configuration/OptionsConfiguration.cs`). Use `__` in environment variables.

| Section | Notes |
|---|---|
| `ConnectionStrings:Chat` | restricted runtime role (required outside Testing) |
| `Authentication` | HTTPS `Authority`/`Issuer`; `WorkloadClients` allowlist |
| `Dependencies` | HTTPS `AuthBaseUrl`, `SchoolBaseUrl`, `BusinessApiBaseUrl`; workload `ClientSecret` |
| `Chat` | `BrowserOrigins` (exact HTTPS origins), bounded run/model/preview limits, `ConfirmedLessonActionsEnabled`, `EmergencyDisabled`, `TimeZone` (IANA zone of the school's wall clock, default `Europe/Vilnius`: a time given without a zone is read in it and the assistant answers in it) |
| `Mcp` | `Enabled`, `Endpoint` |
| `Model` | disabled by default; enabling requires `AllowSyntheticCloud`, HTTPS `Endpoint`, `Deployment`, `Region` |
| `Store:DeploymentId` | registered model deployment identity |

## Run locally

```powershell
dotnet run --project Vairas.ChatBackend --launch-profile https
dotnet run --project Vairas.ChatBackend -- --initialize [--register-model]   # operator command: migrate, grant
```

The complete local stack is started from `../local/Start.ps1`. The confirmed-action profile is described in
[docs/confirmed-lesson-actions.md](docs/confirmed-lesson-actions.md).

## Tests

```powershell
dotnet test Vairas.ChatBackend.slnx             # Docker required for the integration tests
./scripts/verify.ps1 -SkipIntegration           # unit tests with the 70 % coverage gate, no Docker
./scripts/verify.ps1                            # the same and the integration tests
```

Unit tests have the category `Unit`, integration tests `Integration`:

```powershell
dotnet test Vairas.ChatBackend.Tests --filter TestCategory=Unit
```

API exports: `api/`. Extended notes, design sources, validation reports and evidence:
`../../Documentation/Communication/Api/chat.openapi.yaml` (published contract) and `../../Documentation/Database/chat-backend/` (database).

## Tests and coverage

Requirements: .NET SDK 10 and Docker (PostgreSQL integration tests start a throw-away container via Testcontainers).

```powershell
dotnet test Vairas.ChatBackend.slnx                  # unit + integration tests
dotnet test Vairas.ChatBackend.ServiceTests/Vairas.ChatBackend.ServiceTests.csproj   # end-to-end smoke test only (it is also part of the solution run)
dotnet test Vairas.ChatBackend.slnx --collect:"XPlat Code Coverage" --settings coverage.runsettings --results-directory TestResults   # measure coverage
```

**Coverage report:** [docs/coverage/README.md](docs/coverage/README.md) (summary, per-assembly table, least covered files); machine-readable `docs/coverage/coverage-summary.json` and `docs/coverage/index.html` (per-file table). The raw cobertura XML of a local run is written to `TestResults/`.