import { useEffect, useState, type CSSProperties } from 'react';

export interface ChartTheme {
  isDark: boolean;
  grid: string;
  axis: string;
  tooltipStyle: CSSProperties;
  tooltipLabelStyle: CSSProperties;
  primary: string;
  critical: string;
  warning: string;
  success: string;
  moderate: string;
}

function readChartTheme(): ChartTheme {
  const isDark =
    typeof document !== 'undefined' &&
    document.documentElement.getAttribute('data-theme') === 'dark';

  return isDark
    ? {
        isDark: true,
        grid: '#243247',
        axis: '#94a3b8',
        tooltipStyle: {
          backgroundColor: '#0f172a',
          border: '1px solid #334155',
          borderRadius: 6,
          color: '#f1f5f9',
          fontSize: 12,
        },
        tooltipLabelStyle: { color: '#f8fafc', fontWeight: 600, marginBottom: 4 },
        primary: '#60a5fa',
        critical: '#f87171',
        warning: '#fb923c',
        success: '#4ade80',
        moderate: '#facc15',
      }
    : {
        isDark: false,
        grid: '#e2e8f0',
        axis: '#475569',
        tooltipStyle: {
          backgroundColor: '#ffffff',
          border: '1px solid #cbd5e1',
          borderRadius: 6,
          color: '#0f172a',
          fontSize: 12,
        },
        tooltipLabelStyle: { color: '#0f172a', fontWeight: 600, marginBottom: 4 },
        primary: '#2563eb',
        critical: '#dc2626',
        warning: '#ea580c',
        success: '#15803d',
        moderate: '#ca8a04',
      };
}

/**
 * Observes `data-theme` on `<html>` so Recharts axes, grids, and tooltips stay legible in both Light & Dark mode.
 */
export function useChartTheme(): ChartTheme {
  const [theme, setTheme] = useState<ChartTheme>(() => readChartTheme());

  useEffect(() => {
    const sync = () => setTheme(readChartTheme());
    sync();

    const observer = new MutationObserver(sync);
    observer.observe(document.documentElement, {
      attributes: true,
      attributeFilter: ['data-theme'],
    });
    return () => observer.disconnect();
  }, []);

  return theme;
}
