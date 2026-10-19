# Regulatory Evaluation Notes

**Not legal advice. Early Development. Synthetic data only. Not for clinical use.** CLIS has no certification, regulatory conformity, clinical validation or production-readiness claim.

Intended purpose, actual functionality, deployment context and commercial claims determine classification and obligations. A laboratory label alone neither establishes nor excludes medical-device status. Assess individual functions before commercial or clinical release, particularly interpretation, automated validation, diagnostic recommendations or patient-specific decision support. Keep potentially regulated functions identifiable rather than assuming the entire product shares one classification.

## Frameworks to Evaluate

| Framework                                                                      | Evaluation question, where applicable                                                                                   |
| ------------------------------------------------------------------------------ | ----------------------------------------------------------------------------------------------------------------------- |
| General Data Protection Regulation (GDPR)                                      | What legal bases, health-data conditions, rights, contracts, safeguards and assessments apply to the actual processing? |
| ISO/IEC 27001                                                                  | What information security management scope, risk treatment, evidence and operational controls are appropriate?          |
| ISO 27799                                                                      | Which health-information security controls apply to the intended environment?                                           |
| ISO 13485                                                                      | Is a medical-device quality management system required or appropriate for the assessed product/functions?               |
| IEC 62304                                                                      | Which medical-device software lifecycle processes apply if a function is in scope?                                      |
| ISO 14971                                                                      | What medical-device risk management applies to the intended purpose and hazards?                                        |
| IEC 82304-1                                                                    | Which health-software product safety and lifecycle considerations apply?                                                |
| Medical Device Regulation (MDR), Regulation (EU) 2017/745                      | Does the intended purpose bring any function into scope, and with what classification and evidence requirements?        |
| In Vitro Diagnostic Medical Device Regulation (IVDR), Regulation (EU) 2017/746 | Does any function qualify as in vitro diagnostic medical-device software, and what follows from that assessment?        |

These are evaluation candidates, not a declaration that every framework applies. Confirm applicable editions, harmonised status, national requirements and current regulator guidance with qualified specialists. No clinical, security or regulatory assurance can be inferred from an accepted ADR, passing unit tests, FHIR compatibility or an Azure service choice.

## Future Evidence

Before real data or clinical release, establish intended-purpose statements, a function inventory, classification rationale, risk and quality processes, traceability from requirements to verification, clinical/performance evaluation where required, operational controls and review ownership. Privacy work includes tenancy, DPIA/DPA evaluation, retention/deletion, incident handling and data residency; see the [security model](../security/security-model.md).

The [original PRD](../../CLIS-Product-and-Requirements.md) records the product ambition. The [bootstrap boundary](../product/README.md) deliberately excludes clinical implementation and deployment.
