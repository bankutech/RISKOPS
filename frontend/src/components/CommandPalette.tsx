import { useEffect, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Search, X } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import type {
  AssetDto,
  CorrectiveActionSummaryDto,
  FacilityDto,
  InspectionSummaryDto,
  PagedResult,
  RiskFindingSummaryDto,
  RoleName,
} from '../types/api';
import { useDebouncedValue } from '../utils/hooks';

interface PaletteItem {
  id: string;
  group: string;
  label: string;
  meta?: string;
  to: string;
}

const ROUTES: { label: string; to: string; group: string; roles?: RoleName[] }[] = [
  { label: 'Overview Dashboard', to: '/', group: 'Pages' },
  { label: 'Facilities', to: '/facilities', group: 'Pages' },
  { label: 'Assets Inventory', to: '/assets', group: 'Pages' },
  { label: 'Digital Inspections', to: '/inspections', group: 'Pages' },
  { label: 'Risk Register', to: '/risks', group: 'Pages' },
  { label: 'Corrective Actions (CAPA)', to: '/actions', group: 'Pages' },
  { label: 'Red-Tag Impairments', to: '/impairments', group: 'Pages' },
  { label: 'Analytics & Rankings', to: '/analytics', group: 'Pages' },
  { label: 'Management Reports', to: '/reports', group: 'Pages' },
  { label: 'Audit Logs', to: '/audit-logs', group: 'Pages', roles: ['Administrator'] },
  { label: 'Administration', to: '/administration', group: 'Pages', roles: ['Administrator'] },
];

export function CommandPalette() {
  const { hasRole } = useAuth();
  const navigate = useNavigate();
  const dialogRef = useRef<HTMLDialogElement>(null);
  const inputRef = useRef<HTMLInputElement>(null);
  const [open, setOpen] = useState(false);
  const [query, setQuery] = useState('');
  const debounced = useDebouncedValue(query.trim(), 200);
  const [remoteItems, setRemoteItems] = useState<PaletteItem[]>([]);
  const [searching, setSearching] = useState(false);

  useEffect(() => {
    const onKeyDown = (e: KeyboardEvent) => {
      if ((e.ctrlKey || e.metaKey) && e.key.toLowerCase() === 'k') {
        e.preventDefault();
        setOpen((prev) => !prev);
      }
    };
    window.addEventListener('keydown', onKeyDown);
    return () => window.removeEventListener('keydown', onKeyDown);
  }, []);

  useEffect(() => {
    const dialog = dialogRef.current;
    if (!dialog) return;
    if (open && !dialog.open) {
      dialog.showModal();
      setTimeout(() => inputRef.current?.focus(), 0);
    } else if (!open && dialog.open) {
      dialog.close();
      setQuery('');
      setRemoteItems([]);
    }
  }, [open]);

  useEffect(() => {
    if (!open || debounced.length < 2) {
      setRemoteItems([]);
      setSearching(false);
      return;
    }

    const controller = new AbortController();
    setSearching(true);
    const qs = buildQuery({ search: debounced, pageSize: 4 });

    Promise.allSettled([
      apiRequest<PagedResult<FacilityDto>>(`/api/v1/facilities${qs}`, { signal: controller.signal }),
      apiRequest<PagedResult<AssetDto>>(`/api/v1/assets${qs}`, { signal: controller.signal }),
      apiRequest<PagedResult<InspectionSummaryDto>>(`/api/v1/inspections${qs}`, { signal: controller.signal }),
      apiRequest<PagedResult<RiskFindingSummaryDto>>(`/api/v1/risks${qs}`, { signal: controller.signal }),
      apiRequest<PagedResult<CorrectiveActionSummaryDto>>(`/api/v1/actions${qs}`, { signal: controller.signal }),
    ])
      .then(([facs, assets, insps, risks, actions]) => {
        if (controller.signal.aborted) return;
        const collected: PaletteItem[] = [];
        if (facs.status === 'fulfilled') {
          for (const f of facs.value.items) {
            collected.push({ id: `f-${f.id}`, group: 'Facilities', label: f.name, meta: `${f.code} · ${f.city}`, to: `/facilities/${f.id}` });
          }
        }
        if (assets.status === 'fulfilled') {
          for (const a of assets.value.items) {
            collected.push({ id: `a-${a.id}`, group: 'Assets', label: a.name, meta: `${a.assetTag} · ${a.facilityCode}`, to: `/assets/${a.id}` });
          }
        }
        if (insps.status === 'fulfilled') {
          for (const i of insps.value.items) {
            collected.push({ id: `i-${i.id}`, group: 'Inspections', label: i.title, meta: `${i.inspectionNumber} · ${i.status}`, to: `/inspections/${i.id}` });
          }
        }
        if (risks.status === 'fulfilled') {
          for (const r of risks.value.items) {
            collected.push({ id: `r-${r.id}`, group: 'Risk Findings', label: r.title, meta: `${r.findingCode} · ${r.currentLevel} (${r.currentScore})`, to: `/risks/${r.id}` });
          }
        }
        if (actions.status === 'fulfilled') {
          for (const act of actions.value.items) {
            collected.push({ id: `act-${act.id}`, group: 'Corrective Actions', label: act.title, meta: `${act.actionCode} · ${act.status}`, to: `/actions/${act.id}` });
          }
        }
        setRemoteItems(collected);
      })
      .finally(() => {
        if (!controller.signal.aborted) setSearching(false);
      });

    return () => controller.abort();
  }, [open, debounced]);

  const qLower = query.trim().toLowerCase();
  const routeHits: PaletteItem[] = ROUTES
    .filter((r) => !r.roles || hasRole(...r.roles))
    .filter((r) => !qLower || r.label.toLowerCase().includes(qLower))
    .map((r) => ({ id: `route-${r.to}`, group: r.group, label: r.label, to: r.to }));

  const combined = [...routeHits, ...remoteItems];
  const groups = Array.from(new Set(combined.map((i) => i.group)));

  const handleSelect = (item: PaletteItem) => {
    setOpen(false);
    navigate(item.to);
  };

  return (
    <>
      <button
        type="button"
        className="btn btn-sm cmd-trigger-btn"
        aria-label="Open quick jump search (Ctrl+K)"
        title="Quick Jump (Ctrl+K)"
        onClick={() => setOpen(true)}
      >
        <Search size={13} aria-hidden="true" />
        <span className="cmd-trigger-label">Search...</span>
        <kbd className="cmd-kbd">Ctrl K</kbd>
      </button>

      <dialog
        ref={dialogRef}
        className="modal cmd-dialog"
        aria-label="Quick jump command palette"
        onClose={() => setOpen(false)}
        onCancel={(e) => {
          e.preventDefault();
          setOpen(false);
        }}
        onClick={(e) => {
          if (e.target === dialogRef.current) setOpen(false);
        }}
      >
        <div className="cmd-input-row">
          <Search size={16} aria-hidden="true" color="#64748b" />
          <input
            ref={inputRef}
            type="text"
            className="cmd-input"
            aria-label="Search pages, facilities, assets, inspections, risks, or actions"
            placeholder="Jump to page or search facilities, assets, RSK-, ACT-..."
            value={query}
            onChange={(e) => setQuery(e.target.value)}
          />
          <button
            type="button"
            className="btn btn-ghost btn-sm"
            aria-label="Close quick jump"
            onClick={() => setOpen(false)}
          >
            <X size={15} aria-hidden="true" />
          </button>
        </div>

        <div className="cmd-results">
          {searching && <p className="cmd-hint">Searching records...</p>}
          {!searching && combined.length === 0 && (
            <p className="cmd-hint">No matching pages or records for &ldquo;{query}&rdquo;.</p>
          )}
          {groups.map((group) => (
            <div key={group} className="cmd-group">
              <div className="cmd-group-label">{group}</div>
              {combined
                .filter((i) => i.group === group)
                .map((item) => (
                  <button
                    key={item.id}
                    type="button"
                    className="cmd-item"
                    onClick={() => handleSelect(item)}
                  >
                    <span className="cmd-item-title">{item.label}</span>
                    {item.meta && <span className="cmd-item-meta mono">{item.meta}</span>}
                  </button>
                ))}
            </div>
          ))}
        </div>
      </dialog>
    </>
  );
}
