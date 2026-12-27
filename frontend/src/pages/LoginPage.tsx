import { useState, type FormEvent } from 'react';
import { Link, useNavigate } from 'react-router-dom';
import { ArrowRight, ShieldCheck } from 'lucide-react';
import { apiRequest } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import { BrandMark } from '../components/BrandMark';

const DEMO_ACCOUNTS = [
  { role: 'Administrator (Apex)', email: 'admin@apexindustrial.demo' },
  { role: 'Risk Engineer', email: 'engineer@apexindustrial.demo' },
  { role: 'Facility Manager (3 of 5 sites)', email: 'manager@apexindustrial.demo' },
  { role: 'Maintenance Engineer', email: 'maintenance@apexindustrial.demo' },
  { role: 'Management (Read-Only)', email: 'executive@apexindustrial.demo' },
  { role: 'Admin (Meridian — Tenant 2)', email: 'admin@meridianlogistics.demo' },
];

export function LoginPage() {
  const { login, verifyMfaLogin } = useAuth();
  const navigate = useNavigate();
  const [mode, setMode] = useState<'login' | 'mfa' | 'forgot' | 'reset'>('login');
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [mfaToken, setMfaToken] = useState('');
  const [mfaCode, setMfaCode] = useState('');
  const [resetToken, setResetToken] = useState('');
  const [newPassword, setNewPassword] = useState('');
  const [infoMessage, setInfoMessage] = useState<string | null>(null);
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setInfoMessage(null);
    if (!email.trim() || !password) {
      setError('Please enter both email address and password.');
      return;
    }

    setSubmitting(true);
    try {
      const res = await login(email.trim(), password);
      if (res?.requiresMfa && res.mfaToken) {
        setMfaToken(res.mfaToken);
        setMfaCode('');
        setMode('mfa');
        return;
      }
      navigate('/', { replace: true });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sign-in failed. Please verify your credentials.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleMfaSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    if (!mfaCode.trim()) {
      setError('Please enter your 6-digit authenticator code.');
      return;
    }
    setSubmitting(true);
    try {
      await verifyMfaLogin(mfaToken, mfaCode.trim());
      navigate('/', { replace: true });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Invalid authenticator code.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleForgotSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setInfoMessage(null);
    if (!email.trim()) {
      setError('Please enter your work email address.');
      return;
    }
    setSubmitting(true);
    try {
      const res = await apiRequest<{ message: string }>(
        '/api/v1/auth/forgot-password',
        { method: 'POST', body: JSON.stringify({ email: email.trim() }) },
        false,
      );
      setInfoMessage(res.message);
      setMode('reset');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Unable to process password reset request.');
    } finally {
      setSubmitting(false);
    }
  };

  const handleResetSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    setInfoMessage(null);
    if (!email.trim() || !resetToken.trim() || !newPassword) {
      setError('Please enter email, reset token, and new password.');
      return;
    }
    setSubmitting(true);
    try {
      await apiRequest<void>(
        '/api/v1/auth/reset-password',
        {
          method: 'POST',
          body: JSON.stringify({ email: email.trim(), token: resetToken.trim(), newPassword }),
        },
        false,
      );
      setInfoMessage('Password has been reset. You can now sign in with your new password.');
      setPassword('');
      setResetToken('');
      setNewPassword('');
      setMode('login');
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Password reset failed.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="login-shell">
      <div className="login-hero">
        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <BrandMark size={30} />
          <div>
            <div className="brand-name" style={{ fontSize: 15 }}>RISKOPS</div>
            <div className="brand-sub">Property Risk Intelligence</div>
          </div>
        </div>

        <div>
          <div className="login-hero-tag">Loss Prevention Engineering</div>
          <h1>Deterministic hazard scoring, inspections, and verified CAPA closure.</h1>
          <p>
            Run multi-facility asset inventories, structured field checklists, explainable 5×5 risk
            assessments, fire-protection impairment permits, and immutable audit trails in one workspace.
          </p>
          <div className="login-signal-card" aria-label="Sample risk prioritization preview">
            <div className="login-signal-header">
              <span>Sample Priority Index</span>
              <span>L × S / 25</span>
            </div>
            {[
              { label: 'Fire Pump Impairment', pct: 80, score: '20', color: '#ef4444' },
              { label: 'Thermal Hotspot — Feeder #3', pct: 64, score: '16', color: '#f97316' },
              { label: 'Secondary Bund Joint Crack', pct: 48, score: '12', color: '#eab308' },
              { label: 'Exit Signage Battery Low', pct: 24, score: '06', color: '#22c55e' },
            ].map((row) => (
              <div key={row.label} className="login-signal-row">
                <span>{row.label}</span>
                <div className="login-signal-bar">
                  <span style={{ width: `${row.pct}%`, background: row.color }} />
                </div>
                <span className="mono" style={{ textAlign: 'right', fontSize: 11.5, color: '#cbd5e1' }}>
                  {row.score}/25
                </span>
              </div>
            ))}
          </div>
        </div>

        <div style={{ display: 'flex', alignItems: 'flex-start', gap: 10, color: '#94a3b8', fontSize: 11.5, maxWidth: 460 }}>
          <ShieldCheck size={16} aria-hidden="true" style={{ flexShrink: 0, marginTop: 2, color: '#60a5fa' }} />
          <span>
            Independent portfolio project inspired by industrial loss prevention engineering.
            Not affiliated with or endorsed by FM. Risk scores do not predict actual insurance losses.
          </span>
        </div>
      </div>

      <div className="login-panel-wrap">
        <div className="login-card">
          <h2 style={{ fontSize: 19, fontWeight: 600 }}>
            {mode === 'login' && 'Sign in to RiskOps'}
            {mode === 'mfa' && 'Two-Factor Authentication'}
            {mode === 'forgot' && 'Reset your password'}
            {mode === 'reset' && 'Enter reset token'}
          </h2>
          <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', marginTop: 4, marginBottom: 20 }}>
            {mode === 'login' && 'Use your work email to open your team workspace.'}
            {mode === 'mfa' && 'Enter the 6-digit code from your authenticator app.'}
            {mode === 'forgot' && 'Enter your work email to receive a password reset token.'}
            {mode === 'reset' && 'Paste the reset token and choose a new password.'}
          </p>

          {infoMessage && <div className="alert alert-success" role="status">{infoMessage}</div>}
          {error && <div className="alert alert-error" role="alert">{error}</div>}

          {mode === 'login' && (
            <form onSubmit={(e) => void handleSubmit(e)} noValidate style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
              <div className="field">
                <label htmlFor="login-email">Work email</label>
                <input
                  id="login-email"
                  name="email"
                  type="email"
                  autoComplete="username"
                  placeholder="name@organization.demo"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  required
                />
              </div>

              <div className="field">
                <label htmlFor="login-password">Password</label>
                <input
                  id="login-password"
                  name="password"
                  type="password"
                  autoComplete="current-password"
                  value={password}
                  onChange={(e) => setPassword(e.target.value)}
                  required
                />
              </div>

              <div style={{ display: 'flex', justifyContent: 'flex-end' }}>
                <button
                  type="button"
                  className="btn-ghost"
                  style={{ fontSize: 12, padding: '2px 4px' }}
                  onClick={() => { setError(null); setInfoMessage(null); setMode('forgot'); }}
                >
                  Forgot password?
                </button>
              </div>

              <button type="submit" className="btn btn-primary" disabled={submitting} style={{ padding: '9px 14px', marginTop: 4 }}>
                {submitting ? 'Signing in...' : 'Sign In'}
              </button>
            </form>
          )}

          {mode === 'mfa' && (
            <form onSubmit={(e) => void handleMfaSubmit(e)} noValidate style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
              <div className="field">
                <label htmlFor="mfa-code">Authenticator code</label>
                <input
                  id="mfa-code"
                  name="mfaCode"
                  type="text"
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  placeholder="123456"
                  value={mfaCode}
                  onChange={(e) => setMfaCode(e.target.value)}
                  required
                />
              </div>
              <button type="submit" className="btn btn-primary" disabled={submitting} style={{ padding: '9px 14px' }}>
                {submitting ? 'Verifying...' : 'Verify Code'}
              </button>
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => { setError(null); setMode('login'); }}
              >
                Back to sign in
              </button>
            </form>
          )}

          {mode === 'forgot' && (
            <form onSubmit={(e) => void handleForgotSubmit(e)} noValidate style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
              <div className="field">
                <label htmlFor="forgot-email">Work email</label>
                <input
                  id="forgot-email"
                  type="email"
                  autoComplete="username"
                  placeholder="name@organization.demo"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  required
                />
              </div>
              <button type="submit" className="btn btn-primary" disabled={submitting} style={{ padding: '9px 14px' }}>
                {submitting ? 'Sending...' : 'Send Reset Token'}
              </button>
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => { setError(null); setInfoMessage(null); setMode('login'); }}
              >
                Back to sign in
              </button>
            </form>
          )}

          {mode === 'reset' && (
            <form onSubmit={(e) => void handleResetSubmit(e)} noValidate style={{ display: 'flex', flexDirection: 'column', gap: 14 }}>
              <div className="field">
                <label htmlFor="reset-email">Work email</label>
                <input
                  id="reset-email"
                  type="email"
                  value={email}
                  onChange={(e) => setEmail(e.target.value)}
                  required
                />
              </div>
              <div className="field">
                <label htmlFor="reset-token">Reset token</label>
                <input
                  id="reset-token"
                  type="text"
                  value={resetToken}
                  onChange={(e) => setResetToken(e.target.value)}
                  required
                />
              </div>
              <div className="field">
                <label htmlFor="reset-password">New password</label>
                <input
                  id="reset-password"
                  type="password"
                  autoComplete="new-password"
                  value={newPassword}
                  onChange={(e) => setNewPassword(e.target.value)}
                  required
                />
              </div>
              <button type="submit" className="btn btn-primary" disabled={submitting} style={{ padding: '9px 14px' }}>
                {submitting ? 'Resetting...' : 'Reset Password'}
              </button>
              <button
                type="button"
                className="btn btn-secondary"
                onClick={() => { setError(null); setInfoMessage(null); setMode('login'); }}
              >
                Back to sign in
              </button>
            </form>
          )}

          {mode === 'login' && (
            <div className="login-sandbox-callout">
              <div>
                <strong style={{ fontSize: 12.5 }}>Exploring without an account?</strong>
                <p>Run a local 5×5 risk plan with CSV export in your browser.</p>
              </div>
              <Link to="/planner" className="btn btn-sm btn-secondary">
                Open Sandbox <ArrowRight size={14} aria-hidden="true" />
              </Link>
            </div>
          )}

          {import.meta.env.VITE_SHOW_DEMO_ACCOUNTS === 'true' && (
            <details style={{ marginTop: 22, fontSize: 12, color: 'var(--text-secondary)', borderTop: '1px solid var(--border)', paddingTop: 14 }}>
              <summary style={{ cursor: 'pointer', fontWeight: 500, color: 'var(--text-primary)' }}>
                Sample Demo Accounts (click to prefill email)
              </summary>
              <p style={{ marginTop: 8, fontSize: 11.5, color: 'var(--text-muted)' }}>
                Seeded demo accounts use the password configured in your local <code>Seed:DemoUserPassword</code> user secret (never hardcoded here).
              </p>
              <div style={{ display: 'flex', flexDirection: 'column', gap: 4, marginTop: 8 }}>
                {DEMO_ACCOUNTS.map((acct) => (
                  <button
                    key={acct.email}
                    type="button"
                    className="btn btn-sm"
                    style={{ justifyContent: 'space-between', fontSize: 11.5 }}
                    onClick={() => setEmail(acct.email)}
                  >
                    <span>{acct.role}</span>
                    <span className="mono" style={{ color: 'var(--text-muted)' }}>{acct.email}</span>
                  </button>
                ))}
              </div>
            </details>
          )}
        </div>
      </div>
    </div>
  );
}
