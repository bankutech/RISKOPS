import { useRef, type ReactNode } from 'react';
import { NavLink, useNavigate } from 'react-router-dom';
import {
  BarChart3,
  Building2,
  ClipboardCheck,
  FileText,
  HardDrive,
  History,
  LayoutDashboard,
  LogOut,
  Menu,
  Settings,
  ShieldAlert,
  Wrench,
  X,
} from 'lucide-react';
import { useAuth } from '../auth/AuthContext';
import type { RoleName } from '../types/api';
import { roleDisplayName } from '../utils/format';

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
  { to: '/analytics', label: 'Analytics', icon: BarChart3, section: 'governance' },
  { to: '/reports', label: 'Reports', icon: FileText, section: 'governance' },
  { to: '/audit-logs', label: 'Audit Logs', icon: History, section: 'governance', roles: ['Administrator'] },
  { to: '/administration', label: 'Administration', icon: Settings, section: 'governance', roles: ['Administrator'] },
];

export function AppShell({ children }: { children: ReactNode }) {
  const { user, logout, hasRole } = useAuth();
  const navigate = useNavigate();
  const mobileDialogRef = useRef<HTMLDialogElement>(null);

  const visibleItems = NAV_ITEMS.filter((item) => !item.roles || hasRole(...item.roles));
  const coreItems = visibleItems.filter((i) => i.section === 'core');
  const govItems = visibleItems.filter((i) => i.section === 'governance');

  const closeMobileDrawer = () => {
    mobileDialogRef.current?.close();
  };

  const renderSidebarContent = (showClose: boolean) => (
    <aside className="sidebar" aria-label="Primary navigation">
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
    </aside>
  );

  const handleSignOut = async () => {
    await logout();
    navigate('/login');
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
            <div className="user-chip">
              <div className="user-meta">
                <span className="user-name">{user?.fullName}</span>
                <span className="user-role">{user?.roles.map(roleDisplayName).join(', ')}</span>
              </div>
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
    </div>
  );
}
