import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { Plus, Search } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { EmptyState, ErrorBanner, LoadingState, ModalDialog, Pagination, SortableTh } from '../components/UiPrimitives';
import type { FacilityDto, FacilityStatus, FacilityType, PagedResult } from '../types/api';
import { formatEnum } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

const FACILITY_TYPES: FacilityType[] = ['Manufacturing', 'Warehouse', 'ColdChain', 'ChemicalStorage', 'DataCenter', 'Utilities', 'OfficeCommercial', 'LogisticsHub'];
const FACILITY_STATUSES: FacilityStatus[] = ['Active', 'Commissioning', 'UnderMaintenance', 'Inactive'];

export function FacilitiesPage() {
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const qc = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const isAdmin = hasRole('Administrator');

  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [typeFilter, setTypeFilter] = useState(searchParams.get('type') ?? '');
  const [statusFilter, setStatusFilter] = useState(searchParams.get('status') ?? '');
  const [sortBy, setSortBy] = useState('code');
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
    name: '',
    type: 'Manufacturing' as FacilityType,
    status: 'Active' as FacilityStatus,
    addressLine: '',
    city: '',
    stateProvince: '',
    country: 'India',
    postalCode: '',
    floorAreaSqMeters: '10000',
    yearBuilt: '2020',
    occupantCount: '100',
    primaryOperations: '',
    notes: '',
  });
  const [formError, setFormError] = useState<string | null>(null);

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['facilities', page, debouncedSearch, typeFilter, statusFilter, sortBy, sortDir],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<FacilityDto>>(
        `/api/v1/facilities${buildQuery({ page, pageSize: 12, search: debouncedSearch, type: typeFilter, status: statusFilter, sortBy, sortDir })}`,
        { signal },
      ),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      apiRequest<FacilityDto>('/api/v1/facilities', {
        method: 'POST',
        body: JSON.stringify({
          name: form.name,
          type: form.type,
          status: form.status,
          addressLine: form.addressLine,
          city: form.city,
          stateProvince: form.stateProvince,
          country: form.country,
          postalCode: form.postalCode,
          floorAreaSqMeters: Number(form.floorAreaSqMeters),
          yearBuilt: form.yearBuilt ? Number(form.yearBuilt) : null,
          occupantCount: form.occupantCount ? Number(form.occupantCount) : null,
          primaryOperations: form.primaryOperations || null,
          notes: form.notes || null,
        }),
      }),
    onSuccess: (created) => {
      notify(`Registered facility ${created.code}`, 'success');
      setModalOpen(false);
      setFormError(null);
      setForm((f) => ({ ...f, name: '', addressLine: '', city: '', stateProvince: '', postalCode: '', primaryOperations: '', notes: '' }));
      void qc.invalidateQueries({ queryKey: ['facilities'] });
      void qc.invalidateQueries({ queryKey: ['facility-options'] });
    },
    onError: (err) => setFormError(err instanceof Error ? err.message : 'Failed to create facility.'),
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
    if (!form.name.trim() || !form.addressLine.trim() || !form.city.trim()) {
      setFormError('Name, address, and city are required.');
      return;
    }
    createMutation.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Facilities</h1>
          <p className="page-subtitle">Industrial and commercial sites within your authorized scope.</p>
        </div>
        {isAdmin && (
          <div className="page-actions">
            <button type="button" className="btn btn-primary" onClick={() => setModalOpen(true)}>
              <Plus size={14} aria-hidden="true" />
              Register Facility
            </button>
          </div>
        )}
      </div>

      <div className="panel">
        <div className="toolbar">
          <div className="toolbar-group">
            <div className="search-input">
              <Search size={14} aria-hidden="true" />
              <input
                type="search"
                aria-label="Search facilities"
                placeholder="Search code, name, city..."
                value={search}
                onChange={(e) => {
                  setSearch(e.target.value);
                  syncQuery({ search: e.target.value });
                }}
              />
            </div>
            <select
              className="filter-select"
              aria-label="Filter by facility type"
              value={typeFilter}
              onChange={(e) => {
                setTypeFilter(e.target.value);
                syncQuery({ type: e.target.value });
              }}
            >
              <option value="">All Types</option>
              {FACILITY_TYPES.map((t) => <option key={t} value={t}>{formatEnum(t)}</option>)}
            </select>
            <select
              className="filter-select"
              aria-label="Filter by status"
              value={statusFilter}
              onChange={(e) => {
                setStatusFilter(e.target.value);
                syncQuery({ status: e.target.value });
              }}
            >
              <option value="">All Statuses</option>
              {FACILITY_STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
        </div>

        {isLoading && <LoadingState />}
        {error && <div className="panel-body"><ErrorBanner error={error} onRetry={() => void refetch()} /></div>}

        {data && data.items.length === 0 && (
          <EmptyState title="No facilities found" description="Adjust filters or register a new facility." />
        )}

        {data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Facilities table">
              <table className="data-table">
                <thead>
                  <tr>
                    <SortableTh label="Code" sortKey="code" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Facility" sortKey="name" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col">Type</th>
                    <SortableTh label="Location" sortKey="city" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Status" sortKey="status" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col" className="table-align-right">Assets</th>
                    <th scope="col" className="table-align-right">Open Risks</th>
                    <th scope="col" className="table-align-right">Critical</th>
                    <th scope="col" className="table-align-right">Overdue</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((f) => (
                    <tr key={f.id}>
                      <td className="mono">{f.code}</td>
                      <td>
                        <Link to={`/facilities/${f.id}`} style={{ fontWeight: 600 }}>{f.name}</Link>
                        {f.managers.length > 0 && (
                          <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>
                            Mgr: {f.managers.map((m) => m.fullName).join(', ')}
                          </div>
                        )}
                      </td>
                      <td>{formatEnum(f.type)}</td>
                      <td>{f.city}, {f.country}</td>
                      <td>
                        <span className={`badge ${f.status === 'Active' ? 'badge-low' : f.status === 'UnderMaintenance' ? 'badge-moderate' : 'badge-neutral'}`}>
                          {formatEnum(f.status)}
                        </span>
                      </td>
                      <td className="table-align-right tabular">{f.assetCount}</td>
                      <td className="table-align-right tabular">{f.openFindingsCount}</td>
                      <td className="table-align-right tabular">
                        {f.criticalFindingsCount > 0 ? <span className="badge badge-critical">{f.criticalFindingsCount}</span> : '0'}
                      </td>
                      <td className="table-align-right tabular">
                        {f.overdueActionsCount > 0 ? <span className="badge badge-high">{f.overdueActionsCount}</span> : '0'}
                      </td>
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
        title="Register New Facility"
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setModalOpen(false)}>Cancel</button>
            <button type="submit" form="create-facility-form" className="btn btn-primary" disabled={createMutation.isPending}>
              {createMutation.isPending ? 'Saving...' : 'Create Facility'}
            </button>
          </>
        }
      >
        {formError && <div className="alert alert-error">{formError}</div>}
        <form id="create-facility-form" onSubmit={handleCreate} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="fac-name">Facility Name *</label>
            <input id="fac-name" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-type">Facility Type</label>
            <select id="fac-type" value={form.type} onChange={(e) => setForm({ ...form, type: e.target.value as FacilityType })}>
              {FACILITY_TYPES.map((t) => <option key={t} value={t}>{formatEnum(t)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="fac-status">Status</label>
            <select id="fac-status" value={form.status} onChange={(e) => setForm({ ...form, status: e.target.value as FacilityStatus })}>
              {FACILITY_STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="fac-addr">Address Line *</label>
            <input id="fac-addr" required value={form.addressLine} onChange={(e) => setForm({ ...form, addressLine: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-city">City *</label>
            <input id="fac-city" required value={form.city} onChange={(e) => setForm({ ...form, city: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-state">State / Province *</label>
            <input id="fac-state" required value={form.stateProvince} onChange={(e) => setForm({ ...form, stateProvince: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-country">Country *</label>
            <input id="fac-country" required value={form.country} onChange={(e) => setForm({ ...form, country: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-postal">Postal Code *</label>
            <input id="fac-postal" required value={form.postalCode} onChange={(e) => setForm({ ...form, postalCode: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-area">Floor Area (m²)</label>
            <input id="fac-area" type="number" min="1" value={form.floorAreaSqMeters} onChange={(e) => setForm({ ...form, floorAreaSqMeters: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="fac-year">Year Built</label>
            <input id="fac-year" type="number" value={form.yearBuilt} onChange={(e) => setForm({ ...form, yearBuilt: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="fac-ops">Primary Operations</label>
            <textarea id="fac-ops" value={form.primaryOperations} onChange={(e) => setForm({ ...form, primaryOperations: e.target.value })} />
          </div>
        </form>
      </ModalDialog>
    </div>
  );
}
