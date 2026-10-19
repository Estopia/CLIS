# CLIS

## Cloud Laboratory Information System

### Product Requirements Document

**Version:** 0.1  
**Status:** Product Definition  
**Product Owner:** Estopia Engineering Ltd  
**Product Type:** Cloud Laboratory Information System  
**Primary Platform:** Microsoft Azure  
**Frontend:** React, TypeScript, IBM Carbon Design System  
**Initial Market:** Germany and European Union  
**Initial Deployment Model:** Cloud SaaS and dedicated customer deployment  
**Primary Language:** English internally, German and English user interface  
**FHIR Target:** HL7 FHIR R4

---

# 1. Product Vision

CLIS is a cloud based Laboratory Information System designed to manage the complete lifecycle of laboratory diagnostics.

The system shall cover:

1. Patient management
2. Order management
3. Specimen management
4. Preanalytics
5. Laboratory worklists
6. Analyzer connectivity
7. Result processing
8. Technical validation
9. Automated validation
10. Critical result management
11. Quality control
12. Clinical chemistry
13. Hematology
14. Coagulation
15. Immunology
16. Microbiology
17. Transfusion diagnostics
18. Reporting
19. HL7 and FHIR interoperability
20. Auditing
21. Administration
22. Analytics
23. Inventory and lot management
24. Multi laboratory operation
25. Cloud infrastructure management

CLIS should feel like professional laboratory software, not like a generic CRUD application with laboratory terminology added afterwards.

The defining advantage of CLIS shall be the combination of modern software architecture with workflows designed around real laboratory processes.

---

# 2. Product Goals

CLIS shall demonstrate that a modern LIS can provide a clean user experience while retaining the depth required for professional laboratory operation.

Primary goals:

1. Model the full laboratory workflow from order creation to final report.
2. Support realistic preanalytical, analytical and postanalytical processes.
3. Provide comprehensive traceability.
4. Support automated and manual validation.
5. Integrate laboratory analyzers and external systems.
6. Provide standards based interoperability.
7. Operate securely in Microsoft Azure.
8. Allow deployment through Infrastructure as Code.
9. Support multi laboratory organizations.
10. Provide configurable workflows instead of hard coded laboratory rules.
11. Support future commercial use.
12. Provide architecture capable of regulatory hardening.
13. Provide a first class developer API.
14. Provide a first class integration API.
15. Remain understandable for laboratory professionals.

---

# 3. Product Principles

## 3.1 Laboratory first

The software shall reflect actual laboratory processes.

The product shall not force laboratory workflows into generic business software concepts where laboratory specific concepts are required.

## 3.2 Traceability first

Relevant clinical and administrative changes must be traceable.

Historical values shall not silently disappear.

## 3.3 Configuration instead of customization

Customer specific behavior should primarily be implemented through configuration.

Examples:

1. Reference ranges
2. Test catalogs
3. Validation rules
4. Workplaces
5. Analyzer mappings
6. Order profiles
7. Critical limits
8. Permissions
9. Report templates
10. Specimen requirements

## 3.4 Standards first

Where established standards exist, CLIS should use them.

Preferred standards include:

1. HL7 FHIR
2. HL7 v2
3. LOINC
4. UCUM
5. SNOMED CT where licensing and use permit
6. ICD where applicable
7. OAuth 2.0
8. OpenID Connect

## 3.5 Secure by design

Security must be part of the architecture and not added after product development.

## 3.6 Automation with human control

Automation should reduce unnecessary laboratory work while maintaining transparent override and review mechanisms.

---

# 4. Intended Product Boundary

CLIS Core is initially positioned as laboratory workflow, information management and interoperability software.

Features involving direct clinical interpretation, diagnostic recommendations, autonomous medical decision making or patient specific risk predictions must remain separately identifiable.

Before commercial release, every function shall be assessed for its regulatory impact based on intended purpose, claims and actual behavior.

Potential future regulated functions should therefore be isolated from CLIS Core where possible.

Suggested product separation:

### CLIS Core

Laboratory workflow and information management.

### CLIS Connect

Interfaces, analyzer connectivity, FHIR and HL7 integration.

### CLIS QC

Laboratory quality control.

### CLIS Micro

Microbiology workflows.

### CLIS Blood

Transfusion diagnostics workflows.

### CLIS Clinical

Potential future clinical interpretation and decision support functions.

---

# 5. Primary Users

## 5.1 Medical Laboratory Technologist

Primary daily user.

Responsibilities include:

1. Specimen reception
2. Analyzer operation
3. Manual testing
4. Result review
5. Technical validation
6. Quality control
7. Specimen rejection
8. Comment entry
9. Repeat measurements
10. Troubleshooting

## 5.2 Senior Laboratory Technologist

Additional permissions:

1. Validation rule management
2. QC review
3. Result correction
4. Lot approval
5. Workflow supervision

## 5.3 Laboratory Physician

Responsibilities include:

1. Medical validation
2. Result interpretation
3. Report release
4. Critical result review
5. Corrected reports

## 5.4 Laboratory Administrator

Responsibilities include:

1. Test catalog configuration
2. Reference range configuration
3. Analyzer configuration
4. User management
5. Workflow configuration

## 5.5 Quality Manager

Responsibilities include:

1. QC monitoring
2. Lot monitoring
3. Nonconformities
4. Audit review
5. Quality reporting

## 5.6 IT Administrator

Responsibilities include:

1. Identity management
2. Integrations
3. System health
4. Security
5. Interface monitoring

## 5.7 Ordering Clinician

Restricted portal access:

1. Order tests
2. Review reports
3. Review patient history
4. Receive critical result notifications where permitted

## 5.8 Customer Administrator

For SaaS customers:

1. Organization settings
2. Billing information
3. User provisioning
4. Site management

---

# 6. Core Architecture

## 6.1 Frontend

Technology:

1. React
2. TypeScript
3. IBM Carbon Design System
4. TanStack Query or equivalent
5. React Hook Form or equivalent
6. Zod or equivalent runtime schema validation

Primary application:

`clis-web`

Optional future applications:

`clis-mobile`
`clis-admin`
`clis-patient`
`clis-ordering`

---

# 7. Backend Architecture

Recommended architecture:

**Modular Monolith first**

Potential modules:

```text
Identity
Organizations
Patients
Encounters
Orders
Specimens
Preanalytics
Worklists
Instruments
Results
ReferenceRanges
Validation
QualityControl
Microbiology
Hematology
Coagulation
BloodBank
Inventory
Reports
Notifications
Interoperability
FHIR
Audit
Analytics
Administration
```

Individual modules may later become separate services where operationally justified.

---

# 8. Azure Architecture

Recommended Azure services:

```text
Azure
│
├── Microsoft Entra ID
├── Azure Container Apps
├── Azure Container Registry
├── Azure SQL Database
├── Azure Service Bus
├── Azure Blob Storage
├── Azure Key Vault
├── Azure Health Data Services
│   └── FHIR Service
├── Azure Cache for Redis
├── Azure Application Insights
├── Azure Monitor
├── Log Analytics Workspace
├── Azure Front Door
├── Azure DNS
└── Private networking
```

Infrastructure shall be deployed using Bicep.

Environments:

```text
Development
Testing
Staging
Production
```

Commercial customer deployments may additionally use isolated subscriptions or resource groups.

---

# 9. Repository Structure

Recommended monorepo:

```text
clis/
│
├── apps/
│   ├── web/
│   ├── api/
│   ├── worker/
│   ├── analyzer-simulator/
│   └── docs/
│
├── packages/
│   ├── domain/
│   ├── contracts/
│   ├── fhir/
│   ├── validation-engine/
│   ├── ui/
│   └── test-utils/
│
├── infrastructure/
│   ├── bicep/
│   ├── environments/
│   └── scripts/
│
├── docs/
│   ├── architecture/
│   ├── requirements/
│   ├── validation/
│   ├── risks/
│   └── adr/
│
└── tests/
```

---

# 10. Functional Requirements

The following requirements define the initial complete product target.

# A. Identity and Access

### CLIS-REQ-001

The system shall authenticate users through Microsoft Entra ID.

### CLIS-REQ-002

The system shall support OpenID Connect authentication.

### CLIS-REQ-003

The system shall support role based access control.

### CLIS-REQ-004

Permissions shall be assignable independently of user roles.

### CLIS-REQ-005

The system shall support laboratory specific roles.

### CLIS-REQ-006

The system shall allow administrators to disable individual accounts.

### CLIS-REQ-007

The system shall terminate access after account deactivation.

### CLIS-REQ-008

The system shall display the currently active organization and laboratory.

### CLIS-REQ-009

Users may belong to multiple laboratories.

### CLIS-REQ-010

All security relevant authentication events shall be auditable.

---

# B. Organization and Multi Site Management

### CLIS-REQ-011

The system shall support multiple customer organizations.

### CLIS-REQ-012

Each organization may contain multiple laboratory sites.

### CLIS-REQ-013

Each laboratory may contain multiple departments.

### CLIS-REQ-014

Departments may contain multiple workplaces.

### CLIS-REQ-015

Analyzer devices shall belong to configurable workplaces.

### CLIS-REQ-016

Test availability may differ between laboratories.

### CLIS-REQ-017

Reference ranges may differ between laboratories.

### CLIS-REQ-018

Users shall only access organizations for which authorization exists.

---

# C. Patient Management

### CLIS-REQ-019

Users shall be able to create patient records.

### CLIS-REQ-020

Users shall be able to search patients by name.

### CLIS-REQ-021

Users shall be able to search patients by date of birth.

### CLIS-REQ-022

Users shall be able to search patients by external identifier.

### CLIS-REQ-023

The system shall support multiple patient identifiers.

### CLIS-REQ-024

The system shall detect potential duplicate patients.

### CLIS-REQ-025

Authorized users shall be able to merge duplicate patients.

### CLIS-REQ-026

Patient merges shall preserve historical identities.

### CLIS-REQ-027

Every patient merge shall generate an audit record.

### CLIS-REQ-028

The system shall display longitudinal laboratory history for a patient.

---

# D. Order Management

### CLIS-REQ-029

Users shall be able to create laboratory orders.

### CLIS-REQ-030

Orders shall support routine and urgent priority.

### CLIS-REQ-031

Orders shall contain one or more requested examinations.

### CLIS-REQ-032

Tests shall be selected from a configurable test catalog.

### CLIS-REQ-033

The system shall support predefined order profiles.

### CLIS-REQ-034

Order profiles may contain multiple tests.

### CLIS-REQ-035

Tests may automatically request additional specimen types.

### CLIS-REQ-036

Orders shall record the requesting clinician.

### CLIS-REQ-037

Orders shall record the requesting organization.

### CLIS-REQ-038

Orders shall record clinical information where provided.

### CLIS-REQ-039

Users shall be able to cancel individual ordered tests.

### CLIS-REQ-040

Users shall be able to cancel complete orders.

---

# E. Specimen Management

### CLIS-REQ-041

The system shall generate unique specimen identifiers.

### CLIS-REQ-042

Specimens shall support barcode representation.

### CLIS-REQ-043

One order may produce multiple specimens.

### CLIS-REQ-044

Specimen type shall be recorded.

### CLIS-REQ-045

Collection time shall be recorded.

### CLIS-REQ-046

Collector identity may be recorded.

### CLIS-REQ-047

Specimen receipt time shall be recorded.

### CLIS-REQ-048

Specimen status shall be visible.

### CLIS-REQ-049

The system shall support aliquots.

### CLIS-REQ-050

Aliquots shall preserve a relationship to the parent specimen.

### CLIS-REQ-051

Aliquots shall receive unique identifiers.

### CLIS-REQ-052

The system shall support specimen storage locations.

### CLIS-REQ-053

The system shall support specimen archival status.

### CLIS-REQ-054

The system shall support specimen disposal documentation.

---

# F. Preanalytics

### CLIS-REQ-055

Users shall be able to reject unsuitable specimens.

### CLIS-REQ-056

Rejection shall require a configurable reason.

### CLIS-REQ-057

The system shall support hemolysis flags.

### CLIS-REQ-058

The system shall support lipemia flags.

### CLIS-REQ-059

The system shall support icterus flags.

### CLIS-REQ-060

The system shall support clot detection documentation.

### CLIS-REQ-061

The system shall support insufficient volume documentation.

### CLIS-REQ-062

The system shall support incorrect container documentation.

### CLIS-REQ-063

The system shall calculate collection to reception time.

### CLIS-REQ-064

The system shall support configurable specimen stability rules.

---

# G. Analyzer and Instrument Management

### CLIS-REQ-065

The system shall maintain a registry of laboratory analyzers.

### CLIS-REQ-066

Each analyzer shall have a unique system identifier.

### CLIS-REQ-067

Analyzer status shall be displayed.

### CLIS-REQ-068

The system shall support bidirectional analyzer communication.

### CLIS-REQ-069

The system shall support host queries.

### CLIS-REQ-070

The system shall generate analyzer worklists.

### CLIS-REQ-071

Analyzer test codes shall map to CLIS test codes.

### CLIS-REQ-072

Analyzer units shall map to CLIS units.

### CLIS-REQ-073

Unknown analyzer codes shall be quarantined.

### CLIS-REQ-074

Instrument flags shall be stored with results.

### CLIS-REQ-075

Raw analyzer messages shall be available for authorized troubleshooting.

### CLIS-REQ-076

CLIS shall provide a simulated analyzer for development and demonstrations.

---

# H. Results

### CLIS-REQ-077

The system shall receive numeric results.

### CLIS-REQ-078

The system shall receive textual results.

### CLIS-REQ-079

The system shall support coded results.

### CLIS-REQ-080

The system shall support qualitative results.

### CLIS-REQ-081

The system shall preserve measurement units.

### CLIS-REQ-082

The system shall record analyzer source.

### CLIS-REQ-083

The system shall record measurement timestamp.

### CLIS-REQ-084

The system shall support manual result entry.

### CLIS-REQ-085

Manual entry shall record the responsible user.

### CLIS-REQ-086

The system shall support result comments.

### CLIS-REQ-087

The system shall support preliminary results.

### CLIS-REQ-088

The system shall support final results.

### CLIS-REQ-089

The system shall support corrected results.

### CLIS-REQ-090

Previous result versions shall remain accessible.

---

# I. Reference Ranges

### CLIS-REQ-091

Tests shall support configurable reference ranges.

### CLIS-REQ-092

Reference ranges may depend on age.

### CLIS-REQ-093

Reference ranges may depend on sex.

### CLIS-REQ-094

Reference ranges may depend on specimen type.

### CLIS-REQ-095

Reference ranges may depend on analyzer or method.

### CLIS-REQ-096

Reference ranges shall be versioned.

### CLIS-REQ-097

Historical results shall retain the range applicable at the time of result generation.

### CLIS-REQ-098

Results outside the reference range shall receive visible flags.

---

# J. Validation

### CLIS-REQ-099

The system shall support unvalidated results.

### CLIS-REQ-100

The system shall support technical validation.

### CLIS-REQ-101

The system shall support medical validation.

### CLIS-REQ-102

Validation shall record user identity.

### CLIS-REQ-103

Validation shall record timestamp.

### CLIS-REQ-104

The system shall support configurable autovalidation rules.

### CLIS-REQ-105

Autovalidation rules shall support numeric conditions.

### CLIS-REQ-106

Autovalidation rules shall support analyzer flags.

### CLIS-REQ-107

Autovalidation rules shall support preanalytical flags.

### CLIS-REQ-108

Autovalidation rules shall support patient history.

### CLIS-REQ-109

The system shall support configurable delta checks.

### CLIS-REQ-110

Every automatic validation decision shall be explainable.

---

# K. Critical Values and Reflex Testing

### CLIS-REQ-111

Tests shall support configurable critical limits.

### CLIS-REQ-112

Critical results shall generate visible alerts.

### CLIS-REQ-113

Critical alerts shall not disappear without documented resolution.

### CLIS-REQ-114

Users shall be able to document telephone notification.

### CLIS-REQ-115

The recipient of critical result notification shall be recorded.

### CLIS-REQ-116

Read back confirmation shall be recordable.

### CLIS-REQ-117

The system shall support configurable reflex testing.

### CLIS-REQ-118

Triggered reflex tests shall retain the rule responsible for their creation.

---

# L. Quality Control

### CLIS-REQ-119

The system shall manage QC materials.

### CLIS-REQ-120

QC materials shall support lot numbers.

### CLIS-REQ-121

QC target means shall be configurable.

### CLIS-REQ-122

QC standard deviations shall be configurable.

### CLIS-REQ-123

The system shall calculate QC deviation from the target mean.

### CLIS-REQ-124

The system shall generate Levey Jennings charts.

### CLIS-REQ-125

The system shall evaluate configurable Westgard rules.

### CLIS-REQ-126

QC violations shall generate alerts.

### CLIS-REQ-127

QC violations may block affected analyzer tests.

### CLIS-REQ-128

Users shall be able to document corrective actions.

### CLIS-REQ-129

QC decisions shall be auditable.

### CLIS-REQ-130

Historical QC data shall remain available for trend analysis.

---

# M. Microbiology

### CLIS-REQ-131

The system shall support microbiology specimens.

### CLIS-REQ-132

Users shall be able to document culture media.

### CLIS-REQ-133

Users shall be able to document organism growth.

### CLIS-REQ-134

Users shall be able to document colony morphology.

### CLIS-REQ-135

Users shall be able to document Gram stain findings.

### CLIS-REQ-136

Users shall be able to record organism identification.

### CLIS-REQ-137

The system shall support MALDI TOF identification data.

### CLIS-REQ-138

The system shall support antimicrobial susceptibility testing.

### CLIS-REQ-139

The system shall store minimum inhibitory concentration values.

### CLIS-REQ-140

The system shall support categorical susceptibility interpretations.

### CLIS-REQ-141

Interpretation rules shall be versioned.

### CLIS-REQ-142

The microbiology report shall support multiple organisms per specimen.

---

# N. Hematology

### CLIS-REQ-143

The system shall support complete blood count results.

### CLIS-REQ-144

The system shall support differential blood counts.

### CLIS-REQ-145

The system shall store hematology analyzer flags.

### CLIS-REQ-146

The system shall support manual differential results.

### CLIS-REQ-147

The system shall support smear review requests.

### CLIS-REQ-148

Users shall be able to record morphological findings.

### CLIS-REQ-149

The system shall support analyzer scattergram attachments.

### CLIS-REQ-150

Smear review criteria shall be configurable.

---

# O. Transfusion Diagnostics

### CLIS-REQ-151

The system shall support ABO blood group results.

### CLIS-REQ-152

The system shall support RhD results.

### CLIS-REQ-153

The system shall support Kell results.

### CLIS-REQ-154

The system shall support antibody screening.

### CLIS-REQ-155

The system shall support antibody identification documentation.

### CLIS-REQ-156

The system shall support direct antiglobulin test results.

### CLIS-REQ-157

The system shall support compatibility testing documentation.

### CLIS-REQ-158

Transfusion diagnostic corrections shall require enhanced audit documentation.

---

# P. Reports

### CLIS-REQ-159

The system shall generate laboratory reports.

### CLIS-REQ-160

Reports shall support PDF output.

### CLIS-REQ-161

Reports shall support configurable templates.

### CLIS-REQ-162

Reports shall include laboratory identification.

### CLIS-REQ-163

Reports shall display reference ranges.

### CLIS-REQ-164

Reports shall display appropriate abnormal flags.

### CLIS-REQ-165

Corrected reports shall identify that a correction occurred.

### CLIS-REQ-166

Historical report versions shall remain retrievable.

---

# Q. Interoperability

### CLIS-REQ-167

CLIS shall provide a documented REST API.

### CLIS-REQ-168

CLIS shall support HL7 FHIR R4 resources.

### CLIS-REQ-169

Patient data shall map to FHIR Patient.

### CLIS-REQ-170

Laboratory orders shall map to FHIR ServiceRequest.

### CLIS-REQ-171

Specimens shall map to FHIR Specimen.

### CLIS-REQ-172

Laboratory results shall map to FHIR Observation.

### CLIS-REQ-173

Laboratory reports shall map to FHIR DiagnosticReport.

### CLIS-REQ-174

Organizations shall map to FHIR Organization.

### CLIS-REQ-175

Healthcare professionals may map to FHIR Practitioner.

### CLIS-REQ-176

The system shall expose a CapabilityStatement where applicable.

### CLIS-REQ-177

The system shall support HL7 v2 integration through CLIS Connect.

### CLIS-REQ-178

Interface messages shall have observable processing states and error queues.

---

# R. Audit and Security

### CLIS-REQ-179

The system shall maintain an immutable logical audit trail for relevant events.

### CLIS-REQ-180

Audit events shall contain actor identity.

### CLIS-REQ-181

Audit events shall contain timestamps.

### CLIS-REQ-182

Audit events shall identify affected entities.

### CLIS-REQ-183

Changes shall preserve old and new values where appropriate.

### CLIS-REQ-184

Production secrets shall not be stored in source code.

### CLIS-REQ-185

Application secrets shall use Azure Key Vault.

### CLIS-REQ-186

Azure workloads shall use managed identities where possible.

### CLIS-REQ-187

All external application traffic shall use encrypted transport.

### CLIS-REQ-188

Security relevant application activity shall be centrally observable.

---

# S. Administration and Analytics

### CLIS-REQ-189

Administrators shall manage test catalogs.

### CLIS-REQ-190

Administrators shall configure specimen requirements.

### CLIS-REQ-191

Administrators shall configure workplaces.

### CLIS-REQ-192

Administrators shall configure analyzer mappings.

### CLIS-REQ-193

Administrators shall manage validation rules.

### CLIS-REQ-194

Administrators shall manage critical limits.

### CLIS-REQ-195

The system shall provide turnaround time analytics.

### CLIS-REQ-196

The system shall provide laboratory workload analytics.

---

# T. Deployment and Reliability

### CLIS-REQ-197

Azure infrastructure shall be reproducibly deployable using Bicep.

### CLIS-REQ-198

Database schema changes shall use version controlled migrations.

### CLIS-REQ-199

Production deployments shall pass automated tests before release.

### CLIS-REQ-200

Production deployments shall support a documented rollback procedure.

---

# 11. Extended Feature Backlog

The following capabilities are not mandatory for the first usable release, but should be anticipated by the architecture.

## 11.1 Advanced order logic

1. Duplicate order detection
2. Minimum retest intervals
3. Standing orders
4. Scheduled orders
5. Recurring orders
6. External laboratory referrals
7. Add on tests
8. Cancellation reasons
9. Order approval workflows
10. Electronic order entry portal

## 11.2 Advanced specimen logistics

1. Rack management
2. Sample routing
3. Archive management
4. Freezer location tracking
5. Plate mapping
6. Tube type validation
7. Automatic aliquot planning
8. Transport tracking
9. Courier integration
10. Chain of custody

## 11.3 Advanced result processing

1. Calculated tests
2. Formula versioning
3. Derived results
4. Unit conversion
5. Measurement uncertainty
6. Result dependencies
7. Reflex testing
8. Repeat measurement logic
9. Dilution workflows
10. Result suppression rules

## 11.4 Clinical chemistry

1. Serum indices
2. Calibration status
3. Repeat rules
4. Dilution rules
5. Measurement range checking
6. Linear range checking
7. Method dependent ranges
8. Analyzer comparison
9. Reagent lot traceability
10. Calibration history

## 11.5 Coagulation

1. PT
2. INR
3. aPTT
4. Fibrinogen
5. D dimer
6. Mixing tests
7. Factor testing
8. Anticoagulation specific ranges
9. Coagulation analyzer flags
10. Clot curve attachment

## 11.6 Immunology

1. Quantitative immunoassays
2. Qualitative immunoassays
3. Borderline zones
4. Titer results
5. Immunofluorescence patterns
6. Pattern classification
7. Image attachments
8. Confirmation workflows

## 11.7 Molecular diagnostics

Potential later module:

1. PCR runs
2. Targets
3. Ct values
4. Controls
5. Batch release
6. Variant results
7. Sequence files
8. Molecular report templates

---

# 12. Analyzer Simulator

CLIS shall include a separate analyzer simulator.

Purpose:

1. Development
2. Automated testing
3. Demonstration
4. Training
5. Performance testing

Supported simulated devices:

1. Chemistry analyzer
2. Hematology analyzer
3. Coagulation analyzer
4. Immunoassay analyzer
5. Microbiology identification system

Example workflow:

```text
CLIS Order
↓
Specimen Barcode
↓
Analyzer Host Query
↓
CLIS Work Order
↓
Analyzer Measurement
↓
Result Transmission
↓
Rule Engine
↓
Validation
↓
Report
```

Simulator configuration:

```text
Throughput
Error frequency
Critical result frequency
Hemolysis frequency
Instrument flags
QC failure frequency
Result distributions
Network latency
Message corruption simulation
```

This component should become one of the primary CLIS demonstration tools.

---

# 13. Validation Rule Engine

The validation engine should be developed as a dedicated domain module.

Example rule:

```text
Rule: K_AUTO_001

Test:
Potassium

Conditions:

Result >= 3.5 mmol/L
Result <= 5.1 mmol/L
HemolysisIndex < 100
AnalyzerFlags = none
DeltaPercent < 20
QCStatus = valid

Action:

TechnicalValidation = automatic
```

Rules shall have:

1. Unique identifier
2. Name
3. Description
4. Version
5. Effective date
6. Status
7. Conditions
8. Actions
9. Created by
10. Approved by
11. Change history

Rule execution shall generate an explanation.

Example:

```text
Rule K_AUTO_001

Result: FAIL

Reason:
Delta check exceeded threshold.

Current result:
4.9 mmol/L

Previous result:
3.6 mmol/L

Delta:
36.1 percent

Action:
Manual review required
```

---

# 14. QC Engine

CLIS QC shall provide:

1. Control materials
2. Control levels
3. Lots
4. Target values
5. Standard deviations
6. Measurement history
7. Levey Jennings visualization
8. Westgard evaluation
9. Analyzer specific QC
10. Test specific QC
11. Run acceptance
12. Run rejection
13. Corrective action documentation
14. Review workflows
15. Trend detection

Potential Westgard rules:

```text
1 2s
1 3s
2 2s
R 4s
4 1s
10x
```

Rules shall be configurable.

---

# 15. Core Data Model

Major entities:

```text
Tenant
Organization
Laboratory
Department
Workplace

User
Role
Permission

Patient
PatientIdentifier
Encounter

Order
OrderItem
OrderProfile

Specimen
SpecimenType
Aliquot
SpecimenEvent
SpecimenRejection

Test
TestMethod
TestCode
Panel
Unit
ReferenceRange

Analyzer
AnalyzerTestMapping
AnalyzerMessage
AnalyzerStatus

Result
ResultVersion
ResultFlag
ResultComment

Validation
ValidationRule
ValidationExecution

CriticalLimit
CriticalNotification

QcMaterial
QcLot
QcResult
QcRule
QcViolation

Reagent
ReagentLot
Calibration

MicrobiologyCulture
CultureMedium
Organism
Identification
SusceptibilityResult

BloodGroupResult
AntibodyScreen
AntibodyIdentification
CompatibilityTest

Report
ReportVersion

AuditEvent

IntegrationEndpoint
IntegrationMessage
IntegrationError

Notification
```

---

# 16. Event Model

Important business events should be represented explicitly.

Examples:

```text
PatientCreated
PatientMerged

OrderCreated
OrderCancelled

SpecimenCollected
SpecimenReceived
SpecimenRejected
SpecimenAliquoted

AnalyzerQueryReceived
AnalyzerWorkOrderCreated
AnalyzerResultReceived

ResultCreated
ResultChanged
ResultFlagged

CriticalResultDetected

ValidationRequested
ResultAutomaticallyValidated
ResultTechnicallyValidated
ResultMedicallyValidated

QcResultReceived
QcRuleViolated
AnalyzerBlocked

ReportCreated
ReportReleased
ReportCorrected
```

Events may be published through Azure Service Bus when asynchronous processing is required.

---

# 17. API Design

Base concept:

```text
/api/v1/patients
/api/v1/orders
/api/v1/specimens
/api/v1/results
/api/v1/qc
/api/v1/instruments
/api/v1/reports
/api/v1/admin
```

API requirements:

1. OpenAPI documentation
2. Versioned API
3. Consistent error format
4. Correlation IDs
5. Pagination
6. Filtering
7. Sorting
8. Rate limiting
9. Authorization
10. Idempotency where required

Example error:

```json
{
  "type": "https://clis.example/errors/specimen-not-found",
  "title": "Specimen not found",
  "status": 404,
  "traceId": "01HQ..."
}
```

---

# 18. FHIR Model

Initial FHIR mappings:

```text
CLIS                    FHIR

Patient                 Patient
Encounter               Encounter
Clinician               Practitioner
Organization            Organization
Order                   ServiceRequest
Specimen                Specimen
Result                   Observation
Report                   DiagnosticReport
```

FHIR storage should remain separate from the internal CLIS transactional model.

CLIS SQL shall remain the authoritative source for internal workflow state where appropriate.

FHIR shall provide standards based representation and interoperability.

---

# 19. HL7 v2 Integration

CLIS Connect should later support common laboratory message patterns.

Potential examples:

```text
ADT
ORM
ORU
ACK
```

Interface processing should provide:

1. Raw message storage
2. Parsed message representation
3. Processing state
4. Retry mechanism
5. Dead letter handling
6. Manual replay
7. Mapping configuration
8. Error details
9. Message correlation
10. Audit history

---

# 20. User Interface

Carbon Design System shall define the primary visual language.

Main navigation:

```text
Dashboard
Patients
Orders
Specimens
Worklists
Results
Validation
Quality Control
Microbiology
Blood Bank
Analyzers
Inventory
Reports
Analytics
Administration
```

---

# 21. Dashboard

Suggested laboratory dashboard widgets:

1. Samples received today
2. Pending samples
3. STAT samples
4. Samples waiting for validation
5. Critical results
6. Analyzer status
7. QC warnings
8. Turnaround time
9. Rejected specimens
10. Workload by department

The dashboard should be operational rather than decorative.

---

# 22. Global Search

A global search function shall allow searching:

```text
Patients
Orders
Specimens
Results
Reports
Analyzers
```

Example search:

```text
00018432
```

Possible matches:

```text
Order 00018432
Specimen 00018432-S01
Patient external ID 00018432
```

Keyboard access should be supported.

---

# 23. Result Workspace

The result workspace should become one of the strongest CLIS screens.

Suggested layout:

```text
Patient header

Order information

Specimen information

Result table

Current result
Previous result
Reference range
Delta
Flags
Analyzer
QC status

Patient history

Validation panel

Comments

Audit history
```

A technologist should be able to understand why a result requires manual review without switching through multiple pages.

---

# 24. Microbiology Workspace

Suggested layout:

```text
Specimen
│
├── Direct examination
├── Gram stain
├── Culture
│   ├── Medium
│   ├── Growth
│   └── Colony
│
├── Identification
│   ├── Biochemical
│   └── MALDI TOF
│
└── Susceptibility
    ├── MIC
    ├── Interpretation
    └── Resistance markers
```

Timeline based visualization is preferred.

---

# 25. Quality Control Interface

QC interface:

```text
Analyzer
Test
Control Level
Lot

Levey Jennings Chart

Current value
Mean
SD
CV

Westgard status

Corrective actions

Historical events
```

The user should be able to click any point in the chart and view:

1. Timestamp
2. Result
3. Lot
4. Analyzer
5. Reagent lot
6. Operator
7. Rule evaluation

---

# 26. Inventory and Lot Tracking

Future inventory module:

1. Reagent registration
2. Lot tracking
3. Expiration dates
4. Storage location
5. Analyzer association
6. Calibration association
7. QC association
8. Result traceability
9. Consumption tracking
10. Low stock warning

A result should ultimately be traceable to:

```text
Result
↓
Analyzer
↓
Reagent lot
↓
Calibration
↓
QC status
```

---

# 27. Audit Trail

Audit events should include:

```text
Event ID
Timestamp
User
Session
Organization
Action
Entity type
Entity ID
Previous state
New state
Reason
Correlation ID
```

Important events include:

```text
LOGIN
LOGOUT
PATIENT_CREATE
PATIENT_EDIT
PATIENT_MERGE
ORDER_CREATE
ORDER_CANCEL
SPECIMEN_RECEIVE
SPECIMEN_REJECT
RESULT_CREATE
RESULT_EDIT
RESULT_VALIDATE
RESULT_CORRECT
REPORT_RELEASE
RULE_CHANGE
USER_ROLE_CHANGE
```

Audit data shall not be modifiable through normal application functions.

---

# 28. Security Architecture

Security controls should include:

1. Microsoft Entra ID
2. Multifactor authentication where configured
3. Role based access control
4. Least privilege
5. Managed identities
6. Azure Key Vault
7. Encryption at rest
8. TLS
9. Secret scanning
10. Dependency scanning
11. Static application security testing
12. Dynamic application security testing
13. Security headers
14. Central logging
15. Rate limiting
16. Login monitoring
17. Audit logging
18. Environment isolation
19. Network segmentation
20. Private endpoints for commercial environments where practical

---

# 29. Privacy

Development and demonstration environments shall use synthetic patient data.

Real patient data shall never be placed in public demo environments.

Commercial readiness should include:

1. Data processing agreements
2. Retention concepts
3. Deletion concepts
4. Access controls
5. Data export
6. Data residency configuration
7. Privacy documentation
8. Processor and subprocessor documentation

---

# 30. Reliability Targets

Portfolio environment targets may be relaxed.

Commercial production target:

```text
Availability target:
99.9 percent or higher

RPO target:
15 minutes or lower

RTO target:
2 hours or lower
```

Final commercial values shall depend on contracted service level agreements and architecture.

---

# 31. Observability

Every request should include a correlation identifier.

CLIS shall monitor:

1. API response time
2. API error rate
3. Database health
4. Queue depth
5. Message processing failures
6. Analyzer connectivity
7. FHIR failures
8. Authentication errors
9. Background jobs
10. Application exceptions

Recommended platform:

```text
Azure Monitor
Application Insights
Log Analytics
```

---

# 32. Infrastructure as Code

All infrastructure should be stored inside the repository.

Example:

```text
infrastructure/
│
├── main.bicep
├── modules/
│   ├── container-app.bicep
│   ├── database.bicep
│   ├── keyvault.bicep
│   ├── monitoring.bicep
│   ├── servicebus.bicep
│   └── health-data.bicep
│
└── environments/
    ├── dev.bicepparam
    ├── test.bicepparam
    ├── staging.bicepparam
    └── prod.bicepparam
```

Infrastructure deployment should be possible using CI/CD.

---

# 33. CI/CD

Recommended pipeline:

```text
Pull Request
↓
Lint
↓
Unit Tests
↓
Integration Tests
↓
Security Checks
↓
Build
↓
Container Build
↓
Deploy Test
↓
End to End Tests
↓
Approval
↓
Deploy Production
```

Database migrations must run through controlled deployment processes.

---

# 34. Testing Strategy

CLIS shall have multiple testing layers.

## Unit tests

Domain logic.

Examples:

```text
Reference range selection
Delta calculation
Validation rules
Critical limits
Westgard rules
```

## Integration tests

Examples:

```text
Database
Service Bus
FHIR
Authentication
Analyzer interfaces
```

## End to end tests

Example:

```text
Create patient
↓
Create order
↓
Receive specimen
↓
Analyzer result
↓
Autovalidation
↓
Release report
```

## Regression tests

Critical laboratory workflows must remain covered automatically.

---

# 35. Documentation Strategy

Documentation should live with the source code.

Required documentation types:

1. Product requirements
2. Software requirements
3. Architecture documentation
4. Architecture decision records
5. API documentation
6. Database documentation
7. Deployment documentation
8. Security documentation
9. User documentation
10. Validation documentation
11. Test evidence
12. Risk documentation

---

# 36. Requirements Traceability

Each significant requirement should eventually map to implementation and testing.

Example:

```text
CLIS-REQ-109
Delta checks

↓ implemented by

ValidationEngine.DeltaCheck

↓ tested by

CLIS-TEST-0217
CLIS-TEST-0218
CLIS-TEST-0219
```

A traceability matrix should eventually be generated automatically.

---

# 37. Risk Register

Even before any formal medical device classification, CLIS should maintain a software and clinical workflow risk register.

Example:

```text
CLIS-RISK-001

Hazard:
Incorrect reference range

Cause:
Incorrect configuration

Potential effect:
Abnormal result displayed as normal

Controls:
Reference range versioning
Configuration validation
Approval workflow
Automated tests
Audit trail
```

Other initial risks:

1. Patient misidentification
2. Specimen misidentification
3. Incorrect unit mapping
4. Analyzer mapping error
5. Duplicate result transmission
6. Missing critical result notification
7. Incorrect delta comparison
8. Incorrect QC state
9. Unauthorized data access
10. Failed interface message
11. Incorrect report correction
12. Time synchronization failure
13. Duplicate patients
14. Configuration error
15. Failed backups

---

# 38. Commercial Architecture

CLIS should support two deployment models.

## SaaS

```text
Estopia managed
Multi tenant application
Customer isolated logically
Central updates
Subscription pricing
```

## Dedicated

```text
Dedicated Azure environment
Customer specific deployment
Optional customer subscription
Custom networking
Custom identity
Custom interfaces
```

Larger hospitals may prefer dedicated environments.

---

# 39. Licensing Concept

Potential product structure:

```text
CLIS Core
CLIS Connect
CLIS QC
CLIS Micro
CLIS Blood
CLIS Analytics
```

Potential licensing dimensions:

1. Number of laboratories
2. Number of users
3. Number of analyzers
4. Number of orders
5. Interface modules
6. Premium support
7. Dedicated hosting

Pricing shall not be fixed until real customer discovery has been completed.

---

# 40. Regulatory and Quality Roadmap

Commercial launch requires a separate legal and regulatory assessment.

Potential standards and frameworks to evaluate:

1. GDPR
2. UK GDPR where applicable
3. ISO/IEC 27001
4. ISO 27799
5. ISO 13485 if applicable
6. IEC 62304 if applicable
7. ISO 14971 if applicable
8. IEC 82304-1 where applicable
9. MDR
10. IVDR
11. MDCG software guidance

No certification claim shall be made until certification has actually been completed.

---

# 41. Commercial Quality System Preparation

Even before formal certification, development should include:

1. Controlled requirements
2. Controlled releases
3. Code review
4. Test evidence
5. Change history
6. Risk tracking
7. Issue tracking
8. Security vulnerability tracking
9. Release notes
10. Architecture decisions
11. Supplier tracking
12. Incident management

This minimizes later rework.

---

# 42. Demo Environment

CLIS should have a publicly accessible demonstration environment containing synthetic data.

Example organization:

**St. Example University Hospital**

Departments:

```text
Clinical Chemistry
Hematology
Coagulation
Immunology
Microbiology
Blood Bank
```

Synthetic patient population:

At least 500 patients.

Synthetic history:

At least 12 months.

Demo workload:

At least 100,000 historical results.

This allows charts, trends and search functions to feel realistic.

---

# 43. Demo Scenario

The flagship demonstration should tell a complete story.

Example:

### Patient

Max Mustermann  
54 years

### Emergency order

```text
CBC
CRP
Creatinine
Sodium
Potassium
Troponin
```

### Workflow

```text
Order created

Specimens generated

EDTA received
Serum received

Analyzer simulator queries barcode

Work order transmitted

Analyzer sends results

Potassium:
7.1 mmol/L

CLIS detects critical value

Autovalidation blocked

Technologist reviews result

Repeat measurement requested

Repeat:
7.0 mmol/L

Technologist validates result

Critical notification workflow starts

Physician notified

Read back documented

Final report released

FHIR DiagnosticReport generated

Audit trail complete
```

This single demo would showcase:

1. Ordering
2. Specimen tracking
3. Analyzer communication
4. Critical values
5. Repeat testing
6. Validation
7. Notifications
8. Reporting
9. FHIR
10. Audit trail

---

# 44. Product Roadmap

## v0.1 Foundation

Goal:

Application skeleton and infrastructure.

Features:

1. Monorepo
2. React application
3. Carbon Design System
4. Backend
5. Azure SQL
6. Entra authentication
7. Bicep infrastructure
8. CI pipeline
9. Basic auditing

---

## v0.2 Patients and Orders

Features:

1. Patients
2. Patient search
3. Orders
4. Test catalog
5. Order profiles
6. Specimens
7. Barcode generation

First complete manual workflow becomes possible.

---

## v0.3 Laboratory Workflow

Features:

1. Specimen reception
2. Worklists
3. Results
4. Reference ranges
5. Flags
6. Manual validation
7. Reports

CLIS becomes usable as a basic LIS prototype.

---

## v0.4 Validation and QC

Features:

1. Delta checks
2. Critical limits
3. Validation rule engine
4. Autovalidation
5. QC
6. Levey Jennings
7. Westgard
8. Corrective actions

This release should make CLIS substantially more impressive than common portfolio projects.

---

## v0.5 Analyzer Integration

Features:

1. Analyzer simulator
2. Host query
3. Work order transmission
4. Result transmission
5. Analyzer mapping
6. Error queues
7. Analyzer monitoring

This becomes the primary technical demo release.

---

## v0.6 Interoperability

Features:

1. FHIR Patient
2. FHIR ServiceRequest
3. FHIR Specimen
4. FHIR Observation
5. FHIR DiagnosticReport
6. Azure Health Data Services
7. HL7 integration foundation

At this point CLIS becomes a serious Healthcare IT portfolio project.

---

## v0.7 Specialist Modules

Features:

1. Hematology
2. Coagulation
3. Microbiology
4. Advanced QC
5. Inventory
6. Reagent lots

---

## v0.8 Blood Bank and Advanced Workflows

Features:

1. Blood grouping
2. Antibody screening
3. Compatibility testing
4. Advanced result correction
5. Advanced audit requirements

This module should remain optional for commercial pilots until its risk profile and regulatory implications have been assessed in detail.

---

## v0.9 Commercial Hardening

Features:

1. Penetration testing
2. Performance testing
3. Backup testing
4. Disaster recovery
5. Tenant isolation testing
6. Security review
7. Documentation completion
8. Data protection documentation
9. Operational runbooks
10. Customer onboarding
11. Support processes
12. Monitoring dashboards

---

## v1.0 Commercial Pilot

Target:

A controlled pilot with a real laboratory or non clinical laboratory environment.

Requirements:

1. Defined intended purpose
2. Legal review
3. Security review
4. Privacy review
5. Support processes
6. Backup plan
7. Incident response
8. User documentation
9. Administrator documentation
10. Validation evidence
11. Customer agreement
12. Defined SLA

---

# 45. Success Metrics

Portfolio success:

1. Complete end to end laboratory workflow.
2. Public demo.
3. Professional documentation.
4. Automated tests.
5. Real Azure deployment.
6. Real FHIR integration.
7. Simulated analyzer integration.
8. Full audit trail.
9. High quality user interface.
10. Recruiters can understand the product within five minutes.

Commercial readiness indicators:

1. Pilot customer interest.
2. Interface successfully integrated with third party system.
3. Stable deployment pipeline.
4. Security assessment completed.
5. Formal quality processes established.
6. Support processes established.
7. Regulatory classification assessed.
8. First commercial pilot completed.

---

# 46. Definition of Impressive

CLIS is not considered complete simply because users can create patients and enter laboratory values.

The project should create the impression that the developer understands:

```text
Laboratory medicine
Software architecture
Cloud infrastructure
Healthcare interoperability
Information security
Quality management
Product development
Software testing
Requirements engineering
User experience
```

The target reaction from a Healthcare IT employer should be:

> This person did not simply build a laboratory themed CRUD application. They understand how a laboratory actually operates.

The target reaction from a potential customer should eventually be:

> This looks like a serious modern laboratory information platform.

---

# 47. Long Term Vision

Potential future ecosystem:

```text
CLIS Platform
│
├── CLIS Core
│
├── CLIS Connect
│
├── CLIS QC
│
├── CLIS Micro
│
├── CLIS Blood
│
├── CLIS Analytics
│
├── CLIS Mobile
│
├── CLIS API
└── CLIS Cloud
```

Potential future capabilities:

1. Multi site laboratory networks
2. Central laboratory management
3. Reference laboratory workflows
4. External order portal
5. Patient result portal
6. Mobile specimen collection
7. Digital pathology integration
8. Molecular diagnostics
9. Advanced operational analytics
10. Capacity planning
11. Predictive maintenance
12. Secure AI assisted workflow functions

Any AI based clinical function must remain separately governed and assessed before production use.

---

# 48. Immediate Development Priority

The first implementation phase should not begin with microbiology, AI or advanced analytics.

Recommended first vertical slice:

```text
Login
↓
Patient
↓
Laboratory Order
↓
Specimen
↓
Barcode
↓
Analyzer Simulator
↓
Result
↓
Reference Range
↓
Validation
↓
Report
↓
FHIR
↓
Audit Trail
```

Once this workflow works perfectly, additional laboratory disciplines can be layered onto the same platform.

This vertical slice becomes the architectural proof that CLIS works as a real Laboratory Information System rather than a collection of disconnected screens.

---

# 49. First Milestone Definition

**CLIS Milestone 1: First Result**

Milestone is reached when the following scenario can be completed:

1. User signs in through Microsoft Entra ID.
2. User creates a synthetic patient.
3. User creates a chemistry order.
4. CLIS generates a serum specimen.
5. CLIS generates a barcode.
6. Specimen is marked as received.
7. Analyzer simulator queries the barcode.
8. CLIS returns the requested tests.
9. Simulator generates results.
10. Results arrive asynchronously.
11. CLIS assigns reference ranges.
12. CLIS evaluates flags.
13. CLIS executes validation rules.
14. User reviews the result.
15. User validates the result.
16. CLIS generates a laboratory report.
17. CLIS creates corresponding FHIR resources.
18. Every relevant action appears in the audit trail.

This should be completed before expanding significantly into additional modules.

---

# 50. Product Statement

**CLIS is a cloud Laboratory Information System designed around real laboratory workflows, standards based interoperability and modern cloud infrastructure. It manages the diagnostic process from laboratory order and specimen collection through analyzer processing, validation, quality control and final reporting.**