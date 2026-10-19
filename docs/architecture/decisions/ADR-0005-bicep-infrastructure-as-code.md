# ADR-0005: Bicep Infrastructure as Code

## Status

Accepted.

## Context

The planned Azure platform needs reviewable, parameterised definitions for development, test, staging and production. Bootstrap must validate those definitions locally without cloud authentication, remote modules or resource changes.

## Decision

Use resource-group-scoped Bicep with ten local resource modules, stable resource API versions and four environment parameter examples. Compile the root, each module and parameter examples locally into ignored `.artifacts`. Keep required future identity/image values external; the local script supplies transient synthetic syntax fixtures only for parameter compilation. Inspect structured emitted templates for security invariants.

Do not add Terraform, deployment/what-if steps, directory extensions, account queries or registry publishing. Existing resource-group context, real identity grants, image supply and network access belong to a separately authorised deployment design.

## Consequences

Definitions can be reviewed and compiled without Azure credentials, but Bicep is Azure-specific and compiler/schema upgrades need maintenance. Compilation cannot prove permissions, capacity, resource-name availability, private access or deployability. Secure restricted defaults may be intentionally unusable before networking is designed. Passing compile/template checks is not an approval to deploy or a security certification.
