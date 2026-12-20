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
let refreshPromise: Promise<AuthResponse | null> | null = null;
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

async function performRefresh(): Promise<AuthResponse | null> {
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

// Single-flight refresh prevents React StrictMode double-mounts or concurrent 401s
// from sending duplicate cookies that trip backend refresh-token reuse detection.
export async function refreshAccessToken(): Promise<AuthResponse | null> {
  if (!refreshPromise) {
    refreshPromise = performRefresh().finally(() => {
      refreshPromise = null;
    });
  }
  return refreshPromise;
}

async function getRefreshedTokenSingleton(): Promise<string | null> {
  const res = await refreshAccessToken();
  return res?.accessToken ?? null;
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
  if (res.status === 413) {
    return new ApiError('Uploaded payload exceeds the maximum allowed size (10 MB per file).', 413, 'payload_too_large');
  }
  if (res.status === 504) {
    return new ApiError('The server timed out processing this request. Try narrowing facility or date filters and retry.', 504, 'gateway_timeout');
  }
  try {
    const body = await res.json();
    const detail = body.detail || body.title || `Request failed with status ${res.status}`;
    return new ApiError(detail, res.status, body.code, body.errors, body.correlationId);
  } catch {
    return new ApiError(`Request failed with status ${res.status}`, res.status);
  }
}

function createTimeoutSignal(ms: number, upstream?: AbortSignal | null): { signal: AbortSignal; cleanup: () => void } {
  const controller = new AbortController();
  const timer = globalThis.setTimeout(() => controller.abort(new DOMException('Request timed out.', 'TimeoutError')), ms);
  const onAbort = () => controller.abort(upstream?.reason);
  if (upstream) {
    if (upstream.aborted) controller.abort(upstream.reason);
    else upstream.addEventListener('abort', onAbort, { once: true });
  }
  return {
    signal: controller.signal,
    cleanup: () => {
      globalThis.clearTimeout(timer);
      upstream?.removeEventListener('abort', onAbort);
    },
  };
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

  const { signal, cleanup } = createTimeoutSignal(30_000, options.signal);
  let res: Response;
  try {
    res = await fetch(path, {
      ...options,
      headers,
      signal,
      credentials: 'include',
    });
  } catch (err) {
    if (err instanceof DOMException && err.name === 'TimeoutError') {
      throw new ApiError('Request timed out after 30 seconds. Check connectivity or narrow filters and retry.', 504, 'client_timeout');
    }
    throw err;
  } finally {
    cleanup();
  }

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

  const fetchWithTimeout = async () => {
    const { signal, cleanup } = createTimeoutSignal(60_000);
    try {
      return await fetch(path, { headers, signal, credentials: 'include' });
    } finally {
      cleanup();
    }
  };

  let res = await fetchWithTimeout();
  if (res.status === 401) {
    const newToken = await getRefreshedTokenSingleton();
    if (newToken) {
      headers.set('Authorization', `Bearer ${newToken}`);
      res = await fetchWithTimeout();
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
