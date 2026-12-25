import { useEffect, useRef, useState, type FormEvent, type ReactNode } from 'react';
import { NavLink, useNavigate } from 'react-router-dom';
import {
  BarChart3,
  Building2,
  ClipboardCheck,
  FileText,
  Flame,
  HardDrive,
  History,
  KeyRound,
  LayoutDashboard,
  LogOut,
  Menu,
  Moon,
  Settings,
  ShieldAlert,
  Sun,
  Wrench,
  X,
} from 'lucide-react';
import { apiRequest } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import type { RoleName } from '../types/api';
import { roleDisplayName } from '../utils/format';
import { CommandPalette } from './CommandPalette';
import { NotificationCenter } from './NotificationCenter';
import { useToast } from './ToastContext';
import { ModalDialog } from './UiPrimitives';

interface NavItem {
  to: string;
  label: string;
  icon: typeof LayoutDashboard;
  section: 'core' | 'governance';
  roles?: RoleName[];
}

export const NAV_ITEMS: NavItem[] = [
  { to: '/', label: 'Overview', icon: LayoutDashboard, section: 'core' },
  { to: '/facilities', label: 'Facilities', icon: Building2, section: 'core' },
  { to: '/assets', label: 'Assets', icon: HardDrive, section: 'core' },
  { to: '/inspections', label: 'Inspections', icon: ClipboardCheck, section: 'core' },
  { to: '/risks', label: 'Risk Register', icon: ShieldAlert, section: 'core' },
  { to: '/actions', label: 'Corrective Actions', icon: Wrench, section: 'core' },
  { to: '/impairments', label: 'Impairments', icon: Flame, section: 'core' },
  { to: '/analytics', label: 'Analytics', icon: BarChart3, section: 'governance' },
  { to: '/reports', label: 'Reports', icon: FileText, section: 'governance' },
  { to: '/audit-logs', label: 'Audit Logs', icon: History, section: 'governance', roles: ['Administrator'] },
  { to: '/administration', label: 'Administration', icon: Settings, section: 'governance', roles: ['Administrator'] },
];

export function AppShell({ children }: { children: ReactNode }) {
  const { user, logout, hasRole } = useAuth();
  const { notify } = useToast();
  const navigate = useNavigate();
  const mobileDialogRef = useRef<HTMLDialogElement>(null);
  const [pwOpen, setPwOpen] = useState(false);
  const [pwForm, setPwForm] = useState({ currentPassword: '', newPassword: '', confirmPassword: '' });
  const [pwError, setPwError] = useState<string | null>(null);
  const [pwSaving, setPwSaving] = useState(false);
  const [theme, setTheme] = useState<'light' | 'dark'>(() => {
    try {
      return localStorage.getItem('riskops.theme') === 'dark' ? 'dark' : 'light';
    } catch {
      return 'light';
    }
  });

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', theme);
    try {
      localStorage.setItem('riskops.theme', theme);
    } catch {
      // Ignore storage errors in restricted environments
    }
  }, [theme]);

  const visibleItems = NAV_ITEMS.filter((item) => !item.roles || hasRole(...item.roles));
  const coreItems = visibleItems.filter((i) => i.section === 'core');
  const govItems = visibleItems.filter((i) => i.section === 'governance');

  const closeMobileDrawer = () => {
    mobileDialogRef.current?.close();
  };

  const renderSidebarContent = (showClose: boolean) => (
    <aside className="sidebar" aria-label="Primary navigation">
      <div className="sidebar-sticky">
      <div className="sidebar-brand">
        <span className="brand-mark" aria-hidden="true">RO</span>
        <div className="brand-text" style={{ flex: 1, minWidth: 0 }}>
          <span className="brand-name">RISKOPS</span>
          <span className="brand-sub">Loss Prevention</span>
        </div>
        {showClose && (
          <button
            type="button"
            className="btn-ghost"
            style={{ color: '#cbd5e1', padding: 4 }}
            aria-label="Close navigation menu"
            onClick={closeMobileDrawer}
          >
            <X size={18} aria-hidden="true" />
          </button>
        )}
      </div>

      <nav className="sidebar-nav">
        <div className="nav-section-label">Operations</div>
        {coreItems.map((item) => {
          const Icon = item.icon;
          return (
            <NavLink
              key={item.to}
              to={item.to}
              end={item.to === '/'}
              onClick={showClose ? closeMobileDrawer : undefined}
              className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`}
            >
              <Icon size={16} aria-hidden="true" />
              <span>{item.label}</span>
            </NavLink>
          );
        })}

        <div className="nav-section-label">Governance</div>
        {govItems.map((item) => {
          const Icon = item.icon;
          return (
            <NavLink
              key={item.to}
              to={item.to}
              onClick={showClose ? closeMobileDrawer : undefined}
              className={({ isActive }) => `nav-link ${isActive ? 'active' : ''}`}
            >
              <Icon size={16} aria-hidden="true" />
              <span>{item.label}</span>
            </NavLink>
          );
        })}
      </nav>

      <div className="sidebar-footer">
        Independent portfolio project. Not affiliated with FM. Risk scores do not predict financial losses.
      </div>
      </div>
    </aside>
  );

  const handleSignOut = async () => {
    await logout();
    navigate('/login');
  };

  const handleChangePassword = async (e: FormEvent) => {
    e.preventDefault();
    setPwError(null);
    if (!pwForm.currentPassword || !pwForm.newPassword) {
      setPwError('Current and new passwords are required.');
      return;
    }
    if (pwForm.newPassword.length < 10) {
      setPwError('New password must be at least 10 characters.');
      return;
    }
    if (pwForm.newPassword !== pwForm.confirmPassword) {
      setPwError('New password and confirmation do not match.');
      return;
    }
    setPwSaving(true);
    try {
      await apiRequest<void>('/api/v1/auth/change-password', {
        method: 'POST',
        body: JSON.stringify({ currentPassword: pwForm.currentPassword, newPassword: pwForm.newPassword }),
      });
      setPwOpen(false);
      setPwForm({ currentPassword: '', newPassword: '', confirmPassword: '' });
      notify('Password updated. Please sign in again.', 'success');
      await logout();
      navigate('/login');
    } catch (err) {
      setPwError(err instanceof Error ? err.message : 'Password change failed.');
    } finally {
      setPwSaving(false);
    }
  };

  return (
    <div className="app-shell">
      <a href="#main-content" className="skip-link">Skip to main content</a>
      {renderSidebarContent(false)}

      <dialog
        ref={mobileDialogRef}
        className="mobile-nav-dialog"
        aria-label="Navigation menu"
        onClick={(e) => {
          if (e.target === mobileDialogRef.current) closeMobileDrawer();
        }}
      >
        {renderSidebarContent(true)}
      </dialog>

      <div className="main-column">
        <header className="topbar">
          <div className="topbar-left">
            <button
              type="button"
              className="btn btn-sm mobile-menu-btn"
              aria-label="Open navigation menu"
              onClick={() => mobileDialogRef.current?.showModal()}
            >
              <Menu size={16} aria-hidden="true" />
            </button>
            <span className="topbar-org">{user?.organizationName}</span>
            {user?.isDemoOrganization && <span className="demo-pill">Demo Data</span>}
          </div>

          <div className="topbar-right">
            <CommandPalette />
            <div className="user-chip">
              <div className="user-meta">
                <span className="user-name">{user?.fullName}</span>
                <span className="user-role">{user?.roles.map(roleDisplayName).join(', ')}</span>
              </div>
              <NotificationCenter />
              <button
                type="button"
                className="btn btn-sm"
                onClick={() => setTheme((prev) => (prev === 'dark' ? 'light' : 'dark'))}
                aria-label={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
                title={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
              >
                {theme === 'dark' ? <Sun size={14} aria-hidden="true" /> : <Moon size={14} aria-hidden="true" />}
              </button>
              <button
                type="button"
                className="btn btn-sm"
                onClick={() => {
                  setPwError(null);
                  setPwForm({ currentPassword: '', newPassword: '', confirmPassword: '' });
                  setPwOpen(true);
                }}
                aria-label="Change password"
                title="Change password"
              >
                <KeyRound size={14} aria-hidden="true" />
              </button>
              <button
                type="button"
                className="btn btn-sm"
                onClick={() => void handleSignOut()}
                aria-label="Sign out"
              >
                <LogOut size={14} aria-hidden="true" />
                <span>Sign Out</span>
              </button>
            </div>
          </div>
        </header>

        <main id="main-content" className="page-content" tabIndex={-1}>{children}</main>
      </div>

      <ModalDialog
        open={pwOpen}
        onClose={() => setPwOpen(false)}
        title="Change Password"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setPwOpen(false)}>Cancel</button>
            <button type="submit" form="change-pw-form" className="btn btn-primary" disabled={pwSaving}>
              {pwSaving ? 'Updating...' : 'Update Password'}
            </button>
          </>
        }
      >
        {pwError && <div className="alert alert-error" role="alert">{pwError}</div>}
        <form id="change-pw-form" onSubmit={(e) => void handleChangePassword(e)} className="form-grid" noValidate>
          <div className="field full">
            <label htmlFor="pw-current">Current Password *</label>
            <input
              id="pw-current"
              type="password"
              autoComplete="current-password"
              value={pwForm.currentPassword}
              onChange={(e) => setPwForm({ ...pwForm, currentPassword: e.target.value })}
            />
          </div>
          <div className="field full">
            <label htmlFor="pw-new">New Password * (min 10 chars, mixed case, digit, symbol)</label>
            <input
              id="pw-new"
              type="password"
              autoComplete="new-password"
              value={pwForm.newPassword}
              onChange={(e) => setPwForm({ ...pwForm, newPassword: e.target.value })}
            />
          </div>
          <div className="field full">
            <label htmlFor="pw-confirm">Confirm New Password *</label>
            <input
              id="pw-confirm"
              type="password"
              autoComplete="new-password"
              value={pwForm.confirmPassword}
              onChange={(e) => setPwForm({ ...pwForm, confirmPassword: e.target.value })}
            />
          </div>
          <p style={{ gridColumn: '1 / -1', fontSize: 11.5, color: 'var(--text-muted)', margin: 0 }}>
            Changing your password revokes all active refresh tokens and requires signing in again.
          </p>
        </form>
      </ModalDialog>
    </div>
  );
}
