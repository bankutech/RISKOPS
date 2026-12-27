import { useEffect, useMemo, useRef, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { Search, X } from 'lucide-react';
import { apiRequest, buildQuery } from '../api/client';
import { useAuth } from '../auth/AuthContext';
import type {
  AssetDto,
  CorrectiveActionSummaryDto,
  FacilityDto,
  ImpairmentPermitDto,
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
  const [activeIndex, setActiveIndex] = useState(0);
  const itemRefs = useRef<(HTMLButtonElement | null)[]>([]);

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
      apiRequest<PagedResult<ImpairmentPermitDto>>(`/api/v1/impairments${qs}`, { signal: controller.signal }),
    ])
      .then(([facs, assets, insps, risks, actions, impairments]) => {
        if (controller.signal.aborted) return;
        const collected: PaletteItem[] = [];
        if (facs.status === 'fulfilled' && Array.isArray(facs.value?.items)) {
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
          if (risks.value.totalCount > 4) {
            collected.push({ id: 'r-all', group: 'Risk Findings', label: `View all ${risks.value.totalCount} matching findings`, meta: 'Risk Register', to: `/risks?search=${encodeURIComponent(debounced)}` });
          }
        }
        if (actions.status === 'fulfilled') {
          for (const act of actions.value.items) {
            collected.push({ id: `act-${act.id}`, group: 'Corrective Actions', label: act.title, meta: `${act.actionCode} · ${act.status}`, to: `/actions/${act.id}` });
          }
          if (actions.value.totalCount > 4) {
            collected.push({ id: 'act-all', group: 'Corrective Actions', label: `View all ${actions.value.totalCount} matching actions`, meta: 'Corrective Actions', to: `/actions?search=${encodeURIComponent(debounced)}` });
          }
        }
        if (impairments.status === 'fulfilled') {
          for (const p of impairments.value.items) {
            collected.push({ id: `imp-${p.id}`, group: 'Red-Tag Impairments', label: p.systemAffected, meta: `${p.permitCode} · ${p.status}`, to: `/impairments?search=${encodeURIComponent(p.permitCode)}` });
          }
          if (impairments.value.totalCount > 4) {
            collected.push({ id: 'imp-all', group: 'Red-Tag Impairments', label: `View all ${impairments.value.totalCount} matching impairments`, meta: 'Red-Tag Impairments', to: `/impairments?search=${encodeURIComponent(debounced)}` });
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
  const routeHits: PaletteItem[] = useMemo(
    () =>
      ROUTES
        .filter((r) => !r.roles || hasRole(...r.roles))
        .filter((r) => !qLower || r.label.toLowerCase().includes(qLower))
        .map((r) => ({ id: `route-${r.to}`, group: r.group, label: r.label, to: r.to })),
    [hasRole, qLower],
  );

  const combined = useMemo(() => [...routeHits, ...remoteItems], [routeHits, remoteItems]);
  const groups = useMemo(() => Array.from(new Set(combined.map((i) => i.group))), [combined]);
  const indexById = useMemo(() => new Map(combined.map((item, idx) => [item.id, idx])), [combined]);

  useEffect(() => {
    setActiveIndex(0);
  }, [qLower, remoteItems.length]);

  useEffect(() => {
    const activeEl = itemRefs.current[activeIndex];
    if (activeEl && typeof activeEl.scrollIntoView === 'function') {
      activeEl.scrollIntoView({ block: 'nearest' });
    }
  }, [activeIndex]);

  const handleSelect = (item: PaletteItem) => {
    setOpen(false);
    navigate(item.to);
  };

  const activeItem = combined[activeIndex];

  const onInputKeyDown = (e: React.KeyboardEvent<HTMLInputElement>) => {
    if (combined.length === 0) return;
    if (e.key === 'ArrowDown') {
      e.preventDefault();
      setActiveIndex((prev) => (prev + 1) % combined.length);
    } else if (e.key === 'ArrowUp') {
      e.preventDefault();
      setActiveIndex((prev) => (prev - 1 + combined.length) % combined.length);
    } else if (e.key === 'Enter' && activeItem) {
      e.preventDefault();
      handleSelect(activeItem);
    }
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
            role="combobox"
            aria-expanded={open}
            aria-controls="cmd-results-listbox"
            aria-activedescendant={activeItem ? `cmd-opt-${activeItem.id}` : undefined}
            className="cmd-input"
            aria-label="Search pages, facilities, assets, inspections, risks, actions, or impairments"
            placeholder="Jump to page or search facilities, assets, RSK-, ACT-, IMP-..."
            value={query}
            onChange={(e) => setQuery(e.target.value)}
            onKeyDown={onInputKeyDown}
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

        <div id="cmd-results-listbox" role="listbox" aria-label="Quick jump results" className="cmd-results">
          {searching && <p className="cmd-hint">Searching records...</p>}
          {!searching && combined.length === 0 && (
            <p className="cmd-hint">No matching pages or records for &ldquo;{query}&rdquo;.</p>
          )}
          {groups.map((group) => (
            <div key={group} className="cmd-group">
              <div className="cmd-group-label">{group}</div>
              {combined
                .filter((i) => i.group === group)
                .map((item) => {
                  const idx = indexById.get(item.id) ?? -1;
                  const isSelected = idx === activeIndex;
                  return (
                    <button
                      key={item.id}
                      id={`cmd-opt-${item.id}`}
                      ref={(el) => {
                        if (idx >= 0) itemRefs.current[idx] = el;
                      }}
                      type="button"
                      role="option"
                      aria-selected={isSelected}
                      className={`cmd-item ${isSelected ? 'active' : ''}`}
                      onMouseEnter={() => { if (idx >= 0) setActiveIndex(idx); }}
                      onClick={() => handleSelect(item)}
                    >
                      <span className="cmd-item-title">{item.label}</span>
                      {item.meta && <span className="cmd-item-meta mono">{item.meta}</span>}
                    </button>
                  );
                })}
            </div>
          ))}
        </div>
      </dialog>
    </>
  );
}
