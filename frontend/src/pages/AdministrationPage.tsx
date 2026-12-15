import { useState, type FormEvent } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { Plus } from 'lucide-react';
import { apiRequest } from '../api/client';
import { useToast } from '../components/ToastContext';
import { ErrorBanner, LoadingState, ModalDialog } from '../components/UiPrimitives';
import type { FacilityOptionDto, OrganizationDto, RiskScoringConfigDto, RoleName, UserDto } from '../types/api';
import { formatDateTime, roleDisplayName } from '../utils/format';

const ALL_ROLES: RoleName[] = ['Administrator', 'RiskEngineer', 'FacilityManager', 'MaintenanceEngineer', 'Management'];

export function AdministrationPage() {
  const { notify } = useToast();
  const qc = useQueryClient();
  const [tab, setTab] = useState<'users' | 'scoring' | 'org'>('users');

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Administration</h1>
          <p className="page-subtitle">Manage organization profile, RBAC user access, facility assignments, and versioned risk scoring thresholds.</p>
        </div>
      </div>

      <div className="panel">
        <div className="tabs-bar" role="tablist" aria-label="Administration sections">
          <button type="button" role="tab" aria-selected={tab === 'users'} className={`tab-btn ${tab === 'users' ? 'active' : ''}`} onClick={() => setTab('users')}>Users & Roles</button>
          <button type="button" role="tab" aria-selected={tab === 'scoring'} className={`tab-btn ${tab === 'scoring' ? 'active' : ''}`} onClick={() => setTab('scoring')}>Risk Scoring Matrix Config</button>
          <button type="button" role="tab" aria-selected={tab === 'org'} className={`tab-btn ${tab === 'org' ? 'active' : ''}`} onClick={() => setTab('org')}>Organization Profile</button>
        </div>
        <div className="panel-body">
          {tab === 'users' && <UsersTab notify={notify} qc={qc} />}
          {tab === 'scoring' && <ScoringConfigTab notify={notify} qc={qc} />}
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
  const [initialized, setInitialized] = useState(false);

  if (active && !initialized) {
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
    setInitialized(true);
  }

  const updateCfg = useMutation({
    mutationFn: () =>
      apiRequest<RiskScoringConfigDto>('/api/v1/admin/scoring-configs', {
        method: 'PUT',
        body: JSON.stringify({
          lowMax: Number(form.lowMax),
          moderateMax: Number(form.moderateMax),
          highMax: Number(form.highMax),
          criticalMin: Number(form.highMax) + 1,
          lowSlaDays: Number(form.lowSlaDays),
          moderateSlaDays: Number(form.moderateSlaDays),
          highSlaDays: Number(form.highSlaDays),
          criticalSlaDays: Number(form.criticalSlaDays),
          notes: form.notes || null,
        }),
      }),
    onSuccess: (created) => {
      notify(`Published scoring configuration v${created.version}`, 'success');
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
        <div className="field"><label>Critical Band Range</label><input readOnly value={`${Number(form.highMax) + 1} – 25`} /></div>
        <div className="field"><label htmlFor="sla-low">Low SLA (days)</label><input id="sla-low" type="number" min="1" value={form.lowSlaDays} onChange={(e) => setForm({ ...form, lowSlaDays: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sla-mod">Moderate SLA (days)</label><input id="sla-mod" type="number" min="1" value={form.moderateSlaDays} onChange={(e) => setForm({ ...form, moderateSlaDays: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sla-high">High SLA (days)</label><input id="sla-high" type="number" min="1" value={form.highSlaDays} onChange={(e) => setForm({ ...form, highSlaDays: Number(e.target.value) })} /></div>
        <div className="field"><label htmlFor="sla-crit">Critical SLA (days)</label><input id="sla-crit" type="number" min="1" value={form.criticalSlaDays} onChange={(e) => setForm({ ...form, criticalSlaDays: Number(e.target.value) })} /></div>
        <div className="field full"><label htmlFor="sc-notes">Change Rationale</label><input id="sc-notes" placeholder="Reason for publishing new scoring config version..." value={form.notes} onChange={(e) => setForm({ ...form, notes: e.target.value })} /></div>
        <div className="field full">
          <button type="submit" className="btn btn-primary" style={{ alignSelf: 'flex-start' }} disabled={updateCfg.isPending}>
            Publish New Scoring Version
          </button>
        </div>
      </form>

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
    </div>
  );
}

function OrganizationTab({ notify, qc }: { notify: (m: string, v?: 'info' | 'success' | 'error') => void; qc: ReturnType<typeof useQueryClient> }) {
  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['admin-org'],
    queryFn: () => apiRequest<OrganizationDto>('/api/v1/admin/organization'),
  });

  const [form, setForm] = useState({ name: '', industry: '', headquartersLocation: '', contactEmail: '', description: '' });
  const [initialized, setInitialized] = useState(false);

  if (data && !initialized) {
    setForm({
      name: data.name,
      industry: data.industry,
      headquartersLocation: data.headquartersLocation,
      contactEmail: data.contactEmail ?? '',
      description: data.description ?? '',
    });
    setInitialized(true);
  }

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
