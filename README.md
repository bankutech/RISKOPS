# RiskOps

![.NET](https://img.shields.io/badge/.NET-512BD4?style=flat-square&logo=dotnet&logoColor=white) ![React](https://img.shields.io/badge/React-20232A?style=flat-square&logo=react&logoColor=white)

**A property-risk and loss-prevention workspace that turns facility inspections, relative risk scoring, corrective actions and permit records into a connected engineering review.**

### Problem and approach

Risk observations often live in separate inspection sheets, asset lists and email threads. RiskOps models how those observations become structured risk records and follow-up actions without treating a risk score as an insurance-loss prediction. It organizes facilities, assets, inspections and impairments in one React workspace backed by layered .NET application code.

### Product walkthrough

![Interface screenshot](docs/screenshots/overview.png)

- **Facility and asset context.** The user guide describes searchable facility and asset tables with filter, sort and pagination state. Facility and asset entities provide the context for later observations.

- **Inspection workflow.** Inspection controllers and domain workflow code represent checklist-driven review. Inspection findings can be connected with risk and action records rather than left as isolated text.

- **Explainable scoring.** The domain engine calculates a relative 5×5 likelihood/severity score and returns a level, recommended SLA, configuration version and explanation. The score supports ordering observations, not prediction of monetary losses.

- **Corrective action management.** Separate action controllers and state machines represent the progress of remediation records, giving risks a follow-up workflow rather than only a dashboard status.

- **Impairments and review evidence.** Impairment workflows, audit logs, reports and analytics support an evidence-oriented review, with separate navigation based on the user guide.

### System Architecture

```mermaid
flowchart TD
    N0["React risk review workspace" ]
    N1["ASP.NET Core API controllers" ]
    N2["Application validation and workflow" ]
    N3["Domain scoring and state machines" ]
    N4["EF Core persistence and reports" ]
    N0 --> N1
    N1 --> N2
    N2 --> N3
    N3 --> N4
```

### Engineering decisions

Domain entities and deterministic scoring sit outside the API layer, keeping risk logic separate from HTTP presentation and persistence. The scoring result stores explanatory context and configuration version, enabling a review of why a risk was categorized as it was. The infrastructure layer contains persistence and reporting concerns; the user guide and screenshot evidence demonstrate the intended product interface.

### Evidence and project references

[Risk scoring engine](src/RiskOps.Domain/Services/RiskScoringEngine.cs) · [Architecture](docs/architecture.md) · [User guide](docs/USER_GUIDE.md) · [Database](docs/database.md) · [Testing](docs/testing.md). Additional interface views: [Risk detail](docs/screenshots/risk-detail.png), [Inspections](docs/screenshots/inspections.png), [Scoring preview](docs/screenshots/scoring-preview.png).

### Scope and next steps

Relative risk scoring is a prioritization aid, not a loss estimate, inspection certification or underwriting decision. Production property assessments require qualified professionals, trustworthy site data and independent validation.
