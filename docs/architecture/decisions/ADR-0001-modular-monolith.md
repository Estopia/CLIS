# ADR-0001: Modular Monolith

## Status

Accepted.

## Context

CLIS has a broad future laboratory module catalogue, but bootstrap implements only a small System metadata slice. Independent services would introduce distributed transactions, deployment coordination and operational overhead before those boundaries are understood.

## Decision

Start with a .NET modular monolith, organised by explicit module ownership and Domain/Application/Infrastructure boundaries. Run API and Worker as separate hosts sharing the same application foundation. Domain has no project or infrastructure dependencies; Contracts remains independent. Add genuine modules as behaviour appears rather than empty folders for the full PRD catalogue.

## Consequences

Local development and refactoring remain straightforward, and architecture tests can enforce dependency direction. Shared deployment/release coordination and the risk of accidental cross-module coupling remain costs. Module ownership and future transaction boundaries need active review. Extract a service only for demonstrated operational or organisational need, with a new ADR; microservices and Kubernetes are not bootstrap scope.
