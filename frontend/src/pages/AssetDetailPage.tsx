import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, Plus } from 'lucide-react';
import { apiRequest } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { AttachmentPanel, ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import type { AssetDetailDto, MaintenanceOutcome } from '../types/api';
import { formatDate, formatEnum, inspectionBadgeClass, riskBadgeClass } from '../utils/format';

export function AssetDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { isReadOnlyManagement } = useAuth();
  const { notify } = useToast();
  const qc = useQueryClient();

  const [maintOpen, setMaintOpen] = useState(false);
  const [form, setForm] = useState({
    performedAt: new Date().toISOString().slice(0, 10),
    maintenanceType: '',
    outcome: 'Passed' as MaintenanceOutcome,
    summary: '',
    nextDueAt: '',
    workOrderReference: '',
  });
  const [formError, setFormError] = useState<string | null>(null);

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['asset-detail', id],
    queryFn: () => apiRequest<AssetDetailDto>(`/api/v1/assets/${id}`),
    enabled: Boolean(id),
  });

  const addMaint = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/assets/${id}/maintenance`, {
        method: 'POST',
        body: JSON.stringify({
          performedAt: new Date(form.performedAt).toISOString(),
          maintenanceType: form.maintenanceType,
          outcome: form.outcome,
          summary: form.summary,
          nextDueAt: form.nextDueAt ? new Date(form.nextDueAt).toISOString() : null,
          workOrderReference: form.workOrderReference || null,
        }),
      }),
    onSuccess: () => {
      notify('Maintenance record logged', 'success');
      setMaintOpen(false);
      setFormError(null);
      setForm((f) => ({ ...f, maintenanceType: '', summary: '', workOrderReference: '' }));
      void qc.invalidateQueries({ queryKey: ['asset-detail', id] });
    },
    onError: (err) => setFormError(err instanceof Error ? err.message : 'Failed to record maintenance.'),
  });

  if (isLoading) return <LoadingState message="Loading asset history..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const { asset } = data;

  const submitMaint = (e: FormEvent) => {
    e.preventDefault();
    if (!form.maintenanceType.trim() || !form.summary.trim()) {
      setFormError('Maintenance type and summary are required.');
      return;
    }
    addMaint.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <Link to="/assets" style={{ fontSize: 12, display: 'inline-flex', alignItems: 'center', gap: 4, marginBottom: 6 }}>
            <ArrowLeft size={13} aria-hidden="true" /> Back to Assets
          </Link>
          <h1 className="page-title">{asset.name}</h1>
          <p className="page-subtitle">
            <span className="mono">{asset.assetTag}</span> · {formatEnum(asset.category)} · <Link to={`/facilities/${asset.facilityId}`}>{asset.facilityCode} — {asset.facilityName}</Link>
          </p>
        </div>
        {!isReadOnlyManagement && (
          <button type="button" className="btn btn-primary" onClick={() => setMaintOpen(true)}>
            <Plus size={14} aria-hidden="true" /> Log Maintenance
          </button>
        )}
      </div>

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-header"><h2 className="panel-title">Asset Specification</h2></div>
        <div className="panel-body">
          <div className="detail-kv">
            <div><div className="kv-label">Status</div><div className="kv-value">{formatEnum(asset.status)}</div></div>
            <div><div className="kv-label">Criticality</div><div className="kv-value">{formatEnum(asset.criticality)}</div></div>
            <div><div className="kv-label">Manufacturer</div><div className="kv-value">{asset.manufacturer ?? '—'}</div></div>
            <div><div className="kv-label">Model / Serial</div><div className="kv-value">{[asset.model, asset.serialNumber].filter(Boolean).join(' / ') || '—'}</div></div>
            <div><div className="kv-label">Location</div><div className="kv-value">{asset.locationWithinFacility ?? '—'}</div></div>
            <div><div className="kv-label">Installed</div><div className="kv-value">{formatDate(asset.installedAt)}</div></div>
            <div><div className="kv-label">Last Maintenance</div><div className="kv-value">{formatDate(asset.lastMaintenanceAt)}</div></div>
            <div><div className="kv-label">Next Maintenance</div><div className="kv-value">{formatDate(asset.nextMaintenanceAt)}</div></div>
          </div>
          {asset.technicalNotes && <p style={{ marginTop: 12, fontSize: 12.5, color: 'var(--text-secondary)' }}>{asset.technicalNotes}</p>}
        </div>
      </div>

      <div className="grid-2">
        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Maintenance History ({data.maintenanceHistory.length})</h2></div>
          <div className="panel-body">
            {data.maintenanceHistory.length === 0 ? (
              <p style={{ color: 'var(--text-muted)' }}>No maintenance records logged yet.</p>
            ) : (
              <div className="timeline">
                {data.maintenanceHistory.map((m) => (
                  <div key={m.id} className="timeline-item">
                    <div style={{ display: 'flex', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
                      <strong style={{ fontSize: 12.5 }}>{m.maintenanceType}</strong>
                      <span className={`badge ${m.outcome === 'Passed' ? 'badge-low' : 'badge-high'}`}>{formatEnum(m.outcome)}</span>
                    </div>
                    <p style={{ fontSize: 12, color: 'var(--text-secondary)', marginTop: 2 }}>{m.summary}</p>
                    <div style={{ fontSize: 11, color: 'var(--text-muted)', marginTop: 2 }}>
                      {formatDate(m.performedAt)} · {m.performedByName} {m.workOrderReference ? `· ${m.workOrderReference}` : ''}
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>
        </div>

        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Linked Risk Findings ({data.riskFindings.length})</h2></div>
          <div className="table-wrapper">
            {data.riskFindings.length === 0 ? (
              <div className="panel-body" style={{ color: 'var(--text-muted)' }}>No risk findings linked to this asset.</div>
            ) : (
              <table className="data-table">
                <thead><tr><th scope="col">Finding</th><th scope="col">Score</th><th scope="col">Level</th><th scope="col">Status</th></tr></thead>
                <tbody>
                  {data.riskFindings.map((r) => (
                    <tr key={r.id}>
                      <td><Link to={`/risks/${r.id}`} style={{ fontWeight: 500 }}>{r.title}</Link><div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{r.findingCode}</div></td>
                      <td className="mono">{r.currentScore}/25</td>
                      <td><span className={riskBadgeClass(r.currentLevel)}>{r.currentLevel}</span></td>
                      <td>{formatEnum(r.status)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>
      </div>

      <div className="grid-2">
        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Inspection History ({data.inspectionHistory.length})</h2></div>
          <div className="table-wrapper">
            {data.inspectionHistory.length === 0 ? (
              <div className="panel-body" style={{ color: 'var(--text-muted)' }}>No inspections linked to this asset.</div>
            ) : (
              <table className="data-table">
                <thead><tr><th scope="col">Inspection</th><th scope="col">Date</th><th scope="col">Status</th></tr></thead>
                <tbody>
                  {data.inspectionHistory.map((i) => (
                    <tr key={i.id}>
                      <td><Link to={`/inspections/${i.id}`} style={{ fontWeight: 500 }}>{i.title}</Link><div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{i.inspectionNumber}</div></td>
                      <td>{formatDate(i.scheduledDate)}</td>
                      <td><span className={inspectionBadgeClass(i.status)}>{formatEnum(i.status)}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>

        <AttachmentPanel entityType="Asset" entityId={asset.id} canUpload={!isReadOnlyManagement} />
      </div>

      <ModalDialog
        open={maintOpen}
        onClose={() => setMaintOpen(false)}
        title="Log Maintenance Activity"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setMaintOpen(false)}>Cancel</button>
            <button type="submit" form="maint-form" className="btn btn-primary" disabled={addMaint.isPending}>Save Record</button>
          </>
        }
      >
        {formError && <div className="alert alert-error">{formError}</div>}
        <form id="maint-form" onSubmit={submitMaint} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="m-type">Maintenance Type *</label>
            <input id="m-type" placeholder="e.g., Infrared Thermography, Weekly Churn Test" value={form.maintenanceType} onChange={(e) => setForm({ ...form, maintenanceType: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="m-date">Performed Date</label>
            <input id="m-date" type="date" value={form.performedAt} onChange={(e) => setForm({ ...form, performedAt: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="m-outcome">Outcome</label>
            <select id="m-outcome" value={form.outcome} onChange={(e) => setForm({ ...form, outcome: e.target.value as MaintenanceOutcome })}>
              {(['Passed', 'RepairsRequired', 'Partial', 'Deferred'] as MaintenanceOutcome[]).map((o) => <option key={o} value={o}>{formatEnum(o)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="m-wo">Work Order Reference</label>
            <input id="m-wo" value={form.workOrderReference} onChange={(e) => setForm({ ...form, workOrderReference: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="m-next">Next Due Date</label>
            <input id="m-next" type="date" value={form.nextDueAt} onChange={(e) => setForm({ ...form, nextDueAt: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="m-summary">Technical Summary *</label>
            <textarea id="m-summary" value={form.summary} onChange={(e) => setForm({ ...form, summary: e.target.value })} />
          </div>
        </form>
      </ModalDialog>
    </div>
  );
}
