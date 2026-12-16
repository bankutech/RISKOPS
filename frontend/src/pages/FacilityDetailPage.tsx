import { useQuery } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, Download } from 'lucide-react';
import { apiRequest, buildQuery, downloadAuthorizedFile } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { AttachmentPanel, ErrorBanner, LoadingState } from '../components/UiPrimitives';
import { useToast } from '../components/ToastContext';
import type { FacilityOverviewDto } from '../types/api';
import { formatDateTime, formatEnum, riskBadgeClass } from '../utils/format';

export function FacilityDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { isReadOnlyManagement } = useAuth();
  const { notify } = useToast();

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['facility-overview', id],
    queryFn: () => apiRequest<FacilityOverviewDto>(`/api/v1/facilities/${id}/overview`),
    enabled: Boolean(id),
  });

  if (isLoading) return <LoadingState message="Loading facility overview..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const { facility } = data;

  return (
    <div>
      <div className="page-header">
        <div>
          <Link to="/facilities" style={{ fontSize: 12, display: 'inline-flex', alignItems: 'center', gap: 4, marginBottom: 6 }}>
            <ArrowLeft size={13} aria-hidden="true" /> Back to Facilities
          </Link>
          <h1 className="page-title">{facility.name}</h1>
          <p className="page-subtitle">
            <span className="mono">{facility.code}</span> · {formatEnum(facility.type)} · {facility.city}, {facility.stateProvince}, {facility.country}
          </p>
        </div>
        <div className="page-actions">
          <button
            type="button"
            className="btn"
            onClick={() => {
              downloadAuthorizedFile(
                `/api/v1/reports/facility-risk${buildQuery({ facilityId: facility.id })}`,
                `riskops-${facility.code.toLowerCase()}-risk-report.pdf`,
              ).catch((err) => notify(err instanceof Error ? err.message : 'PDF download failed.', 'error'));
            }}
          >
            <Download size={14} aria-hidden="true" />
            Facility Risk PDF
          </button>
          <Link to={`/assets?facilityId=${facility.id}`} className="btn">View Assets</Link>
          <Link to={`/risks?facilityId=${facility.id}`} className="btn btn-primary">View Risks</Link>
        </div>
      </div>

      <div className="kpi-grid">
        <div className="kpi-card"><span className="kpi-label">Registered Assets</span><span className="kpi-value">{facility.assetCount}</span></div>
        <div className="kpi-card"><span className="kpi-label">Inspections</span><span className="kpi-value">{facility.totalInspectionsCount}</span></div>
        <div className="kpi-card high"><span className="kpi-label">Open Findings</span><span className="kpi-value">{facility.openFindingsCount}</span></div>
        <div className="kpi-card crit"><span className="kpi-label">Critical Findings</span><span className="kpi-value">{facility.criticalFindingsCount}</span></div>
        <div className="kpi-card crit"><span className="kpi-label">Overdue Actions</span><span className="kpi-value">{facility.overdueActionsCount}</span></div>
      </div>

      <div className="grid-2">
        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Facility Profile</h2></div>
          <div className="panel-body">
            <div className="detail-kv">
              <div><div className="kv-label">Status</div><div className="kv-value">{formatEnum(facility.status)}</div></div>
              <div><div className="kv-label">Floor Area</div><div className="kv-value tabular">{facility.floorAreaSqMeters.toLocaleString()} m²</div></div>
              <div><div className="kv-label">Year Built</div><div className="kv-value tabular">{facility.yearBuilt ?? '—'}</div></div>
              <div><div className="kv-label">Occupants</div><div className="kv-value tabular">{facility.occupantCount ?? '—'}</div></div>
              <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Address</div><div className="kv-value">{facility.addressLine}, {facility.city}, {facility.stateProvince} {facility.postalCode}, {facility.country}</div></div>
              <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Primary Operations</div><div className="kv-value">{facility.primaryOperations ?? '—'}</div></div>
              <div style={{ gridColumn: '1 / -1' }}>
                <div className="kv-label">Assigned Managers</div>
                <div className="kv-value">
                  {facility.managers.length === 0 ? 'Unassigned' : facility.managers.map((m) => `${m.fullName} (${m.email})`).join(', ')}
                </div>
              </div>
            </div>
          </div>
        </div>

        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Inventory & Exposure Snapshot</h2></div>
          <div className="panel-body" style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
            <div>
              <div className="kv-label" style={{ marginBottom: 6 }}>Findings by Risk Level</div>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                {data.findingsByLevel.map((fl) => (
                  <span key={fl.level} className={riskBadgeClass(fl.level)}>
                    {fl.level}: {fl.count}
                  </span>
                ))}
              </div>
            </div>
            <div>
              <div className="kv-label" style={{ marginBottom: 6 }}>Assets by Category</div>
              {data.assetsByCategory.length === 0 ? (
                <p style={{ color: 'var(--text-muted)', fontSize: 12.5 }}>No assets registered yet.</p>
              ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 6 }}>
                  {data.assetsByCategory.map((c) => (
                    <div key={c.category} style={{ display: 'flex', justifyContent: 'space-between', fontSize: 12.5, borderBottom: '1px solid var(--border)', paddingBottom: 4 }}>
                      <span>{formatEnum(c.category)}</span>
                      <strong className="mono">{c.count}</strong>
                    </div>
                  ))}
                </div>
              )}
            </div>
          </div>
        </div>
      </div>

      <div className="grid-2">
        <AttachmentPanel entityType="Facility" entityId={facility.id} canUpload={!isReadOnlyManagement} />
        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Recent Facility Activity</h2></div>
          <div className="panel-body">
            {data.recentActivity.length === 0 ? (
              <p style={{ color: 'var(--text-muted)', fontSize: 12.5 }}>No audit activity recorded for this facility.</p>
            ) : (
              <div className="timeline">
                {data.recentActivity.map((ev) => (
                  <div key={ev.id} className="timeline-item">
                    <div style={{ fontSize: 12.5, fontWeight: 500 }}>{formatEnum(ev.actionType.replace('.', ' · '))}</div>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>
                      {ev.userEmail ?? 'system'} · {formatDateTime(ev.occurredAt)}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>
      </div>
    </div>
  );
}
