import { useEffect, useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, Download, Plus } from 'lucide-react';
import { apiRequest } from '../api/client';
import { downloadAuthorizedFile } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { AttachmentPanel, ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import type { InspectionDetailDto, InspectionItemDto, InspectionItemResponse, RiskCategory } from '../types/api';
import { formatDate, formatDateTime, formatEnum, inspectionBadgeClass, riskBadgeClass } from '../utils/format';

const RESPONSES: InspectionItemResponse[] = ['Pending', 'Pass', 'Fail', 'ObservationNeeded', 'NotApplicable'];
const CATEGORIES: RiskCategory[] = ['FireProtection', 'ElectricalHazard', 'ProcessSafety', 'NaturalHazard', 'WaterDamage', 'StructuralIntegrity', 'StorageHazard', 'EmergencyPreparedness', 'HumanElement', 'EquipmentBreakdown'];

interface QueuedChecklistUpdate {
  itemId: string;
  assetId: string | null;
  category: RiskCategory;
  prompt: string;
  response: InspectionItemResponse;
  observationNotes: string;
  sortOrder: number;
  queuedAt: string;
}

function offlineQueueKey(inspectionId: string): string {
  return `riskops.offline.inspection.${inspectionId}`;
}

function readOfflineQueue(inspectionId?: string): QueuedChecklistUpdate[] {
  if (!inspectionId) return [];
  try {
    const raw = localStorage.getItem(offlineQueueKey(inspectionId));
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

function writeOfflineQueue(inspectionId: string, queue: QueuedChecklistUpdate[]): void {
  try {
    if (queue.length === 0) {
      localStorage.removeItem(offlineQueueKey(inspectionId));
    } else {
      localStorage.setItem(offlineQueueKey(inspectionId), JSON.stringify(queue));
    }
  } catch {
    // Ignore storage quota or restricted-environment errors
  }
}

export function InspectionDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const qc = useQueryClient();
  const canEdit = hasRole('Administrator', 'RiskEngineer');

  const [reviewModal, setReviewModal] = useState<'submit' | 'approve' | 'return' | null>(null);
  const [reviewNotes, setReviewNotes] = useState('');
  const [itemModal, setItemModal] = useState(false);
  const [findingItem, setFindingItem] = useState<InspectionItemDto | null>(null);

  const [newItem, setNewItem] = useState({ category: 'FireProtection' as RiskCategory, prompt: '', response: 'Pending' as InspectionItemResponse, observationNotes: '' });
  const [findingForm, setFindingForm] = useState({ title: '', description: '', likelihood: 3, severity: 4, assessmentRationale: '', recommendedAction: '' });
  const [offlineQueue, setOfflineQueue] = useState<QueuedChecklistUpdate[]>(() => readOfflineQueue(id));
  const [syncingQueue, setSyncingQueue] = useState(false);

  useEffect(() => {
    setOfflineQueue(readOfflineQueue(id));
  }, [id]);

  const hasUnsavedWork = reviewModal !== null || itemModal || findingItem !== null;
  useEffect(() => {
    if (!hasUnsavedWork) return;
    const onBeforeUnload = (e: BeforeUnloadEvent) => {
      e.preventDefault();
      e.returnValue = '';
    };
    window.addEventListener('beforeunload', onBeforeUnload);
    return () => window.removeEventListener('beforeunload', onBeforeUnload);
  }, [hasUnsavedWork]);

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['inspection-detail', id],
    queryFn: () => apiRequest<InspectionDetailDto>(`/api/v1/inspections/${id}`),
    enabled: Boolean(id),
  });

  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: ['inspection-detail', id] });
    void qc.invalidateQueries({ queryKey: ['inspections'] });
  };

  const transition = useMutation({
    mutationFn: ({ action, notes }: { action: 'start' | 'submit' | 'begin-review' | 'return' | 'approve'; notes?: string }) =>
      apiRequest<InspectionDetailDto>(`/api/v1/inspections/${id}/${action}`, {
        method: 'POST',
        body: action === 'start' || action === 'begin-review' ? undefined : JSON.stringify({ reviewNotes: notes ?? '' }),
      }),
    onSuccess: (updated) => {
      notify(`Inspection moved to ${formatEnum(updated.status)}`, 'success');
      setReviewModal(null);
      setReviewNotes('');
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Transition failed.', 'error'),
  });

  const queueChecklistUpdate = (item: InspectionItemDto, response: InspectionItemResponse, notes: string) => {
    if (!id) return;
    const entry: QueuedChecklistUpdate = {
      itemId: item.id,
      assetId: item.assetId ?? null,
      category: item.category,
      prompt: item.prompt,
      response,
      observationNotes: notes,
      sortOrder: item.sortOrder,
      queuedAt: new Date().toISOString(),
    };
    setOfflineQueue((prev) => {
      const next = [...prev.filter((q) => q.itemId !== item.id), entry];
      writeOfflineQueue(id, next);
      return next;
    });
    notify('Offline: checklist change queued locally.', 'info');
  };

  const flushOfflineQueue = async () => {
    if (!id || syncingQueue) return;
    const current = readOfflineQueue(id);
    if (current.length === 0) return;

    setSyncingQueue(true);
    let syncedCount = 0;
    const remaining = [...current];

    try {
      for (const entry of current) {
        try {
          await apiRequest(`/api/v1/inspections/${id}/items/${entry.itemId}`, {
            method: 'PUT',
            body: JSON.stringify({
              assetId: entry.assetId,
              category: entry.category,
              prompt: entry.prompt,
              response: entry.response,
              observationNotes: entry.observationNotes,
              sortOrder: entry.sortOrder,
            }),
          });
          syncedCount += 1;
          remaining.shift();
        } catch {
          break;
        }
      }
      writeOfflineQueue(id, remaining);
      setOfflineQueue(remaining);
      if (syncedCount > 0) {
        notify(`Synced ${syncedCount} offline checklist update(s).`, 'success');
        invalidate();
      }
    } finally {
      setSyncingQueue(false);
    }
  };

  useEffect(() => {
    const onOnline = () => {
      void flushOfflineQueue();
    };
    window.addEventListener('online', onOnline);
    return () => window.removeEventListener('online', onOnline);
  }, [id]);

  const updateItem = useMutation({
    mutationFn: async ({ item, response, notes }: { item: InspectionItemDto; response: InspectionItemResponse; notes: string }) => {
      if (typeof navigator !== 'undefined' && navigator.onLine === false) {
        queueChecklistUpdate(item, response, notes);
        return { queued: true as const };
      }
      try {
        await apiRequest(`/api/v1/inspections/${id}/items/${item.id}`, {
          method: 'PUT',
          body: JSON.stringify({
            assetId: item.assetId ?? null,
            category: item.category,
            prompt: item.prompt,
            response,
            observationNotes: notes,
            sortOrder: item.sortOrder,
          }),
        });
        return { queued: false as const };
      } catch (err) {
        const isNetworkError =
          err instanceof TypeError ||
          (typeof navigator !== 'undefined' && navigator.onLine === false);
        if (isNetworkError) {
          queueChecklistUpdate(item, response, notes);
          return { queued: true as const };
        }
        throw err;
      }
    },
    onSuccess: (result) => {
      if (result.queued) return;
      notify('Checklist item saved', 'success');
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to update item.', 'error'),
  });

  const addItem = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/inspections/${id}/items`, {
        method: 'POST',
        body: JSON.stringify({
          assetId: null,
          category: newItem.category,
          prompt: newItem.prompt,
          response: newItem.response,
          observationNotes: newItem.observationNotes || null,
          sortOrder: (data?.items.length ?? 0) + 1,
        }),
      }),
    onSuccess: () => {
      notify('Checklist item added', 'success');
      setItemModal(false);
      setNewItem({ category: 'FireProtection', prompt: '', response: 'Pending', observationNotes: '' });
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to add item.', 'error'),
  });

  const createFinding = useMutation({
    mutationFn: () =>
      apiRequest('/api/v1/risks', {
        method: 'POST',
        body: JSON.stringify({
          facilityId: data!.facilityId,
          assetId: findingItem?.assetId ?? null,
          inspectionId: data!.id,
          inspectionItemId: findingItem?.id ?? null,
          title: findingForm.title,
          description: findingForm.description,
          category: findingItem?.category ?? 'FireProtection',
          likelihood: Number(findingForm.likelihood),
          severity: Number(findingForm.severity),
          assessmentRationale: findingForm.assessmentRationale,
          recommendedAction: findingForm.recommendedAction,
        }),
      }),
    onSuccess: () => {
      notify('Risk finding created with server-calculated score', 'success');
      setFindingItem(null);
      invalidate();
      void qc.invalidateQueries({ queryKey: ['risks'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to record finding.', 'error'),
  });

  if (isLoading) return <LoadingState message="Loading inspection..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const editableItems = canEdit && (data.status === 'Draft' || data.status === 'InProgress');

  const submitFinding = (e: FormEvent) => {
    e.preventDefault();
    if (!findingForm.title.trim() || !findingForm.description.trim() || !findingForm.assessmentRationale.trim() || !findingForm.recommendedAction.trim()) {
      notify('Complete all required risk finding fields.', 'error');
      return;
    }
    createFinding.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <Link to="/inspections" style={{ fontSize: 12, display: 'inline-flex', alignItems: 'center', gap: 4, marginBottom: 6 }}>
            <ArrowLeft size={13} aria-hidden="true" /> Back to Inspections
          </Link>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
            <h1 className="page-title">{data.title}</h1>
            <span className={inspectionBadgeClass(data.status)}>{formatEnum(data.status)}</span>
          </div>
          <p className="page-subtitle">
            <span className="mono">{data.inspectionNumber}</span> · <Link to={`/facilities/${data.facilityId}`}>{data.facilityCode} — {data.facilityName}</Link> · Scheduled {formatDate(data.scheduledDate)}
          </p>
        </div>

        <div className="page-actions">
            <button type="button" className="btn btn-sm" onClick={() => window.print()}>
              Print Summary
            </button>
            <button
              type="button"
              className="btn"
              onClick={() => {
                downloadAuthorizedFile(`/api/v1/reports/inspections/${data.id}`, `${data.inspectionNumber}.pdf`)
                .catch((err) => notify(err instanceof Error ? err.message : 'PDF download failed.', 'error'));
            }}
          >
            <Download size={14} aria-hidden="true" /> Export PDF
          </button>

          {canEdit && data.status === 'Draft' && (
            <button type="button" className="btn btn-primary" onClick={() => transition.mutate({ action: 'start' })}>
              Start Inspection
            </button>
          )}
          {canEdit && data.status === 'InProgress' && (
            <button type="button" className="btn btn-primary" onClick={() => setReviewModal('submit')}>
              Submit for Review
            </button>
          )}
          {canEdit && data.status === 'Submitted' && (
            <button type="button" className="btn btn-primary" onClick={() => transition.mutate({ action: 'begin-review' })}>
              Begin Review
            </button>
          )}
          {canEdit && data.status === 'UnderReview' && (
            <>
              <button type="button" className="btn btn-danger" onClick={() => setReviewModal('return')}>
                Return for Rework
              </button>
              <button type="button" className="btn btn-primary" onClick={() => setReviewModal('approve')}>
                Approve Inspection
              </button>
            </>
          )}
        </div>
      </div>

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-body">
          <div className="detail-kv">
            <div><div className="kv-label">Lead Inspector</div><div className="kv-value">{data.leadInspectorName}</div></div>
            <div><div className="kv-label">Reviewer</div><div className="kv-value">{data.reviewedByName ?? 'Pending'}</div></div>
            <div><div className="kv-label">Type</div><div className="kv-value">{formatEnum(data.type)}</div></div>
            <div><div className="kv-label">Approved At</div><div className="kv-value">{formatDateTime(data.approvedAt)}</div></div>
            {data.templateName && <div><div className="kv-label">Checklist Template</div><div className="kv-value">{data.templateName}</div></div>}
            {data.recurrenceIntervalDays && (
              <div>
                <div className="kv-label">Recurrence</div>
                <div className="kv-value">
                  Every {data.recurrenceIntervalDays} days
                  {data.nextScheduledDate && <> · Next: {formatDate(data.nextScheduledDate)}</>}
                  {data.spawnedNextInspectionId && (
                    <> · <Link to={`/inspections/${data.spawnedNextInspectionId}`}>Open Scheduled Draft</Link></>
                  )}
                </div>
              </div>
            )}
            {data.scopeSummary && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Scope</div><div className="kv-value">{data.scopeSummary}</div></div>}
            {data.assets.length > 0 && (
              <div style={{ gridColumn: '1 / -1' }}>
                <div className="kv-label" style={{ marginBottom: 4 }}>Linked Facility Assets ({data.assets.length})</div>
                <div style={{ display: 'flex', flexWrap: 'wrap', gap: 6 }}>
                  {data.assets.map((a) => (
                    <Link key={a.id} to={`/assets/${a.id}`} className="badge badge-neutral" style={{ textDecoration: 'none' }}>
                      <span className="mono">{a.assetTag}</span> · {a.name}
                    </Link>
                  ))}
                </div>
              </div>
            )}
            {data.summaryNotes && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Summary Notes</div><div className="kv-value">{data.summaryNotes}</div></div>}
            {data.reviewNotes && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Review Notes</div><div className="kv-value">{data.reviewNotes}</div></div>}
          </div>
        </div>
      </div>

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-header">
          <h2 className="panel-title">Inspection Checklist ({data.items.length})</h2>
          {editableItems && (
            <button type="button" className="btn btn-sm" onClick={() => setItemModal(true)}>
              <Plus size={13} aria-hidden="true" /> Add Item
            </button>
          )}
        </div>
        {offlineQueue.length > 0 && (
          <div
            className="alert alert-warning"
            role="status"
            style={{ margin: '0 16px 12px', display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 12 }}
          >
            <span>Offline queue ({offlineQueue.length} pending) — changes will sync automatically when back online.</span>
            <button
              type="button"
              className="btn btn-sm"
              disabled={syncingQueue || (typeof navigator !== 'undefined' && navigator.onLine === false)}
              onClick={() => void flushOfflineQueue()}
            >
              {syncingQueue ? 'Syncing...' : 'Sync now'}
            </button>
          </div>
        )}
        <div className="table-wrapper checklist-table-desktop">
          <table className="data-table">
            <thead>
              <tr>
                <th scope="col" style={{ width: 42 }}>#</th>
                <th scope="col">Category</th>
                <th scope="col">Criterion</th>
                <th scope="col" style={{ width: 170 }}>Response</th>
                <th scope="col">Observations</th>
                {canEdit && <th scope="col">Action</th>}
              </tr>
            </thead>
            <tbody>
              {data.items.map((item, idx) => (
                <ChecklistRow
                  key={item.id}
                  index={idx + 1}
                  item={item}
                  editable={editableItems}
                  canRaiseFinding={canEdit}
                  onSave={(response, notes) => updateItem.mutate({ item, response, notes })}
                  onRaiseFinding={() => {
                    setFindingItem(item);
                    setFindingForm({
                      title: item.prompt.slice(0, 80),
                      description: item.observationNotes || item.prompt,
                      likelihood: 3,
                      severity: 4,
                      assessmentRationale: `Raised from inspection ${data.inspectionNumber} checklist item #${idx + 1}.`,
                      recommendedAction: '',
                    });
                  }}
                />
              ))}
            </tbody>
          </table>
        </div>
        <div className="checklist-cards-mobile">
          {data.items.map((item, idx) => (
            <ChecklistCard
              key={item.id}
              index={idx + 1}
              item={item}
              editable={editableItems}
              canRaiseFinding={canEdit}
              onSave={(response, notes) => updateItem.mutate({ item, response, notes })}
              onRaiseFinding={() => {
                setFindingItem(item);
                setFindingForm({
                  title: item.prompt.slice(0, 80),
                  description: item.observationNotes || item.prompt,
                  likelihood: 3,
                  severity: 4,
                  assessmentRationale: `Raised from inspection ${data.inspectionNumber} checklist item #${idx + 1}.`,
                  recommendedAction: '',
                });
              }}
            />
          ))}
        </div>
      </div>

      <div className="grid-2">
        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Linked Risk Findings ({data.riskFindings.length})</h2></div>
          <div className="table-wrapper">
            {data.riskFindings.length === 0 ? (
              <div className="panel-body" style={{ color: 'var(--text-muted)' }}>No risk findings linked yet.</div>
            ) : (
              <table className="data-table">
                <thead><tr><th scope="col">Finding</th><th scope="col">Score</th><th scope="col">Level</th></tr></thead>
                <tbody>
                  {data.riskFindings.map((r) => (
                    <tr key={r.id}>
                      <td><Link to={`/risks/${r.id}`} style={{ fontWeight: 500 }}>{r.title}</Link><div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{r.findingCode}</div></td>
                      <td className="mono">{r.currentScore}/25</td>
                      <td><span className={riskBadgeClass(r.currentLevel)}>{r.currentLevel}</span></td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>
        <AttachmentPanel entityType="Inspection" entityId={data.id} canUpload={canEdit} />
      </div>

      <ModalDialog
        open={reviewModal !== null}
        onClose={() => setReviewModal(null)}
        title={reviewModal === 'approve' ? 'Approve Inspection' : reviewModal === 'return' ? 'Return for Rework' : 'Submit Inspection'}
        footer={
          <>
            <button type="button" className="btn" onClick={() => setReviewModal(null)}>Cancel</button>
            <button
              type="button"
              className={`btn ${reviewModal === 'return' ? 'btn-danger' : 'btn-primary'}`}
              disabled={transition.isPending}
              onClick={() => {
                if (reviewModal === 'return' && !reviewNotes.trim()) {
                  notify('Review notes are mandatory when returning an inspection.', 'error');
                  return;
                }
                transition.mutate({ action: reviewModal!, notes: reviewNotes });
              }}
            >
              Confirm
            </button>
          </>
        }
      >
        <div className="field">
          <label htmlFor="rev-notes">{reviewModal === 'submit' ? 'Inspection Summary Notes' : 'Review Notes'}{reviewModal === 'return' ? ' *' : ''}</label>
          <textarea id="rev-notes" value={reviewNotes} onChange={(e) => setReviewNotes(e.target.value)} />
        </div>
      </ModalDialog>

      <ModalDialog
        open={itemModal}
        onClose={() => setItemModal(false)}
        title="Add Checklist Criterion"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setItemModal(false)}>Cancel</button>
            <button type="button" className="btn btn-primary" onClick={() => addItem.mutate()} disabled={!newItem.prompt.trim()}>Add Item</button>
          </>
        }
      >
        <div className="form-grid">
          <div className="field">
            <label htmlFor="ci-cat">Category</label>
            <select id="ci-cat" value={newItem.category} onChange={(e) => setNewItem({ ...newItem, category: e.target.value as RiskCategory })}>
              {CATEGORIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ci-resp">Initial Response</label>
            <select id="ci-resp" value={newItem.response} onChange={(e) => setNewItem({ ...newItem, response: e.target.value as InspectionItemResponse })}>
              {RESPONSES.map((r) => <option key={r} value={r}>{formatEnum(r)}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="ci-prompt">Inspection Criterion *</label>
            <textarea id="ci-prompt" value={newItem.prompt} onChange={(e) => setNewItem({ ...newItem, prompt: e.target.value })} />
          </div>
        </div>
      </ModalDialog>

      <ModalDialog
        open={findingItem !== null}
        onClose={() => setFindingItem(null)}
        title="Record Risk Finding from Inspection"
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setFindingItem(null)}>Cancel</button>
            <button type="submit" form="insp-finding-form" className="btn btn-primary" disabled={createFinding.isPending}>Record Finding</button>
          </>
        }
      >
        <form id="insp-finding-form" onSubmit={submitFinding} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="rf-title">Finding Title *</label>
            <input id="rf-title" value={findingForm.title} onChange={(e) => setFindingForm({ ...findingForm, title: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="rf-l">Likelihood (1–5)</label>
            <select id="rf-l" value={findingForm.likelihood} onChange={(e) => setFindingForm({ ...findingForm, likelihood: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="rf-s">Severity (1–5)</label>
            <select id="rf-s" value={findingForm.severity} onChange={(e) => setFindingForm({ ...findingForm, severity: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </div>
          <div className="field full">
            <span className="field-hint">Preview Score: <strong className="mono">{findingForm.likelihood * findingForm.severity}/25</strong> (final score & level calculated authoritatively by backend engine).</span>
          </div>
          <div className="field full">
            <label htmlFor="rf-desc">Description *</label>
            <textarea id="rf-desc" value={findingForm.description} onChange={(e) => setFindingForm({ ...findingForm, description: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="rf-rat">Assessment Rationale *</label>
            <textarea id="rf-rat" value={findingForm.assessmentRationale} onChange={(e) => setFindingForm({ ...findingForm, assessmentRationale: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="rf-rec">Recommended Corrective Action *</label>
            <textarea id="rf-rec" value={findingForm.recommendedAction} onChange={(e) => setFindingForm({ ...findingForm, recommendedAction: e.target.value })} />
          </div>
        </form>
      </ModalDialog>
    </div>
  );
}

function ChecklistCard({
  index,
  item,
  editable,
  canRaiseFinding,
  onSave,
  onRaiseFinding,
}: {
  index: number;
  item: InspectionItemDto;
  editable: boolean;
  canRaiseFinding: boolean;
  onSave: (response: InspectionItemResponse, notes: string) => void;
  onRaiseFinding: () => void;
}) {
  const [response, setResponse] = useState<InspectionItemResponse>(item.response);
  const [notes, setNotes] = useState(item.observationNotes ?? '');
  const dirty = response !== item.response || notes !== (item.observationNotes ?? '');

  return (
    <div className="checklist-card">
      <div className="checklist-card-header">
        <span className="mono">#{index}</span>
        <span>{formatEnum(item.category)}</span>
      </div>
      <div className="checklist-card-prompt">{item.prompt}</div>
      <div className="checklist-card-field">
        <span className="kv-label">Response</span>
        {editable ? (
          <select
            className="filter-select"
            style={{ width: '100%' }}
            value={response}
            onChange={(e) => setResponse(e.target.value as InspectionItemResponse)}
            aria-label={`Mobile response for item ${index}`}
          >
            {RESPONSES.map((r) => <option key={r} value={r}>{formatEnum(r)}</option>)}
          </select>
        ) : (
          <span className={`badge ${item.response === 'Fail' ? 'badge-critical' : item.response === 'Pass' ? 'badge-low' : item.response === 'ObservationNeeded' ? 'badge-moderate' : 'badge-neutral'}`} style={{ alignSelf: 'flex-start' }}>
            {formatEnum(item.response)}
          </span>
        )}
      </div>
      <div className="checklist-card-field">
        <span className="kv-label">Observations</span>
        {editable ? (
          <input
            type="text"
            aria-label={`Mobile observation notes for item ${index}`}
            value={notes}
            placeholder="Add observation..."
            onChange={(e) => setNotes(e.target.value)}
            style={{ width: '100%', padding: '6px 8px', border: '1px solid var(--border-strong)', borderRadius: 4, fontSize: 12 }}
          />
        ) : (
          <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{item.observationNotes || '—'}</span>
        )}
      </div>
      {canRaiseFinding && (
        <div className="checklist-card-actions">
          {editable && dirty && (
            <button type="button" className="btn btn-sm btn-primary" onClick={() => onSave(response, notes)}>Save</button>
          )}
          {(item.response === 'Fail' || item.response === 'ObservationNeeded') && (
            <button type="button" className="btn btn-sm" onClick={onRaiseFinding}>Log Risk</button>
          )}
        </div>
      )}
    </div>
  );
}

function ChecklistRow({
  index,
  item,
  editable,
  canRaiseFinding,
  onSave,
  onRaiseFinding,
}: {
  index: number;
  item: InspectionItemDto;
  editable: boolean;
  canRaiseFinding: boolean;
  onSave: (response: InspectionItemResponse, notes: string) => void;
  onRaiseFinding: () => void;
}) {
  const [response, setResponse] = useState<InspectionItemResponse>(item.response);
  const [notes, setNotes] = useState(item.observationNotes ?? '');
  const dirty = response !== item.response || notes !== (item.observationNotes ?? '');

  return (
    <tr>
      <td className="mono">{index}</td>
      <td>{formatEnum(item.category)}</td>
      <td style={{ maxWidth: 340 }}>{item.prompt}</td>
      <td>
        {editable ? (
          <select className="filter-select" style={{ width: '100%' }} value={response} onChange={(e) => setResponse(e.target.value as InspectionItemResponse)} aria-label={`Response for item ${index}`}>
            {RESPONSES.map((r) => <option key={r} value={r}>{formatEnum(r)}</option>)}
          </select>
        ) : (
          <span className={`badge ${item.response === 'Fail' ? 'badge-critical' : item.response === 'Pass' ? 'badge-low' : item.response === 'ObservationNeeded' ? 'badge-moderate' : 'badge-neutral'}`}>
            {formatEnum(item.response)}
          </span>
        )}
      </td>
      <td>
        {editable ? (
          <input
            type="text"
            aria-label={`Observation notes for item ${index}`}
            value={notes}
            placeholder="Add observation..."
            onChange={(e) => setNotes(e.target.value)}
            style={{ width: '100%', padding: '5px 8px', border: '1px solid var(--border-strong)', borderRadius: 4, fontSize: 12 }}
          />
        ) : (
          <span style={{ fontSize: 12, color: 'var(--text-secondary)' }}>{item.observationNotes || '—'}</span>
        )}
      </td>
      {canRaiseFinding && (
        <td>
          <div style={{ display: 'flex', gap: 4 }}>
            {editable && dirty && (
              <button type="button" className="btn btn-sm btn-primary" onClick={() => onSave(response, notes)}>Save</button>
            )}
            {(item.response === 'Fail' || item.response === 'ObservationNeeded') && (
              <button type="button" className="btn btn-sm" onClick={onRaiseFinding}>Log Risk</button>
            )}
          </div>
        </td>
      )}
    </tr>
  );
}
