import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { Flame, Plus, Search } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { EmptyState, ErrorBanner, LoadingState, ModalDialog, Pagination } from '../components/UiPrimitives';
import type { AssetDto, FacilityOptionDto, ImpairmentPermitDto, ImpairmentStatus, PagedResult } from '../types/api';
import { formatDateTime } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

const STATUSES: ImpairmentStatus[] = ['Scheduled', 'Active', 'Restored', 'Cancelled'];

function statusBadge(status: ImpairmentStatus, overdue: boolean) {
  if (overdue) return 'badge badge-critical';
  if (status === 'Active') return 'badge badge-high';
  if (status === 'Scheduled') return 'badge badge-info';
  if (status === 'Restored') return 'badge badge-low';
  return 'badge badge-neutral';
}

export function ImpairmentsPage() {
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const qc = useQueryClient();
  const canManage = hasRole('Administrator', 'RiskEngineer', 'FacilityManager');
  const [searchParams, setSearchParams] = useSearchParams();

  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [facilityId, setFacilityId] = useState(searchParams.get('facilityId') ?? '');
  const [status, setStatus] = useState(searchParams.get('status') ?? '');
  const [overdueOnly, setOverdueOnly] = useState(searchParams.get('overdueOnly') === 'true');

  const [createOpen, setCreateOpen] = useState(false);
  const [actionPermit, setActionPermit] = useState<{ permit: ImpairmentPermitDto; mode: 'restore' | 'cancel' } | null>(null);
  const [actionNote, setActionNote] = useState('');
  const [formError, setFormError] = useState<string | null>(null);
  const [form, setForm] = useState({
    facilityId: '',
    assetId: '',
    systemAffected: '',
    reason: '',
    fireWatchAssigned: true,
    fireWatchOwner: '',
    precautions: '',
    scheduledStartAt: new Date().toISOString().slice(0, 16),
    expectedRestoreAt: new Date(Date.now() + 8 * 3600_000).toISOString().slice(0, 16),
    activateImmediately: true,
  });

  const syncParams = (next: { search?: string; facilityId?: string; status?: string; overdueOnly?: boolean }) => {
    const p = new URLSearchParams(searchParams);
    for (const [k, v] of Object.entries(next)) {
      if (!v) p.delete(k);
      else p.set(k, String(v));
    }
    setSearchParams(p, { replace: true });
    setPage(1);
  };

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const selectedFacId = form.facilityId || facilities?.[0]?.id || '';
  const { data: facAssets } = useQuery({
    queryKey: ['impairment-assets', selectedFacId],
    queryFn: () => apiRequest<PagedResult<AssetDto>>(`/api/v1/assets${buildQuery({ facilityId: selectedFacId, pageSize: 100 })}`),
    enabled: createOpen && Boolean(selectedFacId),
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['impairments', page, debouncedSearch, facilityId, status, overdueOnly],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<ImpairmentPermitDto>>(
        `/api/v1/impairments${buildQuery({ page, pageSize: 15, search: debouncedSearch, facilityId, status, overdueOnly: overdueOnly || undefined })}`,
        { signal },
      ),
  });

  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: ['impairments'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
    void qc.invalidateQueries({ queryKey: ['analytics-intelligence'] });
  };

  const createMutation = useMutation({
    mutationFn: () =>
      apiRequest<ImpairmentPermitDto>('/api/v1/impairments', {
        method: 'POST',
        body: JSON.stringify({
          facilityId: selectedFacId,
          assetId: form.assetId || null,
          systemAffected: form.systemAffected,
          reason: form.reason,
          fireWatchAssigned: form.fireWatchAssigned,
          fireWatchOwner: form.fireWatchOwner || null,
          precautions: form.precautions,
          scheduledStartAt: new Date(form.scheduledStartAt).toISOString(),
          expectedRestoreAt: new Date(form.expectedRestoreAt).toISOString(),
          activateImmediately: form.activateImmediately,
        }),
      }),
    onSuccess: (created) => {
      notify(`Issued red-tag permit ${created.permitCode}`, 'success');
      setCreateOpen(false);
      setFormError(null);
      setForm((f) => ({ ...f, systemAffected: '', reason: '', fireWatchOwner: '', precautions: '', assetId: '' }));
      invalidate();
    },
    onError: (err) => setFormError(err instanceof Error ? err.message : 'Could not issue permit.'),
  });

  const activateMutation = useMutation({
    mutationFn: (permit: ImpairmentPermitDto) =>
      apiRequest<ImpairmentPermitDto>(`/api/v1/impairments/${permit.id}/activate`, {
        method: 'POST',
        body: JSON.stringify({ rowVersion: permit.rowVersion }),
      }),
    onSuccess: (updated) => {
      notify(`${updated.permitCode} is now Active`, 'success');
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Activation failed.', 'error'),
  });

  const transitionMutation = useMutation({
    mutationFn: ({ id, mode, note, rowVersion }: { id: string; mode: 'restore' | 'cancel'; note: string; rowVersion: string }) =>
      apiRequest<ImpairmentPermitDto>(`/api/v1/impairments/${id}/${mode}`, {
        method: 'POST',
        body: JSON.stringify(mode === 'restore' ? { restorationNotes: note, rowVersion } : { reason: note, rowVersion }),
      }),
    onSuccess: (updated) => {
      notify(`${updated.permitCode} moved to ${updated.status}`, 'success');
      setActionPermit(null);
      setActionNote('');
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Update failed.', 'error'),
  });

  const handleCreate = (e: FormEvent) => {
    e.preventDefault();
    setFormError(null);
    if (!form.systemAffected.trim() || !form.reason.trim() || !form.precautions.trim()) {
      setFormError('System affected, reason, and precautions are required.');
      return;
    }
    if (new Date(form.expectedRestoreAt) <= new Date(form.scheduledStartAt)) {
      setFormError('Expected restoration time must be later than scheduled start time.');
      return;
    }
    createMutation.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title" style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
            <Flame size={20} color="#dc2626" aria-hidden="true" />
            Fire-Protection Impairments (Red-Tag Permits)
          </h1>
          <p className="page-subtitle">Track temporary outages of sprinklers, fire pumps, alarms, and utilities with fire-watch precautions and restoration verification.</p>
        </div>
        {canManage && (
          <button type="button" className="btn btn-primary" onClick={() => { setFormError(null); setCreateOpen(true); }}>
            <Plus size={14} aria-hidden="true" /> Issue Red-Tag Permit
          </button>
        )}
      </div>

      <div className="panel">
        <div className="toolbar">
          <div className="toolbar-group">
            <div className="search-input">
              <Search size={14} aria-hidden="true" />
              <input
                type="search"
                aria-label="Search impairment permits"
                placeholder="Search code, system, facility..."
                value={search}
                onChange={(e) => { setSearch(e.target.value); syncParams({ search: e.target.value }); }}
              />
            </div>
            <select
              className="filter-select"
              aria-label="Filter by facility"
              value={facilityId}
              onChange={(e) => { setFacilityId(e.target.value); syncParams({ facilityId: e.target.value }); }}
            >
              <option value="">All Facilities</option>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
            <select
              className="filter-select"
              aria-label="Filter by status"
              value={status}
              onChange={(e) => { setStatus(e.target.value); syncParams({ status: e.target.value }); }}
            >
              <option value="">All Statuses</option>
              {STATUSES.map((s) => <option key={s} value={s}>{s}</option>)}
            </select>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12.5, cursor: 'pointer' }}>
              <input type="checkbox" checked={overdueOnly} onChange={(e) => { setOverdueOnly(e.target.checked); syncParams({ overdueOnly: e.target.checked }); }} />
              Overdue Only
            </label>
          </div>
        </div>

        {isLoading && <LoadingState />}
        {error && <div className="panel-body"><ErrorBanner error={error} onRetry={() => void refetch()} /></div>}
        {data && data.items.length === 0 && <EmptyState title="No impairment permits matched" description="Issue a Red-Tag Permit whenever a fire-protection system is taken offline." />}

        {data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Impairment permits table">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Permit</th>
                    <th scope="col">System Affected & Facility</th>
                    <th scope="col">Fire Watch</th>
                    <th scope="col">Expected Restore (UTC)</th>
                    <th scope="col">Status</th>
                    {canManage && <th scope="col">Actions</th>}
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((p) => (
                    <tr key={p.id}>
                      <td className="mono" style={{ whiteSpace: 'nowrap' }}>{p.permitCode}</td>
                      <td>
                        <div style={{ fontWeight: 600 }}>{p.systemAffected}</div>
                        <div style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
                          <Link to={`/facilities/${p.facilityId}`}>{p.facilityCode}</Link>
                          {p.assetId && <> · <Link to={`/assets/${p.assetId}`}>{p.assetTag}</Link></>}
                          {' · '}{p.reason}
                        </div>
                        {p.restorationNotes && (
                          <div style={{ fontSize: 11.5, color: 'var(--risk-low-text)', marginTop: 2 }}>Restored: {p.restorationNotes}</div>
                        )}
                      </td>
                      <td>
                        {p.fireWatchAssigned ? (
                          <div>
                            <span className="badge badge-low">Assigned</span>
                            {p.fireWatchOwner && <div style={{ fontSize: 11, color: 'var(--text-muted)', marginTop: 2 }}>{p.fireWatchOwner}</div>}
                          </div>
                        ) : (
                          <span className="badge badge-critical">No Fire Watch</span>
                        )}
                      </td>
                      <td className="tabular" style={{ color: p.isOverdue ? 'var(--risk-crit-text)' : undefined, fontWeight: p.isOverdue ? 600 : 400 }}>
                        {formatDateTime(p.expectedRestoreAt)}
                      </td>
                      <td>
                        <span className={statusBadge(p.status, p.isOverdue)}>
                          {p.isOverdue ? 'Overdue' : p.status}
                        </span>
                      </td>
                      {canManage && (
                        <td>
                          <div style={{ display: 'flex', gap: 4, flexWrap: 'wrap' }}>
                            {p.status === 'Scheduled' && (
                              <button type="button" className="btn btn-sm btn-primary" onClick={() => activateMutation.mutate(p)}>
                                Activate
                              </button>
                            )}
                            {p.status === 'Active' && (
                              <button type="button" className="btn btn-sm btn-primary" onClick={() => { setActionNote(''); setActionPermit({ permit: p, mode: 'restore' }); }}>
                                Restore
                              </button>
                            )}
                            {(p.status === 'Scheduled' || p.status === 'Active') && (
                              <button type="button" className="btn btn-sm btn-danger" onClick={() => { setActionNote(''); setActionPermit({ permit: p, mode: 'cancel' }); }}>
                                Cancel
                              </button>
                            )}
                          </div>
                        </td>
                      )}
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <Pagination page={data.page} pageSize={data.pageSize} totalCount={data.totalCount} onPageChange={setPage} />
          </>
        )}
      </div>

      <ModalDialog
        open={createOpen}
        onClose={() => setCreateOpen(false)}
        title="Issue Fire-Protection Impairment Permit (Red-Tag)"
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setCreateOpen(false)}>Cancel</button>
            <button type="submit" form="create-imp-form" className="btn btn-primary" disabled={createMutation.isPending}>
              {createMutation.isPending ? 'Issuing...' : 'Issue Permit'}
            </button>
          </>
        }
      >
        {formError && <div className="alert alert-error" role="alert">{formError}</div>}
        <form id="create-imp-form" onSubmit={handleCreate} className="form-grid" noValidate>
          <div className="field">
            <label htmlFor="imp-fac">Facility *</label>
            <select id="imp-fac" value={selectedFacId} onChange={(e) => setForm({ ...form, facilityId: e.target.value, assetId: '' })}>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="imp-asset">Affected Asset (optional)</label>
            <select id="imp-asset" value={form.assetId} onChange={(e) => setForm({ ...form, assetId: e.target.value })}>
              <option value="">General / Multiple Assets</option>
              {facAssets?.items.map((a) => <option key={a.id} value={a.id}>{a.assetTag} — {a.name}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="imp-sys">Protection System Affected *</label>
            <input id="imp-sys" placeholder="e.g., Sprinkler Riser #2 — Packaging Hall" value={form.systemAffected} onChange={(e) => setForm({ ...form, systemAffected: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="imp-start">Scheduled Start *</label>
            <input id="imp-start" type="datetime-local" value={form.scheduledStartAt} onChange={(e) => setForm({ ...form, scheduledStartAt: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="imp-end">Expected Restore *</label>
            <input id="imp-end" type="datetime-local" value={form.expectedRestoreAt} onChange={(e) => setForm({ ...form, expectedRestoreAt: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="imp-reason">Reason for Impairment *</label>
            <textarea id="imp-reason" value={form.reason} onChange={(e) => setForm({ ...form, reason: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="imp-prec">Compensatory Precautions *</label>
            <textarea id="imp-prec" placeholder="Suspend hot work, stage portable extinguishers, notify emergency team..." value={form.precautions} onChange={(e) => setForm({ ...form, precautions: e.target.value })} />
          </div>
          <div className="field" style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
            <input id="imp-fw" type="checkbox" style={{ width: 'auto' }} checked={form.fireWatchAssigned} onChange={(e) => setForm({ ...form, fireWatchAssigned: e.target.checked })} />
            <label htmlFor="imp-fw" style={{ fontWeight: 400 }}>Continuous Fire Watch Assigned</label>
          </div>
          <div className="field">
            <label htmlFor="imp-fwo">Fire Watch Owner</label>
            <input id="imp-fwo" placeholder="Name / shift team" value={form.fireWatchOwner} onChange={(e) => setForm({ ...form, fireWatchOwner: e.target.value })} />
          </div>
          <div className="field full" style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
            <input id="imp-act" type="checkbox" style={{ width: 'auto' }} checked={form.activateImmediately} onChange={(e) => setForm({ ...form, activateImmediately: e.target.checked })} />
            <label htmlFor="imp-act" style={{ fontWeight: 400 }}>Activate Red-Tag immediately (sends alert notifications)</label>
          </div>
        </form>
      </ModalDialog>

      <ModalDialog
        open={actionPermit !== null}
        onClose={() => setActionPermit(null)}
        title={actionPermit?.mode === 'restore' ? `Restore Protection — ${actionPermit.permit.permitCode}` : `Cancel Permit — ${actionPermit?.permit.permitCode}`}
        footer={
          <>
            <button type="button" className="btn" onClick={() => setActionPermit(null)}>Cancel</button>
            <button
              type="button"
              className={`btn ${actionPermit?.mode === 'cancel' ? 'btn-danger' : 'btn-primary'}`}
              disabled={transitionMutation.isPending}
              onClick={() => {
                if (!actionPermit || !actionNote.trim()) {
                  notify('Please provide required verification notes or cancellation reason.', 'error');
                  return;
                }
                transitionMutation.mutate({
                  id: actionPermit.permit.id,
                  mode: actionPermit.mode,
                  note: actionNote,
                  rowVersion: actionPermit.permit.rowVersion,
                });
              }}
            >
              Confirm
            </button>
          </>
        }
      >
        <div className="field">
          <label htmlFor="imp-note">
            {actionPermit?.mode === 'restore' ? 'Restoration Verification Notes *' : 'Cancellation Reason *'}
          </label>
          <textarea id="imp-note" value={actionNote} onChange={(e) => setActionNote(e.target.value)} />
        </div>
      </ModalDialog>
    </div>
  );
}
