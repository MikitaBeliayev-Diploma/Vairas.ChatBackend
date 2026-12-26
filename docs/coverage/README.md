# Vairas.ChatBackend — code coverage

**Line coverage 87.92 %** (4025/4578 executable lines), branch coverage 70.48 % — threshold 70 % **met**. Generated 2026-12-26.

| Assembly | Line % | Lines | Branch % |
|---|---:|---:|---:|
| Vairas.ChatBackend | 78.94 | 1571/1990 | 58.8 |
| Vairas.ChatBackend.Business | 92.98 | 1629/1752 | 78.4 |
| Vairas.ChatBackend.Domain | 100.0 | 370/370 | 95.83 |
| Vairas.ChatBackend.Persistence | 97.64 | 455/466 | 92.86 |

## How it was measured

- Tool: coverlet (`XPlat Code Coverage`) driven by `Backend/local/coverage.py`; settings `Vairas.ChatBackend/coverage.runsettings` (migrations and test assemblies excluded).
- Test projects: `Vairas.ChatBackend.Business.Tests`, `Vairas.ChatBackend.Domain.Tests`, `Vairas.ChatBackend.ServiceTests`, `Vairas.ChatBackend.Tests`; line hits of all test projects of the service are merged (maximum per line), so shared code is never counted twice.
- Filter: `TestCategory!=Broker`. Broker tests need the Service Bus emulator and are executed (and passed) separately by `local/test_all.py`.
- The numbers are measured line coverage, not a statement about functional completeness; acceptance status is tracked in `Verification/ba-traceability.md` of the project workspace.

## Reproduce

```powershell
cd Backend
py -3 local/coverage.py --services Vairas.ChatBackend --filter "TestCategory!=Broker" --threshold 70
```

## Files

`coverage-summary.json` (machine-readable, per file) and `index.html` (per-file table, lowest coverage first) are in this folder.

## Least covered files

| File | Line % | Lines |
|---|---:|---:|
| `Startup/DatabaseProvisioning.cs` | 0.0 | 0/89 |
| `Startup/DefaultChatLimits.cs` | 0.0 | 0/6 |
| `Startup/SyntheticModelProbe.cs` | 0.0 | 0/62 |
| `Vairas.ChatBackend.Business/Interfaces/IModelAdapter.cs` | 0.0 | 0/1 |
| `Vairas.ChatBackend.Persistence/DataAccess/ChatDesignFactory.cs` | 0.0 | 0/4 |
| `Configuration/Options/ModelOptionsValidator.cs` | 45.45 | 5/11 |
| `Startup/StartupCommands.cs` | 45.45 | 5/11 |
| `Controllers/Sessions/SessionsController.cs` | 53.12 | 17/32 |
