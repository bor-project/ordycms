# Content API integration tests

Initialize a disposable PostgreSQL 16+ database with the current `OrdyCMS.Data` initial migration and set `ORDYCMS_TEST_CONNECTION`.

```powershell
$env:ORDYCMS_TEST_CONNECTION = 'Host=localhost;Port=5432;Database=ordycms_test;Username=ordycms;Password=<password>'
dotnet run --project src/server/tests/OrdyCMS.Content.Api.IntegrationTests
```

```bash
export ORDYCMS_TEST_CONNECTION='Host=localhost;Port=5432;Database=ordycms_test;Username=ordycms;Password=<password>'
dotnet run --project src/server/tests/OrdyCMS.Content.Api.IntegrationTests
```

The executable creates schema fixtures and starts Kestrel in the same process on an available loopback port. It uses the application's module registration, HTTP serialization, request limits, endpoints, and error filter. The host is stopped and disposed after the checks.

Checks cover schema membership, constraints and ordered enumerations; exact primitive JSON values under `ru-RU`; keyset pagination; logical and JSON depth limits; path copying and shared ancestors; restoration without new values; rollback of invalid requests; value ownership; concurrent expected-version checks; and explicit activation and deselection history.

The fixtures use real commits and remain in the disposable database. The executable has a two-minute timeout.
