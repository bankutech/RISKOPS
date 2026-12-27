import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { Download, Plus, Search, X } from 'lucide-react';
import { apiRequest, buildQuery, downloadAuthorizedFile } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { EmptyState, ErrorBanner, LoadingState, ModalDialog, Pagination, SortableTh } from '../components/UiPrimitives';
import type { AssetDto, FacilityOptionDto, PagedResult, RiskCategory, RiskFindingDetailDto, RiskFindingStatus, RiskFindingSummaryDto, RiskLevel } from '../types/api';
import { findingBadgeClass, formatDate, formatEnum, riskBadgeClass } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

const LEVELS: RiskLevel[] = ['Critical', 'High', 'Moderate', 'Low'];
const CATEGORIES: RiskCategory[] = ['FireProtection', 'ElectricalHazard', 'ProcessSafety', 'NaturalHazard', 'WaterDamage', 'StructuralIntegrity', 'StorageHazard', 'EmergencyPreparedness', 'HumanElement', 'EquipmentBreakdown'];
const STATUSES: RiskFindingStatus[] = ['Open', 'InRemediation', 'Mitigated', 'Accepted', 'Closed'];

export function RisksPage() {
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const canCreate = hasRole('Administrator', 'RiskEngineer');

  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [facilityId, setFacilityId] = useState(searchParams.get('facilityId') ?? '');
  const [level, setLevel] = useState(searchParams.get('level') ?? '');
  const [category, setCategory] = useState(searchParams.get('category') ?? '');
  const [status, setStatus] = useState(searchParams.get('status') ?? '');
  const likelihood = searchParams.get('likelihood') ?? '';
  const severity = searchParams.get('severity') ?? '';

  const syncQuery = (updates: Record<string, string>) => {
    const next = new URLSearchParams(searchParams);
    for (const [k, v] of Object.entries(updates)) {
      if (!v) next.delete(k);
      else next.set(k, v);
    }
    setSearchParams(next, { replace: true });
    setPage(1);
  };
  const [sortBy, setSortBy] = useState('score');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('desc');
  const [modalOpen, setModalOpen] = useState(false);

  const [form, setForm] = useState({
    facilityId: '',
    assetId: '',
    title: '',
    description: '',
    category: 'FireProtection' as RiskCategory,
    likelihood: 3,
    severity: 4,
    assessmentRationale: '',
    recommendedAction: '',
  });
  const [formError, setFormError] = useState<string | null>(null);

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const activeFacilityForModal = form.facilityId || facilities?.[0]?.id || '';
  const { data: facAssets } = useQuery({
    queryKey: ['assets-for-facility', activeFacilityForModal],
    queryFn: () => apiRequest<PagedResult<AssetDto>>(`/api/v1/assets${buildQuery({ facilityId: activeFacilityForModal, pageSize: 50 })}`),
    enabled: modalOpen && Boolean(activeFacilityForModal),
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['risks', page, debouncedSearch, facilityId, level, category, status, likelihood, severity, sortBy, sortDir],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<RiskFindingSummaryDto>>(
        `/api/v1/risks${buildQuery({ page, pageSize: 15, search: debouncedSearch, facilityId, level, category, status, likelihood, severity, sortBy, sortDir })}`,
        { signal },
      ),
  });

  const createMutation = useMutation({
    mutationFn: () =>
      apiRequest<RiskFindingDetailDto>('/api/v1/risks', {
        method: 'POST',
        body: JSON.stringify({
          facilityId: activeFacilityForModal,
          assetId: form.assetId || null,
          title: form.title,
          description: form.description,
          category: form.category,
          likelihood: Number(form.likelihood),
          severity: Number(form.severity),
          assessmentRationale: form.assessmentRationale,
          recommendedAction: form.recommendedAction,
        }),
      }),
    onSuccess: (created) => {
      notify(`Created ${created.findingCode} (Score ${created.currentScore}/25 — ${created.currentLevel})`, 'success');
      setModalOpen(false);
      void qc.invalidateQueries({ queryKey: ['risks'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      navigate(`/risks/${created.id}`);
    },
    onError: (err) => setFormError(err instanceof Error ? err.message : 'Failed to create risk finding.'),
  });

  const handleSort = (key: string) => {
    if (sortBy === key) setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'));
    else { setSortBy(key); setSortDir('desc'); }
  };

  const clearMatrixFilter = () => {
    const next = new URLSearchParams(searchParams);
    next.delete('likelihood');
    next.delete('severity');
    setSearchParams(next);
    setPage(1);
  };

  const handleCreate = (e: FormEvent) => {
    e.preventDefault();
    setFormError(null);
    if (!form.title.trim() || !form.description.trim() || !form.assessmentRationale.trim() || !form.recommendedAction.trim()) {
      setFormError('Title, description, assessment rationale, and recommended action are required.');
      return;
    }
    createMutation.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Risk Register</h1>
          <p className="page-subtitle">Explainable Likelihood × Severity findings calculated authoritatively by the backend scoring engine.</p>
        </div>
        <div className="page-actions">
          <button
            type="button"
            className="btn"
            onClick={() => {
              downloadAuthorizedFile(
                `/api/v1/risks/export/csv${buildQuery({ facilityId, level, category, status, search })}`,
                'riskops-risk-register.csv',
              ).catch((err) => notify(err instanceof Error ? err.message : 'CSV export failed.', 'error'));
            }}
          >
            <Download size={14} aria-hidden="true" /> Export CSV
          </button>
          {canCreate && (
            <button type="button" className="btn btn-primary" onClick={() => setModalOpen(true)}>
              <Plus size={14} aria-hidden="true" /> Record Finding
            </button>
          )}
        </div>
      </div>

      {(likelihood || severity) && (
        <div className="alert alert-info" style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between' }}>
          <span>Filtered by 5×5 matrix cell: <strong>L{likelihood || '*'} × S{severity || '*'}</strong></span>
          <button type="button" className="btn btn-sm" onClick={clearMatrixFilter}><X size={13} aria-hidden="true" /> Clear Matrix Filter</button>
        </div>
      )}

      {data && (
        <div className="kpi-grid" style={{ marginBottom: 14 }}>
          <div className="kpi-card">
            <span className="kpi-label">Matching Findings</span>
            <span className="kpi-value">{data.totalCount}</span>
            <span className="kpi-meta">Across active filter scope</span>
          </div>
          <div className="kpi-card crit">
            <span className="kpi-label">Critical (Page)</span>
            <span className="kpi-value" style={{ color: data.items.some((r) => r.currentLevel === 'Critical') ? 'var(--risk-crit-text)' : undefined }}>
              {data.items.filter((r) => r.currentLevel === 'Critical').length}
            </span>
            <span className="kpi-meta">Immediate containment band</span>
          </div>
          <div className="kpi-card high">
            <span className="kpi-label">High (Page)</span>
            <span className="kpi-value">{data.items.filter((r) => r.currentLevel === 'High').length}</span>
            <span className="kpi-meta">Prioritized engineering SLA</span>
          </div>
          <div className="kpi-card ok">
            <span className="kpi-label">Open CAPA Links</span>
            <span className="kpi-value">{data.items.reduce((sum, r) => sum + r.openActionsCount, 0)}</span>
            <span className="kpi-meta">Active actions on visible page</span>
          </div>
        </div>
      )}

      <div className="panel">
        <div className="toolbar">
          <div className="toolbar-group">
            <div className="search-input">
              <Search size={14} aria-hidden="true" />
              <input type="search" aria-label="Search risk findings" placeholder="Search code, title, description..." value={search} onChange={(e) => { setSearch(e.target.value); syncQuery({ search: e.target.value }); }} />
            </div>
            <select className="filter-select" aria-label="Filter by facility" value={facilityId} onChange={(e) => { setFacilityId(e.target.value); syncQuery({ facilityId: e.target.value }); }}>
              <option value="">All Facilities</option>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
            <select className="filter-select" aria-label="Filter by risk level" value={level} onChange={(e) => { setLevel(e.target.value); syncQuery({ level: e.target.value }); }}>
              <option value="">All Levels</option>
              {LEVELS.map((l) => <option key={l} value={l}>{l}</option>)}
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
        {data && data.items.length === 0 && <EmptyState title="No risk findings matched" description="Clear filters or log a new finding." />}

        {data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Risk register table">
              <table className="data-table">
                <thead>
                  <tr>
                    <SortableTh label="Code" sortKey="code" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Finding" sortKey="title" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col">Facility / Asset</th>
                    <th scope="col">Category</th>
                    <SortableTh label="Score" sortKey="score" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} alignRight />
                    <SortableTh label="Level" sortKey="level" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Status" sortKey="status" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Identified" sortKey="identified" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((r) => (
                    <tr key={r.id}>
                      <td className="mono">{r.findingCode}</td>
                      <td>
                        <Link to={`/risks/${r.id}`} style={{ fontWeight: 600 }}>{r.title}</Link>
                        {r.inspectionNumber && <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{r.inspectionNumber}</div>}
                      </td>
                      <td>
                        <div>{r.facilityCode}</div>
                        {r.assetTag && <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{r.assetTag}</div>}
                      </td>
                      <td>{formatEnum(r.category)}</td>
                      <td className="table-align-right mono">
                        <strong>{r.currentScore}</strong>
                        <span style={{ color: 'var(--text-muted)', fontSize: 11 }}> ({r.currentLikelihood}×{r.currentSeverity})</span>
                      </td>
                      <td><span className={riskBadgeClass(r.currentLevel)}>{r.currentLevel}</span></td>
                      <td><span className={findingBadgeClass(r.status)}>{formatEnum(r.status)}</span></td>
                      <td className="tabular">{formatDate(r.identifiedAt)}</td>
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
        title="Record New Risk Finding"
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setModalOpen(false)}>Cancel</button>
            <button type="submit" form="create-risk-form" className="btn btn-primary" disabled={createMutation.isPending}>
              Save & Calculate Score
            </button>
          </>
        }
      >
        {formError && <div className="alert alert-error">{formError}</div>}
        <form id="create-risk-form" onSubmit={handleCreate} className="form-grid" noValidate>
          <div className="field">
            <label htmlFor="rk-fac">Facility *</label>
            <select id="rk-fac" value={activeFacilityForModal} onChange={(e) => setForm({ ...form, facilityId: e.target.value, assetId: '' })}>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="rk-asset">Affected Asset (optional)</label>
            <select id="rk-asset" value={form.assetId} onChange={(e) => setForm({ ...form, assetId: e.target.value })}>
              <option value="">Facility-wide / General</option>
              {facAssets?.items.map((a) => <option key={a.id} value={a.id}>{a.assetTag} — {a.name}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="rk-title">Risk Title *</label>
            <input id="rk-title" value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="rk-cat">Category</label>
            <select id="rk-cat" value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value as RiskCategory })}>
              {CATEGORIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
            </select>
          </div>
          <div className="field">
            <label>Preview Score (Server Authoritative)</label>
            <div style={{ padding: '7px 10px', background: 'var(--bg-surface-subtle)', border: '1px solid var(--border)', borderRadius: 4 }}>
              <span className="mono"><strong>{form.likelihood * form.severity}</strong> / 25</span>
              <span style={{ fontSize: 11, color: 'var(--text-muted)', marginLeft: 8 }}>Calculated & classified on save</span>
            </div>
          </div>
          <div className="field">
            <label htmlFor="rk-l">Likelihood (1 Rare – 5 Almost Certain)</label>
            <select id="rk-l" value={form.likelihood} onChange={(e) => setForm({ ...form, likelihood: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="rk-s">Severity (1 Insignificant – 5 Catastrophic)</label>
            <select id="rk-s" value={form.severity} onChange={(e) => setForm({ ...form, severity: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="rk-desc">Description *</label>
            <textarea id="rk-desc" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="rk-rat">Assessment Rationale *</label>
            <textarea id="rk-rat" value={form.assessmentRationale} onChange={(e) => setForm({ ...form, assessmentRationale: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="rk-rec">Recommended Corrective Action *</label>
            <textarea id="rk-rec" value={form.recommendedAction} onChange={(e) => setForm({ ...form, recommendedAction: e.target.value })} />
          </div>
        </form>
      </ModalDialog>
    </div>
  );
}
