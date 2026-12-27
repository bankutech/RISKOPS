import { useMemo, useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { Link, useNavigate } from 'react-router-dom';
import {
  Bar,
  BarChart,
  CartesianGrid,
  Cell,
  Legend,
  Line,
  LineChart,
  ResponsiveContainer,
  Tooltip,
  XAxis,
  YAxis,
} from 'recharts';
import { AlertTriangle, Download } from 'lucide-react';
import { apiRequest, buildQuery, downloadAuthorizedFile } from '../api/client';
import type { DashboardDto, FacilityOptionDto } from '../types/api';
import { ErrorBanner, LoadingState, RiskMatrix } from '../components/UiPrimitives';
import { useToast } from '../components/ToastContext';
import { formatDate, formatDateTime, formatEnum, riskBadgeClass } from '../utils/format';
import { useChartTheme } from '../utils/useChartTheme';

const LEVEL_COLORS: Record<string, string> = {
  Low: '#15803d',
  Moderate: '#ca8a04',
  High: '#ea580c',
  Critical: '#dc2626',
};

export function OverviewPage() {
  const navigate = useNavigate();
  const { notify } = useToast();
  const chartTheme = useChartTheme();
  const [facilityId, setFacilityId] = useState('');
  const [dateRange, setDateRange] = useState<'all' | '30d' | '90d' | '180d'>('all');

  const fromUtc = useMemo(() => {
    if (dateRange === 'all') return undefined;
    const days = dateRange === '30d' ? 30 : dateRange === '90d' ? 90 : 180;
    return new Date(Date.now() - days * 86400000).toISOString();
  }, [dateRange]);

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['dashboard', facilityId, dateRange],
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      apiRequest<DashboardDto>(
        `/api/v1/analytics/dashboard${buildQuery({ facilityId: facilityId || undefined, fromUtc })}`,
        { signal },
      ),
  });

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Risk Intelligence Overview</h1>
          <p className="page-subtitle">
            Live portfolio exposure, inspection throughput, and corrective action metrics computed from SQL Server records.
          </p>
        </div>
        <div className="page-actions">
          <select
            className="filter-select"
            aria-label="Filter dashboard by facility"
            value={facilityId}
            onChange={(e) => setFacilityId(e.target.value)}
          >
            <option value="">All Authorized Facilities</option>
            {facilities?.map((f) => (
              <option key={f.id} value={f.id}>{f.code} — {f.name}</option>
            ))}
          </select>

          <select
            className="filter-select"
            aria-label="Filter dashboard by date window"
            value={dateRange}
            onChange={(e) => setDateRange(e.target.value as typeof dateRange)}
          >
            <option value="all">All Time</option>
            <option value="30d">Last 30 Days</option>
            <option value="90d">Last 90 Days</option>
            <option value="180d">Last 6 Months</option>
          </select>

          <button
            type="button"
            className="btn"
            title={
              facilityId
                ? 'Downloads a Facility Risk Engineering PDF scoped to the selected facility and date range.'
                : 'Downloads a portfolio-wide Executive Management Summary PDF across all authorized facilities.'
            }
            onClick={() => {
              const endpoint = facilityId
                ? `/api/v1/reports/facility-risk${buildQuery({ facilityId, fromUtc })}`
                : `/api/v1/reports/executive-summary${buildQuery({ fromUtc })}`;
              const filename = facilityId ? 'riskops-facility-risk-report.pdf' : 'riskops-executive-summary.pdf';
              downloadAuthorizedFile(endpoint, filename)
                .catch((err) => notify(err instanceof Error ? err.message : 'PDF download failed.', 'error'));
            }}
          >
            <Download size={14} aria-hidden="true" />
            {facilityId ? 'Facility Risk PDF' : 'Portfolio Executive PDF'}
          </button>
        </div>
      </div>

      {isLoading && <LoadingState message="Calculating live dashboard metrics..." />}
      {error && <ErrorBanner error={error} onRetry={() => void refetch()} />}

      {data && (
        <>
          {(data.activeImpairmentsCount ?? 0) > 0 && (
            <div className="alert alert-warn" role="status" style={{ display: 'flex', alignItems: 'center', justifyContent: 'space-between', gap: 10, flexWrap: 'wrap', marginBottom: 14 }}>
              <span>
                <strong>{data.activeImpairmentsCount} active fire-protection impairment(s)</strong> (Red-Tag Permit) in scope. Verify fire-watch precautions and restoration timeline.
              </span>
              <Link to="/impairments?status=Active" className="btn btn-sm">Review Impairments</Link>
            </div>
          )}

          <div className="kpi-grid">
            <div className="kpi-card">
              <span className="kpi-label">Facilities</span>
              <span className="kpi-value">{data.totalFacilities}</span>
              <span className="kpi-meta">{data.totalAssets} registered assets</span>
            </div>
            <div className="kpi-card">
              <span className="kpi-label">Inspections</span>
              <span className="kpi-value">{data.totalInspections}</span>
              <span className="kpi-meta">{data.pendingReviewInspections} pending review</span>
            </div>
            <div className="kpi-card high">
              <span className="kpi-label">Open Findings</span>
              <span className="kpi-value">{data.totalOpenFindings}</span>
              <span className="kpi-meta">Avg score {data.averageRiskScore}/25</span>
            </div>
            <div className="kpi-card crit">
              <span className="kpi-label">Critical Findings</span>
              <span className="kpi-value" style={{ color: data.criticalFindings > 0 ? 'var(--risk-crit-text)' : undefined }}>
                {data.criticalFindings}
              </span>
              <span className="kpi-meta">{data.highFindings} high-risk open</span>
            </div>
            <div className="kpi-card crit">
              <span className="kpi-label">Overdue Actions</span>
              <span className="kpi-value" style={{ color: data.overdueActions > 0 ? 'var(--risk-crit-text)' : undefined }}>
                {data.overdueActions}
              </span>
              <span className="kpi-meta">Escalated past due date</span>
            </div>
            <div className="kpi-card ok">
              <span className="kpi-label">Completed Actions</span>
              <span className="kpi-value">{data.completedActions}</span>
              <span className="kpi-meta">Verified closures</span>
            </div>
          </div>

          <div className="grid-3-2">
            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">Facility Risk Comparison</h2>
                  <p className="panel-subtitle">Open findings by severity band across authorized sites</p>
                </div>
                <Link to="/analytics" style={{ fontSize: 12 }}>Full analytics</Link>
              </div>
              <div className="panel-body" style={{ height: 280 }}>
                {data.facilityComparison.length === 0 ? (
                  <p style={{ color: 'var(--text-muted)' }}>No facility data in current filter scope.</p>
                ) : (
                  <ResponsiveContainer width="100%" height="100%">
                    <BarChart data={data.facilityComparison} margin={{ top: 8, right: 12, left: -12, bottom: 4 }}>
                      <CartesianGrid strokeDasharray="3 3" stroke={chartTheme.grid} vertical={false} />
                      <XAxis dataKey="facilityCode" tick={{ fontSize: 11, fill: chartTheme.axis }} />
                      <YAxis allowDecimals={false} tick={{ fontSize: 11, fill: chartTheme.axis }} />
                      <Tooltip contentStyle={chartTheme.tooltipStyle} labelStyle={chartTheme.tooltipLabelStyle} />
                      <Legend wrapperStyle={{ fontSize: 11.5 }} />
                      <Bar dataKey="criticalFindings" name="Critical" stackId="a" fill={chartTheme.critical} isAnimationActive={false} />
                      <Bar dataKey="highFindings" name="High" stackId="a" fill={chartTheme.warning} isAnimationActive={false} />
                      <Bar dataKey="moderateFindings" name="Moderate" stackId="a" fill={chartTheme.moderate} isAnimationActive={false} />
                      <Bar dataKey="lowFindings" name="Low" stackId="a" fill={chartTheme.success} isAnimationActive={false} />
                    </BarChart>
                  </ResponsiveContainer>
                )}
              </div>
            </section>

            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">5×5 Risk Matrix</h2>
                  <p className="panel-subtitle">
                    Config v{data.activeScoringConfig.version} · Click any cell to drill down
                  </p>
                </div>
              </div>
              <div className="panel-body">
                <RiskMatrix
                  cells={data.riskMatrix}
                  onCellClick={(l, s) =>
                    navigate(`/risks?likelihood=${l}&severity=${s}${facilityId ? `&facilityId=${facilityId}` : ''}`)
                  }
                />
              </div>
            </section>
          </div>

          <div className="grid-2">
            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">6-Month Risk & Remediation Trend</h2>
                  <p className="panel-subtitle">Identified findings vs. verified corrective action closures</p>
                </div>
              </div>
              <div className="panel-body" style={{ height: 240 }}>
                <ResponsiveContainer width="100%" height="100%">
                  <LineChart data={data.monthlyTrends} margin={{ top: 8, right: 12, left: -12, bottom: 4 }}>
                    <CartesianGrid strokeDasharray="3 3" stroke={chartTheme.grid} />
                    <XAxis dataKey="month" tick={{ fontSize: 11, fill: chartTheme.axis }} />
                    <YAxis allowDecimals={false} domain={[0, 'auto']} tick={{ fontSize: 11, fill: chartTheme.axis }} />
                    <Tooltip contentStyle={chartTheme.tooltipStyle} labelStyle={chartTheme.tooltipLabelStyle} />
                    <Legend wrapperStyle={{ fontSize: 11.5 }} />
                    <Line type="linear" dataKey="findingsIdentified" name="Findings Identified" stroke={chartTheme.primary} strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
                    <Line type="linear" dataKey="highOrCriticalIdentified" name="High / Critical" stroke={chartTheme.critical} strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
                    <Line type="linear" dataKey="actionsCompleted" name="Actions Completed" stroke={chartTheme.success} strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
                  </LineChart>
                </ResponsiveContainer>
              </div>
            </section>

            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">Open Risk Distribution</h2>
                  <p className="panel-subtitle">Prioritization band breakdown (non-actuarial indicator)</p>
                </div>
              </div>
              <div className="panel-body" style={{ height: 240 }}>
                <ResponsiveContainer width="100%" height="100%">
                  <BarChart data={data.riskDistribution} margin={{ top: 8, right: 12, left: -12, bottom: 4 }}>
                    <CartesianGrid strokeDasharray="3 3" stroke={chartTheme.grid} vertical={false} />
                    <XAxis dataKey="level" tick={{ fontSize: 11.5, fill: chartTheme.axis }} />
                    <YAxis allowDecimals={false} domain={[0, 'auto']} tick={{ fontSize: 11, fill: chartTheme.axis }} />
                    <Tooltip contentStyle={chartTheme.tooltipStyle} labelStyle={chartTheme.tooltipLabelStyle} />
                    <Bar dataKey="count" name="Open Findings" isAnimationActive={false}>
                      {data.riskDistribution.map((entry) => (
                        <Cell key={entry.level} fill={LEVEL_COLORS[entry.level] ?? chartTheme.axis} />
                      ))}
                    </Bar>
                  </BarChart>
                </ResponsiveContainer>
              </div>
            </section>
          </div>

          <div className="grid-2">
            <section className="panel">
              <div className="panel-header">
                <div style={{ display: 'flex', alignItems: 'center', gap: 6 }}>
                  <AlertTriangle size={15} color="#dc2626" aria-hidden="true" />
                  <h2 className="panel-title">Urgent Overdue Corrective Actions</h2>
                </div>
                <Link to="/actions?overdueOnly=true" style={{ fontSize: 12 }}>View all overdue</Link>
              </div>
              <div className="table-wrapper">
                {data.urgentOverdueActions.length === 0 ? (
                  <div className="panel-body" style={{ color: 'var(--text-muted)' }}>
                    No overdue corrective actions in current scope.
                  </div>
                ) : (
                  <table className="data-table">
                    <thead>
                      <tr>
                        <th scope="col">Action</th>
                        <th scope="col">Facility</th>
                        <th scope="col">Risk</th>
                        <th scope="col">Due Date</th>
                        <th scope="col" className="table-align-right">Tier</th>
                      </tr>
                    </thead>
                    <tbody>
                      {data.urgentOverdueActions.map((a) => (
                        <tr key={a.id}>
                          <td>
                            <Link to={`/actions/${a.id}`} style={{ fontWeight: 500 }}>{a.title}</Link>
                            <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{a.actionCode}</div>
                          </td>
                          <td>{a.facilityCode}</td>
                          <td><span className={riskBadgeClass(a.riskLevel)}>{a.riskLevel}</span></td>
                          <td className="tabular" style={{ color: 'var(--risk-crit-text)' }}>{formatDate(a.dueDate)}</td>
                          <td className="table-align-right">
                            <span className="badge badge-critical mono">T{a.escalationLevel}</span>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>
            </section>

            <section className="panel">
              <div className="panel-header">
                <h2 className="panel-title">Recent Activity Stream</h2>
                <span className="panel-subtitle">Append-only audit trail</span>
              </div>
              <div className="panel-body">
                {data.recentActivities.length === 0 ? (
                  <p style={{ color: 'var(--text-muted)' }}>No recent events recorded.</p>
                ) : (
                  <div className="timeline">
                    {data.recentActivities.slice(0, 7).map((ev) => (
                      <div key={ev.id} className="timeline-item">
                        <div style={{ fontSize: 12.5, fontWeight: 500 }}>
                          {formatEnum(ev.actionType.replace('.', ' · '))}
                        </div>
                        <div style={{ fontSize: 11.5, color: 'var(--text-muted)' }}>
                          {ev.userEmail ?? 'system'}
                          {ev.facilityName ? ` · ${ev.facilityName}` : ''}
                          {' · '}
                          {formatDateTime(ev.occurredAt)}
                        </div>
                      </div>
                    ))}
                  </div>
                )}
              </div>
            </section>
          </div>
        </>
      )}
    </div>
  );
}
