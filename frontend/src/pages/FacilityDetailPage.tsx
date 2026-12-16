import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, Download, Pencil, Trash2 } from 'lucide-react';
import { apiRequest, buildQuery, downloadAuthorizedFile } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { AttachmentPanel, ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import { useToast } from '../components/ToastContext';
import type { FacilityDto, FacilityOverviewDto, FacilityStatus, FacilityType } from '../types/api';
import { formatDateTime, formatEnum, riskBadgeClass } from '../utils/format';

const FAC_TYPES: FacilityType[] = ['Manufacturing', 'Warehouse', 'ColdChain', 'ChemicalStorage', 'DataCenter', 'Utilities', 'OfficeCommercial', 'LogisticsHub'];
const FAC_STATUSES: FacilityStatus[] = ['Active', 'Commissioning', 'UnderMaintenance', 'Inactive'];

export function FacilityDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasRole } = useAuth();
  const isAdmin = hasRole('Administrator');
  const canUploadFacilityFiles = hasRole('Administrator', 'RiskEngineer', 'FacilityManager');
  const { notify } = useToast();
  const navigate = useNavigate();
  const qc = useQueryClient();

  const [editOpen, setEditOpen] = useState(false);
  const [deleteOpen, setDeleteOpen] = useState(false);
  const [editError, setEditError] = useState<string | null>(null);
  const [editForm, setEditForm] = useState({
    name: '', type: 'Manufacturing' as FacilityType, status: 'Active' as FacilityStatus,
    addressLine: '', city: '', stateProvince: '', country: '', postalCode: '',
    floorAreaSqMeters: '0', yearBuilt: '', occupantCount: '', primaryOperations: '', notes: '',
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['facility-overview', id],
    queryFn: () => apiRequest<FacilityOverviewDto>(`/api/v1/facilities/${id}/overview`),
    enabled: Boolean(id),
  });

  const updateMutation = useMutation({
    mutationFn: (rowVersion: string) =>
      apiRequest<FacilityDto>(`/api/v1/facilities/${id}`, {
        method: 'PUT',
        body: JSON.stringify({
          name: editForm.name,
          type: editForm.type,
          status: editForm.status,
          addressLine: editForm.addressLine,
          city: editForm.city,
          stateProvince: editForm.stateProvince,
          country: editForm.country,
          postalCode: editForm.postalCode,
          floorAreaSqMeters: Number(editForm.floorAreaSqMeters),
          yearBuilt: editForm.yearBuilt ? Number(editForm.yearBuilt) : null,
          occupantCount: editForm.occupantCount ? Number(editForm.occupantCount) : null,
          primaryOperations: editForm.primaryOperations || null,
          notes: editForm.notes || null,
          managerUserIds: null,
          rowVersion,
        }),
      }),
    onSuccess: () => {
      notify('Facility updated', 'success');
      setEditOpen(false);
      setEditError(null);
      void qc.invalidateQueries({ queryKey: ['facility-overview', id] });
      void qc.invalidateQueries({ queryKey: ['facilities'] });
      void qc.invalidateQueries({ queryKey: ['facility-options'] });
    },
    onError: (err) => setEditError(err instanceof Error ? err.message : 'Failed to update facility.'),
  });

  const deleteMutation = useMutation({
    mutationFn: () => apiRequest<void>(`/api/v1/facilities/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      notify('Facility deleted', 'success');
      void qc.invalidateQueries({ queryKey: ['facilities'] });
      void qc.invalidateQueries({ queryKey: ['facility-options'] });
      navigate('/facilities');
    },
    onError: (err) => {
      notify(err instanceof Error ? err.message : 'Failed to delete facility.', 'error');
      setDeleteOpen(false);
    },
  });

  if (isLoading) return <LoadingState message="Loading facility overview..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const { facility } = data;

  const openEdit = () => {
    setEditError(null);
    setEditForm({
      name: facility.name,
      type: facility.type,
      status: facility.status,
      addressLine: facility.addressLine,
      city: facility.city,
      stateProvince: facility.stateProvince,
      country: facility.country,
      postalCode: facility.postalCode,
      floorAreaSqMeters: String(facility.floorAreaSqMeters),
      yearBuilt: facility.yearBuilt ? String(facility.yearBuilt) : '',
      occupantCount: facility.occupantCount ? String(facility.occupantCount) : '',
      primaryOperations: facility.primaryOperations ?? '',
      notes: facility.notes ?? '',
    });
    setEditOpen(true);
  };

  const submitEdit = (e: FormEvent) => {
    e.preventDefault();
    if (!editForm.name.trim() || !editForm.addressLine.trim() || !editForm.city.trim()) {
      setEditError('Name, address, and city are required.');
      return;
    }
    updateMutation.mutate(facility.rowVersion);
  };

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
        <div className="page-actions" style={{ flexWrap: 'wrap' }}>
          {isAdmin && (
            <>
              <button type="button" className="btn" onClick={openEdit}>
                <Pencil size={14} aria-hidden="true" /> Edit
              </button>
              <button type="button" className="btn btn-danger" onClick={() => setDeleteOpen(true)}>
                <Trash2 size={14} aria-hidden="true" /> Delete
              </button>
            </>
          )}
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
        <AttachmentPanel entityType="Facility" entityId={facility.id} canUpload={canUploadFacilityFiles} />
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

      <ModalDialog
        open={editOpen}
        onClose={() => setEditOpen(false)}
        title={`Edit Facility — ${facility.code}`}
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setEditOpen(false)}>Cancel</button>
            <button type="submit" form="edit-fac-form" className="btn btn-primary" disabled={updateMutation.isPending}>
              {updateMutation.isPending ? 'Saving...' : 'Save Changes'}
            </button>
          </>
        }
      >
        {editError && <div className="alert alert-error" role="alert">{editError}</div>}
        <form id="edit-fac-form" onSubmit={submitEdit} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="ef-name">Facility Name *</label>
            <input id="ef-name" value={editForm.name} onChange={(e) => setEditForm({ ...editForm, name: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-type">Type</label>
            <select id="ef-type" value={editForm.type} onChange={(e) => setEditForm({ ...editForm, type: e.target.value as FacilityType })}>
              {FAC_TYPES.map((t) => <option key={t} value={t}>{formatEnum(t)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ef-status">Status</label>
            <select id="ef-status" value={editForm.status} onChange={(e) => setEditForm({ ...editForm, status: e.target.value as FacilityStatus })}>
              {FAC_STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="ef-addr">Address Line *</label>
            <input id="ef-addr" value={editForm.addressLine} onChange={(e) => setEditForm({ ...editForm, addressLine: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-city">City *</label>
            <input id="ef-city" value={editForm.city} onChange={(e) => setEditForm({ ...editForm, city: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-state">State / Province</label>
            <input id="ef-state" value={editForm.stateProvince} onChange={(e) => setEditForm({ ...editForm, stateProvince: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-country">Country</label>
            <input id="ef-country" value={editForm.country} onChange={(e) => setEditForm({ ...editForm, country: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-postal">Postal Code</label>
            <input id="ef-postal" value={editForm.postalCode} onChange={(e) => setEditForm({ ...editForm, postalCode: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-area">Floor Area (m²)</label>
            <input id="ef-area" type="number" min="1" value={editForm.floorAreaSqMeters} onChange={(e) => setEditForm({ ...editForm, floorAreaSqMeters: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-year">Year Built</label>
            <input id="ef-year" type="number" min="1800" max="2100" value={editForm.yearBuilt} onChange={(e) => setEditForm({ ...editForm, yearBuilt: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ef-occ">Occupants</label>
            <input id="ef-occ" type="number" min="0" value={editForm.occupantCount} onChange={(e) => setEditForm({ ...editForm, occupantCount: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="ef-ops">Primary Operations</label>
            <input id="ef-ops" value={editForm.primaryOperations} onChange={(e) => setEditForm({ ...editForm, primaryOperations: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="ef-notes">Notes</label>
            <textarea id="ef-notes" value={editForm.notes} onChange={(e) => setEditForm({ ...editForm, notes: e.target.value })} />
          </div>
        </form>
      </ModalDialog>

      <ModalDialog
        open={deleteOpen}
        onClose={() => setDeleteOpen(false)}
        title={`Delete ${facility.code}?`}
        footer={
          <>
            <button type="button" className="btn" onClick={() => setDeleteOpen(false)}>Cancel</button>
            <button type="button" className="btn btn-danger" disabled={deleteMutation.isPending} onClick={() => deleteMutation.mutate()}>
              {deleteMutation.isPending ? 'Deleting...' : 'Delete Facility'}
            </button>
          </>
        }
      >
        <p style={{ fontSize: 13 }}>
          Permanently remove <strong>{facility.name}</strong>? Facilities with linked assets, inspections, or risk findings cannot be deleted — set status to <em>Inactive</em> instead.
        </p>
      </ModalDialog>
    </div>
  );
}
