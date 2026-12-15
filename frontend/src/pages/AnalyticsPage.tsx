import { useQuery } from '@tanstack/react-query';
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { apiRequest } from '../api/client';
import { ErrorBanner, LoadingState, RiskMatrix } from '../components/UiPrimitives';
import type { DashboardDto } from '../types/api';
import { formatEnum } from '../utils/format';
import { Link, useNavigate } from 'react-router-dom';

export function AnalyticsPage() {
  const navigate = useNavigate();
  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['analytics-dashboard'],
    queryFn: () => apiRequest<DashboardDto>('/api/v1/analytics/dashboard'),
  });

  if (isLoading) return <LoadingState message="Running analytics aggregations..." />;
  if (error) return <ErrorBanner error={error} onRetry={() => void refetch()} />;
  if (!data) return null;

  const categoryData = data.categoryBreakdown.map((c) => ({ ...c, label: formatEnum(c.category) }));

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Analytics & Exposure Trends</h1>
          <p className="page-subtitle">Cross-facility comparisons, category concentration, and monthly remediation velocity.</p>
        </div>
      </div>

      <div className="grid-2">
        <section className="panel">
          <div className="panel-header"><h2 className="panel-title">Findings by Risk Category</h2></div>
          <div className="panel-body" style={{ height: 290 }}>
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={categoryData} layout="vertical" margin={{ top: 4, right: 16, left: 24, bottom: 4 }}>
                <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" horizontal={false} />
                <XAxis type="number" allowDecimals={false} tick={{ fontSize: 11, fill: '#475569' }} />
                <YAxis type="category" dataKey="label" width={135} tick={{ fontSize: 11, fill: '#475569' }} />
                <Tooltip />
                <Bar dataKey="count" name="Findings" fill="#1d4ed8" />
              </BarChart>
            </ResponsiveContainer>
          </div>
        </section>

        <section className="panel">
          <div className="panel-header">
            <div>
              <h2 className="panel-title">Active Scoring Matrix (v{data.activeScoringConfig.version})</h2>
              <p className="panel-subtitle">
                Low 1–{data.activeScoringConfig.lowMax} · Mod {data.activeScoringConfig.lowMax + 1}–{data.activeScoringConfig.moderateMax} · High {data.activeScoringConfig.moderateMax + 1}–{data.activeScoringConfig.highMax} · Crit {data.activeScoringConfig.criticalMin}–25
              </p>
            </div>
          </div>
          <div className="panel-body">
            <RiskMatrix cells={data.riskMatrix} onCellClick={(l, s) => navigate(`/risks?likelihood=${l}&severity=${s}`)} />
          </div>
        </section>
      </div>

      <div className="panel" style={{ marginBottom: 16 }}>
        <div className="panel-header"><h2 className="panel-title">Monthly Average Score & Throughput</h2></div>
        <div className="panel-body" style={{ height: 260 }}>
          <ResponsiveContainer width="100%" height="100%">
            <LineChart data={data.monthlyTrends} margin={{ top: 8, right: 16, left: -8, bottom: 4 }}>
              <CartesianGrid strokeDasharray="3 3" stroke="#e2e8f0" />
              <XAxis dataKey="month" tick={{ fontSize: 11, fill: '#475569' }} />
              <YAxis tick={{ fontSize: 11, fill: '#475569' }} />
              <Tooltip />
              <Legend wrapperStyle={{ fontSize: 11.5 }} />
              <Line type="monotone" dataKey="averageAssessmentScore" name="Avg Risk Score" stroke="#ea580c" strokeWidth={2} />
              <Line type="monotone" dataKey="inspectionsApproved" name="Inspections Approved" stroke="#1d4ed8" strokeWidth={2} />
              <Line type="monotone" dataKey="actionsCompleted" name="Actions Completed" stroke="#15803d" strokeWidth={2} />
            </LineChart>
          </ResponsiveContainer>
        </div>
      </div>

      <div className="panel">
        <div className="panel-header"><h2 className="panel-title">Facility Comparison Table</h2></div>
        <div className="table-wrapper" tabIndex={0} role="region" aria-label="Facility comparison table">
          <table className="data-table">
            <thead>
              <tr>
                <th scope="col">Facility</th>
                <th scope="col">Type</th>
                <th scope="col" className="table-align-right">Assets</th>
                <th scope="col" className="table-align-right">Inspections</th>
                <th scope="col" className="table-align-right">Open Risks</th>
                <th scope="col" className="table-align-right">Critical</th>
                <th scope="col" className="table-align-right">High</th>
                <th scope="col" className="table-align-right">Avg Score</th>
                <th scope="col" className="table-align-right">Overdue</th>
                <th scope="col" className="table-align-right">Completed</th>
              </tr>
            </thead>
            <tbody>
              {data.facilityComparison.map((f) => (
                <tr key={f.facilityId}>
                  <td>
                    <Link to={`/facilities/${f.facilityId}`} style={{ fontWeight: 600 }}>{f.facilityName}</Link>
                    <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{f.facilityCode}</div>
                  </td>
                  <td>{formatEnum(f.type)}</td>
                  <td className="table-align-right tabular">{f.assetCount}</td>
                  <td className="table-align-right tabular">{f.inspectionsCount}</td>
                  <td className="table-align-right tabular">{f.openFindings}</td>
                  <td className="table-align-right tabular">{f.criticalFindings}</td>
                  <td className="table-align-right tabular">{f.highFindings}</td>
                  <td className="table-align-right mono">{f.averageRiskScore.toFixed(1)}</td>
                  <td className="table-align-right tabular" style={{ color: f.overdueActions > 0 ? 'var(--risk-crit-text)' : undefined }}>{f.overdueActions}</td>
                  <td className="table-align-right tabular">{f.completedActions}</td>
                </tr>
              ))}
            </tbody>
          </table>
        </div>
      </div>
    </div>
  );
}
