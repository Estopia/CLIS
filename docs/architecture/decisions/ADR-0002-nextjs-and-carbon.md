# ADR-0002: Next.js and Carbon

## Status

Accepted.

## Context

The PRD selects React, TypeScript and IBM Carbon for a professional laboratory interface. Bootstrap needs consistent accessible interaction patterns, explicit module routes and a reproducible toolchain without introducing competing styling systems.

## Decision

Use stable Next.js App Router and React, strict TypeScript, IBM Carbon React/icons, Sass and locally served IBM Plex assets. Use Node.js 24.x and the exact root pnpm `packageManager` version. Keep routes as Server Components where possible and place interactive Carbon navigation behind a small client boundary. Centralise HTTP handling in the API client. Do not introduce Tailwind or a competing component framework without an accepted ADR.

## Consequences

Carbon supplies a coherent shell and interaction vocabulary, but does not guarantee accessibility without verification. Sass/build integration, client-boundary compatibility and Carbon upgrades need tests; larger client bundles are a trade-off. The English-only bootstrap does not implement German localisation. Web hosting and authentication remain separate decisions; this ADR does not authorise a deployment or add product analytics.
