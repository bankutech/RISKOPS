interface BrandMarkProps {
  size?: number;
}

/**
 * Geometric 2×2 risk-matrix emblem evoking RiskOps's deterministic engineering scoring grid.
 */
export function BrandMark({ size = 28 }: BrandMarkProps) {
  return (
    <svg
      width={size}
      height={size}
      viewBox="0 0 28 28"
      fill="none"
      aria-hidden="true"
      style={{ flexShrink: 0, display: 'block' }}
    >
      <rect width="28" height="28" rx="6" fill="#0f172a" stroke="#2563eb" strokeWidth="1.5" />
      <rect x="6" y="6" width="6.5" height="6.5" rx="1.25" fill="#ea580c" />
      <rect x="15.5" y="6" width="6.5" height="6.5" rx="1.25" fill="#dc2626" />
      <rect x="6" y="15.5" width="6.5" height="6.5" rx="1.25" fill="#15803d" />
      <rect x="15.5" y="15.5" width="6.5" height="6.5" rx="1.25" fill="#3b82f6" />
    </svg>
  );
}
