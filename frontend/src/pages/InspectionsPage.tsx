import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Plus, Search } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { EmptyState, ErrorBanner, LoadingState, ModalDialog, Pagination, SortableTh } from '../components/UiPrimitives';
import type { AssetDto, FacilityOptionDto, InspectionDetailDto, InspectionStatus, InspectionSummaryDto, InspectionTemplateDto, InspectionType, PagedResult } from '../types/api';
import { formatDate, formatEnum, inspectionBadgeClass } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

const TYPES: InspectionType[] = ['Scheduled', 'AdHoc', 'FollowUp', 'Impairment', 'NaturalHazardReadiness'];
const STATUSES: InspectionStatus[] = ['Draft', 'InProgress', 'Submitted', 'UnderReview', 'Approved'];

export function InspectionsPage() {
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const navigate = useNavigate();
  const [searchParams, setSearchParams] = useSearchParams();
  const qc = useQueryClient();
  const canCreate = hasRole('Administrator', 'RiskEngineer');

  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [facilityId, setFacilityId] = useState(searchParams.get('facilityId') ?? '');
  const [status, setStatus] = useState(searchParams.get('status') ?? '');
  const [sortBy, setSortBy] = useState('scheduled');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('desc');
  const [modalOpen, setModalOpen] = useState(false);

  const syncQuery = (updates: Record<string, string>) => {
    const next = new URLSearchParams(searchParams);
    for (const [k, v] of Object.entries(updates)) {
      if (!v) next.delete(k);
      else next.set(k, v);
    }
    setSearchParams(next, { replace: true });
    setPage(1);
  };

  const [form, setForm] = useState({
    facilityId: '',
    title: '',
    type: 'Scheduled' as InspectionType,
    scheduledDate: new Date().toISOString().slice(0, 10),
    scopeSummary: '',
    assetIds: [] as string[],
    populateDefaultChecklist: true,
    templateId: '',
    recurrenceIntervalDays: '',
  });
  const [formError, setFormError] = useState<string | null>(null);
  const [idemKey, setIdemKey] = useState('');

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const { data: templates } = useQuery({
    queryKey: ['inspection-templates-active'],
    queryFn: () => apiRequest<InspectionTemplateDto[]>('/api/v1/inspections/templates?activeOnly=true'),
    enabled: modalOpen,
  });

  const selectedFacilityId = form.facilityId || facilities?.[0]?.id || '';
  const { data: facilityAssets } = useQuery({
    queryKey: ['inspection-facility-assets', selectedFacilityId],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<AssetDto>>(
        `/api/v1/assets${buildQuery({ facilityId: selectedFacilityId, pageSize: 100 })}`,
        { signal },
      ),
    enabled: modalOpen && Boolean(selectedFacilityId),
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['inspections', page, debouncedSearch, facilityId, status, sortBy, sortDir],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<InspectionSummaryDto>>(
        `/api/v1/inspections${buildQuery({ page, pageSize: 15, search: debouncedSearch, facilityId, status, sortBy, sortDir })}`,
        { signal },
      ),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      apiRequest<InspectionDetailDto>('/api/v1/inspections', {
        method: 'POST',
        headers: idemKey ? { 'Idempotency-Key': idemKey } : undefined,
        body: JSON.stringify({
          facilityId: selectedFacilityId,
          title: form.title,
          type: form.type,
          scheduledDate: new Date(form.scheduledDate).toISOString(),
          scopeSummary: form.scopeSummary || null,
          assetIds: form.assetIds,
          populateDefaultChecklist: form.templateId ? false : form.populateDefaultChecklist,
          templateId: form.templateId || null,
          recurrenceIntervalDays: form.recurrenceIntervalDays ? Number(form.recurrenceIntervalDays) : null,
        }),
      }),
    onSuccess: (created) => {
      notify(`Created inspection ${created.inspectionNumber}`, 'success');
      setModalOpen(false);
      void qc.invalidateQueries({ queryKey: ['inspections'] });
      navigate(`/inspections/${created.id}`);
    },
    onError: (err) => setFormError(err instanceof Error ? err.message : 'Failed to create inspection.'),
  });

  const handleSort = (key: string) => {
    if (sortBy === key) setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'));
    else { setSortBy(key); setSortDir('asc'); }
  };

  const handleCreate = (e: FormEvent) => {
    e.preventDefault();
    if (!form.title.trim()) {
      setFormError('Inspection title is required.');
      return;
    }
    createMutation.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Digital Inspections</h1>
          <p className="page-subtitle">Lifecycle: Draft → In Progress → Submitted → Under Review → Approved</p>
        </div>
        {canCreate && (
          <button
            type="button"
            className="btn btn-primary"
            onClick={() => {
              setFormError(null);
              setIdemKey(typeof crypto !== 'undefined' && 'randomUUID' in crypto ? crypto.randomUUID() : `${Date.now()}-${Math.random()}`);
              setModalOpen(true);
            }}
          >
            <Plus size={14} aria-hidden="true" /> New Inspection
          </button>
        )}
      </div>

      <div className="panel">
        <div className="toolbar">
          <div className="toolbar-group">
            <div className="search-input">
              <Search size={14} aria-hidden="true" />
              <input type="search" aria-label="Search inspections" placeholder="Search number, title, facility..." value={search} onChange={(e) => { setSearch(e.target.value); syncQuery({ search: e.target.value }); }} />
            </div>
            <select className="filter-select" aria-label="Filter by facility" value={facilityId} onChange={(e) => { setFacilityId(e.target.value); syncQuery({ facilityId: e.target.value }); }}>
              <option value="">All Facilities</option>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
            <select className="filter-select" aria-label="Filter by status" value={status} onChange={(e) => { setStatus(e.target.value); syncQuery({ status: e.target.value }); }}>
              <option value="">All Statuses</option>
              {STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
        </div>

        {isLoading && <LoadingState />}
        {error && <div className="panel-body"><ErrorBanner error={error} onRetry={() => void refetch()} /></div>}
        {data && data.items.length === 0 && <EmptyState title="No inspections found" description="Create a new inspection or adjust filters." />}

        {data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Inspections table">
              <table className="data-table">
                <thead>
                  <tr>
                    <SortableTh label="Number" sortKey="number" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Title" sortKey="title" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col">Facility</th>
                    <th scope="col">Type</th>
                    <SortableTh label="Scheduled" sortKey="scheduled" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col">Inspector</th>
                    <SortableTh label="Status" sortKey="status" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col" className="table-align-right">Failed</th>
                    <th scope="col" className="table-align-right">Findings</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((i) => (
                    <tr key={i.id}>
                      <td className="mono">{i.inspectionNumber}</td>
                      <td><Link to={`/inspections/${i.id}`} style={{ fontWeight: 600 }}>{i.title}</Link></td>
                      <td>{i.facilityCode}</td>
                      <td>{formatEnum(i.type)}</td>
                      <td className="tabular">
                        {formatDate(i.scheduledDate)}
                        {i.recurrenceIntervalDays ? (
                          <div style={{ fontSize: 10.5, color: 'var(--accent)' }}>Every {i.recurrenceIntervalDays}d</div>
                        ) : null}
                      </td>
                      <td>{i.leadInspectorName}</td>
                      <td><span className={inspectionBadgeClass(i.status)}>{formatEnum(i.status)}</span></td>
                      <td className="table-align-right tabular">{i.failedItemCount > 0 ? <span className="badge badge-critical">{i.failedItemCount}</span> : '0'}</td>
                      <td className="table-align-right tabular">{i.findingsCount}</td>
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
        open={modalOpen}
        onClose={() => setModalOpen(false)}
        title="Schedule Digital Inspection"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setModalOpen(false)}>Cancel</button>
            <button type="submit" form="create-insp-form" className="btn btn-primary" disabled={createMutation.isPending}>Create Inspection</button>
          </>
        }
      >
        {formError && <div className="alert alert-error">{formError}</div>}
        <form id="create-insp-form" onSubmit={handleCreate} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="ins-fac">Facility *</label>
            <select
              id="ins-fac"
              value={selectedFacilityId}
              onChange={(e) => setForm({ ...form, facilityId: e.target.value, assetIds: [] })}
            >
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
          </div>
          {facilityAssets && facilityAssets.items.length > 0 && (
            <fieldset className="field full" style={{ border: '1px solid var(--border)', borderRadius: 'var(--radius-sm)', padding: '8px 10px' }}>
              <legend style={{ fontSize: 12, fontWeight: 600, padding: '0 4px' }}>
                Scope Assets (optional — {form.assetIds.length} selected)
              </legend>
              <div style={{ maxHeight: 140, overflowY: 'auto', display: 'flex', flexDirection: 'column', gap: 4 }}>
                {facilityAssets.items.map((a) => {
                  const checked = form.assetIds.includes(a.id);
                  return (
                    <label key={a.id} style={{ display: 'flex', alignItems: 'center', gap: 8, fontSize: 12.5, fontWeight: 400, cursor: 'pointer' }}>
                      <input
                        type="checkbox"
                        style={{ width: 'auto' }}
                        checked={checked}
                        onChange={(e) =>
                          setForm((prev) => ({
                            ...prev,
                            assetIds: e.target.checked
                              ? [...prev.assetIds, a.id]
                              : prev.assetIds.filter((x) => x !== a.id),
                          }))
                        }
                      />
                      <span className="mono" style={{ fontSize: 11.5 }}>{a.assetTag}</span>
                      <span>{a.name}</span>
                    </label>
                  );
                })}
              </div>
            </fieldset>
          )}
          <div className="field full">
            <label htmlFor="ins-title">Inspection Title *</label>
            <input id="ins-title" required placeholder="e.g., Q4 Fire Protection & Switchgear Survey" value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ins-type">Type</label>
            <select id="ins-type" value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as InspectionType })}>
              {TYPES.map((t) => <option key={t} value={t}>{formatEnum(t)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ins-date">Scheduled Date</label>
            <input id="ins-date" type="date" value={form.scheduledDate} onChange={(e) => setForm({ ...form, scheduledDate: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ins-tpl">Checklist Template</label>
            <select id="ins-tpl" value={form.templateId} onChange={(e) => setForm({ ...form, templateId: e.target.value })}>
              <option value="">Standard Default Checklist</option>
              {templates?.map((t) => (
                <option key={t.id} value={t.id}>{t.name} ({t.items.length} items)</option>
              ))}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ins-rec">Recurrence Schedule</label>
            <select id="ins-rec" value={form.recurrenceIntervalDays} onChange={(e) => setForm({ ...form, recurrenceIntervalDays: e.target.value })}>
              <option value="">One-time Inspection</option>
              <option value="30">Monthly (Every 30 days)</option>
              <option value="90">Quarterly (Every 90 days)</option>
              <option value="180">Semi-Annual (Every 180 days)</option>
              <option value="365">Annual (Every 365 days)</option>
            </select>
          </div>
          <div className="field full">
            <label htmlFor="ins-scope">Scope Summary</label>
            <textarea id="ins-scope" value={form.scopeSummary} onChange={(e) => setForm({ ...form, scopeSummary: e.target.value })} />
          </div>
          {!form.templateId && (
            <div className="field full" style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
              <input
                id="ins-chk"
                type="checkbox"
                style={{ width: 'auto' }}
                checked={form.populateDefaultChecklist}
                onChange={(e) => setForm({ ...form, populateDefaultChecklist: e.target.checked })}
              />
              <label htmlFor="ins-chk" style={{ fontWeight: 400 }}>
                Auto-populate standard industrial loss-prevention checklist items for this inspection type
              </label>
            </div>
          )}
        </form>
      </ModalDialog>
    </div>
  );
}
