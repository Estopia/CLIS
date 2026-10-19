# ADR-0003: .NET Backend and Solution Layout

## Status

Accepted.

## Context

The PRD provides an earlier conceptual monorepo tree with generic `apps`/`packages` entries. The controlling bootstrap specifies a concrete .NET solution layout and a dependency-free local startup. Retaining both layouts would duplicate ownership and obscure project references.

## Decision

Use .NET 10 LTS, ASP.NET Core, C#, REST/OpenAPI and built-in configuration, dependency injection and structured logging. Place the classic ten-project solution at `backend/CLIS.sln`: six libraries/hosts under `backend/src`, Analyzer Simulator under `backend/tools` and three xUnit projects under `backend/tests`. The pnpm workspace covers `apps/*` only.

This explicit bootstrap layout **supersedes the PRD's conceptual repository tree** without modifying the original PRD. API references Application, Infrastructure and Contracts; Worker references Application and Infrastructure; Infrastructure references Application and Domain; Application references Domain; Domain and Contracts remain independent. The initial simulator has no CLIS project dependency.

Prepare an empty EF Core SQL Server boundary, disabled by default. Bootstrap has no database entities, migrations, startup connection or clinical API. SDK selection follows root `global.json`; the wrapper prefers optional `.tools/dotnet` before `PATH`.

## Consequences

The solution is explicit, testable and independent of npm project conventions. Maintaining Node and .NET toolchains adds setup/CI cost, and the layered project structure requires reference guards. SQL-provider behaviour cannot be validated until a schema exists. SDK/package updates and any future layout changes require lockfile/configuration/documentation coordination, not silent PRD rewrites.
