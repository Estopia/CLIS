# ADR-0004: Azure Platform

## Status

Accepted.

## Context

The PRD identifies Microsoft Azure as the primary platform for future SaaS and dedicated customer deployments in Germany/the EU. Bootstrap must remain usable without cloud accounts, credentials, databases or provisioning.

## Decision

Prepare Azure Container Apps for API/Worker, ACR, SQL Database, Blob Storage, Service Bus, Key Vault, managed identities, Log Analytics/Application Insights and optional Health Data Services FHIR. Use separate workload identities and least-privilege access. Keep FHIR and runtime telemetry off initially. Web hosting is undecided; private networking, Front Door and caching are deferred design work.

Current authorisation is infrastructure code and local compilation only. Do not authenticate, inspect cloud accounts, create resources/Entra objects, deploy/what-if or publish containers. No deployed environment, usable identity or live integration is claimed.

## Consequences

Managed services reduce some future operating burden but introduce platform coupling, cost, regional constraints and identity/network complexity. Restricted defaults alone are not production connectivity. Real authentication, SQL contained-user grants, images, private routing, operations and cost approval remain separate gates. Azure service selection is not a residency, regulatory compliance or certification guarantee.
