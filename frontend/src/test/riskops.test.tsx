import { describe, expect, it, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { AppShell } from '../components/AppShell';
import { ErrorBanner, RiskMatrix, SortableTh } from '../components/UiPrimitives';
import { ApiError } from '../api/client';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { Route, Routes } from 'react-router-dom';
import { RiskDetailPage } from '../pages/RiskDetailPage';
import { AdministrationPage } from '../pages/AdministrationPage';
import { ReportsPage } from '../pages/ReportsPage';
import { InspectionDetailPage } from '../pages/InspectionDetailPage';
import { AuthProvider } from '../auth/AuthContext';
import { ToastProvider } from '../components/ToastContext';
import { LoginPage } from '../pages/LoginPage';
import { formatBytes, formatEnum } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';
import { act, renderHook } from '@testing-library/react';
import type { MatrixCellDto } from '../types/api';

function mockFetchOnce(status: number, body: unknown) {
  return vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
    const url = String(input);
    if (url.includes('/api/v1/notifications/unread-count')) {
      return new Response(JSON.stringify({ unreadCount: 0 }), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      });
    }
    return new Response(JSON.stringify(body), {
      status,
      headers: { 'Content-Type': 'application/json' },
    });
  });
}

describe('RiskOps UI Components & Auth Visibility', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
  });

  it('hides Audit Logs and Administration nav links for non-Administrator roles', async () => {
    mockFetchOnce(200, {
      accessToken: 'test-jwt',
      expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
      user: {
        id: 'u-1',
        organizationId: 'o-1',
        organizationName: 'Apex Industrial (Demo)',
        isDemoOrganization: true,
        email: 'engineer@apexindustrial.demo',
        fullName: 'Rohan Kulkarni',
        roles: ['RiskEngineer'],
        assignedFacilityIds: [],
      },
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell>
                <div>content</div>
              </AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    await waitFor(() => expect(screen.getByText('Rohan Kulkarni')).toBeInTheDocument());
    expect(screen.getByRole('link', { name: 'Risk Register' })).toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Audit Logs' })).not.toBeInTheDocument();
    expect(screen.queryByRole('link', { name: 'Administration' })).not.toBeInTheDocument();
    expect(screen.getByText('Demo Data')).toBeInTheDocument();
  });

  it('shows Audit Logs and Administration nav links for Administrator role', async () => {
    mockFetchOnce(200, {
      accessToken: 'test-jwt-admin',
      expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
      user: {
        id: 'u-admin',
        organizationId: 'o-1',
        organizationName: 'Apex Industrial (Demo)',
        isDemoOrganization: true,
        email: 'admin@apexindustrial.demo',
        fullName: 'Ananya Deshmukh',
        roles: ['Administrator'],
        assignedFacilityIds: [],
      },
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell>
                <div>admin content</div>
              </AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    await waitFor(() => expect(screen.getByRole('link', { name: 'Audit Logs' })).toBeInTheDocument());
    expect(screen.getByRole('link', { name: 'Administration' })).toBeInTheDocument();
  });

  it('validates login form and surfaces backend error states cleanly', async () => {
    mockFetchOnce(401, { detail: 'Refresh token missing.' }); // mount refresh

    render(
      <MemoryRouter>
        <ToastProvider>
          <AuthProvider>
            <LoginPage />
          </AuthProvider>
        </ToastProvider>
      </MemoryRouter>,
    );

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Sign In' }));
    expect(await screen.findByRole('alert')).toHaveTextContent('Please enter both email address and password.');

    vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
      new Response(JSON.stringify({ detail: 'Invalid email or password.' }), {
        status: 401,
        headers: { 'Content-Type': 'application/json' },
      }),
    );
    await user.type(screen.getByLabelText('Work email'), 'bad@apexindustrial.demo');
    await user.type(screen.getByLabelText('Password'), 'WrongPassword1!');
    await user.click(screen.getByRole('button', { name: 'Sign In' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.');
  });

  it('renders interactive 5x5 RiskMatrix with WAI-ARIA grid semantics and emits clicked L/S coordinates', async () => {
    const cells: MatrixCellDto[] = [
      { likelihood: 4, severity: 5, score: 20, level: 'Critical', count: 3 },
      { likelihood: 1, severity: 1, score: 1, level: 'Low', count: 0 },
    ];
    const onCellClick = vi.fn();
    render(<RiskMatrix cells={cells} onCellClick={onCellClick} />);

    expect(screen.getByRole('grid', { name: /5 by 5 Risk Matrix/i })).toBeInTheDocument();
    expect(screen.getAllByRole('row')).toHaveLength(6);
    expect(screen.getAllByRole('columnheader')).toHaveLength(6);
    expect(screen.getAllByRole('rowheader')).toHaveLength(5);
    expect(screen.getAllByRole('gridcell')).toHaveLength(25);

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: /Likelihood 4, Severity 5, Score 20, Critical, 3 open findings/i }));
    expect(onCellClick).toHaveBeenCalledWith(4, 5);
  });

  it('sets aria-sort on active sortable table header only', async () => {
    const onSort = vi.fn();
    render(
      <table>
        <thead>
          <tr>
            <SortableTh label="Score" sortKey="score" activeSortBy="score" activeSortDir="desc" onSort={onSort} />
            <SortableTh label="Title" sortKey="title" activeSortBy="score" activeSortDir="desc" onSort={onSort} />
          </tr>
        </thead>
      </table>,
    );

    const headers = screen.getAllByRole('columnheader');
    expect(headers[0]).toHaveAttribute('aria-sort', 'descending');
    expect(headers[1]).not.toHaveAttribute('aria-sort');

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: 'Title' }));
    expect(onSort).toHaveBeenCalledWith('title');
  });

  it('formats enums and file byte sizes predictably', () => {
    expect(formatEnum('PendingVerification')).toBe('Pending Verification');
    expect(formatEnum('ElectricalInfrastructure')).toBe('Electrical Infrastructure');
    expect(formatBytes(512)).toBe('512 B');
    expect(formatBytes(2048)).toBe('2.0 KB');
  });

  it('debounces rapid search input updates before triggering API queries', () => {
    vi.useFakeTimers();
    const { result, rerender } = renderHook(({ q }) => useDebouncedValue(q, 250), {
      initialProps: { q: '' },
    });

    rerender({ q: 'p' });
    rerender({ q: 'pu' });
    rerender({ q: 'pun' });
    rerender({ q: 'pune' });

    expect(result.current).toBe('');
    act(() => {
      vi.advanceTimersByTime(249);
    });
    expect(result.current).toBe('');

    act(() => {
      vi.advanceTimersByTime(1);
    });
    expect(result.current).toBe('pune');
    vi.useRealTimers();
  });

  it('displays correlation reference ID inside ErrorBanner when ApiError includes it', () => {
    const err = new ApiError('Record conflict occurred.', 409, 'concurrency_conflict', undefined, 'corr-abc-123');
    render(<ErrorBanner error={err} />);
    expect(screen.getByRole('alert')).toHaveTextContent('Record conflict occurred.');
    expect(screen.getByText(/Reference ID: corr-abc-123/)).toBeInTheDocument();
  });

  it('validates Change Password modal fields inside AppShell', async () => {
    mockFetchOnce(200, {
      accessToken: 'test-jwt-pw',
      expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
      user: {
        id: 'u-pw',
        organizationId: 'o-1',
        organizationName: 'Apex Industrial (Demo)',
        isDemoOrganization: true,
        email: 'engineer@apexindustrial.demo',
        fullName: 'Rohan Kulkarni',
        roles: ['RiskEngineer'],
        assignedFacilityIds: [],
      },
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell>
                <div>content</div>
              </AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await waitFor(() => expect(screen.getByText('Rohan Kulkarni')).toBeInTheDocument());
    await user.click(screen.getByRole('button', { name: 'Change password' }));

    await user.type(screen.getByLabelText('Current Password *'), 'OldPass#1234');
    await user.type(screen.getByLabelText(/^New Password \*/), 'Short#1');
    await user.type(screen.getByLabelText('Confirm New Password *'), 'Short#1');
    await user.click(screen.getByRole('button', { name: 'Update Password' }));
    expect(await screen.findByText('New password must be at least 10 characters.')).toBeInTheDocument();

    await user.clear(screen.getByLabelText(/^New Password \*/));
    await user.clear(screen.getByLabelText('Confirm New Password *'));
    await user.type(screen.getByLabelText(/^New Password \*/), 'NewStrong#Pass99!');
    await user.type(screen.getByLabelText('Confirm New Password *'), 'Mismatch#Pass99!');
    await user.click(screen.getByRole('button', { name: 'Update Password' }));
    expect(await screen.findByText('New password and confirmation do not match.')).toBeInTheDocument();
  });

  it('renders residual risk reduction delta badge on RiskDetailPage', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-risk',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-eng',
            organizationId: 'o-1',
            organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true,
            email: 'engineer@apexindustrial.demo',
            fullName: 'Rohan Kulkarni',
            roles: ['RiskEngineer'],
            assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/risks/r-1')) {
        return new Response(JSON.stringify({
          id: 'r-1',
          findingCode: 'RSK-2026-0001',
          facilityId: 'f-1',
          facilityCode: 'FAC-0001',
          facilityName: 'Pune Plant',
          title: 'Cooling Gauge Failure',
          description: 'Pressure gauge unreadable.',
          category: 'EquipmentBreakdown',
          status: 'Mitigated',
          currentLikelihood: 1,
          currentSeverity: 3,
          currentScore: 3,
          currentLevel: 'Low',
          currentExplanation: 'Score reduced post mitigation.',
          scoringConfigVersion: 1,
          recommendedAction: 'Replace gauge.',
          identifiedAt: '2026-01-01T00:00:00Z',
          identifiedById: 'u-eng',
          identifiedByName: 'Rohan Kulkarni',
          lastAssessedAt: '2026-02-01T00:00:00Z',
          assessmentHistory: [
            {
              id: 'a-2', riskFindingId: 'r-1', scoringConfigVersion: 1, type: 'PostMitigation',
              likelihood: 1, severity: 3, calculatedScore: 3, riskLevel: 'Low',
              explanation: 'Post mitigation', rationale: 'Replaced.', assessedById: 'u-eng',
              assessedByName: 'Rohan Kulkarni', assessedAt: '2026-02-01T00:00:00Z',
            },
            {
              id: 'a-1', riskFindingId: 'r-1', scoringConfigVersion: 1, type: 'Initial',
              likelihood: 4, severity: 5, calculatedScore: 20, riskLevel: 'Critical',
              explanation: 'Initial', rationale: 'Unreadable.', assessedById: 'u-eng',
              assessedByName: 'Rohan Kulkarni', assessedAt: '2026-01-01T00:00:00Z',
            },
          ],
          correctiveActions: [],
          scoreDisclaimer: 'Non-actuarial.',
          rowVersion: 'AAAA',
          createdAt: '2026-01-01T00:00:00Z',
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(JSON.stringify([]), { status: 200, headers: { 'Content-Type': 'application/json' } });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter initialEntries={['/risks/r-1']}>
          <ToastProvider>
            <AuthProvider>
              <Routes>
                <Route path="/risks/:id" element={<RiskDetailPage />} />
              </Routes>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    expect(await screen.findByText('20 → 3 (-85%)')).toBeInTheDocument();
  });

  it('displays NotificationCenter unread badge and marks items read', async () => {
    let unread = 1;
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-notif',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-n', organizationId: 'o-1', organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true, email: 'engineer@apexindustrial.demo',
            fullName: 'Rohan Kulkarni', roles: ['RiskEngineer'], assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/notifications/unread-count')) {
        return new Response(JSON.stringify({ unreadCount: unread }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/notifications/read-all') && init?.method === 'POST') {
        unread = 0;
        return new Response(JSON.stringify({ updated: 1 }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/notifications?')) {
        return new Response(JSON.stringify({
          items: [{
            id: 'n-1', type: 'ActionEscalated', severity: 'Critical',
            title: 'Escalation Tier 3: ACT-2026-0001',
            message: 'Past due action requires review.',
            linkUrl: '/actions/a-1', isRead: unread === 0, readAt: null,
            createdAt: '2026-12-16T00:00:00Z',
          }],
          page: 1, pageSize: 20, totalCount: 1, totalPages: 1,
          hasPreviousPage: false, hasNextPage: false, unreadCount: unread,
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(JSON.stringify([]), { status: 200, headers: { 'Content-Type': 'application/json' } });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell><div>body</div></AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    const bell = await screen.findByRole('button', { name: 'Notifications (1 unread)' });
    await user.click(bell);
    expect(await screen.findByText('Escalation Tier 3: ACT-2026-0001')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Mark All Read' }));
    await waitFor(() => expect(screen.getByRole('button', { name: 'Notifications' })).toBeInTheDocument());
  });

  it('opens CommandPalette via Ctrl+K, hides Admin routes for non-Admins, and filters routes', async () => {
    mockFetchOnce(200, {
      accessToken: 'test-jwt-cmd',
      expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
      user: {
        id: 'u-cmd',
        organizationId: 'o-1',
        organizationName: 'Apex Industrial (Demo)',
        isDemoOrganization: true,
        email: 'engineer@apexindustrial.demo',
        fullName: 'Rohan Kulkarni',
        roles: ['RiskEngineer'],
        assignedFacilityIds: [],
      },
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell><div>content</div></AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await waitFor(() => expect(screen.getByText('Rohan Kulkarni')).toBeInTheDocument());
    await user.keyboard('{Control>}k{/Control}');

    const dialog = screen.getByRole('dialog', { name: 'Quick jump command palette' });
    expect(dialog).toBeInTheDocument();
    expect(screen.getByRole('option', { name: 'Red-Tag Impairments' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Administration' })).not.toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Audit Logs' })).not.toBeInTheDocument();

    const search = screen.getByLabelText(/Search pages, facilities/);
    await user.type(search, 'impair');
    expect(screen.getByRole('option', { name: 'Red-Tag Impairments' })).toBeInTheDocument();
    expect(screen.queryByRole('option', { name: 'Risk Register' })).not.toBeInTheDocument();

    // Keyboard ArrowDown / Enter activates selected option cleanly
    await user.keyboard('{ArrowDown}{ArrowUp}{Enter}');
    expect(screen.queryByRole('dialog', { name: 'Quick jump command palette' })).not.toBeInTheDocument();
  });

  it('scopes inspection selector by facility and validates date range in ReportsPage', async () => {
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-rep',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-rep', organizationId: 'o-1', organizationName: 'Apex Industrial', isDemoOrganization: false,
            email: 'admin@apexindustrial.demo', fullName: 'Admin User', roles: ['Administrator'], assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/reports/catalog')) {
        return new Response(JSON.stringify([
          { reportKey: 'facility-risk', title: 'Facility Risk Engineering Report', description: 'Desc', format: 'PDF', requiresFacilitySelection: false },
          { reportKey: 'inspection', title: 'Digital Inspection Report', description: 'Desc', format: 'PDF', requiresFacilitySelection: true },
        ]), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/facilities/options')) {
        return new Response(JSON.stringify([
          { id: 'fac-1', code: 'FAC-0001', name: 'Pune Plant', type: 'Manufacturing', status: 'Active' },
          { id: 'fac-2', code: 'FAC-0002', name: 'Chennai Hub', type: 'Warehouse', status: 'Active' },
        ]), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/inspections')) {
        const items = url.includes('facilityId=fac-2')
          ? []
          : [{ id: 'ins-1', inspectionNumber: 'INS-2026-0001', facilityId: 'fac-1', facilityCode: 'FAC-0001', facilityName: 'Pune Plant', title: 'Q4 Audit', type: 'Scheduled', status: 'Approved', leadInspectorId: 'u-1', leadInspectorName: 'Eng', scheduledDate: '2026-12-01T00:00:00Z', assetCount: 1, itemCount: 5, failedItemCount: 0, findingsCount: 0 }];
        return new Response(JSON.stringify({ items, page: 1, pageSize: 50, totalCount: items.length, totalPages: 1, hasPreviousPage: false, hasNextPage: false }), {
          status: 200, headers: { 'Content-Type': 'application/json' },
        });
      }
      return new Response(JSON.stringify([]), { status: 200, headers: { 'Content-Type': 'application/json' } });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter initialEntries={['/reports']}>
          <ToastProvider>
            <AuthProvider>
              <ReportsPage />
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await waitFor(() => expect(screen.getByText(/FAC-0001 · INS-2026-0001/)).toBeInTheDocument());

    await user.selectOptions(screen.getByLabelText('Facility Scope'), 'fac-2');
    await waitFor(() => expect(fetchSpy).toHaveBeenCalledWith(expect.stringContaining('facilityId=fac-2'), expect.anything()));
    expect(await screen.findByText('No inspections available in current scope')).toBeInTheDocument();

    await user.type(screen.getByLabelText('From Date'), '2026-12-15');
    await user.type(screen.getByLabelText('To Date'), '2026-12-01');
    expect(await screen.findByText(/From Date must be on or before To Date/)).toBeInTheDocument();
  });

  it('renders ScoringImpactPreview card after clicking Preview Impact in AdministrationPage', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-admin-preview',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-admin',
            organizationId: 'o-1',
            organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true,
            email: 'admin@apexindustrial.demo',
            fullName: 'Ananya Deshmukh',
            roles: ['Administrator'],
            assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/admin/escalation-policy')) {
        return new Response(JSON.stringify({
          tier1MaxDays: 7, tier2MaxDays: 14, reminderLeadDays: 3, notes: null, updatedAt: '2026-12-01T00:00:00Z',
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/admin/scoring-configs/preview-impact') && init?.method === 'POST') {
        return new Response(JSON.stringify({
          currentConfigVersion: 1,
          totalOpenFindingsEvaluated: 12,
          unchangedCount: 9,
          escalatedCount: 3,
          downgradedCount: 0,
          shifts: [{ fromLevel: 'High', toLevel: 'Critical', count: 3 }],
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/admin/scoring-configs')) {
        return new Response(JSON.stringify([{
          id: 'sc-1', version: 1, isActive: true,
          lowMax: 4, moderateMax: 9, highMax: 16, criticalMin: 17,
          lowSlaDays: 90, moderateSlaDays: 60, highSlaDays: 30, criticalSlaDays: 7,
          createdAt: '2026-12-01T00:00:00Z',
        }]), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(JSON.stringify([]), {
        status: 200,
        headers: { 'Content-Type': 'application/json' },
      });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter initialEntries={['/administration']}>
          <ToastProvider>
            <AuthProvider>
              <AdministrationPage />
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await user.click(await screen.findByRole('tab', { name: 'Scoring & Escalation' }));
    await user.click(await screen.findByRole('button', { name: 'Preview Impact' }));

    expect(await screen.findByText(/Threshold Impact Simulation \(vs v1 · 12 open finding\(s\)\)/)).toBeInTheDocument();
    expect(screen.getByText('Escalated: 3')).toBeInTheDocument();
    expect(screen.getByText('Downgraded: 0')).toBeInTheDocument();
    expect(screen.getByText('Unchanged: 9')).toBeInTheDocument();
    expect(screen.getByText('×3')).toBeInTheDocument();
  });

  it('supports WAI-ARIA arrow-key roving focus in RiskMatrix (REV-069)', async () => {
    const cells: MatrixCellDto[] = [
      { likelihood: 3, severity: 3, score: 9, count: 2, level: 'Moderate' },
      { likelihood: 4, severity: 3, score: 12, count: 1, level: 'High' },
    ];
    render(<RiskMatrix cells={cells} />);

    const user = userEvent.setup();
    const startBtn = screen.getByRole('button', { name: /Likelihood 3, Severity 3/ });
    startBtn.focus();
    expect(document.activeElement).toBe(startBtn);

    await user.keyboard('{ArrowUp}');
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /Likelihood 4, Severity 3/ }));

    await user.keyboard('{ArrowRight}');
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /Likelihood 4, Severity 4/ }));

    await user.keyboard('{ArrowDown}');
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /Likelihood 3, Severity 4/ }));

    await user.keyboard('{ArrowLeft}');
    expect(document.activeElement).toBe(startBtn);

    await user.keyboard('{End}');
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /Likelihood 3, Severity 5/ }));

    await user.keyboard('{Home}');
    expect(document.activeElement).toBe(screen.getByRole('button', { name: /Likelihood 3, Severity 1/ }));
  });

  it('syncs AdministrationPage active tab with ?tab= URL parameter (REV-008)', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-admin-tab',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-admin',
            organizationId: 'o-1',
            organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true,
            email: 'admin@apexindustrial.demo',
            fullName: 'Ananya Deshmukh',
            roles: ['Administrator'],
            assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/admin/escalation-policy')) {
        return new Response(JSON.stringify({
          tier1MaxDays: 7, tier2MaxDays: 14, reminderLeadDays: 3, notes: null, updatedAt: '2026-12-01T00:00:00Z',
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(JSON.stringify([]), { status: 200, headers: { 'Content-Type': 'application/json' } });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter initialEntries={['/administration?tab=scoring']}>
          <ToastProvider>
            <AuthProvider>
              <AdministrationPage />
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const scoringTab = await screen.findByRole('tab', { name: 'Scoring & Escalation' });
    expect(scoringTab).toHaveAttribute('aria-selected', 'true');
  });

  it('shows View all N matching footer in CommandPalette when totalCount > 4 and links impairments with search (REV-009)', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-cmd-all',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-cmd', organizationId: 'o-1', organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true, email: 'engineer@apexindustrial.demo',
            fullName: 'Rohan Kulkarni', roles: ['RiskEngineer'], assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/notifications/unread-count')) {
        return new Response(JSON.stringify({ unreadCount: 0 }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/risks?')) {
        return new Response(JSON.stringify({
          items: [{ id: 'r-1', findingCode: 'RSK-1', title: 'Pump Leak', currentLevel: 'High', currentScore: 12 }],
          totalCount: 11,
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/impairments?')) {
        return new Response(JSON.stringify({
          items: [{ id: 'imp-1', permitCode: 'IMP-2026-0099', systemAffected: 'Main Sprinkler', status: 'Active' }],
          totalCount: 1,
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(JSON.stringify({ items: [], totalCount: 0 }), { status: 200, headers: { 'Content-Type': 'application/json' } });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell><div>content</div></AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await waitFor(() => expect(screen.getByText('Rohan Kulkarni')).toBeInTheDocument());
    await user.keyboard('{Control>}k{/Control}');

    const search = screen.getByLabelText(/Search pages, facilities/);
    await user.type(search, 'pump');

    expect(await screen.findByRole('option', { name: /View all 11 matching findings/ })).toBeInTheDocument();
    expect(await screen.findByRole('option', { name: /Main Sprinkler/ })).toBeInTheDocument();
  });

  it('toggles dark mode theme and persists preference in localStorage (REV-002)', async () => {
    localStorage.removeItem('riskops.theme');
    mockFetchOnce(200, {
      accessToken: 'test-jwt-theme',
      expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
      user: {
        id: 'u-theme',
        organizationId: 'o-1',
        organizationName: 'Apex Industrial (Demo)',
        isDemoOrganization: true,
        email: 'engineer@apexindustrial.demo',
        fullName: 'Rohan Kulkarni',
        roles: ['RiskEngineer'],
        assignedFacilityIds: [],
      },
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell><div>content</div></AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await waitFor(() => expect(screen.getByText('Rohan Kulkarni')).toBeInTheDocument());
    expect(document.documentElement.getAttribute('data-theme')).toBe('light');

    const toggleBtn = screen.getByRole('button', { name: 'Switch to dark mode' });
    await user.click(toggleBtn);

    expect(document.documentElement.getAttribute('data-theme')).toBe('dark');
    expect(localStorage.getItem('riskops.theme')).toBe('dark');
    expect(screen.getByRole('button', { name: 'Switch to light mode' })).toBeInTheDocument();
  });

  it('handles TOTP MFA step on LoginPage when requiresMfa is returned', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(null, { status: 401 });
      }
      if (url.includes('/api/v1/auth/login')) {
        return new Response(JSON.stringify({
          accessToken: '',
          expiresAtUtc: new Date(Date.now() + 300_000).toISOString(),
          user: {
            id: 'u-1',
            organizationId: 'o-1',
            organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true,
            email: 'admin@apexindustrial.demo',
            fullName: 'Admin User',
            roles: ['Admin'],
            assignedFacilityIds: [],
            twoFactorEnabled: true,
          },
          requiresMfa: true,
          mfaToken: 'protected-mfa-token',
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/auth/mfa/verify')) {
        return new Response(JSON.stringify({
          accessToken: 'jwt-after-mfa',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-1',
            organizationId: 'o-1',
            organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true,
            email: 'admin@apexindustrial.demo',
            fullName: 'Admin User',
            roles: ['Admin'],
            assignedFacilityIds: [],
            twoFactorEnabled: true,
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(null, { status: 404 });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <LoginPage />
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await user.type(screen.getByLabelText(/work email/i), 'admin@apexindustrial.demo');
    await user.type(screen.getByLabelText(/password/i), 'DemoPass#2026');
    await user.click(screen.getByRole('button', { name: /sign in/i }));

    const codeInput = await screen.findByPlaceholderText('123456');
    await user.type(codeInput, '123456');
    await user.click(screen.getByRole('button', { name: 'Verify Code' }));

    await waitFor(() => {
      expect(globalThis.fetch).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/auth/mfa/verify'),
        expect.objectContaining({ method: 'POST' }),
      );
    });
  });

  it('handles forgot password and reset password flow on LoginPage', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(null, { status: 401 });
      }
      if (url.includes('/api/v1/auth/forgot-password')) {
        return new Response(JSON.stringify({
          message: 'If an account with that email exists, a password reset link has been sent.',
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/auth/reset-password')) {
        return new Response(null, { status: 204 });
      }
      return new Response(null, { status: 404 });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <LoginPage />
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await user.click(screen.getByRole('button', { name: /forgot password\?/i }));
    await user.type(screen.getByLabelText(/work email/i), 'engineer@apexindustrial.demo');
    await user.click(screen.getByRole('button', { name: 'Send Reset Token' }));

    expect(await screen.findByText(/if an account with that email exists/i)).toBeInTheDocument();
    await user.type(screen.getByLabelText('Reset token'), 'sample-reset-token');
    await user.type(screen.getByLabelText('New password'), 'NewStrong#Pass2026!');
    await user.click(screen.getByRole('button', { name: /reset password/i }));

    expect(await screen.findByText(/password has been reset/i)).toBeInTheDocument();
  });

  it('opens 2FA modal in AppShell, loads setup key, and enables TOTP', async () => {
    vi.spyOn(globalThis, 'fetch').mockImplementation(async (input) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-eng',
            organizationId: 'o-1',
            organizationName: 'Apex Industrial (Demo)',
            isDemoOrganization: true,
            email: 'engineer@apexindustrial.demo',
            fullName: 'Rohan Kulkarni',
            roles: ['RiskEngineer'],
            assignedFacilityIds: [],
            twoFactorEnabled: false,
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/auth/mfa/setup')) {
        return new Response(JSON.stringify({
          sharedKey: 'JBSWY3DPEHPK3PXP',
          authenticatorUri: 'otpauth://totp/RiskOps:engineer@apexindustrial.demo?secret=JBSWY3DPEHPK3PXP&issuer=RiskOps&digits=6',
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/auth/mfa/enable')) {
        return new Response(null, { status: 204 });
      }
      if (url.includes('/api/v1/auth/me')) {
        return new Response(JSON.stringify({
          id: 'u-eng',
          organizationId: 'o-1',
          organizationName: 'Apex Industrial (Demo)',
          isDemoOrganization: true,
          email: 'engineer@apexindustrial.demo',
          fullName: 'Rohan Kulkarni',
          roles: ['RiskEngineer'],
          assignedFacilityIds: [],
          twoFactorEnabled: true,
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      return new Response(null, { status: 404 });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter>
          <ToastProvider>
            <AuthProvider>
              <AppShell><div>content</div></AppShell>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    await waitFor(() => expect(screen.getByText('Rohan Kulkarni')).toBeInTheDocument());
    await user.click(screen.getByRole('button', { name: 'Two-Factor Authentication' }));

    expect(await screen.findByText('JBSWY3DPEHPK3PXP')).toBeInTheDocument();
    expect(await screen.findByAltText('TOTP Authenticator QR Code')).toBeInTheDocument();
    await user.type(screen.getByPlaceholderText('123456'), '654321');
    await user.click(screen.getByRole('button', { name: 'Enable 2FA' }));

    await waitFor(() => {
      expect(globalThis.fetch).toHaveBeenCalledWith(
        expect.stringContaining('/api/v1/auth/mfa/enable'),
        expect.objectContaining({ method: 'POST' }),
      );
    });
  });

  it('queues checklist updates in localStorage when offline and auto-syncs on online event', async () => {
    localStorage.removeItem('riskops.offline.inspection.ins-offline-1');
    const fetchSpy = vi.spyOn(globalThis, 'fetch').mockImplementation(async (input, init) => {
      const url = String(input);
      if (url.includes('/api/v1/auth/refresh')) {
        return new Response(JSON.stringify({
          accessToken: 'test-jwt-offline',
          expiresAtUtc: new Date(Date.now() + 900_000).toISOString(),
          user: {
            id: 'u-eng', organizationId: 'o-1', organizationName: 'Apex Industrial',
            isDemoOrganization: true, email: 'engineer@apexindustrial.demo',
            fullName: 'Rohan Kulkarni', roles: ['RiskEngineer'], assignedFacilityIds: [],
          },
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.endsWith('/api/v1/inspections/ins-offline-1')) {
        return new Response(JSON.stringify({
          id: 'ins-offline-1',
          inspectionNumber: 'INS-2026-0099',
          facilityId: 'fac-1',
          facilityCode: 'FAC-0001',
          facilityName: 'Pune Plant',
          title: 'Offline Test Inspection',
          type: 'Scheduled',
          status: 'InProgress',
          leadInspectorId: 'u-eng',
          leadInspectorName: 'Rohan Kulkarni',
          scheduledDate: '2026-12-01T00:00:00Z',
          assets: [],
          items: [
            {
              id: 'item-1',
              assetId: null,
              category: 'FireProtection',
              prompt: 'Check sprinkler valve pressure',
              response: 'Pending',
              observationNotes: '',
              sortOrder: 1,
            },
          ],
          riskFindings: [],
          attachments: [],
        }), { status: 200, headers: { 'Content-Type': 'application/json' } });
      }
      if (url.includes('/api/v1/inspections/ins-offline-1/items/item-1') && init?.method === 'PUT') {
        return new Response(null, { status: 204 });
      }
      return new Response(JSON.stringify([]), { status: 200, headers: { 'Content-Type': 'application/json' } });
    });

    const qc = new QueryClient({ defaultOptions: { queries: { retry: false } } });
    render(
      <QueryClientProvider client={qc}>
        <MemoryRouter initialEntries={['/inspections/ins-offline-1']}>
          <ToastProvider>
            <AuthProvider>
              <Routes>
                <Route path="/inspections/:id" element={<InspectionDetailPage />} />
              </Routes>
            </AuthProvider>
          </ToastProvider>
        </MemoryRouter>
      </QueryClientProvider>,
    );

    const user = userEvent.setup();
    expect((await screen.findAllByText('Check sprinkler valve pressure')).length).toBeGreaterThan(0);

    const originalOnLine = navigator.onLine;
    Object.defineProperty(navigator, 'onLine', { value: false, configurable: true });
    try {
      const selects = screen.getAllByRole('combobox');
      await user.selectOptions(selects[0], 'Pass');
      const saveButtons = screen.getAllByRole('button', { name: 'Save' });
      await user.click(saveButtons[0]);

      expect(await screen.findByText(/Offline queue \(1 pending\)/)).toBeInTheDocument();
      const offlineKey = Object.keys(localStorage).find(
        (k) => k.startsWith('riskops.offline.inspection.') && k.endsWith('.ins-offline-1'),
      );
      expect(offlineKey).toBeTruthy();
      const stored = JSON.parse(localStorage.getItem(offlineKey!) ?? '[]');
      expect(stored).toHaveLength(1);
      expect(stored[0].itemId).toBe('item-1');

      Object.defineProperty(navigator, 'onLine', { value: true, configurable: true });
      await act(async () => {
        window.dispatchEvent(new Event('online'));
      });

      await waitFor(() => {
        expect(fetchSpy).toHaveBeenCalledWith(
          expect.stringContaining('/api/v1/inspections/ins-offline-1/items/item-1'),
          expect.objectContaining({ method: 'PUT' }),
        );
      });
      await waitFor(() => {
        expect(screen.queryByText(/Offline queue \(1 pending\)/)).not.toBeInTheDocument();
      });
      expect(localStorage.getItem('riskops.offline.inspection.ins-offline-1')).toBeNull();
    } finally {
      Object.defineProperty(navigator, 'onLine', { value: originalOnLine, configurable: true });
    }
  });
});
