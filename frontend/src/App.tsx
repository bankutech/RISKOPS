import { lazy, Suspense, type ReactNode } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from './auth/AuthContext';
import { ToastProvider } from './components/ToastContext';
import { ErrorBoundary } from './components/ErrorBoundary';
import { AppShell } from './components/AppShell';
import { LoadingState } from './components/UiPrimitives';
import type { RoleName } from './types/api';
import { Planner } from './pages/Planner';
import { LoginPage } from './pages/LoginPage';

const OverviewPage = lazy(() => import('./pages/OverviewPage').then((m) => ({ default: m.OverviewPage })));
const FacilitiesPage = lazy(() => import('./pages/FacilitiesPage').then((m) => ({ default: m.FacilitiesPage })));
const FacilityDetailPage = lazy(() => import('./pages/FacilityDetailPage').then((m) => ({ default: m.FacilityDetailPage })));
const AssetsPage = lazy(() => import('./pages/AssetsPage').then((m) => ({ default: m.AssetsPage })));
const AssetDetailPage = lazy(() => import('./pages/AssetDetailPage').then((m) => ({ default: m.AssetDetailPage })));
const InspectionsPage = lazy(() => import('./pages/InspectionsPage').then((m) => ({ default: m.InspectionsPage })));
const InspectionDetailPage = lazy(() => import('./pages/InspectionDetailPage').then((m) => ({ default: m.InspectionDetailPage })));
const RisksPage = lazy(() => import('./pages/RisksPage').then((m) => ({ default: m.RisksPage })));
const RiskDetailPage = lazy(() => import('./pages/RiskDetailPage').then((m) => ({ default: m.RiskDetailPage })));
const ActionsPage = lazy(() => import('./pages/ActionsPage').then((m) => ({ default: m.ActionsPage })));
const ActionDetailPage = lazy(() => import('./pages/ActionDetailPage').then((m) => ({ default: m.ActionDetailPage })));
const ImpairmentsPage = lazy(() => import('./pages/ImpairmentsPage').then((m) => ({ default: m.ImpairmentsPage })));
const AnalyticsPage = lazy(() => import('./pages/AnalyticsPage').then((m) => ({ default: m.AnalyticsPage })));
const ReportsPage = lazy(() => import('./pages/ReportsPage').then((m) => ({ default: m.ReportsPage })));
const AuditLogsPage = lazy(() => import('./pages/AuditLogsPage').then((m) => ({ default: m.AuditLogsPage })));
const AdministrationPage = lazy(() => import('./pages/AdministrationPage').then((m) => ({ default: m.AdministrationPage })));

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 20_000,
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

queryClient.setQueryDefaults(['facility-options'], { staleTime: 5 * 60_000 });
queryClient.setQueryDefaults(['reports-catalog'], { staleTime: 10 * 60_000 });

function ProtectedRoute({ children, roles }: { children: ReactNode; roles?: RoleName[] }) {
  const { user, isLoading, hasRole } = useAuth();
  if (isLoading) return <LoadingState message="Verifying session..." />;
  if (!user) return <Navigate to="/login" replace />;
  if (roles && !hasRole(...roles)) {
    return (
      <AppShell>
        <div className="alert alert-error" role="alert">
          You do not have permission to view this section. Authorization is enforced server-side.
        </div>
      </AppShell>
    );
  }
  return (
    <AppShell>
      <Suspense fallback={<LoadingState message="Loading module..." />}>{children}</Suspense>
    </AppShell>
  );
}

function PublicLoginRoute() {
  const { user, isLoading } = useAuth();
  if (isLoading) return <LoadingState message="Checking session..." />;
  if (user) return <Navigate to="/" replace />;
  return <LoginPage />;
}

export function App() {
  return (
    <ErrorBoundary>
      <QueryClientProvider client={queryClient}>
        <ToastProvider>
          <AuthProvider>
            <BrowserRouter>
              <Routes>
                <Route path="/planner" element={<Planner />} />
                <Route path="/login" element={<PublicLoginRoute />} />
                <Route path="/" element={<ProtectedRoute><OverviewPage /></ProtectedRoute>} />
                <Route path="/facilities" element={<ProtectedRoute><FacilitiesPage /></ProtectedRoute>} />
                <Route path="/facilities/:id" element={<ProtectedRoute><FacilityDetailPage /></ProtectedRoute>} />
                <Route path="/assets" element={<ProtectedRoute><AssetsPage /></ProtectedRoute>} />
                <Route path="/assets/:id" element={<ProtectedRoute><AssetDetailPage /></ProtectedRoute>} />
                <Route path="/inspections" element={<ProtectedRoute><InspectionsPage /></ProtectedRoute>} />
                <Route path="/inspections/:id" element={<ProtectedRoute><InspectionDetailPage /></ProtectedRoute>} />
                <Route path="/risks" element={<ProtectedRoute><RisksPage /></ProtectedRoute>} />
                <Route path="/risks/:id" element={<ProtectedRoute><RiskDetailPage /></ProtectedRoute>} />
                <Route path="/actions" element={<ProtectedRoute><ActionsPage /></ProtectedRoute>} />
                <Route path="/actions/:id" element={<ProtectedRoute><ActionDetailPage /></ProtectedRoute>} />
                <Route path="/impairments" element={<ProtectedRoute><ImpairmentsPage /></ProtectedRoute>} />
                <Route path="/analytics" element={<ProtectedRoute><AnalyticsPage /></ProtectedRoute>} />
                <Route path="/reports" element={<ProtectedRoute><ReportsPage /></ProtectedRoute>} />
                <Route path="/audit-logs" element={<ProtectedRoute roles={['Administrator']}><AuditLogsPage /></ProtectedRoute>} />
                <Route path="/administration" element={<ProtectedRoute roles={['Administrator']}><AdministrationPage /></ProtectedRoute>} />
                <Route path="*" element={<Navigate to="/" replace />} />
              </Routes>
            </BrowserRouter>
          </AuthProvider>
        </ToastProvider>
      </QueryClientProvider>
    </ErrorBoundary>
  );
}
export default App;
