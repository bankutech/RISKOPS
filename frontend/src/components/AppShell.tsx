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
  ShieldCheck,
  Sun,
  Wrench,
  X,
} from 'lucide-react';
import QRCode from 'qrcode';
import { apiRequest } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import type { MfaSetupResponse, RoleName } from '../types/api';
import { roleDisplayName } from '../utils/format';
import { CommandPalette } from './CommandPalette';
import { BrandMark } from './BrandMark';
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
  const { user, logout, hasRole, refreshUser } = useAuth();
  const { notify } = useToast();
  const navigate = useNavigate();
  const mobileDialogRef = useRef<HTMLDialogElement>(null);
  const [pwOpen, setPwOpen] = useState(false);
  const [pwForm, setPwForm] = useState({ currentPassword: '', newPassword: '', confirmPassword: '' });
  const [pwError, setPwError] = useState<string | null>(null);
  const [pwSaving, setPwSaving] = useState(false);
  const [mfaOpen, setMfaOpen] = useState(false);
  const [mfaSetup, setMfaSetup] = useState<MfaSetupResponse | null>(null);
  const [mfaQrDataUrl, setMfaQrDataUrl] = useState<string | null>(null);
  const [mfaQrError, setMfaQrError] = useState(false);
  const [mfaCode, setMfaCode] = useState('');
  const [mfaDisablePassword, setMfaDisablePassword] = useState('');
  const [mfaError, setMfaError] = useState<string | null>(null);
  const [mfaSaving, setMfaSaving] = useState(false);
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

  useEffect(() => {
    let cancelled = false;
    if (!mfaSetup?.authenticatorUri) {
      setMfaQrDataUrl(null);
      setMfaQrError(false);
      return;
    }
    setMfaQrError(false);
    QRCode.toDataURL(mfaSetup.authenticatorUri, { width: 180, margin: 1 })
      .then((url) => {
        if (!cancelled) setMfaQrDataUrl(url);
      })
      .catch(() => {
        if (!cancelled) {
          setMfaQrDataUrl(null);
          setMfaQrError(true);
        }
      });
    return () => {
      cancelled = true;
    };
  }, [mfaSetup?.authenticatorUri]);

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
        <BrandMark size={28} />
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

  const openMfaModal = async () => {
    setMfaError(null);
    setMfaCode('');
    setMfaDisablePassword('');
    setMfaSetup(null);
    setMfaOpen(true);
    if (!user?.twoFactorEnabled) {
      try {
        const setup = await apiRequest<MfaSetupResponse>('/api/v1/auth/mfa/setup');
        setMfaSetup(setup);
      } catch (err) {
        setMfaError(err instanceof Error ? err.message : 'Unable to load 2FA setup.');
      }
    }
  };

  const handleEnableMfa = async (e: FormEvent) => {
    e.preventDefault();
    setMfaError(null);
    if (!mfaCode.trim()) {
      setMfaError('Enter the 6-digit code from your authenticator app.');
      return;
    }
    setMfaSaving(true);
    try {
      await apiRequest<void>('/api/v1/auth/mfa/enable', {
        method: 'POST',
        body: JSON.stringify({ code: mfaCode.trim() }),
      });
      await refreshUser();
      setMfaOpen(false);
      notify('Two-factor authentication enabled.', 'success');
    } catch (err) {
      setMfaError(err instanceof Error ? err.message : 'Failed to enable 2FA.');
    } finally {
      setMfaSaving(false);
    }
  };

  const handleDisableMfa = async (e: FormEvent) => {
    e.preventDefault();
    setMfaError(null);
    if (!mfaDisablePassword) {
      setMfaError('Enter your current password to disable 2FA.');
      return;
    }
    setMfaSaving(true);
    try {
      await apiRequest<void>('/api/v1/auth/mfa/disable', {
        method: 'POST',
        body: JSON.stringify({ password: mfaDisablePassword }),
      });
      await refreshUser();
      setMfaOpen(false);
      notify('Two-factor authentication disabled.', 'success');
    } catch (err) {
      setMfaError(err instanceof Error ? err.message : 'Failed to disable 2FA.');
    } finally {
      setMfaSaving(false);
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
                onClick={() => void openMfaModal()}
                aria-label="Two-Factor Authentication"
              >
                <ShieldCheck size={14} aria-hidden="true" />
                <span>{user?.twoFactorEnabled ? '2FA On' : '2FA'}</span>
              </button>
              <span className="topbar-divider" aria-hidden="true" />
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

      <ModalDialog
        open={mfaOpen}
        onClose={() => setMfaOpen(false)}
        title="Two-Factor Authentication (TOTP)"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setMfaOpen(false)}>Close</button>
            {user?.twoFactorEnabled ? (
              <button type="submit" form="disable-mfa-form" className="btn btn-danger" disabled={mfaSaving}>
                {mfaSaving ? 'Disabling...' : 'Disable 2FA'}
              </button>
            ) : (
              <button type="submit" form="enable-mfa-form" className="btn btn-primary" disabled={mfaSaving || !mfaSetup}>
                {mfaSaving ? 'Verifying...' : 'Enable 2FA'}
              </button>
            )}
          </>
        }
      >
        {mfaError && <div className="alert alert-error" role="alert">{mfaError}</div>}
        {user?.twoFactorEnabled ? (
          <form id="disable-mfa-form" onSubmit={(e) => void handleDisableMfa(e)} className="form-grid" noValidate>
            <p style={{ gridColumn: '1 / -1', fontSize: 13, margin: 0 }}>
              Two-factor authentication is currently <strong>enabled</strong> on your account.
            </p>
            <div className="field full">
              <label htmlFor="mfa-disable-pw">Current Password *</label>
              <input
                id="mfa-disable-pw"
                type="password"
                autoComplete="current-password"
                value={mfaDisablePassword}
                onChange={(e) => setMfaDisablePassword(e.target.value)}
              />
            </div>
          </form>
        ) : (
          <form id="enable-mfa-form" onSubmit={(e) => void handleEnableMfa(e)} className="form-grid" noValidate>
            <p style={{ gridColumn: '1 / -1', fontSize: 12.5, color: 'var(--text-secondary)', margin: 0 }}>
              Add this account to your authenticator app (Google Authenticator, Authy, 1Password) using the secret key below, then enter the 6-digit code to verify.
            </p>
            {mfaSetup && (
              <>
                {mfaQrDataUrl ? (
                  <div className="field full" style={{ alignItems: 'center', textAlign: 'center' }}>
                    <img
                      src={mfaQrDataUrl}
                      alt="TOTP Authenticator QR Code"
                      width={180}
                      height={180}
                      style={{ borderRadius: 8, background: '#ffffff', padding: 6, border: '1px solid var(--border)' }}
                    />
                  </div>
                ) : mfaQrError ? (
                  <p className="field full" style={{ fontSize: 12, color: 'var(--text-muted)', margin: 0 }}>
                    Could not render QR image. Enter the secret key below manually in your authenticator app.
                  </p>
                ) : null}
                <div className="field full">
                  <label>Authenticator Secret Key</label>
                  <code style={{ padding: '8px 10px', background: 'var(--bg-surface-subtle)', border: '1px solid var(--border)', borderRadius: 6, fontSize: 13, wordBreak: 'break-all', color: 'var(--text-primary)' }}>
                    {mfaSetup.sharedKey}
                  </code>
                </div>
              </>
            )}
            <div className="field full">
              <label htmlFor="mfa-enable-code">6-Digit Verification Code *</label>
              <input
                id="mfa-enable-code"
                type="text"
                inputMode="numeric"
                autoComplete="one-time-code"
                placeholder="123456"
                value={mfaCode}
                onChange={(e) => setMfaCode(e.target.value)}
              />
            </div>
          </form>
        )}
      </ModalDialog>
    </div>
  );
}
