import { useEffect, useId, useRef, useState, type ReactNode } from 'react';
import { ArrowDown, ArrowUp, ArrowUpDown, ChevronLeft, ChevronRight, Download, Paperclip, Trash2, Upload, X } from 'lucide-react';
import { apiRequest, ApiError, buildQuery, downloadAuthorizedFile } from '../api/client';
import type { AttachmentDto, AttachmentEntityType, MatrixCellDto } from '../types/api';
import { formatBytes, formatDateTime } from '../utils/format';
import { useToast } from './ToastContext';

interface ModalProps {
  open: boolean;
  onClose: () => void;
  title: string;
  size?: 'md' | 'lg';
  children: ReactNode;
  footer?: ReactNode;
}

/**
 * Accessible modal using the native HTML <dialog> element (showModal / top-layer / Esc handling).
 * No manual role="dialog", aria-modal, or focus trap needed per Modern Web Guidance.
 */
export function ModalDialog({ open, onClose, title, size = 'md', children, footer }: ModalProps) {
  const ref = useRef<HTMLDialogElement>(null);
  const titleId = useId();

  useEffect(() => {
    const dialog = ref.current;
    if (!dialog) return;
    if (open && !dialog.open) {
      dialog.showModal();
    } else if (!open && dialog.open) {
      dialog.close();
    }
  }, [open]);

  return (
    <dialog
      ref={ref}
      className={size === 'lg' ? 'modal modal-lg' : 'modal'}
      aria-labelledby={titleId}
      onClose={() => {
        if (ref.current) ref.current.returnValue = '';
        onClose();
      }}
      onCancel={(e) => {
        e.preventDefault();
        onClose();
      }}
    >
      <div className="modal-header">
        <h2 id={titleId}>{title}</h2>
        <button type="button" className="btn btn-ghost btn-sm" onClick={onClose} aria-label="Close dialog">
          <X size={16} aria-hidden="true" />
        </button>
      </div>
      <div className="modal-body">{children}</div>
      {footer && <div className="modal-footer">{footer}</div>}
    </dialog>
  );
}

interface SortableHeaderProps {
  label: string;
  sortKey: string;
  activeSortBy?: string;
  activeSortDir?: 'asc' | 'desc';
  onSort: (key: string) => void;
  alignRight?: boolean;
}

export function SortableTh({ label, sortKey, activeSortBy, activeSortDir, onSort, alignRight }: SortableHeaderProps) {
  const isActive = activeSortBy?.toLowerCase() === sortKey.toLowerCase();
  const ariaSort = isActive ? (activeSortDir === 'desc' ? 'descending' : 'ascending') : undefined;

  return (
    <th scope="col" aria-sort={ariaSort} className={alignRight ? 'table-align-right' : undefined}>
      <button
        type="button"
        className="sort-btn"
        aria-description="Sortable"
        style={alignRight ? { justifyContent: 'flex-end' } : undefined}
        onClick={() => onSort(sortKey)}
      >
        <span>{label}</span>
        {isActive ? (
          activeSortDir === 'desc' ? (
            <ArrowDown size={13} aria-hidden="true" />
          ) : (
            <ArrowUp size={13} aria-hidden="true" />
          )
        ) : (
          <ArrowUpDown size={12} aria-hidden="true" style={{ opacity: 0.4 }} />
        )}
      </button>
    </th>
  );
}

interface PaginationProps {
  page: number;
  pageSize: number;
  totalCount: number;
  onPageChange: (nextPage: number) => void;
}

export function Pagination({ page, pageSize, totalCount, onPageChange }: PaginationProps) {
  const totalPages = Math.max(1, Math.ceil(totalCount / pageSize));
  const start = totalCount === 0 ? 0 : (page - 1) * pageSize + 1;
  const end = Math.min(totalCount, page * pageSize);

  return (
    <div className="table-pagination">
      <span className="tabular">
        Showing <strong>{start}</strong>–<strong>{end}</strong> of <strong>{totalCount}</strong>
      </span>
      <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
        <button
          type="button"
          className="btn btn-sm"
          disabled={page <= 1}
          onClick={() => onPageChange(page - 1)}
          aria-label="Previous page"
        >
          <ChevronLeft size={14} aria-hidden="true" />
          Prev
        </button>
        <span className="mono" style={{ padding: '0 6px', fontSize: 12 }}>
          {page} / {totalPages}
        </span>
        <button
          type="button"
          className="btn btn-sm"
          disabled={page >= totalPages}
          onClick={() => onPageChange(page + 1)}
          aria-label="Next page"
        >
          Next
          <ChevronRight size={14} aria-hidden="true" />
        </button>
      </div>
    </div>
  );
}

export function LoadingState({ message = 'Loading records...' }: { message?: string }) {
  return (
    <div className="state-box" role="status" aria-live="polite">
      <p>{message}</p>
    </div>
  );
}

export function EmptyState({ title, description, action }: { title: string; description?: string; action?: ReactNode }) {
  return (
    <div className="state-box">
      <h3>{title}</h3>
      {description && <p style={{ fontSize: 12.5, marginTop: 4 }}>{description}</p>}
      {action && <div style={{ marginTop: 12 }}>{action}</div>}
    </div>
  );
}

export function ErrorBanner({ error, onRetry }: { error: unknown; onRetry?: () => void }) {
  const [copied, setCopied] = useState(false);
  const message = error instanceof Error ? error.message : 'An unexpected error occurred.';
  const correlationId = error instanceof ApiError ? error.correlationId : undefined;
  return (
    <div className="alert alert-error" role="alert" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 12, flexWrap: 'wrap' }}>
      <div>
        <span>{message}</span>
        {correlationId && (
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, marginTop: 4, flexWrap: 'wrap' }}>
            <span className="mono" style={{ fontSize: 11, opacity: 0.9 }}>
              Reference ID: {correlationId}
            </span>
            <button
              type="button"
              className="btn btn-sm"
              style={{ padding: '1px 6px', fontSize: 10.5 }}
              onClick={() => {
                void navigator.clipboard?.writeText(correlationId).then(() => {
                  setCopied(true);
                  setTimeout(() => setCopied(false), 1800);
                });
              }}
            >
              {copied ? 'Copied' : 'Copy ID'}
            </button>
          </div>
        )}
      </div>
      {onRetry && (
        <button type="button" className="btn btn-sm" onClick={onRetry}>
          Retry
        </button>
      )}
    </div>
  );
}

interface RiskMatrixProps {
  cells: MatrixCellDto[];
  onCellClick?: (likelihood: number, severity: number) => void;
}

export function RiskMatrix({ cells, onCellClick }: RiskMatrixProps) {
  const cellMap = new Map<string, MatrixCellDto>();
  for (const c of cells) cellMap.set(`${c.likelihood}-${c.severity}`, c);

  return (
    <div>
      <div className="matrix-grid" role="grid" aria-label="5 by 5 Risk Matrix (Likelihood vs Severity)">
        <div className="matrix-row" role="row">
          <div className="matrix-axis-label" role="columnheader" title="Likelihood vs Severity">L\S</div>
          {[1, 2, 3, 4, 5].map((s) => (
            <div key={`sh-${s}`} className="matrix-axis-label" role="columnheader">S{s}</div>
          ))}
        </div>
        {[5, 4, 3, 2, 1].map((l) => (
          <div key={`row-${l}`} className="matrix-row" role="row">
            <div className="matrix-axis-label" role="rowheader">L{l}</div>
            {[1, 2, 3, 4, 5].map((s) => {
              const cell = cellMap.get(`${l}-${s}`);
              const score = cell?.score ?? l * s;
              const level = cell?.level ?? 'Low';
              const count = cell?.count ?? 0;
              return (
                <div key={`${l}-${s}`} className="matrix-gridcell" role="gridcell">
                  <button
                    type="button"
                    data-matrix-coord={`${l}-${s}`}
                    className={`matrix-cell level-${level} ${count === 0 ? 'zero' : ''}`}
                    onClick={() => onCellClick?.(l, s)}
                    onKeyDown={(e) => {
                      let nextL = l;
                      let nextS = s;
                      if (e.key === 'ArrowUp') nextL = Math.min(5, l + 1);
                      else if (e.key === 'ArrowDown') nextL = Math.max(1, l - 1);
                      else if (e.key === 'ArrowLeft') nextS = Math.max(1, s - 1);
                      else if (e.key === 'ArrowRight') nextS = Math.min(5, s + 1);
                      else if (e.key === 'Home') nextS = 1;
                      else if (e.key === 'End') nextS = 5;
                      else return;
                      e.preventDefault();
                      e.currentTarget
                        .closest('[role="grid"]')
                        ?.querySelector<HTMLButtonElement>(`button[data-matrix-coord="${nextL}-${nextS}"]`)
                        ?.focus();
                    }}
                    title={`Likelihood ${l} × Severity ${s} = Score ${score} (${level}): ${count} open finding(s)`}
                    aria-label={`Likelihood ${l}, Severity ${s}, Score ${score}, ${level}, ${count} open findings`}
                  >
                    <span className="matrix-cell-score">{score}</span>
                    <span className="matrix-cell-count">{count}</span>
                  </button>
                </div>
              );
            })}
          </div>
        ))}
      </div>
      <div style={{ display: 'flex', justifyContent: 'space-between', marginTop: 8, fontSize: 11, color: 'var(--text-muted)', flexWrap: 'wrap', gap: 6 }}>
        <span>Rows: Likelihood (L1 Rare → L5 Almost Certain)</span>
        <span>Cols: Severity (S1 Insignificant → S5 Catastrophic)</span>
      </div>
    </div>
  );
}

interface AttachmentPanelProps {
  entityType: AttachmentEntityType;
  entityId: string;
  canUpload: boolean;
}

export function AttachmentPanel({ entityType, entityId, canUpload }: AttachmentPanelProps) {
  const { notify } = useToast();
  const [items, setItems] = useState<AttachmentDto[]>([]);
  const [loading, setLoading] = useState(true);
  const [uploading, setUploading] = useState(false);
  const [error, setError] = useState<string | null>(null);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const load = async (signal?: AbortSignal) => {
    setLoading(true);
    setError(null);
    try {
      const data = await apiRequest<AttachmentDto[]>(
        `/api/v1/attachments${buildQuery({ entityType, entityId })}`,
        { signal },
      );
      if (!signal?.aborted) setItems(data);
    } catch (err) {
      if (signal?.aborted || (err instanceof DOMException && err.name === 'AbortError')) return;
      setError(err instanceof Error ? err.message : 'Failed to load attachments.');
    } finally {
      if (!signal?.aborted) setLoading(false);
    }
  };

  useEffect(() => {
    const controller = new AbortController();
    void load(controller.signal);
    return () => controller.abort();
    // eslint-disable-next-line react-hooks/exhaustive-deps
  }, [entityType, entityId]);

  const handleUpload = async (file: File) => {
    setUploading(true);
    setError(null);
    try {
      const fd = new FormData();
      fd.append('entityType', entityType);
      fd.append('entityId', entityId);
      fd.append('file', file);
      await apiRequest<AttachmentDto>('/api/v1/attachments', { method: 'POST', body: fd });
      notify(`Uploaded ${file.name}`, 'success');
      await load();
    } catch (err) {
      const msg = err instanceof Error ? err.message : 'Upload failed.';
      setError(msg);
      notify(msg, 'error');
    } finally {
      setUploading(false);
      if (fileInputRef.current) fileInputRef.current.value = '';
    }
  };

  const handleDelete = async (att: AttachmentDto) => {
    try {
      await apiRequest<void>(`/api/v1/attachments/${att.id}`, { method: 'DELETE' });
      notify(`Removed ${att.originalFileName}`, 'success');
      await load();
    } catch (err) {
      notify(err instanceof Error ? err.message : 'Delete failed.', 'error');
    }
  };

  return (
    <div className="panel">
      <div className="panel-header">
        <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
          <Paperclip size={15} aria-hidden="true" />
          <span className="panel-title">Evidence & Attachments ({items.length})</span>
        </div>
        {canUpload && (
          <div>
            <input
              ref={fileInputRef}
              type="file"
              accept=".pdf,.png,.jpg,.jpeg,.webp,.txt,.csv"
              className="sr-only"
              onChange={(e) => {
                const file = e.target.files?.[0];
                if (file) void handleUpload(file);
              }}
              aria-label="Upload supporting attachment"
            />
            <button
              type="button"
              className="btn btn-sm"
              disabled={uploading}
              onClick={() => fileInputRef.current?.click()}
            >
              <Upload size={13} aria-hidden="true" />
              {uploading ? 'Uploading...' : 'Attach File'}
            </button>
          </div>
        )}
      </div>
      <div className="panel-body">
        {error && <div className="alert alert-error">{error}</div>}
        {loading ? (
          <p style={{ color: 'var(--text-muted)', fontSize: 12.5 }}>Loading attachments...</p>
        ) : items.length === 0 ? (
          <p style={{ color: 'var(--text-muted)', fontSize: 12.5 }}>
            No supporting photos or documents attached yet. Permitted: PDF, PNG, JPG, WEBP, TXT, CSV (max 10 MB).
          </p>
        ) : (
          <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
            {items.map((att) => (
              <div
                key={att.id}
                style={{
                  display: 'flex',
                  alignItems: 'center',
                  justifyContent: 'space-between',
                  gap: 12,
                  padding: '8px 10px',
                  border: '1px solid var(--border)',
                  borderRadius: 'var(--radius-sm)',
                  flexWrap: 'wrap',
                }}
              >
                <div style={{ minWidth: 0 }}>
                  <div style={{ fontWeight: 500, fontSize: 12.5 }}>{att.originalFileName}</div>
                  <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>
                    {formatBytes(att.sizeBytes)} · Uploaded by {att.uploadedByName} · {formatDateTime(att.uploadedAt)}
                  </div>
                </div>
                <div style={{ display: 'flex', gap: 6 }}>
                  <button
                    type="button"
                    className="btn btn-sm"
                    onClick={() => {
                      downloadAuthorizedFile(`/api/v1/attachments/${att.id}/download`, att.originalFileName)
                        .catch((err) => notify(err instanceof Error ? err.message : 'Download failed.', 'error'));
                    }}
                  >
                    <Download size={13} aria-hidden="true" />
                    Download
                  </button>
                  {canUpload && (
                    <button
                      type="button"
                      className="btn btn-sm btn-danger"
                      aria-label={`Delete ${att.originalFileName}`}
                      onClick={() => void handleDelete(att)}
                    >
                      <Trash2 size={13} aria-hidden="true" />
                    </button>
                  )}
                </div>
              </div>
            ))}
          </div>
        )}
      </div>
    </div>
  );
}
