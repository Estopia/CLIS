# ADR-0006: FHIR as Interoperability Model

## Status

Accepted.

## Context

CLIS targets HL7 FHIR R4 exchange while needing laboratory-specific workflow, traceability and relational transactions. Treating exchange resources as the entire internal model would couple application rules and persistence to external representation choices.

## Decision

Use Azure SQL as the planned primary application store and FHIR R4 as the interoperability model. Keep internal domain/application contracts separate from FHIR mappings and external identifiers. An optional Azure Health Data Services FHIR definition is disabled in initial examples. Do not implement clinical resources, synchronisation or FHIR authorisation in bootstrap.

## Consequences

Internal modelling can reflect laboratory workflows without abandoning standards-based exchange. Separate models introduce mapping, versioning, reconciliation and potential consistency work; FHIR conformance, terminology use and identifier lifecycle need explicit future tests. FHIR service availability does not establish correct mappings, patient matching, clinical safety or regulatory compliance. FHIR is not a replacement for SQL, audit history or tenant authorisation.
