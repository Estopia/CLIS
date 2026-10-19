# Product and Bootstrap Scope

The preserved [CLIS Product and Requirements document](../../CLIS-Product-and-Requirements.md) is the original product definition, version 0.1, owned by Estopia Engineering Ltd. It describes the intended laboratory information system for Germany and the European Union. It is not evidence that its requirements are implemented.

## Current Boundary

The authorised bootstrap establishes a reproducible local toolchain, a Next.js/Carbon navigation shell, a small .NET System metadata slice, runnable API/Worker/Analyzer Simulator hosts, local-only Bicep definitions, tests and maintenance workflows. Dashboard counts are static placeholders, not clinical indicators.

The bootstrap UI is **English only**. German localisation is future work; a bilingual interface is not claimed. Product/module identifiers retain the original spelling where they are part of a contract.

There are no implemented Patient, Order or Specimen domains, barcode workflow, SQL schema/migrations, real authentication, analyser protocol, result processing, reference-range logic, validation engine, report generation, Service Bus integration or FHIR synchronisation. No real patient data may be processed, and no Azure resource creation or modification is authorised.

## Next Milestone

The proposed next milestone is **First Result**: Patient -> Order -> Specimen -> Barcode -> Analyzer Simulator -> Result -> Reference Range -> Validation -> Report -> FHIR -> Audit Trail. This is a planning direction, not work completed or permission to implement it. The parent integration task owns the further implementation plan after bootstrap validation.

The explicit bootstrap backend layout supersedes the PRD's earlier conceptual repository tree without changing that source document; see [ADR-0003](../architecture/decisions/ADR-0003-dotnet-backend.md). [Architecture](../architecture/overview.md), [security](../security/security-model.md) and [regulatory notes](../compliance/regulatory-notes.md) define the present technical and evaluation boundaries. Not for clinical use.
