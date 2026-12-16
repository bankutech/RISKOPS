import { useState, type FormEvent } from 'react';
import { useNavigate } from 'react-router-dom';
import { ShieldCheck } from 'lucide-react';
import { useAuth } from '../auth/AuthContext';

const DEMO_ACCOUNTS = [
  { role: 'Administrator (Apex)', email: 'admin@apexindustrial.demo' },
  { role: 'Risk Engineer', email: 'engineer@apexindustrial.demo' },
  { role: 'Facility Manager (3 of 5 sites)', email: 'manager@apexindustrial.demo' },
  { role: 'Maintenance Engineer', email: 'maintenance@apexindustrial.demo' },
  { role: 'Management (Read-Only)', email: 'executive@apexindustrial.demo' },
  { role: 'Admin (Meridian — Tenant 2)', email: 'admin@meridianlogistics.demo' },
];

export function LoginPage() {
  const { login } = useAuth();
  const navigate = useNavigate();
  const [email, setEmail] = useState('');
  const [password, setPassword] = useState('');
  const [error, setError] = useState<string | null>(null);
  const [submitting, setSubmitting] = useState(false);

  const handleSubmit = async (e: FormEvent) => {
    e.preventDefault();
    setError(null);
    if (!email.trim() || !password) {
      setError('Please enter both email address and password.');
      return;
    }

    setSubmitting(true);
    try {
      await login(email.trim(), password);
      navigate('/', { replace: true });
    } catch (err) {
      setError(err instanceof Error ? err.message : 'Sign-in failed. Please verify your credentials.');
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <div className="login-shell">
      <div className="login-hero">
        <div style={{ display: 'flex', alignItems: 'center', gap: 10 }}>
          <span className="brand-mark" aria-hidden="true">RO</span>
          <div>
            <div className="brand-name" style={{ fontSize: 15 }}>RISKOPS</div>
            <div className="brand-sub">Enterprise Property Risk Intelligence</div>
          </div>
        </div>

        <div>
          <h1>Engineering-driven risk identification, prioritization, and loss prevention.</h1>
          <p>
            Manage multi-facility asset inventories, structured field inspections, explainable 5×5 risk
            assessments, corrective action verification, executive reporting, and immutable audit trails
            on ASP.NET Core, SQL Server, and React.
          </p>
        </div>

        <div style={{ display: 'flex', alignItems: 'flex-start', gap: 10, color: '#94a3b8', fontSize: 12 }}>
          <ShieldCheck size={18} aria-hidden="true" style={{ flexShrink: 0, marginTop: 2, color: '#60a5fa' }} />
          <span>
            Independent educational portfolio project inspired by industrial loss prevention engineering.
            Not affiliated with or endorsed by FM. Risk scores do not predict actual insurance losses.
          </span>
        </div>
      </div>

      <div className="login-panel-wrap">
        <div className="login-card">
          <h2 style={{ fontSize: 19, fontWeight: 600 }}>Sign in to RiskOps</h2>
          <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', marginTop: 4, marginBottom: 20 }}>
            Authenticate with your organization credentials to continue.
          </p>

          {error && <div className="alert alert-error" role="alert">{error}</div>}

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

            <button type="submit" className="btn btn-primary" disabled={submitting} style={{ padding: '9px 14px', marginTop: 4 }}>
              {submitting ? 'Signing in...' : 'Sign In'}
            </button>
          </form>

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
