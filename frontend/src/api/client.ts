import type { AuthResponse } from '../types/api';

export class ApiError extends Error {
  status: number;
  code?: string;
  errors?: Record<string, string[]>;
  correlationId?: string;

  constructor(
    message: string,
    status: number,
    code?: string,
    errors?: Record<string, string[]>,
    correlationId?: string,
  ) {
    super(message);
    this.name = 'ApiError';
    this.status = status;
    this.code = code;
    this.errors = errors;
    this.correlationId = correlationId;
  }
}

// Access token is stored strictly in JavaScript memory (never localStorage/sessionStorage)
// to minimize XSS token-theft exposure. Refresh uses an HttpOnly SameSite=Strict cookie.
let accessToken: string | null = null;
let refreshPromise: Promise<string | null> | null = null;
let onSessionLost: (() => void) | null = null;

export function setAccessToken(token: string | null) {
  accessToken = token;
}

export function getAccessToken(): string | null {
  return accessToken;
}

export function registerSessionLostHandler(handler: () => void) {
  onSessionLost = handler;
}

export async function refreshAccessToken(): Promise<AuthResponse | null> {
  const res = await fetch('/api/v1/auth/refresh', {
    method: 'POST',
    credentials: 'include',
  });
  if (!res.ok) {
    accessToken = null;
    return null;
  }
  const data = (await res.json()) as AuthResponse;
  accessToken = data.accessToken;
  return data;
}

async function getRefreshedTokenSingleton(): Promise<string | null> {
  if (!refreshPromise) {
    refreshPromise = refreshAccessToken()
      .then((res) => res?.accessToken ?? null)
      .finally(() => {
        refreshPromise = null;
      });
  }
  return refreshPromise;
}

export function buildQuery(params: Record<string, unknown>): string {
  const sp = new URLSearchParams();
  for (const [k, v] of Object.entries(params)) {
    if (v !== undefined && v !== null && v !== '') {
      sp.set(k, String(v));
    }
  }
  const qs = sp.toString();
  return qs ? `?${qs}` : '';
}

async function parseError(res: Response): Promise<ApiError> {
  try {
    const body = await res.json();
    const detail = body.detail || body.title || `Request failed with status ${res.status}`;
    return new ApiError(detail, res.status, body.code, body.errors, body.correlationId);
  } catch {
    return new ApiError(`Request failed with status ${res.status}`, res.status);
  }
}

export async function apiRequest<T>(
  path: string,
  options: RequestInit = {},
  retryOn401 = true,
): Promise<T> {
  const headers = new Headers(options.headers);
  if (accessToken && !headers.has('Authorization')) {
    headers.set('Authorization', `Bearer ${accessToken}`);
  }
  if (options.body && !(options.body instanceof FormData) && !headers.has('Content-Type')) {
    headers.set('Content-Type', 'application/json');
  }

  const res = await fetch(path, {
    ...options,
    headers,
    credentials: 'include',
  });

  if (res.status === 401 && retryOn401 && !path.startsWith('/api/v1/auth/login') && !path.startsWith('/api/v1/auth/refresh')) {
    const newToken = await getRefreshedTokenSingleton();
    if (newToken) {
      return apiRequest<T>(path, options, false);
    }
    onSessionLost?.();
  }

  if (!res.ok) {
    throw await parseError(res);
  }

  if (res.status === 204) {
    return undefined as T;
  }

  return (await res.json()) as T;
}

export async function downloadAuthorizedFile(path: string, fallbackFilename: string): Promise<void> {
  const headers = new Headers();
  if (accessToken) headers.set('Authorization', `Bearer ${accessToken}`);

  let res = await fetch(path, { headers, credentials: 'include' });
  if (res.status === 401) {
    const newToken = await getRefreshedTokenSingleton();
    if (newToken) {
      headers.set('Authorization', `Bearer ${newToken}`);
      res = await fetch(path, { headers, credentials: 'include' });
    } else {
      onSessionLost?.();
    }
  }

  if (!res.ok) {
    throw await parseError(res);
  }

  const disposition = res.headers.get('Content-Disposition');
  let filename = fallbackFilename;
  const match = disposition?.match(/filename="?([^";]+)"?/i);
  if (match?.[1]) filename = match[1];

  const blob = await res.blob();
  const url = URL.createObjectURL(blob);
  const a = document.createElement('a');
  a.href = url;
  a.download = filename;
  document.body.appendChild(a);
  a.click();
  a.remove();
  URL.revokeObjectURL(url);
}
