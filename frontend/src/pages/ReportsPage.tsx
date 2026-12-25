import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Download, FileText } from 'lucide-react';
import { apiRequest, buildQuery, downloadAuthorizedFile } from '../api/client';
import { useToast } from '../components/ToastContext';
import { ErrorBanner, LoadingState } from '../components/UiPrimitives';
import type { FacilityOptionDto, InspectionSummaryDto, PagedResult, ReportMetadataDto } from '../types/api';
import { formatDate } from '../utils/format';

export function ReportsPage() {
  const { notify } = useToast();
  const [facilityId, setFacilityId] = useState('');
  const [inspectionId, setInspectionId] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [windowDays, setWindowDays] = useState(90);
  const [downloadingKey, setDownloadingKey] = useState<string | null>(null);

  const { data: catalog, isLoading, error, refetch } = useQuery({
    queryKey: ['reports-catalog'],
    queryFn: () => apiRequest<ReportMetadataDto[]>('/api/v1/reports/catalog'),
  });

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const { data: inspections } = useQuery({
    queryKey: ['inspections-for-reports', facilityId],
    queryFn: () => apiRequest<PagedResult<InspectionSummaryDto>>(
      `/api/v1/inspections${buildQuery({ pageSize: 50, facilityId: facilityId || undefined })}`,
    ),
  });

  const invalidDateRange = Boolean(fromDate && toDate && fromDate > toDate);
  const effectiveInspectionId = inspectionId || inspections?.items[0]?.id || '';

  const generate = async (reportKey: string) => {
    const usesDateRange = ['facility-risk', 'executive-summary', 'corrective-actions', 'overdue-actions', 'asset-maintenance'].includes(reportKey);
    if (usesDateRange && invalidDateRange) {
      notify('From Date must be earlier than or equal to To Date.', 'error');
      return;
    }

    setDownloadingKey(reportKey);
    const fromUtc = fromDate ? new Date(fromDate).toISOString() : undefined;
    const toUtc = toDate ? new Date(toDate + 'T23:59:59Z').toISOString() : undefined;

    try {
      if (reportKey === 'facility-risk') {
        await downloadAuthorizedFile(
          `/api/v1/reports/facility-risk${buildQuery({ facilityId: facilityId || undefined, fromUtc, toUtc })}`,
          'riskops-facility-risk-report.pdf',
        );
      } else if (reportKey === 'executive-summary') {
        await downloadAuthorizedFile(
          `/api/v1/reports/executive-summary${buildQuery({ facilityId: facilityId || undefined, fromUtc, toUtc })}`,
          'riskops-executive-summary.pdf',
        );
      } else if (reportKey === 'corrective-actions') {
        await downloadAuthorizedFile(
          `/api/v1/reports/corrective-actions${buildQuery({ facilityId: facilityId || undefined, overdueOnly: false, fromUtc, toUtc })}`,
          'riskops-corrective-actions.pdf',
        );
      } else if (reportKey === 'overdue-actions') {
        await downloadAuthorizedFile(
          `/api/v1/reports/corrective-actions${buildQuery({ facilityId: facilityId || undefined, overdueOnly: true, fromUtc, toUtc })}`,
          'riskops-overdue-actions.pdf',
        );
      } else if (reportKey === 'asset-maintenance') {
        await downloadAuthorizedFile(
          `/api/v1/reports/asset-maintenance${buildQuery({ facilityId: facilityId || undefined, overdueOnly: false, fromUtc, toUtc })}`,
          'riskops-asset-maintenance.pdf',
        );
      } else if (reportKey === 'historical-comparison-pdf') {
        await downloadAuthorizedFile(
          `/api/v1/reports/historical-comparison${buildQuery({ facilityId: facilityId || undefined, windowDays, format: 'pdf' })}`,
          `riskops-historical-comparison-${windowDays}d.pdf`,
        );
      } else if (reportKey === 'historical-comparison-csv') {
        await downloadAuthorizedFile(
          `/api/v1/reports/historical-comparison${buildQuery({ facilityId: facilityId || undefined, windowDays, format: 'csv' })}`,
          `riskops-historical-comparison-${windowDays}d.csv`,
        );
      } else if (reportKey === 'inspection') {
        if (!effectiveInspectionId) {
          notify('No inspections available in current facility scope.', 'error');
          return;
        }
        await downloadAuthorizedFile(`/api/v1/reports/inspections/${effectiveInspectionId}`, 'riskops-inspection-report.pdf');
      }
      notify('Report generated and downloaded.', 'success');
    } catch (err) {
      notify(err instanceof Error ? err.message : 'Report generation failed.', 'error');
    } finally {
      setDownloadingKey(null);
    }
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Management Reports</h1>
          <p className="page-subtitle">Generate authorized server-side PDF reports from live SQL Server records.</p>
        </div>
      </div>

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-header"><h2 className="panel-title">Report Parameters</h2></div>
        <div className="panel-body">
          <div className="form-grid" style={{ gridTemplateColumns: 'repeat(auto-fit, minmax(190px, 1fr))' }}>
            <div className="field">
              <label htmlFor="rep-fac">Facility Scope</label>
              <select
                id="rep-fac"
                value={facilityId}
                onChange={(e) => {
                  setFacilityId(e.target.value);
                  setInspectionId('');
                }}
              >
                <option value="">All Authorized Facilities</option>
                {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
              </select>
            </div>
            <div className="field">
              <label htmlFor="rep-from">From Date</label>
              <input id="rep-from" type="date" value={fromDate} onChange={(e) => setFromDate(e.target.value)} />
            </div>
            <div className="field">
              <label htmlFor="rep-to">To Date</label>
              <input id="rep-to" type="date" value={toDate} onChange={(e) => setToDate(e.target.value)} />
            </div>
            <div className="field">
              <label htmlFor="rep-ins">Inspection (for single-site report)</label>
              <select
                id="rep-ins"
                value={effectiveInspectionId}
                disabled={!inspections || inspections.items.length === 0}
                onChange={(e) => setInspectionId(e.target.value)}
              >
                {(!inspections || inspections.items.length === 0) ? (
                  <option value="">No inspections available in current scope</option>
                ) : (
                  inspections.items.map((i) => (
                    <option key={i.id} value={i.id}>
                      {i.facilityCode} · {i.inspectionNumber} — {i.title} ({formatDate(i.scheduledDate)})
                    </option>
                  ))
                )}
              </select>
            </div>
            <div className="field">
              <label htmlFor="rep-win">Comparison Window (days)</label>
              <select id="rep-win" value={windowDays} onChange={(e) => setWindowDays(Number(e.target.value))}>
                <option value={30}>30 Days vs Prior 30</option>
                <option value={60}>60 Days vs Prior 60</option>
                <option value={90}>90 Days vs Prior 90</option>
                <option value={180}>180 Days vs Prior 180</option>
                <option value={365}>365 Days vs Prior 365</option>
              </select>
            </div>
          </div>
          {invalidDateRange && (
            <div className="alert alert-warn" role="status" style={{ marginTop: 12 }}>
              From Date must be on or before To Date before downloading date-filtered reports.
            </div>
          )}
        </div>
      </div>

      {isLoading && <LoadingState />}
      {error && <ErrorBanner error={error} onRetry={() => void refetch()} />}

      {catalog && (
        <div style={{ display: 'grid', gridTemplateColumns: 'repeat(auto-fit, minmax(290px, 1fr))', gap: 14 }}>
          {catalog.map((item) => (
            <div key={item.reportKey} className="panel" style={{ display: 'flex', flexDirection: 'column', justifyContent: 'space-between' }}>
              <div className="panel-body">
                <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', marginBottom: 8 }}>
                  <FileText size={18} color="#1d4ed8" aria-hidden="true" />
                  <span className="badge badge-info mono">{item.format}</span>
                </div>
                <h3 style={{ fontSize: 14, fontWeight: 600 }}>{item.title}</h3>
                <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', marginTop: 4 }}>{item.description}</p>
              </div>
              <div style={{ padding: '10px 16px', borderTop: '1px solid var(--border)', background: 'var(--bg-surface-subtle)', display: 'flex', justifyContent: 'flex-end' }}>
                <button
                  type="button"
                  className="btn btn-primary btn-sm"
                  disabled={
                    downloadingKey === item.reportKey ||
                    (item.reportKey === 'inspection' && !effectiveInspectionId) ||
                    (['facility-risk', 'executive-summary', 'corrective-actions', 'overdue-actions', 'asset-maintenance'].includes(item.reportKey) && invalidDateRange)
                  }
                  onClick={() => void generate(item.reportKey)}
                >
                  <Download size={13} aria-hidden="true" />
                  {downloadingKey === item.reportKey ? 'Generating...' : `Download ${item.format}`}
                </button>
              </div>
            </div>
          ))}
        </div>
      )}
    </div>
  );
}
