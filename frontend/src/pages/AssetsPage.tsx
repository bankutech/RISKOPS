import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { Plus, Search } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { EmptyState, ErrorBanner, LoadingState, ModalDialog, Pagination, SortableTh } from '../components/UiPrimitives';
import type { AssetCategory, AssetCriticality, AssetDto, AssetStatus, FacilityOptionDto, PagedResult } from '../types/api';
import { formatDate, formatEnum } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

const CATEGORIES: AssetCategory[] = ['ElectricalInfrastructure', 'FireProtection', 'IndustrialMachinery', 'WaterInfrastructure', 'StorageFacility', 'EmergencySystem', 'BuildingInfrastructure'];
const STATUSES: AssetStatus[] = ['Operational', 'Degraded', 'UnderMaintenance', 'OutOfService', 'Decommissioned'];
const CRITICALITIES: AssetCriticality[] = ['Low', 'Medium', 'High', 'MissionCritical'];

export function AssetsPage() {
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const qc = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const canCreate = hasRole('Administrator', 'RiskEngineer', 'FacilityManager');

  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [facilityId, setFacilityId] = useState(searchParams.get('facilityId') ?? '');
  const [category, setCategory] = useState(searchParams.get('category') ?? '');
  const [status, setStatus] = useState(searchParams.get('status') ?? '');
  const [sortBy, setSortBy] = useState('assetTag');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('asc');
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
    facilityId: searchParams.get('facilityId') ?? '',
    name: '',
    category: 'FireProtection' as AssetCategory,
    status: 'Operational' as AssetStatus,
    criticality: 'High' as AssetCriticality,
    manufacturer: '',
    model: '',
    serialNumber: '',
    locationWithinFacility: '',
    installedAt: '',
    nextMaintenanceAt: '',
    technicalNotes: '',
  });
  const [formError, setFormError] = useState<string | null>(null);

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['assets', page, debouncedSearch, facilityId, category, status, sortBy, sortDir],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<AssetDto>>(
        `/api/v1/assets${buildQuery({ page, pageSize: 15, search: debouncedSearch, facilityId, category, status, sortBy, sortDir })}`,
        { signal },
      ),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      apiRequest<AssetDto>('/api/v1/assets', {
        method: 'POST',
        body: JSON.stringify({
          facilityId: form.facilityId || facilities?.[0]?.id,
          name: form.name,
          category: form.category,
          status: form.status,
          criticality: form.criticality,
          manufacturer: form.manufacturer || null,
          model: form.model || null,
          serialNumber: form.serialNumber || null,
          locationWithinFacility: form.locationWithinFacility || null,
          installedAt: form.installedAt ? new Date(form.installedAt).toISOString() : null,
          nextMaintenanceAt: form.nextMaintenanceAt ? new Date(form.nextMaintenanceAt).toISOString() : null,
          technicalNotes: form.technicalNotes || null,
        }),
      }),
    onSuccess: (created) => {
      notify(`Registered asset ${created.assetTag}`, 'success');
      setModalOpen(false);
      setFormError(null);
      setForm((f) => ({ ...f, name: '', manufacturer: '', model: '', serialNumber: '', locationWithinFacility: '', technicalNotes: '' }));
      void qc.invalidateQueries({ queryKey: ['assets'] });
    },
    onError: (err) => setFormError(err instanceof Error ? err.message : 'Failed to register asset.'),
  });

  const handleSort = (key: string) => {
    if (sortBy === key) setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'));
    else {
      setSortBy(key);
      setSortDir('asc');
    }
  };

  const handleCreate = (e: FormEvent) => {
    e.preventDefault();
    setFormError(null);
    if (!form.name.trim()) {
      setFormError('Asset name is required.');
      return;
    }
    if (!form.facilityId && !facilities?.[0]?.id) {
      setFormError('Please select a facility.');
      return;
    }
    createMutation.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Assets</h1>
          <p className="page-subtitle">Equipment, protection systems, and critical infrastructure across facilities.</p>
        </div>
        {canCreate && (
          <button type="button" className="btn btn-primary" onClick={() => setModalOpen(true)}>
            <Plus size={14} aria-hidden="true" />
            Register Asset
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
                aria-label="Search assets"
                placeholder="Search tag, name, manufacturer..."
                value={search}
                onChange={(e) => { setSearch(e.target.value); syncQuery({ search: e.target.value }); }}
              />
            </div>
            <select className="filter-select" aria-label="Filter by facility" value={facilityId} onChange={(e) => { setFacilityId(e.target.value); syncQuery({ facilityId: e.target.value }); }}>
              <option value="">All Facilities</option>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
            <select className="filter-select" aria-label="Filter by category" value={category} onChange={(e) => { setCategory(e.target.value); syncQuery({ category: e.target.value }); }}>
              <option value="">All Categories</option>
              {CATEGORIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
            </select>
            <select className="filter-select" aria-label="Filter by status" value={status} onChange={(e) => { setStatus(e.target.value); syncQuery({ status: e.target.value }); }}>
              <option value="">All Statuses</option>
              {STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
        </div>

        {isLoading && <LoadingState />}
        {error && <div className="panel-body"><ErrorBanner error={error} onRetry={() => void refetch()} /></div>}
        {data && data.items.length === 0 && <EmptyState title="No assets matched" description="Try broadening your search or category filter." />}

        {data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Assets table">
              <table className="data-table">
                <thead>
                  <tr>
                    <SortableTh label="Tag" sortKey="assetTag" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Asset" sortKey="name" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Facility" sortKey="facility" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Category" sortKey="category" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Criticality" sortKey="criticality" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Status" sortKey="status" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col">Next Maint.</th>
                    <th scope="col" className="table-align-right">Open Risks</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((a) => (
                    <tr key={a.id}>
                      <td className="mono">{a.assetTag}</td>
                      <td>
                        <Link to={`/assets/${a.id}`} style={{ fontWeight: 600 }}>{a.name}</Link>
                        {a.locationWithinFacility && (
                          <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>{a.locationWithinFacility}</div>
                        )}
                      </td>
                      <td><Link to={`/facilities/${a.facilityId}`}>{a.facilityCode}</Link></td>
                      <td>{formatEnum(a.category)}</td>
                      <td>
                        <span className={`badge ${a.criticality === 'MissionCritical' ? 'badge-critical' : a.criticality === 'High' ? 'badge-high' : a.criticality === 'Medium' ? 'badge-moderate' : 'badge-low'}`}>
                          {formatEnum(a.criticality)}
                        </span>
                      </td>
                      <td>
                        <span className={`badge ${a.status === 'Operational' ? 'badge-low' : a.status === 'OutOfService' ? 'badge-critical' : 'badge-moderate'}`}>
                          {formatEnum(a.status)}
                        </span>
                      </td>
                      <td className="tabular">{formatDate(a.nextMaintenanceAt)}</td>
                      <td className="table-align-right tabular">{a.openFindingsCount}</td>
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
        title="Register Asset"
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setModalOpen(false)}>Cancel</button>
            <button type="submit" form="create-asset-form" className="btn btn-primary" disabled={createMutation.isPending}>
              {createMutation.isPending ? 'Saving...' : 'Create Asset'}
            </button>
          </>
        }
      >
        {formError && <div className="alert alert-error">{formError}</div>}
        <form id="create-asset-form" onSubmit={handleCreate} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="ast-fac">Facility *</label>
            <select id="ast-fac" value={form.facilityId || facilities?.[0]?.id || ''} onChange={(e) => setForm({ ...form, facilityId: e.target.value })}>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="ast-name">Asset Name *</label>
            <input id="ast-name" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ast-cat">Category</label>
            <select id="ast-cat" value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value as AssetCategory })}>
              {CATEGORIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ast-crit">Criticality</label>
            <select id="ast-crit" value={form.criticality} onChange={(e) => setForm({ ...form, criticality: e.target.value as AssetCriticality })}>
              {CRITICALITIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ast-status">Status</label>
            <select id="ast-status" value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value as AssetStatus })}>
              {STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ast-loc">Location in Facility</label>
            <input id="ast-loc" value={form.locationWithinFacility} onChange={(e) => setForm({ ...form, locationWithinFacility: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ast-mfg">Manufacturer</label>
            <input id="ast-mfg" value={form.manufacturer} onChange={(e) => setForm({ ...form, manufacturer: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ast-sn">Serial Number</label>
            <input id="ast-sn" value={form.serialNumber} onChange={(e) => setForm({ ...form, serialNumber: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ast-inst">Installed Date</label>
            <input id="ast-inst" type="date" value={form.installedAt} onChange={(e) => setForm({ ...form, installedAt: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="ast-maint">Next Maintenance Due</label>
            <input id="ast-maint" type="date" value={form.nextMaintenanceAt} onChange={(e) => setForm({ ...form, nextMaintenanceAt: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="ast-notes">Technical Notes</label>
            <textarea id="ast-notes" value={form.technicalNotes} onChange={(e) => setForm({ ...form, technicalNotes: e.target.value })} />
          </div>
        </form>
      </ModalDialog>
    </div>
  );
}
