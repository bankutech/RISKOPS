import { useState } from 'react';
import { keepPreviousData, useQuery } from '@tanstack/react-query';
import { Bar, BarChart, CartesianGrid, Legend, Line, LineChart, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import { apiRequest, buildQuery } from '../api/client';
import { ErrorBanner, LoadingState, RiskMatrix } from '../components/UiPrimitives';
import type { DashboardDto, FacilityOptionDto, RiskIntelligenceDto } from '../types/api';
import { formatEnum, riskBadgeClass } from '../utils/format';
import { useChartTheme } from '../utils/useChartTheme';
import { Link, useNavigate } from 'react-router-dom';

export function AnalyticsPage() {
  const navigate = useNavigate();
  const chartTheme = useChartTheme();
  const [facilityId, setFacilityId] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');

  const { data: facilities } = useQuery({
    queryKey: ['facility-options'],
    queryFn: () => apiRequest<FacilityOptionDto[]>('/api/v1/facilities/options'),
  });

  const invalidDateRange = Boolean(fromDate && toDate && fromDate > toDate);

  const { data, isLoading, error, refetch } = useQuery({
    queryKey: ['analytics-dashboard', facilityId, fromDate, toDate],
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      apiRequest<DashboardDto>(
        `/api/v1/analytics/dashboard${buildQuery({
          facilityId,
          fromUtc: fromDate ? new Date(fromDate).toISOString() : undefined,
          toUtc: toDate ? new Date(`${toDate}T23:59:59Z`).toISOString() : undefined,
        })}`,
        { signal },
      ),
    enabled: !invalidDateRange,
  });

  const { data: intel } = useQuery({
    queryKey: ['analytics-intelligence', facilityId, fromDate, toDate],
    placeholderData: keepPreviousData,
    queryFn: ({ signal }) =>
      apiRequest<RiskIntelligenceDto>(
        `/api/v1/analytics/intelligence${buildQuery({
          facilityId,
          fromUtc: fromDate ? new Date(fromDate).toISOString() : undefined,
          toUtc: toDate ? new Date(`${toDate}T23:59:59Z`).toISOString() : undefined,
        })}`,
        { signal },
      ),
    enabled: !invalidDateRange,
  });

  const categoryData = (data?.categoryBreakdown ?? []).map((c) => ({ ...c, label: formatEnum(c.category) }));
  const hasFilters = Boolean(facilityId || fromDate || toDate);

  return (
    <div>
      <div className="page-header">
        <div>
          <h1 className="page-title">Analytics & Exposure Trends</h1>
          <p className="page-subtitle">Cross-facility comparisons, category concentration, and monthly remediation velocity.</p>
        </div>
        <div className="page-actions" style={{ flexWrap: 'wrap', alignItems: 'flex-end' }}>
          <label style={{ display: 'flex', flexDirection: 'column', gap: 3, fontSize: 11, fontWeight: 500, color: 'var(--text-muted)' }}>
            Facility
            <select className="filter-select" aria-label="Filter analytics by facility" value={facilityId} onChange={(e) => setFacilityId(e.target.value)}>
              <option value="">All Authorized Facilities</option>
              {facilities?.map((f) => <option key={f.id} value={f.id}>{f.code} — {f.name}</option>)}
            </select>
          </label>
          <label style={{ display: 'flex', flexDirection: 'column', gap: 3, fontSize: 11, fontWeight: 500, color: 'var(--text-muted)' }}>
            From
            <input type="date" className="filter-select" aria-label="From date" value={fromDate} onChange={(e) => setFromDate(e.target.value)} />
          </label>
          <label style={{ display: 'flex', flexDirection: 'column', gap: 3, fontSize: 11, fontWeight: 500, color: 'var(--text-muted)' }}>
            To
            <input type="date" className="filter-select" aria-label="To date" value={toDate} onChange={(e) => setToDate(e.target.value)} />
          </label>
          {hasFilters && (
            <button type="button" className="btn btn-sm" onClick={() => { setFacilityId(''); setFromDate(''); setToDate(''); }}>
              Reset
            </button>
          )}
        </div>
      </div>

      {invalidDateRange && (
        <div className="alert alert-warn" role="status" style={{ marginBottom: 14 }}>
          From date must be on or before To date.
        </div>
      )}

      {!invalidDateRange && isLoading && <LoadingState message="Running analytics aggregations..." />}
      {!invalidDateRange && error && <ErrorBanner error={error} onRetry={() => void refetch()} />}

      {!invalidDateRange && data && (
        <>
          {intel && (
        <>
          <div className="kpi-grid" style={{ marginBottom: 16 }}>
            <div className="kpi-card">
              <div className="kpi-label">Inspection Completion</div>
              <div className="kpi-value">{intel.inspectionCompletionRatePct.toFixed(1)}%</div>
              <div className="kpi-meta">{intel.upcomingScheduledInspectionsCount} upcoming (30d)</div>
            </div>
            <div className="kpi-card">
              <div className="kpi-label">CAPA On-Time Closure</div>
              <div className="kpi-value">{intel.capaOnTimeClosureRatePct.toFixed(1)}%</div>
              <div className="kpi-meta">Escalation Tiers: {intel.escalationPolicy.tier1MaxDays}d / {intel.escalationPolicy.tier2MaxDays}d</div>
            </div>
            <div className="kpi-card">
              <div className="kpi-label">Avg Score Reduction</div>
              <div className="kpi-value">{intel.averageScoreReductionPct.toFixed(1)}%</div>
              <div className="kpi-meta">{intel.reassessedFindingsCount} reassessed finding(s)</div>
            </div>
            <div className={`kpi-card ${intel.overdueMaintenanceAssetsCount > 0 ? 'crit' : 'ok'}`}>
              <div className="kpi-label">Overdue PM Assets</div>
              <div className="kpi-value" style={{ color: intel.overdueMaintenanceAssetsCount > 0 ? 'var(--risk-crit-text)' : undefined }}>
                {intel.overdueMaintenanceAssetsCount}
              </div>
              <div className="kpi-meta">Scheduled maintenance past due</div>
            </div>
          </div>

          <div className="grid-2" style={{ marginBottom: 16 }}>
            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">Facility Risk Rankings</h2>
                  <p className="panel-subtitle">Ordered by weighted exposure index (worst first)</p>
                </div>
              </div>
              <div className="table-wrapper" tabIndex={0} role="region" aria-label="Facility risk rankings">
                <table className="data-table">
                  <thead>
                    <tr>
                      <th scope="col">#</th>
                      <th scope="col">Facility</th>
                      <th scope="col" className="table-align-right">Index</th>
                      <th scope="col" className="table-align-right">Crit/High</th>
                      <th scope="col" className="table-align-right">Overdue</th>
                    </tr>
                  </thead>
                  <tbody>
                    {intel.facilityRankings.map((r) => (
                      <tr key={r.facilityId}>
                        <td className="mono">{r.rank}</td>
                        <td>
                          <Link to={`/facilities/${r.facilityId}`} style={{ fontWeight: 600 }}>{r.facilityName}</Link>
                          <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{r.facilityCode}</div>
                        </td>
                        <td className="table-align-right mono" style={{ fontWeight: 700 }}>{r.weightedRiskIndex}</td>
                        <td className="table-align-right tabular">{r.criticalFindings} / {r.highFindings}</td>
                        <td className="table-align-right tabular" style={{ color: r.overdueActions > 0 ? 'var(--risk-crit-text)' : undefined }}>{r.overdueActions}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>
              <div style={{ padding: '8px 14px', fontSize: 11, color: 'var(--text-muted)', borderTop: '1px solid var(--border)' }}>
                {intel.indexDisclaimer}
              </div>
            </section>

            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">Reassessment Recommendations ({intel.reassessmentRecommendations.length})</h2>
                  <p className="panel-subtitle">Findings needing post-mitigation or periodic review</p>
                </div>
              </div>
              <div className="table-wrapper" tabIndex={0} role="region" aria-label="Reassessment recommendations">
                {intel.reassessmentRecommendations.length === 0 ? (
                  <div className="panel-body" style={{ color: 'var(--text-muted)', fontSize: 12.5 }}>
                    No findings currently require reassessment.
                  </div>
                ) : (
                  <table className="data-table">
                    <thead>
                      <tr>
                        <th scope="col">Finding</th>
                        <th scope="col">Level</th>
                        <th scope="col">Reason</th>
                      </tr>
                    </thead>
                    <tbody>
                      {intel.reassessmentRecommendations.map((rec) => (
                        <tr key={rec.riskFindingId}>
                          <td>
                            <Link to={`/risks/${rec.riskFindingId}`} style={{ fontWeight: 600 }}>{rec.title}</Link>
                            <div className="mono" style={{ fontSize: 11, color: 'var(--text-muted)' }}>{rec.findingCode} · {rec.facilityCode}</div>
                          </td>
                          <td><span className={riskBadgeClass(rec.currentLevel)}>{rec.currentLevel} ({rec.currentScore})</span></td>
                          <td style={{ fontSize: 12 }}>{rec.reason}</td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                )}
              </div>
            </section>
          </div>
        </>
      )}

      <div className="grid-2">
        <section className="panel">
          <div className="panel-header"><h2 className="panel-title">Findings by Risk Category</h2></div>
          <div className="panel-body" style={{ height: 290 }}>
            <ResponsiveContainer width="100%" height="100%">
              <BarChart data={categoryData} layout="vertical" margin={{ top: 4, right: 16, left: 24, bottom: 4 }}>
                <CartesianGrid strokeDasharray="3 3" stroke={chartTheme.grid} horizontal={false} />
                <XAxis type="number" allowDecimals={false} tick={{ fontSize: 11, fill: chartTheme.axis }} />
                <YAxis type="category" dataKey="label" width={135} tick={{ fontSize: 11, fill: chartTheme.axis }} />
                <Tooltip contentStyle={chartTheme.tooltipStyle} labelStyle={chartTheme.tooltipLabelStyle} />
                <Bar dataKey="count" name="Findings" fill={chartTheme.primary} isAnimationActive={false} />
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
              <CartesianGrid strokeDasharray="3 3" stroke={chartTheme.grid} />
              <XAxis dataKey="month" tick={{ fontSize: 11, fill: chartTheme.axis }} />
              <YAxis allowDecimals={false} domain={[0, 'auto']} tick={{ fontSize: 11, fill: chartTheme.axis }} />
              <Tooltip contentStyle={chartTheme.tooltipStyle} labelStyle={chartTheme.tooltipLabelStyle} />
              <Legend wrapperStyle={{ fontSize: 11.5 }} />
              <Line type="linear" dataKey="averageAssessmentScore" name="Avg Risk Score" stroke={chartTheme.warning} strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
              <Line type="linear" dataKey="inspectionsApproved" name="Inspections Approved" stroke={chartTheme.primary} strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
              <Line type="linear" dataKey="actionsCompleted" name="Actions Completed" stroke={chartTheme.success} strokeWidth={2} dot={{ r: 3 }} isAnimationActive={false} />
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
        </>
      )}
    </div>
  );
}
