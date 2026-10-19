# CLIS Analyzer Simulator

This development-only console reports readiness and exits. It does not simulate
clinical results, connect to instruments or implement HL7/ASTM protocols.

From the repository root, using the pinned .NET SDK:

```sh
dotnet run --project backend/tools/Clis.AnalyzerSimulator
dotnet run --project backend/tools/Clis.AnalyzerSimulator -- --help
```

For a repository-local SDK, use `node scripts/dotnet.mjs` instead of `dotnet`.
Future Chemistry, Hematology, Coagulation, Immunoassay and Microbiology adapters
need explicit protocol contracts and synthetic fixtures before implementation.
None is implemented in this bootstrap.