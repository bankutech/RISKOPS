import { createContext, useCallback, useContext, useEffect, useMemo, useState, type ReactNode } from 'react';
import { purgeOfflineQueuesForLogoutAsync } from '../utils/offlineQueue';
import {
  apiRequest,
  refreshAccessToken,
  registerSessionLostHandler,
  setAccessToken,
} from '../api/client';
import type { AuthResponse, AuthUser, RoleName } from '../types/api';

interface AuthContextValue {
  user: AuthUser | null;
  isLoading: boolean;
  login: (email: string, password: string) => Promise<AuthResponse>;
  verifyMfaLogin: (mfaToken: string, code: string) => Promise<AuthUser>;
  refreshUser: () => Promise<void>;
  logout: () => Promise<void>;
  hasRole: (...roles: RoleName[]) => boolean;
  isReadOnlyManagement: boolean;
}

const AuthContext = createContext<AuthContextValue | null>(null);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<AuthUser | null>(null);
  const [isLoading, setIsLoading] = useState(true);

  useEffect(() => {
    registerSessionLostHandler(() => {
      setAccessToken(null);
      setUser(null);
    });

    let active = true;
    refreshAccessToken()
      .then((res) => {
        if (active && res) {
          setAccessToken(res.accessToken);
          setUser(res.user);
        }
      })
      .catch(() => {
        if (active) {
          setAccessToken(null);
          setUser(null);
        }
      })
      .finally(() => {
        if (active) setIsLoading(false);
      });

    return () => {
      active = false;
    };
  }, []);

  const login = useCallback(async (email: string, password: string): Promise<AuthResponse> => {
    const res = await apiRequest<AuthResponse>(
      '/api/v1/auth/login',
      {
        method: 'POST',
        body: JSON.stringify({ email, password }),
      },
      false,
    );
    if (!res.requiresMfa && res.user) {
      setAccessToken(res.accessToken);
      setUser(res.user);
    }
    return res;
  }, []);

  const verifyMfaLogin = useCallback(async (mfaToken: string, code: string): Promise<AuthUser> => {
    const res = await apiRequest<AuthResponse>(
      '/api/v1/auth/mfa/verify',
      {
        method: 'POST',
        body: JSON.stringify({ mfaToken, code }),
      },
      false,
    );
    if (!res.user) throw new Error('MFA verification failed.');
    setAccessToken(res.accessToken);
    setUser(res.user);
    return res.user;
  }, []);

  const refreshUser = useCallback(async () => {
    const me = await apiRequest<AuthUser>('/api/v1/auth/me');
    setUser(me);
  }, []);

  const logout = useCallback(async () => {
    try {
      await apiRequest<void>('/api/v1/auth/logout', { method: 'POST' }, false);
    } finally {
      setAccessToken(null);
      setUser(null);
      void purgeOfflineQueuesForLogoutAsync();
    }
  }, []);

  const hasRole = useCallback(
    (...roles: RoleName[]) => !!user && roles.some((r) => user.roles.includes(r)),
    [user],
  );

  const isReadOnlyManagement = useMemo(() => {
    if (!user) return true;
    return (
      user.roles.includes('Management') &&
      !user.roles.some((r) =>
        ['Administrator', 'RiskEngineer', 'FacilityManager', 'MaintenanceEngineer'].includes(r),
      )
    );
  }, [user]);

  const value = useMemo<AuthContextValue>(
    () => ({ user, isLoading, login, verifyMfaLogin, refreshUser, logout, hasRole, isReadOnlyManagement }),
    [user, isLoading, login, verifyMfaLogin, refreshUser, logout, hasRole, isReadOnlyManagement],
  );

  return <AuthContext.Provider value={value}>{children}</AuthContext.Provider>;
}

export function useAuth() {
  const ctx = useContext(AuthContext);
  if (!ctx) throw new Error('useAuth must be used within AuthProvider');
  return ctx;
}
