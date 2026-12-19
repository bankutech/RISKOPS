import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useParams } from 'react-router-dom';
import { ArrowLeft, Send } from 'lucide-react';
import { apiRequest } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { AttachmentPanel, ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import type { CorrectiveActionDetailDto, UserDto } from '../types/api';
import { actionBadgeClass, formatDate, formatDateTime, formatEnum, priorityBadgeClass, riskBadgeClass } from '../utils/format';

export function ActionDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasRole, isReadOnlyManagement } = useAuth();
  const { notify } = useToast();
  const qc = useQueryClient();

  const canAssign = hasRole('Administrator', 'RiskEngineer', 'FacilityManager');
  const canVerify = hasRole('Administrator', 'RiskEngineer');
  const canWork = !isReadOnlyManagement;

  const [modal, setModal] = useState<'assign' | 'progress' | 'complete' | 'verify' | 'reject' | 'cancel' | null>(null);
  const [assigneeId, setAssigneeId] = useState('');
  const [progressValue, setProgressValue] = useState(50);
  const [noteText, setNoteText] = useState('');
  const [commentBody, setCommentBody] = useState('');
  const [isTechNote, setIsTechNote] = useState(false);

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['action-detail', id],
    queryFn: () => apiRequest<CorrectiveActionDetailDto>(`/api/v1/actions/${id}`),
    enabled: Boolean(id),
  });

  const { data: users } = useQuery({
    queryKey: ['org-users'],
    queryFn: () => apiRequest<UserDto[]>('/api/v1/admin/users'),
    enabled: canAssign,
  });

  const invalidate = () => {
    void qc.invalidateQueries({ queryKey: ['action-detail', id] });
    void qc.invalidateQueries({ queryKey: ['actions'] });
    void qc.invalidateQueries({ queryKey: ['dashboard'] });
    void qc.invalidateQueries({ queryKey: ['analytics-intelligence'] });
  };

  const callAction = useMutation({
    mutationFn: ({ path, body }: { path: string; body?: unknown }) =>
      apiRequest<CorrectiveActionDetailDto>(`/api/v1/actions/${id}/${path}`, {
        method: 'POST',
        body: body !== undefined ? JSON.stringify(body) : undefined,
      }),
    onSuccess: (updated) => {
      notify(`Updated status to ${formatEnum(updated.status)}`, 'success');
      setModal(null);
      setNoteText('');
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Action update failed.', 'error'),
  });

  const addComment = useMutation({
    mutationFn: () =>
      apiRequest(`/api/v1/actions/${id}/comments`, {
        method: 'POST',
        body: JSON.stringify({ body: commentBody, isTechnicalNote: isTechNote }),
      }),
    onSuccess: () => {
      setCommentBody('');
      notify('Comment added', 'success');
      invalidate();
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to post comment.', 'error'),
  });

  if (isLoading) return <LoadingState message="Loading corrective action..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const submitComment = (e: FormEvent) => {
    e.preventDefault();
    if (!commentBody.trim()) return;
    addComment.mutate();
  };

  const isTerminal = data.status === 'Completed' || data.status === 'Cancelled';

  return (
    <div>
      <div className="page-header">
        <div>
          <Link to="/actions" style={{ fontSize: 12, display: 'inline-flex', alignItems: 'center', gap: 4, marginBottom: 6 }}>
            <ArrowLeft size={13} aria-hidden="true" /> Back to Corrective Actions
          </Link>
          <div style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
            <h1 className="page-title">{data.title}</h1>
            <span className={actionBadgeClass(data.status)}>{formatEnum(data.status)}</span>
            <span className={priorityBadgeClass(data.priority)}>{data.priority}</span>
            {data.isOverdue && <span className="badge badge-critical mono">OVERDUE · TIER {data.escalationLevel}</span>}
          </div>
          <p className="page-subtitle">
            <span className="mono">{data.actionCode}</span> · <Link to={`/facilities/${data.facilityId}`}>{data.facilityCode}</Link> · Risk:{' '}
            <Link to={`/risks/${data.riskFindingId}`}>{data.riskFindingCode}</Link>{' '}
            <span className={riskBadgeClass(data.riskLevel)} style={{ fontSize: 10.5, padding: '1px 5px' }}>{data.riskLevel} ({data.riskScore})</span>
          </p>
        </div>

        <div className="page-actions">
          {canAssign && !isTerminal && data.status !== 'PendingVerification' && (
            <button type="button" className="btn" onClick={() => { setAssigneeId(data.assignedToUserId ?? ''); setModal('assign'); }}>
              {data.assignedToUserId ? 'Reassign' : 'Assign'}
            </button>
          )}
          {canWork && (data.status === 'Assigned' || data.status === 'Reopened') && (
            <button type="button" className="btn btn-primary" onClick={() => callAction.mutate({ path: 'start' })}>
              Start Work
            </button>
          )}
          {canWork && (data.status === 'InProgress' || data.status === 'Assigned' || data.status === 'Reopened') && (
            <button type="button" className="btn" onClick={() => { setProgressValue(data.progressPercent); setModal('progress'); }}>
              Update Progress
            </button>
          )}
          {canWork && data.status === 'InProgress' && (
            <button type="button" className="btn btn-primary" onClick={() => setModal('complete')}>
              Submit for Verification
            </button>
          )}
          {canVerify && data.status === 'PendingVerification' && (
            <>
              <button type="button" className="btn btn-danger" onClick={() => setModal('reject')}>Reject & Reopen</button>
              <button type="button" className="btn btn-primary" onClick={() => setModal('verify')}>Verify & Complete</button>
            </>
          )}
          {canVerify && data.status === 'Completed' && (
            <button type="button" className="btn btn-danger" onClick={() => setModal('reject')}>Reopen</button>
          )}
          {canAssign && !isTerminal && data.status !== 'PendingVerification' && (
            <button type="button" className="btn btn-danger" onClick={() => setModal('cancel')}>Cancel Action</button>
          )}
        </div>
      </div>

      {data.isBlockedByDependency && data.dependsOnActionId && (
        <div className="alert alert-warn" role="status" style={{ marginBottom: 14 }}>
          Verification blocked until prerequisite action{' '}
          <Link to={`/actions/${data.dependsOnActionId}`} className="mono" style={{ fontWeight: 600 }}>
            {data.dependsOnActionCode}
          </Link>{' '}
          is <strong>Completed</strong> (currently {data.dependsOnActionStatus ? formatEnum(data.dependsOnActionStatus) : 'Incomplete'}).
        </div>
      )}

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-body">
          <div className="detail-kv">
            <div><div className="kv-label">Assigned To</div><div className="kv-value">{data.assignedToName ?? 'Unassigned'}</div></div>
            <div><div className="kv-label">Created By</div><div className="kv-value">{data.createdByName}</div></div>
            <div><div className="kv-label">Verified By</div><div className="kv-value">{data.verifiedByName ?? '—'}</div></div>
            <div><div className="kv-label">Due Date</div><div className="kv-value tabular" style={{ color: data.isOverdue ? 'var(--risk-crit-text)' : undefined }}>{formatDate(data.dueDate)}</div></div>
            {data.dependsOnActionId && (
              <div style={{ gridColumn: '1 / -1' }}>
                <div className="kv-label">Prerequisite Dependency</div>
                <div className="kv-value" style={{ display: 'flex', alignItems: 'center', gap: 8, flexWrap: 'wrap' }}>
                  <Link to={`/actions/${data.dependsOnActionId}`} style={{ fontWeight: 600 }}>
                    <span className="mono">{data.dependsOnActionCode}</span> — {data.dependsOnActionTitle}
                  </Link>
                  {data.dependsOnActionStatus && (
                    <span className={actionBadgeClass(data.dependsOnActionStatus)}>{formatEnum(data.dependsOnActionStatus)}</span>
                  )}
                </div>
              </div>
            )}
            <div style={{ gridColumn: '1 / -1' }}>
              <div className="kv-label">Progress ({data.progressPercent}%)</div>
              <div className="progress-track" style={{ marginTop: 6, height: 8 }}>
                <div className="progress-fill" style={{ width: `${data.progressPercent}%` }} />
              </div>
            </div>
            <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Description</div><div className="kv-value">{data.description}</div></div>
            {data.completionNotes && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Completion Evidence Notes</div><div className="kv-value">{data.completionNotes}</div></div>}
            {data.verificationNotes && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Verification Notes</div><div className="kv-value">{data.verificationNotes}</div></div>}
            {data.rejectionReason && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Rejection / Reopen Reason</div><div className="kv-value" style={{ color: 'var(--risk-crit-text)' }}>{data.rejectionReason}</div></div>}
            {data.cancellationReason && <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Cancellation Reason</div><div className="kv-value">{data.cancellationReason}</div></div>}
          </div>
        </div>
      </div>

      <div className="grid-2">
        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Technical Comments ({data.comments.length})</h2></div>
          <div className="panel-body">
            <div className="timeline" style={{ marginBottom: 14 }}>
              {data.comments.length === 0 ? (
                <p style={{ color: 'var(--text-muted)', fontSize: 12.5 }}>No comments posted yet.</p>
              ) : (
                data.comments.map((c) => (
                  <div key={c.id} className="timeline-item">
                    <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                      <strong style={{ fontSize: 12.5 }}>{c.authorName}</strong>
                      {c.isTechnicalNote && <span className="badge badge-info">Technical Note</span>}
                      <span style={{ fontSize: 11, color: 'var(--text-muted)' }}>{formatDateTime(c.createdAt)}</span>
                    </div>
                    <p style={{ fontSize: 12.5, marginTop: 3 }}>{c.body}</p>
                  </div>
                ))
              )}
            </div>

            {canWork && (
              <form onSubmit={submitComment} style={{ display: 'flex', flexDirection: 'column', gap: 8, borderTop: '1px solid var(--border)', paddingTop: 12 }}>
                <textarea
                  aria-label="Add comment or technical note"
                  value={commentBody}
                  placeholder="Add an update or technical observation..."
                  onChange={(e) => setCommentBody(e.target.value)}
                  style={{ width: '100%', minHeight: 68, padding: 8, border: '1px solid var(--border-strong)', borderRadius: 4, fontFamily: 'inherit', fontSize: 12.5 }}
                />
                <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', gap: 8 }}>
                  <label style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontSize: 12 }}>
                    <input type="checkbox" checked={isTechNote} onChange={(e) => setIsTechNote(e.target.checked)} />
                    Mark as technical note
                  </label>
                  <button type="submit" className="btn btn-sm btn-primary" disabled={!commentBody.trim() || addComment.isPending}>
                    <Send size={13} aria-hidden="true" /> Post Comment
                  </button>
                </div>
              </form>
            )}
          </div>
        </div>

        <div className="panel">
          <div className="panel-header">
            <h2 className="panel-title">Status Transition History ({data.history.length})</h2>
            <span className="panel-subtitle">Append-only</span>
          </div>
          <div className="panel-body">
            <div className="timeline">
              {data.history.map((h) => (
                <div key={h.id} className="timeline-item">
                  <div style={{ display: 'flex', alignItems: 'center', gap: 6, flexWrap: 'wrap' }}>
                    {h.fromStatus && <span className="badge badge-neutral">{formatEnum(h.fromStatus)}</span>}
                    {h.fromStatus && <span style={{ color: 'var(--text-muted)' }}>→</span>}
                    <span className={actionBadgeClass(h.toStatus)}>{formatEnum(h.toStatus)}</span>
                  </div>
                  {h.comment && <p style={{ fontSize: 12, marginTop: 3 }}>{h.comment}</p>}
                  <div style={{ fontSize: 11, color: 'var(--text-muted)', marginTop: 2 }}>
                    {h.changedByName} · {formatDateTime(h.changedAt)}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>
      </div>

      <AttachmentPanel entityType="CorrectiveAction" entityId={data.id} canUpload={canWork} />

      <ModalDialog
        open={modal !== null}
        onClose={() => setModal(null)}
        title={
          modal === 'assign' ? 'Assign Corrective Action'
            : modal === 'progress' ? 'Update Remediation Progress'
              : modal === 'complete' ? 'Submit for Verification'
                : modal === 'verify' ? 'Verify & Complete Action'
                  : modal === 'reject' ? 'Reject / Reopen Action'
                    : 'Cancel Corrective Action'
        }
        footer={
          <>
            <button type="button" className="btn" onClick={() => setModal(null)}>Cancel</button>
            <button
              type="button"
              className={`btn ${modal === 'reject' || modal === 'cancel' ? 'btn-danger' : 'btn-primary'}`}
              disabled={callAction.isPending}
              onClick={() => {
                if (modal === 'assign') {
                  if (!assigneeId) { notify('Please choose an assignee.', 'error'); return; }
                  callAction.mutate({ path: 'assign', body: { assignedToUserId: assigneeId, comment: noteText } });
                } else if (modal === 'progress') {
                  callAction.mutate({ path: 'progress', body: { progressPercent: progressValue, comment: noteText } });
                } else if (modal === 'complete') {
                  if (!noteText.trim()) { notify('Completion notes are required.', 'error'); return; }
                  callAction.mutate({ path: 'complete', body: { completionNotes: noteText } });
                } else if (modal === 'verify') {
                  callAction.mutate({ path: 'verify', body: { verificationNotes: noteText } });
                } else if (modal === 'reject') {
                  if (!noteText.trim()) { notify('Reason is required to reopen.', 'error'); return; }
                  callAction.mutate({ path: 'reject', body: { reason: noteText } });
                } else if (modal === 'cancel') {
                  if (!noteText.trim()) { notify('Cancellation justification is required.', 'error'); return; }
                  callAction.mutate({ path: 'cancel', body: { reason: noteText } });
                }
              }}
            >
              Confirm
            </button>
          </>
        }
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
          {modal === 'assign' && (
            <div className="field">
              <label htmlFor="asg-user">Responsible Employee *</label>
              <select id="asg-user" value={assigneeId} onChange={(e) => setAssigneeId(e.target.value)}>
                <option value="">Select employee...</option>
                {users?.filter((u) => u.isActive).map((u) => (
                  <option key={u.id} value={u.id}>{u.fullName} ({u.roles.join(', ')})</option>
                ))}
              </select>
            </div>
          )}
          {modal === 'progress' && (
            <div className="field">
              <label htmlFor="prog-val">Progress Percentage: <strong className="mono">{progressValue}%</strong></label>
              <input id="prog-val" type="range" min="0" max="100" step="5" value={progressValue} onChange={(e) => setProgressValue(Number(e.target.value))} />
            </div>
          )}
          <div className="field">
            <label htmlFor="modal-note">
              {modal === 'complete' ? 'Completion Evidence Notes *' : modal === 'reject' || modal === 'cancel' ? 'Reason *' : 'Notes (optional)'}
            </label>
            <textarea id="modal-note" value={noteText} onChange={(e) => setNoteText(e.target.value)} />
          </div>
        </div>
      </ModalDialog>
    </div>
  );
}
