import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Link, useNavigate, useParams } from 'react-router-dom';
import { ArrowLeft, Pencil, Plus, RefreshCw, TrendingDown } from 'lucide-react';
import { apiRequest } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { useToast } from '../components/ToastContext';
import { AttachmentPanel, ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import type { ActionPriority, AssessmentType, AssignableUserDto, CorrectiveActionDetailDto, CorrectiveActionSummaryDto, PagedResult, RiskCategory, RiskFindingDetailDto, RiskFindingStatus } from '../types/api';
import { actionBadgeClass, findingBadgeClass, formatDate, formatDateTime, formatEnum, riskBadgeClass } from '../utils/format';

const RISK_CATEGORIES: RiskCategory[] = ['FireProtection', 'ElectricalHazard', 'ProcessSafety', 'NaturalHazard', 'WaterDamage', 'StructuralIntegrity', 'StorageHazard', 'EmergencyPreparedness', 'HumanElement', 'EquipmentBreakdown'];
const FINDING_STATUSES: RiskFindingStatus[] = ['Open', 'InRemediation', 'Mitigated', 'Accepted', 'Closed'];

export function RiskDetailPage() {
  const { id } = useParams<{ id: string }>();
  const { hasRole } = useAuth();
  const { notify } = useToast();
  const navigate = useNavigate();
  const qc = useQueryClient();
  const canAssess = hasRole('Administrator', 'RiskEngineer');
  const canCreateAction = hasRole('Administrator', 'RiskEngineer', 'FacilityManager');

  const [reassessOpen, setReassessOpen] = useState(false);
  const [editOpen, setEditOpen] = useState(false);
  const [editError, setEditError] = useState<string | null>(null);
  const [editForm, setEditForm] = useState({
    title: '', description: '', category: 'FireProtection' as RiskCategory,
    status: 'Open' as RiskFindingStatus, recommendedAction: '',
  });
  const [actionOpen, setActionOpen] = useState(false);

  const [reForm, setReForm] = useState({
    likelihood: 2,
    severity: 3,
    type: 'PostMitigation' as AssessmentType,
    rationale: '',
    evidenceNotes: '',
    updateFindingStatus: '' as '' | RiskFindingStatus,
  });

  const [actForm, setActForm] = useState({
    title: '',
    description: '',
    priority: 'High' as ActionPriority,
    dueDate: new Date(Date.now() + 14 * 86400000).toISOString().slice(0, 10),
    assignedToUserId: '',
    dependsOnActionId: '',
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['risk-detail', id],
    queryFn: () => apiRequest<RiskFindingDetailDto>(`/api/v1/risks/${id}`),
    enabled: Boolean(id),
  });

  const { data: users } = useQuery({
    queryKey: ['assignable-users'],
    queryFn: () => apiRequest<AssignableUserDto[]>('/api/v1/users/assignable'),
    enabled: canCreateAction,
  });

  const { data: facilityActions } = useQuery({
    queryKey: ['facility-actions-prereq', data?.facilityId],
    queryFn: () => apiRequest<PagedResult<CorrectiveActionSummaryDto>>(`/api/v1/actions?facilityId=${data!.facilityId}&pageSize=50`),
    enabled: actionOpen && Boolean(data?.facilityId),
  });

  const reassess = useMutation({
    mutationFn: () =>
      apiRequest<RiskFindingDetailDto>(`/api/v1/risks/${id}/assess`, {
        method: 'POST',
        body: JSON.stringify({
          likelihood: Number(reForm.likelihood),
          severity: Number(reForm.severity),
          type: reForm.type,
          rationale: reForm.rationale,
          evidenceNotes: reForm.evidenceNotes || null,
          updateFindingStatus: reForm.updateFindingStatus || null,
        }),
      }),
    onSuccess: (updated) => {
      notify(`Reassessed to ${updated.currentScore}/25 (${updated.currentLevel})`, 'success');
      setReassessOpen(false);
      void qc.invalidateQueries({ queryKey: ['risk-detail', id] });
      void qc.invalidateQueries({ queryKey: ['risks'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['analytics-intelligence'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Reassessment failed.', 'error'),
  });

  const createAction = useMutation({
    mutationFn: () =>
      apiRequest<CorrectiveActionDetailDto>('/api/v1/actions', {
        method: 'POST',
        body: JSON.stringify({
          riskFindingId: id,
          title: actForm.title,
          description: actForm.description,
          priority: actForm.priority,
          dueDate: new Date(actForm.dueDate).toISOString(),
          assignedToUserId: actForm.assignedToUserId || null,
          dependsOnActionId: actForm.dependsOnActionId || null,
        }),
      }),
    onSuccess: (created) => {
      notify(`Created corrective action ${created.actionCode}`, 'success');
      setActionOpen(false);
      void qc.invalidateQueries({ queryKey: ['risk-detail', id] });
      void qc.invalidateQueries({ queryKey: ['facility-actions-prereq'] });
      void qc.invalidateQueries({ queryKey: ['actions'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['analytics-intelligence'] });
      navigate(`/actions/${created.id}`);
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to create corrective action.', 'error'),
  });

  const updateRisk = useMutation({
    mutationFn: (rowVersion: string) =>
      apiRequest<RiskFindingDetailDto>(`/api/v1/risks/${id}`, {
        method: 'PUT',
        body: JSON.stringify({
          title: editForm.title,
          description: editForm.description,
          category: editForm.category,
          status: editForm.status,
          recommendedAction: editForm.recommendedAction,
          rowVersion,
        }),
      }),
    onSuccess: () => {
      notify('Risk finding updated', 'success');
      setEditOpen(false);
      setEditError(null);
      void qc.invalidateQueries({ queryKey: ['risk-detail', id] });
      void qc.invalidateQueries({ queryKey: ['risks'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
      void qc.invalidateQueries({ queryKey: ['analytics-intelligence'] });
    },
    onError: (err) => setEditError(err instanceof Error ? err.message : 'Failed to update finding.'),
  });

  if (isLoading) return <LoadingState message="Loading risk finding..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const initialAssessment = [...data.assessmentHistory].sort((a, b) => a.assessedAt.localeCompare(b.assessedAt))[0];
  const scoreDelta = initialAssessment ? data.currentScore - initialAssessment.calculatedScore : 0;
  const pctChange = initialAssessment && initialAssessment.calculatedScore > 0
    ? Math.round((scoreDelta / initialAssessment.calculatedScore) * 100)
    : 0;

  const submitReassess = (e: FormEvent) => {
    e.preventDefault();
    if (!reForm.rationale.trim()) {
      notify('Rationale is required for every reassessment.', 'error');
      return;
    }
    reassess.mutate();
  };

  const submitAction = (e: FormEvent) => {
    e.preventDefault();
    if (!actForm.title.trim() || !actForm.description.trim()) {
      notify('Action title and description are required.', 'error');
      return;
    }
    createAction.mutate();
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <Link to="/risks" style={{ fontSize: 12, display: 'inline-flex', alignItems: 'center', gap: 4, marginBottom: 6 }}>
            <ArrowLeft size={13} aria-hidden="true" /> Back to Risk Register
          </Link>
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
            <h1 className="page-title">{data.title}</h1>
            <span className={riskBadgeClass(data.currentLevel)}>{data.currentLevel} · {data.currentScore}/25</span>
            <span className={findingBadgeClass(data.status)}>{formatEnum(data.status)}</span>
          </div>
          <p className="page-subtitle">
            <span className="mono">{data.findingCode}</span> · <Link to={`/facilities/${data.facilityId}`}>{data.facilityCode} — {data.facilityName}</Link>
            {data.assetId && <> · <Link to={`/assets/${data.assetId}`}>{data.assetTag}</Link></>}
            {data.inspectionId && <> · <Link to={`/inspections/${data.inspectionId}`}>{data.inspectionNumber}</Link></>}
          </p>
        </div>

        <div className="page-actions" style={{ flexWrap: 'wrap' }}>
          <button type="button" className="btn btn-sm" onClick={() => window.print()}>
            Print Summary
          </button>
          {canAssess && (
            <>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setEditError(null);
                  setEditForm({
                    title: data.title,
                    description: data.description,
                    category: data.category,
                    status: data.status,
                    recommendedAction: data.recommendedAction,
                  });
                  setEditOpen(true);
                }}
              >
                <Pencil size={14} aria-hidden="true" /> Edit
              </button>
              <button
                type="button"
                className="btn"
                onClick={() => {
                  setReForm((f) => ({ ...f, likelihood: data.currentLikelihood, severity: data.currentSeverity, rationale: '' }));
                  setReassessOpen(true);
                }}
              >
                <RefreshCw size={14} aria-hidden="true" /> Reassess Risk
              </button>
            </>
          )}
          {canCreateAction && (
            <button
              type="button"
              className="btn btn-primary"
              onClick={() => {
                setActForm((f) => ({ ...f, title: `Remediate: ${data.title.slice(0, 80)}`, description: data.recommendedAction }));
                setActionOpen(true);
              }}
            >
              <Plus size={14} aria-hidden="true" /> Create Corrective Action
            </button>
          )}
        </div>
      </div>

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-header">
          <div style={{ display: 'flex', alignItems: 'center', gap: 10, flexWrap: 'wrap' }}>
            <h2 className="panel-title">Explainable Risk Score Breakdown (Config v{data.scoringConfigVersion})</h2>
            {data.assessmentHistory.length >= 2 && initialAssessment && scoreDelta !== 0 && (
              <span className={`badge ${scoreDelta < 0 ? 'badge-low' : 'badge-high'}`} style={{ display: 'inline-flex', alignItems: 'center', gap: 4 }}>
                <TrendingDown size={12} aria-hidden="true" style={scoreDelta > 0 ? { transform: 'scaleY(-1)' } : undefined} />
                {initialAssessment.calculatedScore} → {data.currentScore} ({scoreDelta > 0 ? `+${pctChange}` : pctChange}%)
              </span>
            )}
          </div>
          <span className="mono" style={{ fontSize: 13 }}>L{data.currentLikelihood} × S{data.currentSeverity} = <strong>{data.currentScore}</strong> / 25</span>
        </div>
        <div className="panel-body">
          <p style={{ fontSize: 13, lineHeight: 1.55 }}>{data.currentExplanation}</p>
          <div className="detail-kv" style={{ marginTop: 14, borderTop: '1px solid var(--border)', paddingTop: 12 }}>
            <div><div className="kv-label">Category</div><div className="kv-value">{formatEnum(data.category)}</div></div>
            <div><div className="kv-label">Identified By</div><div className="kv-value">{data.identifiedByName}</div></div>
            <div><div className="kv-label">Identified At</div><div className="kv-value">{formatDateTime(data.identifiedAt)}</div></div>
            <div><div className="kv-label">Last Assessed</div><div className="kv-value">{formatDateTime(data.lastAssessedAt)}</div></div>
            <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Technical Description</div><div className="kv-value">{data.description}</div></div>
            <div style={{ gridColumn: '1 / -1' }}><div className="kv-label">Recommended Corrective Measure</div><div className="kv-value">{data.recommendedAction}</div></div>
          </div>
        </div>
      </div>

      <div className="grid-2">
        <div className="panel">
          <div className="panel-header">
            <h2 className="panel-title">Assessment History ({data.assessmentHistory.length})</h2>
            <span className="panel-subtitle">Append-only record</span>
          </div>
          <div className="panel-body">
            <div className="timeline">
              {data.assessmentHistory.map((a) => (
                <div key={a.id} className="timeline-item">
                  <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 8, flexWrap: 'wrap' }}>
                    <div style={{ display: 'flex', alignItems: 'center', gap: 8 }}>
                      <strong className="mono">{a.calculatedScore}/25</strong>
                      <span className={riskBadgeClass(a.riskLevel)}>{a.riskLevel}</span>
                      <span className="badge badge-neutral">{formatEnum(a.type)}</span>
                    </div>
                    <span className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>L{a.likelihood}×S{a.severity} · v{a.scoringConfigVersion}</span>
                  </div>
                  <p style={{ fontSize: 12.5, marginTop: 4 }}>{a.rationale}</p>
                  {a.evidenceNotes && <p style={{ fontSize: 11.5, color: 'var(--text-secondary)', marginTop: 2 }}>Evidence: {a.evidenceNotes}</p>}
                  <div style={{ fontSize: 11, color: 'var(--text-muted)', marginTop: 2 }}>
                    {a.assessedByName} · {formatDateTime(a.assessedAt)}
                  </div>
                </div>
              ))}
            </div>
          </div>
        </div>

        <div className="panel">
          <div className="panel-header"><h2 className="panel-title">Corrective Actions ({data.correctiveActions.length})</h2></div>
          <div className="table-wrapper">
            {data.correctiveActions.length === 0 ? (
              <div className="panel-body" style={{ color: 'var(--text-muted)' }}>No corrective actions created for this finding yet.</div>
            ) : (
              <table className="data-table">
                <thead><tr><th scope="col">Action</th><th scope="col">Status</th><th scope="col">Due</th></tr></thead>
                <tbody>
                  {data.correctiveActions.map((a) => (
                    <tr key={a.id}>
                      <td>
                        <Link to={`/actions/${a.id}`} style={{ fontWeight: 500 }}>{a.title}</Link>
                        <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{a.actionCode} · {a.assignedToName ?? 'Unassigned'}</div>
                      </td>
                      <td><span className={actionBadgeClass(a.status)}>{formatEnum(a.status)}</span></td>
                      <td className="tabular" style={{ color: a.isOverdue ? 'var(--risk-crit-text)' : undefined }}>{formatDate(a.dueDate)}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            )}
          </div>
        </div>
      </div>

      <AttachmentPanel entityType="RiskFinding" entityId={data.id} canUpload={canAssess} />

      <ModalDialog
        open={reassessOpen}
        onClose={() => setReassessOpen(false)}
        title="Record Risk Reassessment"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setReassessOpen(false)}>Cancel</button>
            <button type="submit" form="reassess-form" className="btn btn-primary" disabled={reassess.isPending}>Save Reassessment</button>
          </>
        }
      >
        <form id="reassess-form" onSubmit={submitReassess} className="form-grid" noValidate>
          <div className="field">
            <label htmlFor="ra-type">Assessment Type</label>
            <select id="ra-type" value={reForm.type} onChange={(e) => setReForm({ ...reForm, type: e.target.value as AssessmentType })}>
              <option value="PostMitigation">Post-Mitigation</option>
              <option value="Reassessment">Reassessment</option>
            </select>
          </div>
          <div className="field">
            <label htmlFor="ra-status">Update Finding Status (optional)</label>
            <select id="ra-status" value={reForm.updateFindingStatus} onChange={(e) => setReForm({ ...reForm, updateFindingStatus: e.target.value as RiskFindingStatus | '' })}>
              <option value="">Keep Current ({formatEnum(data.status)})</option>
              <option value="InRemediation">In Remediation</option>
              <option value="Mitigated">Mitigated</option>
              <option value="Accepted">Accepted</option>
              <option value="Closed">Closed</option>
            </select>
          </div>
          <div className="field">
            <label htmlFor="ra-l">Likelihood (1–5)</label>
            <select id="ra-l" value={reForm.likelihood} onChange={(e) => setReForm({ ...reForm, likelihood: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="ra-s">Severity (1–5)</label>
            <select id="ra-s" value={reForm.severity} onChange={(e) => setReForm({ ...reForm, severity: Number(e.target.value) })}>
              {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>{n}</option>)}
            </select>
          </div>
          <div className="field full">
            <span className="field-hint">Delta Preview: <strong className="mono">{data.currentScore} → {reForm.likelihood * reForm.severity}</strong> (backend recalculates authoritatively).</span>
          </div>
          <div className="field full">
            <label htmlFor="ra-rat">Rationale *</label>
            <textarea id="ra-rat" value={reForm.rationale} onChange={(e) => setReForm({ ...reForm, rationale: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="ra-ev">Evidence Notes</label>
            <textarea id="ra-ev" value={reForm.evidenceNotes} onChange={(e) => setReForm({ ...reForm, evidenceNotes: e.target.value })} />
          </div>
        </form>
      </ModalDialog>

      <ModalDialog
        open={actionOpen}
        onClose={() => setActionOpen(false)}
        title="Create Corrective Action"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setActionOpen(false)}>Cancel</button>
            <button type="submit" form="risk-action-form" className="btn btn-primary" disabled={createAction.isPending}>Create Action</button>
          </>
        }
      >
        <form id="risk-action-form" onSubmit={submitAction} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="act-title">Title *</label>
            <input id="act-title" value={actForm.title} onChange={(e) => setActForm({ ...actForm, title: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="act-pri">Priority</label>
            <select id="act-pri" value={actForm.priority} onChange={(e) => setActForm({ ...actForm, priority: e.target.value as ActionPriority })}>
              {(['Critical', 'High', 'Medium', 'Low'] as ActionPriority[]).map((p) => <option key={p} value={p}>{p}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="act-due">Due Date *</label>
            <input id="act-due" type="date" value={actForm.dueDate} onChange={(e) => setActForm({ ...actForm, dueDate: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="act-owner">Assign To (optional)</label>
            <select id="act-owner" value={actForm.assignedToUserId} onChange={(e) => setActForm({ ...actForm, assignedToUserId: e.target.value })}>
              <option value="">Leave Open / Unassigned</option>
              {users?.map((u) => <option key={u.id} value={u.id}>{u.fullName} ({u.roles.join(', ')})</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="act-dep">Prerequisite Action (optional — blocks verification until completed)</label>
            <select id="act-dep" value={actForm.dependsOnActionId} onChange={(e) => setActForm({ ...actForm, dependsOnActionId: e.target.value })}>
              <option value="">No Prerequisite Dependency</option>
              {facilityActions?.items
                .filter((a) => a.status !== 'Cancelled')
                .map((a) => (
                  <option key={a.id} value={a.id}>{a.actionCode} — {a.title} ({formatEnum(a.status)})</option>
                ))}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="act-desc">Description *</label>
            <textarea id="act-desc" value={actForm.description} onChange={(e) => setActForm({ ...actForm, description: e.target.value })} />
          </div>
        </form>
      </ModalDialog>

      <ModalDialog
        open={editOpen}
        onClose={() => setEditOpen(false)}
        title={`Edit Finding — ${data.findingCode}`}
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setEditOpen(false)}>Cancel</button>
            <button type="submit" form="edit-risk-form" className="btn btn-primary" disabled={updateRisk.isPending}>
              {updateRisk.isPending ? 'Saving...' : 'Save Changes'}
            </button>
          </>
        }
      >
        {editError && <div className="alert alert-error" role="alert">{editError}</div>}
        <form
          id="edit-risk-form"
          className="form-grid"
          noValidate
          onSubmit={(e) => {
            e.preventDefault();
            if (!editForm.title.trim() || !editForm.description.trim() || !editForm.recommendedAction.trim()) {
              setEditError('Title, description, and recommended action are required.');
              return;
            }
            updateRisk.mutate(data.rowVersion);
          }}
        >
          <div className="field full">
            <label htmlFor="er-title">Finding Title *</label>
            <input id="er-title" value={editForm.title} onChange={(e) => setEditForm({ ...editForm, title: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="er-cat">Category</label>
            <select id="er-cat" value={editForm.category} onChange={(e) => setEditForm({ ...editForm, category: e.target.value as RiskCategory })}>
              {RISK_CATEGORIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
            </select>
          </div>
          <div className="field">
            <label htmlFor="er-status">Status</label>
            <select id="er-status" value={editForm.status} onChange={(e) => setEditForm({ ...editForm, status: e.target.value as RiskFindingStatus })}>
              {FINDING_STATUSES.map((s) => <option key={s} value={s}>{formatEnum(s)}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="er-desc">Description *</label>
            <textarea id="er-desc" value={editForm.description} onChange={(e) => setEditForm({ ...editForm, description: e.target.value })} />
          </div>
          <div className="field full">
            <label htmlFor="er-rec">Recommended Corrective Action *</label>
            <textarea id="er-rec" value={editForm.recommendedAction} onChange={(e) => setEditForm({ ...editForm, recommendedAction: e.target.value })} />
          </div>
        </form>
      </ModalDialog>
    </div>
  );
}
