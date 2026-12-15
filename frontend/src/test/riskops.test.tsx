import { describe, expect, it, vi, beforeEach } from 'vitest';
import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { AppShell } from '../components/AppShell';
import { RiskMatrix, SortableTh } from '../components/UiPrimitives';
import { AuthProvider } from '../auth/AuthContext';
import { ToastProvider } from '../components/ToastContext';
import { LoginPage } from '../pages/LoginPage';
import { formatBytes, formatEnum } from '../utils/format';
import { useDebouncedValue } from '../utils/hooks';
import { act, renderHook } from '@testing-library/react';
import type { MatrixCellDto } from '../types/api';

function mockFetchOnce(status: number, body: unknown) {
  return vi.spyOn(globalThis, 'fetch').mockResolvedValueOnce(
    new Response(JSON.stringify(body), {
      status,
      headers: { 'Content-Type': 'application/json' },
    }),
  );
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

    render(
      <MemoryRouter>
        <ToastProvider>
          <AuthProvider>
            <AppShell>
              <div>content</div>
            </AppShell>
          </AuthProvider>
        </ToastProvider>
      </MemoryRouter>,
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

    render(
      <MemoryRouter>
        <ToastProvider>
          <AuthProvider>
            <AppShell>
              <div>admin content</div>
            </AppShell>
          </AuthProvider>
        </ToastProvider>
      </MemoryRouter>,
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

    mockFetchOnce(401, { detail: 'Invalid email or password.' });
    await user.type(screen.getByLabelText('Work email'), 'bad@apexindustrial.demo');
    await user.type(screen.getByLabelText('Password'), 'WrongPassword1!');
    await user.click(screen.getByRole('button', { name: 'Sign In' }));

    expect(await screen.findByRole('alert')).toHaveTextContent('Invalid email or password.');
  });

  it('renders interactive 5x5 RiskMatrix and emits clicked L/S coordinates', async () => {
    const cells: MatrixCellDto[] = [
      { likelihood: 4, severity: 5, score: 20, level: 'Critical', count: 3 },
      { likelihood: 1, severity: 1, score: 1, level: 'Low', count: 0 },
    ];
    const onCellClick = vi.fn();
    render(<RiskMatrix cells={cells} onCellClick={onCellClick} />);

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
});
