import { useEffect, useMemo, useRef, useState, type ChangeEvent, type FormEvent } from 'react';
import { Link } from 'react-router-dom';
import {
  ArrowLeft,
  Download,
  Moon,
  Plus,
  Printer,
  Sun,
  Trash2,
  Upload,
  X,
} from 'lucide-react';
import { BrandMark } from '../components/BrandMark';
import { ModalDialog, RiskMatrix } from '../components/UiPrimitives';
import type { MatrixCellDto, RiskLevel } from '../types/api';

interface PlannerItem {
  id: string;
  risk: string;
  action: string;
  owner: string;
  due: string;
  likelihood: number;
  impact: number;
  residualLikelihood?: number;
  residualImpact?: number;
  cost: number;
  done: boolean;
}

type PresetPackKey = 'startup' | 'manufacturing' | 'cold-chain' | 'data-center';

const STORAGE_KEY = 'riskops.planner.v1';

const money = new Intl.NumberFormat('en-US', { style: 'currency', currency: 'USD' });

function classifyScore(score: number): RiskLevel {
  if (score >= 17) return 'Critical';
  if (score >= 10) return 'High';
  if (score >= 5) return 'Moderate';
  return 'Low';
}

function badgeClass(level: RiskLevel): string {
  if (level === 'Critical') return 'badge badge-critical';
  if (level === 'High') return 'badge badge-high';
  if (level === 'Moderate') return 'badge badge-moderate';
  return 'badge badge-low';
}

function escapeCsv(value: string | number): string {
  let s = String(value);
  if (/^[=+\-@\t\r]/.test(s)) s = `'${s}`;
  if (/[",\n\r]/.test(s)) return `"${s.replace(/"/g, '""')}"`;
  return s;
}

function createId(): string {
  if (typeof crypto !== 'undefined' && typeof crypto.randomUUID === 'function') {
    return crypto.randomUUID();
  }
  return `plan-${Date.now()}-${Math.random().toString(36).slice(2, 9)}`;
}

function isValidPlannerItem(x: unknown): x is PlannerItem {
  if (!x || typeof x !== 'object') return false;
  const r = x as Record<string, unknown>;
  const validBand = (v: unknown) => typeof v === 'number' && Number.isInteger(v) && v >= 1 && v <= 5;
  const validOptBand = (v: unknown) => v === undefined || v === null || validBand(v);
  const validOptDate = (v: unknown) =>
    v === undefined || v === null || (typeof v === 'string' && (v === '' || /^\d{4}-\d{2}-\d{2}$/.test(v)));
  return (
    typeof r.id === 'string' &&
    r.id.trim().length > 0 &&
    typeof r.risk === 'string' &&
    r.risk.trim().length > 0 &&
    r.risk.length <= 240 &&
    typeof r.action === 'string' &&
    r.action.trim().length > 0 &&
    r.action.length <= 400 &&
    validBand(r.likelihood) &&
    validBand(r.impact) &&
    validOptBand(r.residualLikelihood) &&
    validOptBand(r.residualImpact) &&
    (r.owner === undefined || r.owner === null || (typeof r.owner === 'string' && r.owner.length <= 120)) &&
    validOptDate(r.dueDate) &&
    typeof r.cost === 'number' &&
    Number.isFinite(r.cost) &&
    r.cost >= 0 &&
    r.cost <= 100_000_000 &&
    typeof r.done === 'boolean'
  );
}

function loadSavedItems(): PlannerItem[] {
  try {
    const raw = localStorage.getItem(STORAGE_KEY);
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    if (!Array.isArray(parsed)) return [];
    return parsed.filter(isValidPlannerItem);
  } catch {
    return [];
  }
}

const PRESET_PACKS: Record<PresetPackKey, { label: string; description: string; items: Array<Omit<PlannerItem, 'id'>> }> = {
  startup: {
    label: 'Startup Ops',
    description: 'Vendor concentration, equipment downtime, and cashflow delays.',
    items: [
      {
        risk: 'Single supplier dependency',
        action: 'Qualify and obtain backup quote from secondary vendor',
        owner: 'Procurement',
        due: '',
        likelihood: 4,
        impact: 5,
        residualLikelihood: 2,
        residualImpact: 3,
        cost: 0,
        done: false,
      },
      {
        risk: 'Critical equipment downtime',
        action: 'Schedule preventive maintenance & spare parts review',
        owner: 'Operations',
        due: '',
        likelihood: 3,
        impact: 4,
        residualLikelihood: 2,
        residualImpact: 3,
        cost: 0,
        done: false,
      },
      {
        risk: 'Delayed invoice collections',
        action: 'Enable automated payment reminders at net-15 and net-30',
        owner: 'Finance',
        due: '',
        likelihood: 2,
        impact: 3,
        residualLikelihood: 1,
        residualImpact: 2,
        cost: 0,
        done: false,
      },
    ],
  },
  manufacturing: {
    label: 'Manufacturing',
    description: 'Sprinkler clearance, HT switchgear hotspots, and press lockout.',
    items: [
      {
        risk: 'Switchgear feeder thermal hotspot',
        action: 'Torque-check busbar lugs and run IR thermography re-scan',
        owner: 'Electrical Lead',
        due: '',
        likelihood: 4,
        impact: 5,
        residualLikelihood: 1,
        residualImpact: 4,
        cost: 2800,
        done: false,
      },
      {
        risk: 'High-piled storage encroaching sprinklers',
        action: 'Stripe 450mm clearance markers and cap rack stacking height',
        owner: 'Warehouse Supv.',
        due: '',
        likelihood: 4,
        impact: 4,
        residualLikelihood: 1,
        residualImpact: 3,
        cost: 950,
        done: false,
      },
      {
        risk: 'Stamping press LOTO audit gap',
        action: 'Refresh lockout-tagout signage and conduct crew verification',
        owner: 'EHS Engineer',
        due: '',
        likelihood: 3,
        impact: 4,
        residualLikelihood: 1,
        residualImpact: 3,
        cost: 600,
        done: false,
      },
    ],
  },
  'cold-chain': {
    label: 'Cold Chain',
    description: 'Refrigeration backup, ammonia detection, and roof parapet uplift.',
    items: [
      {
        risk: 'Ammonia detector calibration overdue',
        action: 'Complete bump test and sensor recalibration across Vault A–C',
        owner: 'Refrigeration Tech',
        due: '',
        likelihood: 4,
        impact: 5,
        residualLikelihood: 1,
        residualImpact: 4,
        cost: 3400,
        done: false,
      },
      {
        risk: 'Backup generator transfer delay',
        action: 'Run full-load ATS switchover test under simulated utility loss',
        owner: 'Facility Eng.',
        due: '',
        likelihood: 3,
        impact: 5,
        residualLikelihood: 1,
        residualImpact: 4,
        cost: 1800,
        done: false,
      },
      {
        risk: 'Insulated dock door seal tear',
        action: 'Replace worn dock cushions to prevent condensation & icing',
        owner: 'Maintenance',
        due: '',
        likelihood: 3,
        impact: 3,
        residualLikelihood: 1,
        residualImpact: 2,
        cost: 1100,
        done: false,
      },
    ],
  },
  'data-center': {
    label: 'Data Center',
    description: 'UPS battery aging, VESDA clean-agent valves, and chilled water leaks.',
    items: [
      {
        risk: 'UPS battery string impedance drift',
        action: 'Replace degraded VRLA jars and re-balance string float voltage',
        owner: 'Critical Ops',
        due: '',
        likelihood: 3,
        impact: 5,
        residualLikelihood: 1,
        residualImpact: 4,
        cost: 9200,
        done: false,
      },
      {
        risk: 'Under-floor chilled water leak sensor blind spot',
        action: 'Extend leak-detection rope cable under CRAH Row B manifold',
        owner: 'MEP Lead',
        due: '',
        likelihood: 3,
        impact: 4,
        residualLikelihood: 1,
        residualImpact: 3,
        cost: 1450,
        done: false,
      },
      {
        risk: 'Clean-agent damper seal inspection due',
        action: 'Perform room-integrity blower-door test and reseal penetrations',
        owner: 'Fire Safety',
        due: '',
        likelihood: 2,
        impact: 5,
        residualLikelihood: 1,
        residualImpact: 3,
        cost: 2600,
        done: false,
      },
    ],
  },
};

export function Planner() {
  const [items, setItems] = useState<PlannerItem[]>(() => loadSavedItems());
  const [editingId, setEditingId] = useState<string | null>(null);
  const [deleteTarget, setDeleteTarget] = useState<PlannerItem | null>(null);
  const [clearAllOpen, setClearAllOpen] = useState(false);
  const [formError, setFormError] = useState<string | null>(null);
  const [notice, setNotice] = useState<string | null>(null);
  const [matrixFilter, setMatrixFilter] = useState<{ l: number; s: number } | null>(null);
  const [simulateResidual, setSimulateResidual] = useState(false);
  const fileInputRef = useRef<HTMLInputElement>(null);

  const [theme, setTheme] = useState<'light' | 'dark'>(() => {
    try {
      return localStorage.getItem('riskops.theme') === 'dark' ? 'dark' : 'light';
    } catch {
      return 'light';
    }
  });

  useEffect(() => {
    document.documentElement.setAttribute('data-theme', theme);
    try {
      localStorage.setItem('riskops.theme', theme);
    } catch {
      // ignore storage errors
    }
  }, [theme]);

  useEffect(() => {
    try {
      localStorage.setItem(STORAGE_KEY, JSON.stringify(items));
    } catch {
      setFormError('Could not save plan to browser storage (quota exceeded or storage blocked). Export JSON backup to keep your changes.');
    }
  }, [items]);

  const effectiveL = (item: PlannerItem) =>
    simulateResidual ? (item.residualLikelihood ?? item.likelihood) : item.likelihood;
  const effectiveI = (item: PlannerItem) =>
    simulateResidual ? (item.residualImpact ?? item.impact) : item.impact;
  const effectiveScore = (item: PlannerItem) => effectiveL(item) * effectiveI(item);

  const editingItem = editingId ? items.find((i) => i.id === editingId) ?? null : null;
  const openItems = useMemo(() => items.filter((item) => !item.done), [items]);

  const rankedItems = useMemo(() => {
    const filtered = matrixFilter
      ? items.filter(
          (item) =>
            !item.done &&
            effectiveL(item) === matrixFilter.l &&
            effectiveI(item) === matrixFilter.s,
        )
      : items;
    return [...filtered].sort(
      (a, b) =>
        Number(a.done) - Number(b.done) ||
        effectiveScore(b) - effectiveScore(a),
    );
  }, [items, matrixFilter, simulateResidual]);

  const openBudget = useMemo(
    () => openItems.reduce((sum, item) => sum + item.cost, 0),
    [openItems],
  );
  const criticalCount = useMemo(
    () => openItems.filter((item) => effectiveScore(item) >= 17).length,
    [openItems, simulateResidual],
  );

  const baselineExposure = useMemo(
    () => openItems.reduce((sum, item) => sum + item.likelihood * item.impact, 0),
    [openItems],
  );
  const residualExposure = useMemo(
    () =>
      openItems.reduce(
        (sum, item) =>
          sum + (item.residualLikelihood ?? item.likelihood) * (item.residualImpact ?? item.impact),
        0,
      ),
    [openItems],
  );
  const reductionPct =
    baselineExposure > 0
      ? Math.round(((baselineExposure - residualExposure) / baselineExposure) * 100)
      : 0;

  const matrixCells: MatrixCellDto[] = useMemo(() => {
    const counts = new Map<string, number>();
    for (const item of openItems) {
      const key = `${effectiveL(item)}-${effectiveI(item)}`;
      counts.set(key, (counts.get(key) ?? 0) + 1);
    }
    const cells: MatrixCellDto[] = [];
    for (let l = 5; l >= 1; l--) {
      for (let s = 1; s <= 5; s++) {
        const score = l * s;
        cells.push({
          likelihood: l,
          severity: s,
          score,
          level: classifyScore(score),
          count: counts.get(`${l}-${s}`) ?? 0,
        });
      }
    }
    return cells;
  }, [openItems, simulateResidual]);

  function loadPreset(key: PresetPackKey) {
    const pack = PRESET_PACKS[key];
    if (items.length > 0 && !window.confirm(`Replace your current ${items.length} risk item(s) with the "${pack.label}" preset pack?`)) {
      return;
    }
    setItems(pack.items.map((item) => ({ ...item, id: createId() })));
    setMatrixFilter(null);
    setEditingId(null);
    setNotice(`Loaded "${pack.label}" preset pack (${pack.items.length} hazards).`);
  }

  function handleSubmit(event: FormEvent<HTMLFormElement>) {
    event.preventDefault();
    setFormError(null);
    setNotice(null);
    const data = new FormData(event.currentTarget);
    const read = (key: string) => String(data.get(key) ?? '').trim();

    const risk = read('risk');
    const action = read('action');
    if (!risk || !action) {
      setFormError('Both Risk Description and Next Action are required.');
      return;
    }

    const likelihood = Math.min(5, Math.max(1, Number(read('likelihood')) || 3));
    const impact = Math.min(5, Math.max(1, Number(read('impact')) || 3));
    const rawCost = read('cost');
    const cost = rawCost === '' ? 0 : Number(rawCost);
    if (!Number.isFinite(cost) || cost < 0 || cost > 999_999_999) {
      setFormError('Estimated cost must be a valid amount between 0 and 999,999,999.');
      return;
    }

    const nextFields = {
      risk,
      action,
      owner: read('owner'),
      due: read('due'),
      likelihood,
      impact,
      cost,
    };

    if (editingItem) {
      setItems((prev) =>
        prev.map((item) => (item.id === editingItem.id ? { ...item, ...nextFields } : item)),
      );
      setEditingId(null);
    } else {
      setItems((prev) => [...prev, { id: createId(), ...nextFields, done: false }]);
    }
    event.currentTarget.reset();
  }

  function handleExportCsv() {
    const header = 'Risk,NextAction,Owner,DueDate,Likelihood,Impact,InherentScore,Band,ResidualScore,CostUSD,Status';
    const rows = items.map((item) => {
      const inherent = item.likelihood * item.impact;
      const residual = (item.residualLikelihood ?? item.likelihood) * (item.residualImpact ?? item.impact);
      return [
        escapeCsv(item.risk),
        escapeCsv(item.action),
        escapeCsv(item.owner || 'Unassigned'),
        escapeCsv(item.due || ''),
        item.likelihood,
        item.impact,
        inherent,
        classifyScore(inherent),
        residual,
        item.cost.toFixed(2),
        item.done ? 'Completed' : 'Open',
      ].join(',');
    });
    const blob = new Blob([[header, ...rows].join('\n')], { type: 'text/csv;charset=utf-8' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `riskops-sandbox-plan-${new Date().toISOString().slice(0, 10)}.csv`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  }

  function handleExportJson() {
    const payload = { version: 1, exportedAt: new Date().toISOString(), items };
    const blob = new Blob([JSON.stringify(payload, null, 2)], { type: 'application/json' });
    const url = URL.createObjectURL(blob);
    const a = document.createElement('a');
    a.href = url;
    a.download = `riskops-sandbox-backup-${new Date().toISOString().slice(0, 10)}.json`;
    document.body.appendChild(a);
    a.click();
    a.remove();
    URL.revokeObjectURL(url);
  }

  function handleImportJson(e: ChangeEvent<HTMLInputElement>) {
    const file = e.target.files?.[0];
    e.target.value = '';
    if (!file) return;
    if (file.size > 1_048_576) {
      setFormError('Backup file exceeds the 1 MB maximum size.');
      return;
    }
    const reader = new FileReader();
    reader.onload = () => {
      try {
        const parsed = JSON.parse(String(reader.result));
        const list = Array.isArray(parsed) ? parsed : parsed?.items;
        if (!Array.isArray(list)) {
          setFormError('Invalid backup JSON: expected an array of risk items.');
          return;
        }
        if (list.length === 0) {
          setFormError('Backup JSON contains no risk items.');
          return;
        }
        if (list.length > 500) {
          setFormError('Backup JSON exceeds the 500-item limit.');
          return;
        }
        const seenIds = new Set<string>();
        for (let i = 0; i < list.length; i++) {
          const entry = list[i];
          if (!isValidPlannerItem(entry)) {
            setFormError(`Import rejected: row ${i + 1} has invalid fields (check integer 1–5 scores, dates, and text lengths).`);
            return;
          }
          if (seenIds.has(entry.id)) {
            setFormError(`Import rejected: duplicate item ID "${entry.id}" at row ${i + 1}.`);
            return;
          }
          seenIds.add(entry.id);
        }
        if (items.length > 0 && !window.confirm(`Replace your current ${items.length} risk item(s) with ${list.length} imported item(s)?`)) {
          return;
        }
        setItems(list as PlannerItem[]);
        setMatrixFilter(null);
        setFormError(null);
        setNotice(`Restored ${list.length} risk item(s) from JSON backup.`);
      } catch {
        setFormError('Could not parse JSON backup file.');
      }
    };
    reader.readAsText(file);
  }

  return (
    <main className="planner-shell">
      <header className="planner-topbar">
        <div style={{ display: 'flex', alignItems: 'center', gap: 12 }}>
          <Link to="/login" style={{ display: 'inline-flex', alignItems: 'center', gap: 9, color: 'var(--text-primary)', textDecoration: 'none' }}>
            <BrandMark size={26} />
            <span style={{ fontWeight: 700, fontSize: 14, letterSpacing: '0.04em' }}>RISKOPS</span>
          </Link>
          <span className="demo-pill">Sandbox · Local Only</span>
        </div>

        <div className="page-actions">
          <button
            type="button"
            className="btn btn-sm"
            onClick={() => setTheme((prev) => (prev === 'dark' ? 'light' : 'dark'))}
            aria-label={theme === 'dark' ? 'Switch to light mode' : 'Switch to dark mode'}
          >
            {theme === 'dark' ? <Sun size={14} aria-hidden="true" /> : <Moon size={14} aria-hidden="true" />}
          </button>
          <input
            ref={fileInputRef}
            type="file"
            accept=".json,application/json"
            style={{ display: 'none' }}
            onChange={handleImportJson}
            aria-label="Import JSON backup"
          />
          <button type="button" className="btn btn-sm" onClick={() => fileInputRef.current?.click()}>
            <Upload size={13} aria-hidden="true" /> Import JSON
          </button>
          <button type="button" className="btn btn-sm" disabled={!items.length} onClick={handleExportJson}>
            <Download size={13} aria-hidden="true" /> JSON
          </button>
          <button type="button" className="btn btn-sm" disabled={!items.length} onClick={handleExportCsv}>
            <Download size={13} aria-hidden="true" /> CSV
          </button>
          <button type="button" className="btn btn-sm" disabled={!items.length} onClick={() => window.print()}>
            <Printer size={13} aria-hidden="true" /> Print
          </button>
          <Link to="/login" className="btn btn-sm btn-primary">
            <ArrowLeft size={13} aria-hidden="true" /> Sign In
          </Link>
        </div>
      </header>

      <div className="planner-container">
        <div className="page-header">
          <div>
            <h1 className="page-title">Risk Assessment Sandbox</h1>
            <p className="page-subtitle">
              Deterministic 5×5 hazard planning with preset packs, matrix filtering, and residual risk simulation. Stored strictly in your browser.
            </p>
          </div>
          <div className="page-actions">
            {items.length > 0 && (
              <button
                type="button"
                className={`btn btn-sm ${simulateResidual ? 'btn-primary' : 'btn-secondary'}`}
                onClick={() => setSimulateResidual((v) => !v)}
              >
                {simulateResidual ? 'Showing Post-Mitigation' : 'Simulate Mitigation'}
              </button>
            )}
            {items.length > 0 && (
              <button type="button" className="btn btn-sm btn-danger" onClick={() => setClearAllOpen(true)}>
                <Trash2 size={13} aria-hidden="true" /> Clear
              </button>
            )}
          </div>
        </div>

        {notice && (
          <div className="alert alert-info" role="status" style={{ display: 'flex', justifyContent: 'space-between', alignItems: 'center', marginBottom: 14 }}>
            <span>{notice}</span>
            <button type="button" className="btn btn-ghost btn-sm" aria-label="Dismiss notice" onClick={() => setNotice(null)}>
              <X size={13} aria-hidden="true" />
            </button>
          </div>
        )}

        <div className="kpi-grid">
          <div className="kpi-card high">
            <span className="kpi-label">Open Risks</span>
            <span className="kpi-value">{openItems.length}</span>
            <span className="kpi-meta">{items.length} total tracked</span>
          </div>
          <div className="kpi-card crit">
            <span className="kpi-label">Critical (17–25)</span>
            <span className="kpi-value" style={{ color: criticalCount > 0 ? 'var(--risk-crit-text)' : undefined }}>
              {criticalCount}
            </span>
            <span className="kpi-meta">{simulateResidual ? 'Post-mitigation view' : 'Inherent baseline'}</span>
          </div>
          <div className="kpi-card ok">
            <span className="kpi-label">Exposure Reduction</span>
            <span className="kpi-value">{baselineExposure > 0 ? `-${reductionPct}%` : '0%'}</span>
            <span className="kpi-meta mono">
              {baselineExposure} → {residualExposure} pts
            </span>
          </div>
          <div className="kpi-card">
            <span className="kpi-label">Open Action Budget (USD)</span>
            <span className="kpi-value">{money.format(openBudget)}</span>
            <span className="kpi-meta">{items.length - openItems.length} completed</span>
          </div>
        </div>

        <div className="planner-layout">
          <div style={{ display: 'flex', flexDirection: 'column', gap: 16 }}>
            <section className="panel">
              <div className="panel-header">
                <h2 className="panel-title">{editingItem ? 'Edit Risk' : 'Add a Risk'}</h2>
              </div>
              <form
                key={editingItem?.id ?? 'add'}
                onSubmit={handleSubmit}
                className="panel-body"
                style={{ display: 'flex', flexDirection: 'column', gap: 12 }}
                noValidate
              >
                {formError && <div className="alert alert-error" role="alert">{formError}</div>}
                <div className="field">
                  <label htmlFor="planner-risk">Risk *</label>
                  <input
                    id="planner-risk"
                    name="risk"
                    autoFocus={Boolean(editingItem)}
                    required
                    placeholder="e.g. Single supplier dependency"
                    defaultValue={editingItem?.risk ?? ''}
                  />
                </div>
                <div className="field">
                  <label htmlFor="planner-action">Next action *</label>
                  <input
                    id="planner-action"
                    name="action"
                    required
                    placeholder="e.g. Get a quote from a second vendor"
                    defaultValue={editingItem?.action ?? ''}
                  />
                </div>
                <div className="planner-pair">
                  <div className="field">
                    <label htmlFor="planner-likelihood">Likelihood (1–5)</label>
                    <select id="planner-likelihood" name="likelihood" defaultValue={editingItem?.likelihood ?? 3}>
                      {[1, 2, 3, 4, 5].map((n) => (
                        <option key={n} value={n}>{n}</option>
                      ))}
                    </select>
                  </div>
                  <div className="field">
                    <label htmlFor="planner-impact">Impact (1–5)</label>
                    <select id="planner-impact" name="impact" defaultValue={editingItem?.impact ?? 3}>
                      {[1, 2, 3, 4, 5].map((n) => (
                        <option key={n} value={n}>{n}</option>
                      ))}
                    </select>
                  </div>
                </div>
                <div className="field">
                  <label htmlFor="planner-owner">Owner</label>
                  <input id="planner-owner" name="owner" placeholder="Team or person" defaultValue={editingItem?.owner ?? ''} />
                </div>
                <div className="planner-pair">
                  <div className="field">
                    <label htmlFor="planner-due">Due date</label>
                    <input id="planner-due" name="due" type="date" defaultValue={editingItem?.due ?? ''} />
                  </div>
                  <div className="field">
                    <label htmlFor="planner-cost">Cost (USD)</label>
                    <input
                      id="planner-cost"
                      name="cost"
                      type="number"
                      min="0"
                      max="999999999"
                      step="0.01"
                      defaultValue={editingItem?.cost ?? 0}
                    />
                  </div>
                </div>
                <div style={{ display: 'flex', gap: 8, marginTop: 4 }}>
                  <button type="submit" className="btn btn-primary" style={{ flex: 1 }}>
                    {editingItem ? 'Save changes' : <><Plus size={14} aria-hidden="true" /> Add risk</>}
                  </button>
                  {editingItem && (
                    <button type="button" className="btn btn-secondary" onClick={() => { setEditingId(null); setFormError(null); }}>
                      Cancel
                    </button>
                  )}
                </div>
              </form>
            </section>

            <section className="panel">
              <div className="panel-header">
                <div>
                  <h2 className="panel-title">5×5 Exposure Matrix</h2>
                  <p className="panel-subtitle">Click a cell to filter · {simulateResidual ? 'Residual' : 'Inherent'} view</p>
                </div>
                {matrixFilter && (
                  <button type="button" className="btn btn-sm" onClick={() => setMatrixFilter(null)}>
                    Reset
                  </button>
                )}
              </div>
              <div className="panel-body">
                <RiskMatrix
                  cells={matrixCells}
                  onCellClick={(l, s) =>
                    setMatrixFilter((prev) => (prev?.l === l && prev?.s === s ? null : { l, s }))
                  }
                />
              </div>
            </section>
          </div>

          <section className="panel">
            <div className="panel-header">
              <div>
                <h2 className="panel-title">Action Plan ({rankedItems.length})</h2>
                <p className="panel-subtitle">
                  {matrixFilter
                    ? `Filtered to L${matrixFilter.l} × I${matrixFilter.s} (${matrixFilter.l * matrixFilter.s}/25)`
                    : 'Ranked by deterministic score (highest first). Scores do not predict losses.'}
                </p>
              </div>
              {matrixFilter && (
                <button type="button" className="btn btn-sm" onClick={() => setMatrixFilter(null)}>
                  <X size={12} aria-hidden="true" /> Clear Filter
                </button>
              )}
            </div>
            <div className="panel-body">
              {items.length === 0 ? (
                <div className="state-box">
                  <h3>Start from scratch or load an industry preset pack</h3>
                  <p style={{ fontSize: 12.5, marginTop: 4, marginBottom: 16 }}>
                    Each preset includes baseline and target post-mitigation scores so you can test the exposure reduction simulator immediately.
                  </p>
                  <div style={{ display: 'flex', flexWrap: 'wrap', gap: 8, justifyContent: 'center' }}>
                    {(Object.keys(PRESET_PACKS) as PresetPackKey[]).map((key) => (
                      <button
                        key={key}
                        type="button"
                        className={key === 'startup' ? 'btn btn-primary btn-sm' : 'btn btn-secondary btn-sm'}
                        onClick={() => loadPreset(key)}
                      >
                        {PRESET_PACKS[key].label}
                      </button>
                    ))}
                  </div>
                </div>
              ) : rankedItems.length === 0 ? (
                <div className="state-box">
                  <h3>No open risks in cell L{matrixFilter?.l} × I{matrixFilter?.s}</h3>
                  <button type="button" className="btn btn-sm" style={{ marginTop: 10 }} onClick={() => setMatrixFilter(null)}>
                    Show all items
                  </button>
                </div>
              ) : (
                <div style={{ display: 'flex', flexDirection: 'column', gap: 12 }}>
                  {rankedItems.map((item) => {
                    const baseScore = item.likelihood * item.impact;
                    const resL = item.residualLikelihood ?? item.likelihood;
                    const resI = item.residualImpact ?? item.impact;
                    const resScore = resL * resI;
                    const shownScore = simulateResidual ? resScore : baseScore;
                    const level = classifyScore(shownScore);
                    const delta = baseScore > 0 ? Math.round(((resScore - baseScore) / baseScore) * 100) : 0;

                    return (
                      <article key={item.id} className="planner-item-card">
                        <div className="planner-item-top">
                          <div style={{ minWidth: 0 }}>
                            <h3 style={{ fontSize: 14, fontWeight: 600, textDecoration: item.done ? 'line-through' : undefined, opacity: item.done ? 0.65 : 1 }}>
                              {item.risk}
                            </h3>
                            <p style={{ fontSize: 12.5, color: 'var(--text-secondary)', marginTop: 3 }}>{item.action}</p>
                          </div>
                          <div style={{ display: 'flex', flexDirection: 'column', alignItems: 'flex-end', gap: 4 }}>
                            <span className={item.done ? 'badge badge-neutral mono' : `${badgeClass(level)} mono`}>
                              {item.done ? 'Done' : `${level} · ${shownScore}/25`}
                            </span>
                            {!item.done && resScore < baseScore && (
                              <span className="mono" style={{ fontSize: 10.5, color: 'var(--risk-low-text)' }}>
                                {baseScore} → {resScore} ({delta}%)
                              </span>
                            )}
                          </div>
                        </div>

                        <div className="planner-item-meta mono">
                          <span>{item.owner || 'Unassigned'}</span>
                          <span>{item.due || 'No deadline'}</span>
                          <span>{money.format(item.cost)}</span>
                          <span>L{effectiveL(item)} × I{effectiveI(item)}</span>
                        </div>

                        <div className="planner-item-actions" style={{ justifyContent: 'space-between' }}>
                          <div style={{ display: 'flex', gap: 6, flexWrap: 'wrap' }}>
                            <button
                              type="button"
                              className="btn btn-sm"
                              disabled={Boolean(editingId)}
                              onClick={() =>
                                setItems((prev) =>
                                  prev.map((row) => (row.id === item.id ? { ...row, done: !row.done } : row)),
                                )
                              }
                            >
                              {item.done ? 'Reopen' : 'Mark done'}
                            </button>
                            <button
                              type="button"
                              className="btn btn-sm"
                              disabled={Boolean(editingId)}
                              onClick={() => { setFormError(null); setEditingId(item.id); }}
                            >
                              Edit
                            </button>
                            <button
                              type="button"
                              className="btn btn-sm btn-danger"
                              disabled={Boolean(editingId)}
                              onClick={() => setDeleteTarget(item)}
                            >
                              Remove
                            </button>
                          </div>

                          {!item.done && (
                            <label style={{ display: 'inline-flex', alignItems: 'center', gap: 5, fontSize: 11, color: 'var(--text-muted)' }}>
                              Target L×I:
                              <select
                                aria-label={`Target residual likelihood for ${item.risk}`}
                                value={resL}
                                style={{ padding: '2px 4px', fontSize: 11 }}
                                onChange={(e) =>
                                  setItems((prev) =>
                                    prev.map((row) => (row.id === item.id ? { ...row, residualLikelihood: Number(e.target.value) } : row)),
                                  )
                                }
                              >
                                {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>L{n}</option>)}
                              </select>
                              <select
                                aria-label={`Target residual impact for ${item.risk}`}
                                value={resI}
                                style={{ padding: '2px 4px', fontSize: 11 }}
                                onChange={(e) =>
                                  setItems((prev) =>
                                    prev.map((row) => (row.id === item.id ? { ...row, residualImpact: Number(e.target.value) } : row)),
                                  )
                                }
                              >
                                {[1, 2, 3, 4, 5].map((n) => <option key={n} value={n}>I{n}</option>)}
                              </select>
                            </label>
                          )}
                        </div>
                      </article>
                    );
                  })}
                </div>
              )}
            </div>
          </section>
        </div>
      </div>

      <ModalDialog
        open={Boolean(deleteTarget)}
        onClose={() => setDeleteTarget(null)}
        title="Remove risk from plan?"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setDeleteTarget(null)}>Cancel</button>
            <button
              type="button"
              className="btn btn-danger"
              onClick={() => {
                if (deleteTarget) {
                  setItems((prev) => prev.filter((row) => row.id !== deleteTarget.id));
                }
                setDeleteTarget(null);
              }}
            >
              Remove
            </button>
          </>
        }
      >
        <p style={{ fontSize: 13 }}>
          Remove <strong>{deleteTarget?.risk}</strong> from your local browser sandbox plan?
        </p>
      </ModalDialog>

      <ModalDialog
        open={clearAllOpen}
        onClose={() => setClearAllOpen(false)}
        title="Clear entire sandbox plan?"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setClearAllOpen(false)}>Cancel</button>
            <button
              type="button"
              className="btn btn-danger"
              onClick={() => {
                setItems([]);
                setEditingId(null);
                setMatrixFilter(null);
                setSimulateResidual(false);
                setClearAllOpen(false);
              }}
            >
              Clear all
            </button>
          </>
        }
      >
        <p style={{ fontSize: 13 }}>
          This removes all {items.length} item(s) stored in your browser for this sandbox. Export JSON or CSV first if you want a backup.
        </p>
      </ModalDialog>
    </main>
  );
}
