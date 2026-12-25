# RiskOps User Guide

## 1. Navigation & Command Palette
- Use the left sidebar to switch between **Overview**, **Analytics**, **Facilities**, **Assets**, **Inspections**, **Risks**, **Actions**, **Impairments**, **Reports**, and (for Administrators) **Audit Logs** and **Administration**.
- Press `Ctrl+K` (or `Cmd+K` on macOS) to open the **Command Palette** and jump to any route or search across entities.
- Toggle **Dark Mode** from the top bar; your preference is saved in `localStorage`.

## 2. Facilities & Assets
- **Facilities** and **Assets** support URL-synced search, filtering, sorting, and pagination.
- **Bulk CSV Asset Import**: Administrators, Risk Engineers, and Facility Managers can import assets in bulk via `POST /api/v1/assets/import` (with `?dryRun=true` for validation without committing). Required CSV columns: `FacilityCode`, `AssetTag`, `Name`, `Category`, `Criticality` (optional: `Status`, `Manufacturer`, `Model`, `SerialNumber`, `LocationWithinFacility`).

## 3. Inspections & Mobile Checklist
- Create inspections from reusable templates or ad-hoc items, with optional recurrence intervals.
- On viewports narrower than `768px`, the inspection checklist automatically switches from a data table to a **mobile card layout** for easier field entry.
- Unsaved checklist or form changes are protected by a `beforeunload` navigation guard.

## 4. Risk Findings, Corrective Actions & Red-Tag Impairments
- Raise risk findings directly from failed or observation-needed checklist items.
- Corrective actions support prerequisite dependencies (`dependsOnActionId`); dependent actions cannot be verified until their prerequisite is completed.
- **Red-Tag Impairment Permits** track fire-protection impairments, fire-watch assignments, overdue escalations, and restoration.

## 5. Reports & Audit Logs
- Export facility-scoped **Executive Summary PDFs**, **Inspection PDFs**, **Asset Maintenance PDFs**, and **Historical Comparison** (PDF/CSV) from **Reports**.
- Administrators can filter **Audit Logs** (URL-synced pagination, entity/action/date filters) and export redacted CSVs.
