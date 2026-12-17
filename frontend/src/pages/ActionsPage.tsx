import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { Link, useSearchParams } from 'react-router-dom';
import { Download, Search } from 'lucide-react';
import { apiRequest, buildQuery, downloadAuthorizedFile } from '../api/client';
import { EmptyState, ErrorBanner, LoadingState, Pagination, SortableTh } from '../components/UiPrimitives';
import { useToast } from '../components/ToastContext';
import type { ActionPriority, CorrectiveActionStatus, CorrectiveActionSummaryDto, EscalationPolicyDto, FacilityOptionDto, PagedResult } from '../types/api';
import { actionBadgeClass, formatDate, formatEnum, priorityBadgeClass, riskBadgeClass } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

const STATUSES: CorrectiveActionStatus[] = ['Open', 'Assigned', 'InProgress', 'PendingVerification', 'Completed', 'Reopened', 'Cancelled'];
const PRIORITIES: ActionPriority[] = ['Critical', 'High', 'Medium', 'Low'];

export function ActionsPage() {
  const [searchParams, setSearchParams] = useSearchParams();
  const { notify } = useToast();
  const [page, setPage] = useState(1);
  const [search, setSearch] = useState(searchParams.get('search') ?? '');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [facilityId, setFacilityId] = useState(searchParams.get('facilityId') ?? '');
  const [status, setStatus] = useState(searchParams.get('status') ?? '');
  const [priority, setPriority] = useState(searchParams.get('priority') ?? '');
  const [overdueOnly, setOverdueOnly] = useState(searchParams.get('overdueOnly') === 'true');
  const [sortBy, setSortBy] = useState('due');
  const [sortDir, setSortDir] = useState<'asc' | 'desc'>('asc');

  const syncQuery = (updates: Record<string, string | boolean>) => {
    const next = new URLSearchParams(searchParams);
    for (const [k, v] of Object.entries(updates)) {
      if (!v) next.delete(k);
      else next.set(k, String(v));
    }
    setSearchParams(next, { replace: true });
    setPage(1);
  };

  const { data: policy } = useQuery({
    queryKey: ['escalation-policy'],
    queryFn: () => apiRequest<EscalationPolicyDto>('/api/v1/admin/escalation-policy'),
  });

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['actions', page, debouncedSearch, facilityId, status, priority, overdueOnly, sortBy, sortDir],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<CorrectiveActionSummaryDto>>(
        `/api/v1/actions${buildQuery({ page, pageSize: 15, search: debouncedSearch, facilityId, status, priority, overdueOnly: overdueOnly || undefined, sortBy, sortDir })}`,
        { signal },
      ),
  });

  const handleSort = (key: string) => {
    if (sortBy === key) setSortDir((d) => (d === 'asc' ? 'desc' : 'asc'));
    else { setSortBy(key); setSortDir('asc'); }
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Corrective Actions</h1>
          <p className="page-subtitle">
            Preventive remediation workflow with overdue escalation (T1: 1–{policy?.tier1MaxDays ?? 7}d, T2: {(policy?.tier1MaxDays ?? 7) + 1}–{policy?.tier2MaxDays ?? 14}d, T3: &gt;{policy?.tier2MaxDays ?? 14}d).
          </p>
        </div>
        <div className="page-actions">
          <button
            type="button"
            className="btn"
            onClick={() => {
              downloadAuthorizedFile(
                `/api/v1/actions/export/csv${buildQuery({ facilityId, status, overdueOnly: overdueOnly || undefined })}`,
                'riskops-corrective-actions.csv',
              ).catch((err) => notify(err instanceof Error ? err.message : 'CSV export failed.', 'error'));
            }}
          >
            <Download size={14} aria-hidden="true" /> Export CSV
          </button>
          <button
            type="button"
            className="btn"
            onClick={() => {
              downloadAuthorizedFile(
                `/api/v1/reports/corrective-actions${buildQuery({ facilityId, overdueOnly })}`,
                overdueOnly ? 'riskops-overdue-actions.pdf' : 'riskops-corrective-actions.pdf',
              ).catch((err) => notify(err instanceof Error ? err.message : 'PDF download failed.', 'error'));
            }}
          >
            <Download size={14} aria-hidden="true" /> Export PDF
          </button>
        </div>
      </div>

      <div className="panel">
        <div className="toolbar">
          <div className="toolbar-group">
            <div className="search-input">
              <Search size={14} aria-hidden="true" />
              <input type="search" aria-label="Search corrective actions" placeholder="Search action, risk code, title..." value={search} onChange={(e) => { setSearch(e.target.value); syncQuery({ search: e.target.value }); }} />
            </div>
            <select className="filter-select" aria-label="Filter by facility" value={facilityId} onChange={(e) => { setFacilityId(e.target.value); syncQuery({ facilityId: e.target.value }); }}>
              <option value="">All Facilities</option>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
            <select className="filter-select" aria-label="Filter by status" value={status} onChange={(e) => { setStatus(e.target.value); syncQuery({ status: e.target.value }); }}>
              <option value="">All Statuses</option>
              {STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
            <select className="filter-select" aria-label="Filter by priority" value={priority} onChange={(e) => { setPriority(e.target.value); syncQuery({ priority: e.target.value }); }}>
              <option value="">All Priorities</option>
              {PRIORITIES.map((p) => <option key={p} value={p}>{p}</option>)}
            </select>
            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12.5, cursor: 'pointer' }}>
              <input type="checkbox" checked={overdueOnly} onChange={(e) => { setOverdueOnly(e.target.checked); syncQuery({ overdueOnly: e.target.checked }); }} />
              Overdue Only
            </label>
          </div>
        </div>

        {isLoading && <LoadingState />}
        {error && <div className="panel-body"><ErrorBanner error={error} onRetry={() => void refetch()} /></div>}
        {data && data.items.length === 0 && <EmptyState title="No corrective actions matched" description="Create corrective actions from any Risk Finding detail page." />}

        {data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Corrective actions table">
              <table className="data-table">
                <thead>
                  <tr>
                    <SortableTh label="Action" sortKey="code" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Title & Linked Risk" sortKey="title" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col">Owner</th>
                    <SortableTh label="Priority" sortKey="priority" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <SortableTh label="Status" sortKey="status" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                    <th scope="col" style={{ minWidth: 100 }}>Progress</th>
                    <SortableTh label="Due Date" sortKey="due" activeSortBy={sortBy} activeSortDir={sortDir} onSort={handleSort} />
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((a) => (
                    <tr key={a.id}>
                      <td>
                        <div className="mono">{a.actionCode}</div>
                        <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>{a.facilityCode}</div>
                      </td>
                      <td>
                        <Link to={`/actions/${a.id}`} style={{ fontWeight: 600 }}>{a.title}</Link>
                        <div style={{ fontSize: 11, color: 'var(--text-muted)', display: 'flex', gap: 6, alignItems: 'center', marginTop: 2 }}>
                          <span className="mono">{a.riskFindingCode}</span>
                          <span className={riskBadgeClass(a.riskLevel)} style={{ padding: '0 5px', fontSize: 10 }}>{a.riskLevel}</span>
                        </div>
                      </td>
                      <td>{a.assignedToName ?? <span style={{ color: 'var(--text-muted)' }}>Unassigned</span>}</td>
                      <td><span className={priorityBadgeClass(a.priority)}>{a.priority}</span></td>
                      <td><span className={actionBadgeClass(a.status)}>{formatEnum(a.status)}</span></td>
                      <td>
                        <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                          <div className="progress-track"><div className="progress-fill" style={{ width: `${a.progressPercent}%` }} /></div>
                          <span className="mono" style={{ fontSize: 11, width: 32 }}>{a.progressPercent}%</span>
                        </div>
                      </td>
                      <td>
                        <div className="tabular" style={{ color: a.isOverdue ? 'var(--risk-crit-text)' : undefined, fontWeight: a.isOverdue ? 600 : 400 }}>
                          {formatDate(a.dueDate)}
                        </div>
                        {a.isOverdue && <span className="badge badge-critical mono" style={{ fontSize: 10, padding: '0 5px' }}>OVERDUE T{a.escalationLevel}</span>}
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
    </div>
  );
}
