import { useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { Copy, Search } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useToast } from '../components/ToastContext';
import { EmptyState, ErrorBanner, LoadingState, ModalDialog, Pagination } from '../components/UiPrimitives';
import type { AuditLogDto, PagedResult } from '../types/api';
import { formatDateTime } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';

export function AuditLogsPage() {
  const { notify } = useToast();
  const [searchParams, setSearchParams] = useSearchParams();
  const page = Math.max(1, Number(searchParams.get('page')) || 1);
  const pageSize = Math.min(100, Math.max(10, Number(searchParams.get('pageSize')) || 20));
  const setPage = (nextPage: number) => {
    setSearchParams((prev) => {
      const next = new URLSearchParams(prev);
      if (nextPage <= 1) next.delete('page');
      else next.set('page', String(nextPage));
      return next;
    }, { replace: true });
  };
  const [search, setSearch] = useState('');
  const debouncedSearch = useDebouncedValue(search, 250);
  const [entityType, setEntityType] = useState('');
  const [actionType, setActionType] = useState('');
  const debouncedActionType = useDebouncedValue(actionType, 250);
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [selected, setSelected] = useState<AuditLogDto | null>(null);

  const invalidDateRange = Boolean(fromDate && toDate && fromDate > toDate);

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['audit-logs', page, pageSize, debouncedSearch, entityType, debouncedActionType, fromDate, toDate],
    queryFn: ({ signal }) =>
      apiRequest<PagedResult<AuditLogDto>>(
        `/api/v1/audit-logs${buildQuery({
          page,
          pageSize,
          search: debouncedSearch,
          entityType,
          actionType: debouncedActionType,
          fromUtc: fromDate ? new Date(fromDate).toISOString() : undefined,
          toUtc: toDate ? new Date(`${toDate}T23:59:59Z`).toISOString() : undefined,
        })}`,
        { signal },
      ),
    enabled: !invalidDateRange,
  });

  const pretty = (raw?: string | null) => {
    if (!raw) return '—';
    try {
      return JSON.stringify(JSON.parse(raw), null, 2);
    } catch {
      return raw;
    }
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Audit Logs</h1>
          <p className="page-subtitle">Immutable append-only history of security and business-critical events. Edits and deletions are blocked server-side.</p>
        </div>
      </div>

      <div className="panel">
        <div className="toolbar">
          <div className="toolbar-group">
            <div className="search-input">
              <Search size={14} aria-hidden="true" />
              <input type="search" aria-label="Search audit logs" placeholder="Search action, user email, entity ID..." value={search} onChange={(e) => { setSearch(e.target.value); setPage(1); }} />
            </div>
            <select className="filter-select" aria-label="Filter by entity type" value={entityType} onChange={(e) => { setEntityType(e.target.value); setPage(1); }}>
              <option value="">All Entities</option>
              {['User', 'Organization', 'Facility', 'Asset', 'AssetMaintenanceRecord', 'Inspection', 'InspectionTemplate', 'RiskFinding', 'RiskScoringConfig', 'EscalationPolicy', 'CorrectiveAction', 'ImpairmentPermit', 'Notification', 'Attachment', 'Report'].map((t) => (
                <option key={t} value={t}>{t}</option>
              ))}
            </select>
            <input
              type="text"
              className="filter-select"
              aria-label="Filter by action type"
              placeholder="Action filter (e.g. Login)"
              value={actionType}
              onChange={(e) => { setActionType(e.target.value); setPage(1); }}
            />
            <input type="date" className="filter-select" aria-label="Audit logs from date" value={fromDate} onChange={(e) => { setFromDate(e.target.value); setPage(1); }} />
            <input type="date" className="filter-select" aria-label="Audit logs to date" value={toDate} onChange={(e) => { setToDate(e.target.value); setPage(1); }} />
            {(entityType || actionType || fromDate || toDate || search) && (
              <button
                type="button"
                className="btn btn-sm"
                onClick={() => { setSearch(''); setEntityType(''); setActionType(''); setFromDate(''); setToDate(''); setPage(1); }}
              >
                Reset
              </button>
            )}
          </div>
        </div>

        {invalidDateRange && (
          <div className="panel-body">
            <div className="alert alert-warn" role="status">
              From date must be on or before To date.
            </div>
          </div>
        )}
        {!invalidDateRange && isLoading && <LoadingState />}
        {!invalidDateRange && error && <div className="panel-body"><ErrorBanner error={error} onRetry={() => void refetch()} /></div>}
        {!invalidDateRange && data && data.items.length === 0 && <EmptyState title="No audit events matched" />}

        {!invalidDateRange && data && data.items.length > 0 && (
          <>
            <div className="table-wrapper" tabIndex={0} role="region" aria-label="Audit logs table">
              <table className="data-table">
                <thead>
                  <tr>
                    <th scope="col">Timestamp (UTC)</th>
                    <th scope="col">Actor</th>
                    <th scope="col">Action</th>
                    <th scope="col">Entity</th>
                    <th scope="col">Facility</th>
                    <th scope="col">Details</th>
                  </tr>
                </thead>
                <tbody>
                  {data.items.map((log) => (
                    <tr key={log.id}>
                      <td className="mono" style={{ fontSize: 11.5 }}>{formatDateTime(log.occurredAt)}</td>
                      <td>{log.userEmail ?? 'system'}</td>
                      <td><span className="badge badge-neutral mono">{log.actionType}</span></td>
                      <td>
                        <div>{log.entityType}</div>
                        <div className="mono" style={{ fontSize: 10.5, color: 'var(--text-muted)' }}>{log.entityId.slice(0, 16)}</div>
                      </td>
                      <td>{log.facilityName ?? '—'}</td>
                      <td>
                        <button type="button" className="btn btn-sm" onClick={() => setSelected(log)}>
                          Inspect
                        </button>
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
        open={selected !== null}
        onClose={() => setSelected(null)}
        title={selected ? `Audit Event — ${selected.actionType}` : 'Audit Event'}
        size="lg"
        footer={
          <div style={{ display: 'flex', gap: 8, justifyContent: 'flex-end', width: '100%' }}>
            {selected && (
              <button
                type="button"
                className="btn"
                onClick={() => {
                  void navigator.clipboard?.writeText(JSON.stringify(selected, null, 2))
                    .then(() => notify('Audit event JSON copied.', 'success'));
                }}
              >
                <Copy size={13} aria-hidden="true" /> Copy JSON
              </button>
            )}
            <button type="button" className="btn" onClick={() => setSelected(null)}>Close</button>
          </div>
        }
      >
        {selected && (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
            <div className="detail-kv">
              <div><div className="kv-label">Occurred At</div><div className="kv-value mono">{formatDateTime(selected.occurredAt)}</div></div>
              <div><div className="kv-label">User</div><div className="kv-value">{selected.userEmail ?? 'system'}</div></div>
              <div><div className="kv-label">Entity</div><div className="kv-value mono">{selected.entityType} / {selected.entityId}</div></div>
              <div><div className="kv-label">Correlation ID</div><div className="kv-value mono">{selected.correlationId ?? '—'}</div></div>
            </div>
            <div className="grid-2" style={{ marginBottom: 0 }}>
              <div>
                <div className="kv-label" style={{ marginBottom: 4 }}>Previous Value</div>
                <pre className="mono" style={{ background: 'var(--bg-surface-subtle)', border: '1px solid var(--border)', borderRadius: 4, padding: 10, fontSize: 11.5, overflow: 'auto', margin: 0 }}>{pretty(selected.previousValueJson)}</pre>
              </div>
              <div>
                <div className="kv-label" style={{ marginBottom: 4 }}>New Value</div>
                <pre className="mono" style={{ background: 'var(--bg-surface-subtle)', border: '1px solid var(--border)', borderRadius: 4, padding: 10, fontSize: 11.5, overflow: 'auto', margin: 0 }}>{pretty(selected.newValueJson)}</pre>
              </div>
            </div>
            {selected.metadataJson && (
              <div>
                <div className="kv-label" style={{ marginBottom: 4 }}>Metadata</div>
                <pre className="mono" style={{ background: 'var(--bg-surface-subtle)', border: '1px solid var(--border)', borderRadius: 4, padding: 10, fontSize: 11.5, overflow: 'auto', margin: 0 }}>{pretty(selected.metadataJson)}</pre>
              </div>
            )}
          </div>
        )}
      </ModalDialog>
    </div>
  );
}
