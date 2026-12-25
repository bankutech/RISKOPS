import { useEffect, useState, type FormEvent } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus } from 'lucide-react';
import { apiRequest } from '../api/client';
import { useToast } from '../components/ToastContext';
import { ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import type {
  EscalationPolicyDto,
  FacilityOptionDto,
  InspectionTemplateDto,
  InspectionType,
  NotificationSeverity,
  OrganizationDto,
  RiskCategory,
  RiskScoringConfigDto,
  RoleName,
  ScoringImpactPreviewDto,
  UserDto,
} from '../types/api';
import { formatDateTime, formatEnum, riskBadgeClass, roleDisplayName } from '../utils/format';

const ALL_ROLES: RoleName[] = ['Administrator', 'RiskEngineer', 'FacilityManager', 'MaintenanceEngineer', 'Management'];
const INSPECTION_TYPES: InspectionType[] = ['Scheduled', 'AdHoc', 'FollowUp', 'Impairment', 'NaturalHazardReadiness'];
const RISK_CATEGORIES: RiskCategory[] = ['FireProtection', 'ElectricalHazard', 'ProcessSafety', 'NaturalHazard', 'WaterDamage', 'StructuralIntegrity', 'StorageHazard', 'EmergencyPreparedness', 'HumanElement', 'EquipmentBreakdown'];

type AdminTab = 'users' | 'scoring' | 'templates' | 'announcements' | 'org';
const VALID_ADMIN_TABS: readonly AdminTab[] = ['users', 'scoring', 'templates', 'announcements', 'org'];

export function AdministrationPage() {
  const { notify } = useToast();
  const qc = useQueryClient();
  const [searchParams, setSearchParams] = useSearchParams();
  const rawTab = searchParams.get('tab');
  const tab: AdminTab = VALID_ADMIN_TABS.includes(rawTab as AdminTab) ? (rawTab as AdminTab) : 'users';
  const setTab = (next: AdminTab) => {
    setSearchParams((prev) => {
      const updated = new URLSearchParams(prev);
      if (next === 'users') updated.delete('tab');
      else updated.set('tab', next);
      return updated;
    }, { replace: true });
  };

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Administration</h1>
          <p className="page-subtitle">Manage organization profile, RBAC access, scoring & escalation thresholds, inspection templates, and announcements.</p>
        </div>
      </div>

      <div className="panel">
        <div className="tabs-bar" role="tablist" aria-label="Administration sections">
          <button type="button" role="tab" aria-selected={tab === 'users'} className={`tab-btn ${tab === 'users' ? 'active' : ''}`} onClick={() => setTab('users')}>Users & Roles</button>
          <button type="button" role="tab" aria-selected={tab === 'scoring'} className={`tab-btn ${tab === 'scoring' ? 'active' : ''}`} onClick={() => setTab('scoring')}>Scoring & Escalation</button>
          <button type="button" role="tab" aria-selected={tab === 'templates'} className={`tab-btn ${tab === 'templates' ? 'active' : ''}`} onClick={() => setTab('templates')}>Inspection Templates</button>
          <button type="button" role="tab" aria-selected={tab === 'announcements'} className={`tab-btn ${tab === 'announcements' ? 'active' : ''}`} onClick={() => setTab('announcements')}>Announcements</button>
          <button type="button" role="tab" aria-selected={tab === 'org'} className={`tab-btn ${tab === 'org' ? 'active' : ''}`} onClick={() => setTab('org')}>Organization Profile</button>
        </div>
        <div className="panel-body">
          {tab === 'users' && <UsersTab notify={notify} qc={qc} />}
          {tab === 'scoring' && <ScoringConfigTab notify={notify} qc={qc} />}
          {tab === 'templates' && <TemplatesTab notify={notify} qc={qc} />}
          {tab === 'announcements' && <AnnouncementsTab notify={notify} qc={qc} />}
          {tab === 'org' && <OrganizationTab notify={notify} qc={qc} />}
        </div>
      </div>
    </div>
  );
}

function UsersTab({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const [modalOpen, setModalOpen] = useState(false);
  const [editing, setEditing] = useState<UserDto | null>(null);
  const [form, setForm] = useState({
    email: '',
    fullName: '',
    jobTitle: '',
    password: '',
    isActive: true,
    roles: ['RiskEngineer'] as RoleName[],
    assignedFacilityIds: [] as string[],
  });

  const { data: users, isLoading, error, refetch } = useQuery({
    queryKey: ['admin-users'],
    queryFn: () => apiRequest<UserDto[]>('/api/v1/admin/users'),
  });

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const saveUser = useMutation({
    mutationFn: () =>
      editing
        ? apiRequest(`/api/v1/admin/users/${editing.id}`, {
            method: 'PUT',
            body: JSON.stringify({
              fullName: form.fullName,
              jobTitle: form.jobTitle || null,
              isActive: form.isActive,
              roles: form.roles,
              assignedFacilityIds: form.assignedFacilityIds,
            }),
          })
        : apiRequest('/api/v1/admin/users', {
            method: 'POST',
            body: JSON.stringify({
              email: form.email,
              fullName: form.fullName,
              jobTitle: form.jobTitle || null,
              password: form.password,
              roles: form.roles,
              assignedFacilityIds: form.assignedFacilityIds,
            }),
          }),
    onSuccess: () => {
      notify(editing ? 'User updated' : 'User created', 'success');
      setModalOpen(false);
      void qc.invalidateQueries({ queryKey: ['admin-users'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Save failed.', 'error'),
  });

  const toggleRole = (role: RoleName) =>
    setForm((f) => ({
      ...f,
      roles: f.roles.includes(role) ? f.roles.filter((r) => r !== role) : [...f.roles, role],
    }));

  const toggleFacility = (fid: string) =>
    setForm((f) => ({
      ...f,
      assignedFacilityIds: f.assignedFacilityIds.includes(fid)
        ? f.assignedFacilityIds.filter((id) => id !== fid)
        : [...f.assignedFacilityIds, fid],
    }));

  if (isLoading) return <LoadingState />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
        <p style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>{users?.length ?? 0} user account(s) in organization.</p>
        <button
          type="button"
          className="btn btn-primary btn-sm"
          onClick={() => {
            setEditing(null);
            setForm({ email: '', fullName: '', jobTitle: '', password: '', isActive: true, roles: ['RiskEngineer'], assignedFacilityIds: [] });
            setModalOpen(true);
          }}
        >
          <Plus size={13} aria-hidden="true" /> Create User
        </button>
      </div>

      <div className="table-wrapper">
        <table className="data-table">
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Email</th>
              <th scope="col">Roles</th>
              <th scope="col">Assigned Sites</th>
              <th scope="col">Status</th>
              <th scope="col">Action</th>
            </tr>
          </thead>
          <tbody>
            {users?.map((u) => (
              <tr key={u.id}>
                <td>
                  <div style={{ fontWeight: 600 }}>{u.fullName}</div>
                  {u.jobTitle && <div style={{ fontSize: 11, color: 'var(--text-muted)' }}>{u.jobTitle}</div>}
                </td>
                <td className="mono" style={{ fontSize: 11.5 }}>{u.email}</td>
                <td>{u.roles.map((r) => <span key={r} className="badge badge-info" style={{ marginRight: 4 }}>{roleDisplayName(r)}</span>)}</td>
                <td className="tabular">{u.assignedFacilityIds.length > 0 ? u.assignedFacilityIds.length : 'Org-wide / Action'}</td>
                <td><span className={`badge ${u.isActive ? 'badge-low' : 'badge-neutral'}`}>{u.isActive ? 'Active' : 'Inactive'}</span></td>
                <td>
                  <button
                    type="button"
                    className="btn btn-sm"
                    onClick={() => {
                      setEditing(u);
                      setForm({
                        email: u.email,
                        fullName: u.fullName,
                        jobTitle: u.jobTitle ?? '',
                        password: '',
                        isActive: u.isActive,
                        roles: u.roles,
                        assignedFacilityIds: u.assignedFacilityIds,
                      });
                      setModalOpen(true);
                    }}
                  >
                    Edit
                  </button>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <ModalDialog
        open={modalOpen}
        onClose={() => setModalOpen(false)}
        title={editing ? `Edit User — ${editing.fullName}` : 'Create Organization User'}
        footer={
          <>
            <button type="button" className="btn" onClick={() => setModalOpen(false)}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={saveUser.isPending || form.roles.length === 0} onClick={() => saveUser.mutate()}>
              {editing ? 'Save Changes' : 'Create User'}
            </button>
          </>
        }
      >
        <div className="form-grid">
          {!editing && (
            <div className="field full">
              <label htmlFor="u-email">Work Email *</label>
              <input id="u-email" type="email" value={form.email} onChange={(e) => setForm({ ...form, email: e.target.value })} />
            </div>
          )}
          <div className="field">
            <label htmlFor="u-name">Full Name *</label>
            <input id="u-name" value={form.fullName} onChange={(e) => setForm({ ...form, fullName: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="u-title">Job Title</label>
            <input id="u-title" value={form.jobTitle} onChange={(e) => setForm({ ...form, jobTitle: e.target.value })} />
          </div>
          {!editing && (
            <div className="field full">
              <label htmlFor="u-pw">Temporary Password * (10+ chars, upper/lower/digit/symbol)</label>
              <input id="u-pw" type="password" value={form.password} onChange={(e) => setForm({ ...form, password: e.target.value })} />
            </div>
          )}
          {editing && (
            <div className="field full" style={{ flexDirection: 'row', alignItems: 'center', gap: 8 }}>
              <input id="u-active" type="checkbox" style={{ width: 'auto' }} checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} />
              <label htmlFor="u-active" style={{ fontWeight: 400 }}>Account Active</label>
            </div>
          )}
          <div className="field full">
            <label>Assigned Roles *</label>
            <div style={{ display: 'flex', flexWrap: 'wrap', gap: 10, paddingTop: 4 }}>
              {ALL_ROLES.map((role) => (
                <label key={role} style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontWeight: 400, fontSize: 12.5 }}>
                  <input type="checkbox" style={{ width: 'auto' }} checked={form.roles.includes(role)} onChange={() => toggleRole(role)} />
                  {roleDisplayName(role)}
                </label>
              ))}
            </div>
          </div>
          <div className="field full">
            <label>Assigned Facilities (scopes Facility Manager access)</label>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 5, paddingTop: 4 }}>
              {facilities?.map((f) => (
                <label key={f.id} style={{ display: 'inline-flex', alignItems: 'center', gap: 6, fontWeight: 400, fontSize: 12.5 }}>
                  <input type="checkbox" style={{ width: 'auto' }} checked={form.assignedFacilityIds.includes(f.id)} onChange={() => toggleFacility(f.id)} />
                  {f.code} — {f.name}
                </label>
              ))}
            </div>
          </div>
        </div>
      </ModalDialog>
    </div>
  );
}

function ScoringConfigTab({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['scoring-configs'],
    queryFn: () => apiRequest<RiskScoringConfigDto[]>('/api/v1/admin/scoring-configs'),
  });

  const active = data?.[0];
  const [form, setForm] = useState({
    lowMax: 4,
    moderateMax: 9,
    highMax: 16,
    lowSlaDays: 90,
    moderateSlaDays: 60,
    highSlaDays: 30,
    criticalSlaDays: 7,
    notes: '',
  });

  useEffect(() => {
    if (!active) return;
    setForm({
      lowMax: active.lowMax,
      moderateMax: active.moderateMax,
      highMax: active.highMax,
      lowSlaDays: active.lowSlaDays,
      moderateSlaDays: active.moderateSlaDays,
      highSlaDays: active.highSlaDays,
      criticalSlaDays: active.criticalSlaDays,
      notes: '',
    });
  }, [active?.id]);

  const [preview, setPreview] = useState<ScoringImpactPreviewDto | null>(null);

  const buildPayload = () => ({
    lowMax: Number(form.lowMax),
    moderateMax: Number(form.moderateMax),
    highMax: Number(form.highMax),
    criticalMin: Number(form.highMax) + 1,
    lowSlaDays: Number(form.lowSlaDays),
    moderateSlaDays: Number(form.moderateSlaDays),
    highSlaDays: Number(form.highSlaDays),
    criticalSlaDays: Number(form.criticalSlaDays),
    notes: form.notes || null,
  });

  const previewImpact = useMutation({
    mutationFn: () =>
      apiRequest<ScoringImpactPreviewDto>('/api/v1/admin/scoring-configs/preview-impact', {
        method: 'POST',
        body: JSON.stringify(buildPayload()),
      }),
    onSuccess: (res) => setPreview(res),
    onError: (err) => notify(err instanceof Error ? err.message : 'Could not preview threshold impact.', 'error'),
  });

  const updateCfg = useMutation({
    mutationFn: () =>
      apiRequest<RiskScoringConfigDto>('/api/v1/admin/scoring-configs', {
        method: 'PUT',
        body: JSON.stringify(buildPayload()),
      }),
    onSuccess: (created) => {
      notify(`Published scoring configuration v${created.version}`, 'success');
      setPreview(null);
      setForm((f) => ({ ...f, notes: '' }));
      void qc.invalidateQueries({ queryKey: ['scoring-configs'] });
      void qc.invalidateQueries({ queryKey: ['dashboard'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Invalid threshold configuration.', 'error'),
  });

  if (isLoading) return <LoadingState />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;

  return (
    <div style={{ display: 'flex', flexDirection: 'column', gap: 18 }}>
      <form
        onSubmit={(e: FormEvent) => { e.preventDefault(); updateCfg.mutate(); }}
        className="form-grid"
      >
        <div className="field"><label htmlFor="sc-low">Low Band Max (1–N)</label><input id="sc-low" type="number" min="1" max="22" value={form.lowMax} onChange={(e) => setForm({ ...form, lowMax: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sc-mod">Moderate Band Max</label><input id="sc-mod" type="number" min="2" max="23" value={form.moderateMax} onChange={(e) => setForm({ ...form, moderateMax: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sc-high">High Band Max (Critical = High+1..25)</label><input id="sc-high" type="number" min="3" max="24" value={form.highMax} onChange={(e) => setForm({ ...form, highMax: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sc-crit-range">Critical Band Range</label><input id="sc-crit-range" readOnly value={`${Number(form.highMax) + 1} – 25`} /></div>
        <div className="field"><label htmlFor="sla-low">Low SLA (days)</label><input id="sla-low" type="number" min="1" value={form.lowSlaDays} onChange={(e) => setForm({ ...form, lowSlaDays: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sla-mod">Moderate SLA (days)</label><input id="sla-mod" type="number" min="1" value={form.moderateSlaDays} onChange={(e) => setForm({ ...form, moderateSlaDays: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sla-high">High SLA (days)</label><input id="sla-high" type="number" min="1" value={form.highSlaDays} onChange={(e) => setForm({ ...form, highSlaDays: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sla-crit">Critical SLA (days)</label><input id="sla-crit" type="number" min="1" value={form.criticalSlaDays} onChange={(e) => setForm({ ...form, criticalSlaDays: Number(e.target.value) })} /></div>
        <div className="field full"><label htmlFor="sc-notes">Change Rationale</label><input id="sc-notes" placeholder="Reason for publishing new scoring config version..." value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></div>
        <div className="field full" style={{ display: 'flex', flexDirection: 'row', gap: 8, flexWrap: 'wrap' }}>
          <button
            type="button"
            className="btn"
            disabled={previewImpact.isPending}
            onClick={() => previewImpact.mutate()}
          >
            {previewImpact.isPending ? 'Simulating...' : 'Preview Impact'}
          </button>
          <button type="submit" className="btn btn-primary" disabled={updateCfg.isPending}>
            Publish New Scoring Version
          </button>
        </div>
      </form>

      {preview && (
        <div className="panel" style={{ background: 'var(--bg-surface-subtle)', border: '1px solid var(--border-strong)' }}>
          <div className="panel-body">
            <div style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', flexWrap: 'wrap', gap: 8 }}>
              <strong style={{ fontSize: 13 }}>
                Threshold Impact Simulation (vs v{preview.currentConfigVersion} · {preview.totalOpenFindingsEvaluated} open finding(s))
              </strong>
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap' }}>
                <span className="badge badge-critical">Escalated: {preview.escalatedCount}</span>
                <span className="badge badge-low">Downgraded: {preview.downgradedCount}</span>
                <span className="badge badge-neutral">Unchanged: {preview.unchangedCount}</span>
              </div>
            </div>
            {preview.shifts.length === 0 ? (
              <p style={{ fontSize: 12, color: 'var(--text-muted)', marginTop: 8, marginBottom: 0 }}>
                No currently open findings would change risk band under these thresholds.
              </p>
            ) : (
              <div style={{ display: 'flex', gap: 8, flexWrap: 'wrap', marginTop: 10 }}>
                {preview.shifts.map((s) => (
                  <span key={`${s.fromLevel}-${s.toLevel}`} className="badge badge-neutral" style={{ display: 'inline-flex', gap: 5, alignItems: 'center' }}>
                    <span className={riskBadgeClass(s.fromLevel)} style={{ padding: '0 4px', fontSize: 10 }}>{s.fromLevel}</span>
                    <span>→</span>
                    <span className={riskBadgeClass(s.toLevel)} style={{ padding: '0 4px', fontSize: 10 }}>{s.toLevel}</span>
                    <strong className="mono">×{s.count}</strong>
                  </span>
                ))}
              </div>
            )}
          </div>
        </div>
      )}

      <div>
        <h3 style={{ fontSize: 13.5, fontWeight: 600, marginBottom: 8 }}>Configuration Version History</h3>
        <div className="table-wrapper">
          <table className="data-table">
            <thead><tr><th scope="col">Version</th><th scope="col">Bands (L / M / H / C)</th><th scope="col">SLAs (d)</th><th scope="col">Created By</th><th scope="col">Created</th></tr></thead>
            <tbody>
              {data?.map((c) => (
                <tr key={c.id}>
                  <td className="mono">v{c.version} {c.isActive && <span className="badge badge-low">Active</span>}</td>
                  <td className="mono">1–{c.lowMax} / {c.lowMax + 1}–{c.moderateMax} / {c.moderateMax + 1}–{c.highMax} / {c.criticalMin}–25</td>
                  <td className="mono">{c.lowSlaDays} / {c.moderateSlaDays} / {c.highSlaDays} / {c.criticalSlaDays}</td>
                  <td>{c.createdByName ?? 'Seed'}</td>
                  <td>{formatDateTime(c.createdAt)}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>

      <EscalationPolicySection notify={notify} qc={qc} />
    </div>
  );
}

function EscalationPolicySection({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const { data } = useQuery({
    queryKey: ['escalation-policy'],
    queryFn: () => apiRequest<EscalationPolicyDto>('/api/v1/admin/escalation-policy'),
  });
  const [form, setForm] = useState({ tier1MaxDays: 7, tier2MaxDays: 14, reminderLeadDays: 3, notes: '' });

  useEffect(() => {
    if (!data) return;
    setForm({
      tier1MaxDays: data.tier1MaxDays,
      tier2MaxDays: data.tier2MaxDays,
      reminderLeadDays: data.reminderLeadDays,
      notes: data.notes ?? '',
    });
  }, [data]);

  const savePolicy = useMutation({
    mutationFn: () =>
      apiRequest<EscalationPolicyDto>('/api/v1/admin/escalation-policy', {
        method: 'PUT',
        body: JSON.stringify({
          tier1MaxDays: Number(form.tier1MaxDays),
          tier2MaxDays: Number(form.tier2MaxDays),
          reminderLeadDays: Number(form.reminderLeadDays),
          notes: form.notes || null,
        }),
      }),
    onSuccess: () => {
      notify('CAPA escalation policy updated', 'success');
      void qc.invalidateQueries({ queryKey: ['escalation-policy'] });
      void qc.invalidateQueries({ queryKey: ['analytics-intelligence'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Could not update escalation policy.', 'error'),
  });

  return (
    <div style={{ borderTop: '1px solid var(--border)', paddingTop: 16 }}>
      <h3 style={{ fontSize: 13.5, fontWeight: 600, marginBottom: 4 }}>CAPA Overdue Escalation Policy</h3>
      <p style={{ fontSize: 12, color: 'var(--text-muted)', marginBottom: 12 }}>
        Tier 1: 1–{form.tier1MaxDays}d overdue · Tier 2: {form.tier1MaxDays + 1}–{form.tier2MaxDays}d overdue · Tier 3: &gt;{form.tier2MaxDays}d overdue (Executive alert)
      </p>
      <form onSubmit={(e: FormEvent) => { e.preventDefault(); savePolicy.mutate(); }} className="form-grid">
        <div className="field">
          <label htmlFor="esc-t1">Tier 1 Max Overdue Days</label>
          <input id="esc-t1" type="number" min="1" max="180" value={form.tier1MaxDays} onChange={(e) => setForm({ ...form, tier1MaxDays: Number(e.target.value) })} />
        </div>
        <div className="field">
          <label htmlFor="esc-t2">Tier 2 Max Overdue Days</label>
          <input id="esc-t2" type="number" min="2" max="365" value={form.tier2MaxDays} onChange={(e) => setForm({ ...form, tier2MaxDays: Number(e.target.value) })} />
        </div>
        <div className="field">
          <label htmlFor="esc-rem">Reminder Lead Days</label>
          <input id="esc-rem" type="number" min="0" max="30" value={form.reminderLeadDays} onChange={(e) => setForm({ ...form, reminderLeadDays: Number(e.target.value) })} />
        </div>
        <div className="field">
          <label htmlFor="esc-notes">Policy Notes</label>
          <input id="esc-notes" value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} />
        </div>
        <div className="field full">
          <button type="submit" className="btn btn-primary" style={{ alignSelf: 'flex-start' }} disabled={savePolicy.isPending}>
            Save Escalation Policy
          </button>
        </div>
      </form>
    </div>
  );
}

function TemplatesTab({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['inspection-templates'],
    queryFn: () => apiRequest<InspectionTemplateDto[]>('/api/v1/inspections/templates'),
  });
  const [modalOpen, setModalOpen] = useState(false);
  const [editingTemplate, setEditingTemplate] = useState<InspectionTemplateDto | null>(null);
  const [form, setForm] = useState({
    name: '',
    inspectionType: 'Scheduled' as InspectionType,
    description: '',
    isActive: true,
    items: [{ category: 'FireProtection' as RiskCategory, prompt: '', sortOrder: 1 }],
  });

  const saveTemplate = useMutation({
    mutationFn: () =>
      apiRequest<InspectionTemplateDto>(
        editingTemplate ? `/api/v1/inspections/templates/${editingTemplate.id}` : '/api/v1/inspections/templates',
        {
          method: editingTemplate ? 'PUT' : 'POST',
          body: JSON.stringify({
            name: form.name,
            inspectionType: form.inspectionType,
            description: form.description || null,
            isActive: form.isActive,
            items: form.items.filter((i) => i.prompt.trim()).map((i, idx) => ({
              category: i.category,
              prompt: i.prompt.trim(),
              sortOrder: idx + 1,
            })),
          }),
        },
      ),
    onSuccess: () => {
      notify(editingTemplate ? 'Inspection template updated' : 'Inspection template created', 'success');
      setModalOpen(false);
      setEditingTemplate(null);
      void qc.invalidateQueries({ queryKey: ['inspection-templates'] });
      void qc.invalidateQueries({ queryKey: ['inspection-templates-active'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Could not save template.', 'error'),
  });

  const removeTemplate = useMutation({
    mutationFn: (id: string) => apiRequest<void>(`/api/v1/inspections/templates/${id}`, { method: 'DELETE' }),
    onSuccess: () => {
      notify('Template removed or deactivated', 'success');
      void qc.invalidateQueries({ queryKey: ['inspection-templates'] });
      void qc.invalidateQueries({ queryKey: ['inspection-templates-active'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to delete template.', 'error'),
  });

  if (isLoading) return <LoadingState />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;

  return (
    <div>
      <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 12 }}>
        <p style={{ fontSize: 12.5, color: 'var(--text-secondary)' }}>{data?.length ?? 0} reusable checklist template(s).</p>
        <button
          type="button"
          className="btn btn-primary btn-sm"
          onClick={() => {
            setEditingTemplate(null);
            setForm({
              name: '',
              inspectionType: 'Scheduled',
              description: '',
              isActive: true,
              items: [{ category: 'FireProtection', prompt: '', sortOrder: 1 }],
            });
            setModalOpen(true);
          }}
        >
          <Plus size={13} aria-hidden="true" /> Create Template
        </button>
      </div>

      <div className="table-wrapper">
        <table className="data-table">
          <thead>
            <tr>
              <th scope="col">Name</th>
              <th scope="col">Type</th>
              <th scope="col" className="table-align-right">Items</th>
              <th scope="col" className="table-align-right">Uses</th>
              <th scope="col">Status</th>
              <th scope="col">Action</th>
            </tr>
          </thead>
          <tbody>
            {data?.map((t) => (
              <tr key={t.id}>
                <td>
                  <div style={{ fontWeight: 600 }}>{t.name}</div>
                  {t.description && <div style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>{t.description}</div>}
                </td>
                <td>{formatEnum(t.inspectionType)}</td>
                <td className="table-align-right tabular">{t.items.length}</td>
                <td className="table-align-right tabular">{t.usageCount}</td>
                <td><span className={`badge ${t.isActive ? 'badge-low' : 'badge-neutral'}`}>{t.isActive ? 'Active' : 'Inactive'}</span></td>
                <td>
                  <div style={{ display: 'flex', gap: 4 }}>
                    <button
                      type="button"
                      className="btn btn-sm"
                      onClick={() => {
                        setEditingTemplate(t);
                        setForm({
                          name: t.name,
                          inspectionType: t.inspectionType,
                          description: t.description ?? '',
                          isActive: t.isActive,
                          items: t.items.length > 0
                            ? t.items.map((i) => ({ category: i.category, prompt: i.prompt, sortOrder: i.sortOrder }))
                            : [{ category: 'FireProtection', prompt: '', sortOrder: 1 }],
                        });
                        setModalOpen(true);
                      }}
                    >
                      Edit
                    </button>
                    {t.isActive && (
                      <button type="button" className="btn btn-sm btn-danger" onClick={() => removeTemplate.mutate(t.id)}>
                        {t.usageCount > 0 ? 'Deactivate' : 'Delete'}
                      </button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
          </tbody>
        </table>
      </div>

      <ModalDialog
        open={modalOpen}
        onClose={() => { setModalOpen(false); setEditingTemplate(null); }}
        title={editingTemplate ? `Edit Template — ${editingTemplate.name}` : 'Create Custom Inspection Template'}
        size="lg"
        footer={
          <>
            <button type="button" className="btn" onClick={() => { setModalOpen(false); setEditingTemplate(null); }}>Cancel</button>
            <button
              type="button"
              className="btn btn-primary"
              disabled={saveTemplate.isPending || !form.name.trim() || !form.items.some((i) => i.prompt.trim())}
              onClick={() => saveTemplate.mutate()}
            >
              {editingTemplate ? 'Save Changes' : 'Save Template'}
            </button>
          </>
        }
      >
        <div className="form-grid">
          <div className="field">
            <label htmlFor="tpl-name">Template Name *</label>
            <input id="tpl-name" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} />
          </div>
          <div className="field">
            <label htmlFor="tpl-type">Inspection Type</label>
            <select id="tpl-type" value={form.inspectionType} onChange={(e) => setForm({ ...form, inspectionType: e.target.value as InspectionType })}>
              {INSPECTION_TYPES.map((t) => <option key={t} value={t}>{formatEnum(t)}</option>)}
            </select>
          </div>
          <div className="field full">
            <label htmlFor="tpl-desc">Description</label>
            <input id="tpl-desc" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} />
          </div>
          <div className="field full">
            <div style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 6 }}>
              <label style={{ margin: 0 }}>Checklist Criteria *</label>
              <button
                type="button"
                className="btn btn-sm"
                onClick={() => setForm((f) => ({
                  ...f,
                  items: [...f.items, { category: 'FireProtection', prompt: '', sortOrder: f.items.length + 1 }],
                }))}
              >
                <Plus size={12} aria-hidden="true" /> Add Criterion
              </button>
            </div>
            <div style={{ display: 'flex', flexDirection: 'column', gap: 8 }}>
              {form.items.map((item, idx) => (
                <div key={idx} style={{ display: 'grid', gridTemplateColumns: '170px 1fr auto', gap: 6, alignItems: 'center' }}>
                  <select
                    aria-label={`Criterion ${idx + 1} category`}
                    value={item.category}
                    onChange={(e) => setForm((f) => ({
                      ...f,
                      items: f.items.map((row, rIdx) => (rIdx === idx ? { ...row, category: e.target.value as RiskCategory } : row)),
                    }))}
                  >
                    {RISK_CATEGORIES.map((c) => <option key={c} value={c}>{formatEnum(c)}</option>)}
                  </select>
                  <input
                    aria-label={`Criterion ${idx + 1} prompt`}
                    placeholder="Inspection verification prompt..."
                    value={item.prompt}
                    onChange={(e) => setForm((f) => ({
                      ...f,
                      items: f.items.map((row, rIdx) => (rIdx === idx ? { ...row, prompt: e.target.value } : row)),
                    }))}
                  />
                  {form.items.length > 1 && (
                    <button
                      type="button"
                      className="btn btn-sm"
                      aria-label={`Remove criterion ${idx + 1}`}
                      onClick={() => setForm((f) => ({ ...f, items: f.items.filter((_, rIdx) => rIdx !== idx) }))}
                    >
                      ×
                    </button>
                  )}
                </div>
              ))}
            </div>
          </div>
        </div>
      </ModalDialog>
    </div>
  );
}

function AnnouncementsTab({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const [form, setForm] = useState({
    title: '',
    message: '',
    severity: 'Info' as NotificationSeverity,
    linkUrl: '/analytics',
  });

  const send = useMutation({
    mutationFn: () =>
      apiRequest<{ recipientCount: number }>('/api/v1/notifications/announcements', {
        method: 'POST',
        body: JSON.stringify({
          title: form.title,
          message: form.message,
          severity: form.severity,
          linkUrl: form.linkUrl || null,
        }),
      }),
    onSuccess: (res) => {
      notify(`Announcement delivered to ${res.recipientCount} active user(s).`, 'success');
      setForm({ title: '', message: '', severity: 'Info', linkUrl: '/analytics' });
      void qc.invalidateQueries({ queryKey: ['notifications-unread-count'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Broadcast failed.', 'error'),
  });

  return (
    <form
      className="form-grid"
      onSubmit={(e: FormEvent) => {
        e.preventDefault();
        if (!form.title.trim() || !form.message.trim()) {
          notify('Title and message are required.', 'error');
          return;
        }
        send.mutate();
      }}
    >
      <div className="field">
        <label htmlFor="ann-title">Announcement Title *</label>
        <input id="ann-title" placeholder="e.g., Monsoon Readiness Inspection Campaign" value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} />
      </div>
      <div className="field">
        <label htmlFor="ann-sev">Severity</label>
        <select id="ann-sev" value={form.severity} onChange={(e) => setForm({ ...form, severity: e.target.value as NotificationSeverity })}>
          <option value="Info">Info</option>
          <option value="Warning">Warning</option>
          <option value="Critical">Critical</option>
        </select>
      </div>
      <div className="field full">
        <label htmlFor="ann-link">Relative Link URL (optional, starts with /)</label>
        <input id="ann-link" placeholder="/inspections" value={form.linkUrl} onChange={(e) => setForm({ ...form, linkUrl: e.target.value })} />
      </div>
      <div className="field full">
        <label htmlFor="ann-msg">Message *</label>
        <textarea id="ann-msg" placeholder="Broadcast message delivered to active organization users respecting announcement preferences..." value={form.message} onChange={(e) => setForm({ ...form, message: e.target.value })} />
      </div>
      <div className="field full">
        <button type="submit" className="btn btn-primary" style={{ alignSelf: 'flex-start' }} disabled={send.isPending}>
          Send Organization Announcement
        </button>
      </div>
    </form>
  );
}

function OrganizationTab({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['admin-org'],
    queryFn: () => apiRequest<OrganizationDto>('/api/v1/admin/organization'),
  });

  const [form, setForm] = useState({ name: '', industry: '', headquartersLocation: '', contactEmail: '', description: '' });

  useEffect(() => {
    if (!data) return;
    setForm({
      name: data.name,
      industry: data.industry,
      headquartersLocation: data.headquartersLocation,
      contactEmail: data.contactEmail ?? '',
      description: data.description ?? '',
    });
  }, [data]);

  const updateOrg = useMutation({
    mutationFn: () =>
      apiRequest<OrganizationDto>('/api/v1/admin/organization', {
        method: 'PUT',
        body: JSON.stringify(form),
      }),
    onSuccess: () => {
      notify('Organization profile updated', 'success');
      void qc.invalidateQueries({ queryKey: ['admin-org'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Update failed.', 'error'),
  });

  if (isLoading) return <LoadingState />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;

  return (
    <form onSubmit={(e: FormEvent) => { e.preventDefault(); updateOrg.mutate(); }} className="form-grid">
      <div className="field"><label htmlFor="org-name">Organization Name</label><input id="org-name" value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} /></div>
      <div className="field"><label htmlFor="org-ind">Industry</label><input id="org-ind" value={form.industry} onChange={(e) => setForm({ ...form, industry: e.target.value })} /></div>
      <div className="field"><label htmlFor="org-hq">Headquarters</label><input id="org-hq" value={form.headquartersLocation} onChange={(e) => setForm({ ...form, headquartersLocation: e.target.value })} /></div>
      <div className="field"><label htmlFor="org-email">Contact Email</label><input id="org-email" type="email" value={form.contactEmail} onChange={(e) => setForm({ ...form, contactEmail: e.target.value })} /></div>
      <div className="field full"><label htmlFor="org-desc">Description</label><textarea id="org-desc" value={form.description} onChange={(e) => setForm({ ...form, description: e.target.value })} /></div>
      <div className="field full">
        <button type="submit" className="btn btn-primary" style={{ alignSelf: 'flex-start' }} disabled={updateOrg.isPending}>
          Save Organization Profile
        </button>
      </div>
    </form>
  );
}
