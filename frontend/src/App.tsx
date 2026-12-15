import type { ReactNode } from 'react';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { AuthProvider, useAuth } from './auth/AuthContext';
import { ToastProvider } from './components/ToastContext';
import { ErrorBoundary } from './components/ErrorBoundary';
import { AppShell } from './components/AppShell';
import { LoadingState } from './components/UiPrimitives';
import type { RoleName } from './types/api';
import { LoginPage } from './pages/LoginPage';
import { OverviewPage } from './pages/OverviewPage';
import { FacilitiesPage } from './pages/FacilitiesPage';
import { FacilityDetailPage } from './pages/FacilityDetailPage';
import { AssetsPage } from './pages/AssetsPage';
import { AssetDetailPage } from './pages/AssetDetailPage';
import { InspectionsPage } from './pages/InspectionsPage';
import { InspectionDetailPage } from './pages/InspectionDetailPage';
import { RisksPage } from './pages/RisksPage';
import { RiskDetailPage } from './pages/RiskDetailPage';
import { ActionsPage } from './pages/ActionsPage';
import { ActionDetailPage } from './pages/ActionDetailPage';
import { AnalyticsPage } from './pages/AnalyticsPage';
import { ReportsPage } from './pages/ReportsPage';
import { AuditLogsPage } from './pages/AuditLogsPage';
import { AdministrationPage } from './pages/AdministrationPage';

const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      staleTime: 20_000,
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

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
  return <AppShell>{children}</AppShell>;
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
