import type { ActionPriority, CorrectiveActionStatus, InspectionStatus, RiskFindingStatus, RiskLevel } from '../types/api';

export function formatEnum(value: string | null | undefined): string {
  if (!value) return '—';
  return value.replace(/([a-z])([A-Z])/g, '$1 $2').replace(/([A-Z])([A-Z][a-z])/g, '$1 $2');
}

export function formatDate(iso: string | null | undefined): string {
  if (!iso) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleDateString('en-US', { year: 'numeric', month: 'short', day: 'numeric' });
}

export function formatDateTime(iso: string | null | undefined): string {
  if (!iso) return '—';
  const d = new Date(iso);
  if (Number.isNaN(d.getTime())) return '—';
  return d.toLocaleString('en-US', {
    year: 'numeric',
    month: 'short',
    day: 'numeric',
    hour: '2-digit',
    minute: '2-digit',
  });
}

export function formatBytes(bytes: number): string {
  if (bytes < 1024) return `${bytes} B`;
  if (bytes < 1024 * 1024) return `${(bytes / 1024).toFixed(1)} KB`;
  return `${(bytes / (1024 * 1024)).toFixed(2)} MB`;
}

export function toDateInputValue(iso?: string | null): string {
  if (!iso) return '';
  return iso.slice(0, 10);
}

export function riskBadgeClass(level: RiskLevel): string {
  switch (level) {
    case 'Critical':
      return 'badge badge-critical';
    case 'High':
      return 'badge badge-high';
    case 'Moderate':
      return 'badge badge-moderate';
    default:
      return 'badge badge-low';
  }
}

export function priorityBadgeClass(priority: ActionPriority): string {
  switch (priority) {
    case 'Critical':
      return 'badge badge-critical';
    case 'High':
      return 'badge badge-high';
    case 'Medium':
      return 'badge badge-moderate';
    default:
      return 'badge badge-low';
  }
}

export function inspectionBadgeClass(status: InspectionStatus): string {
  switch (status) {
    case 'Approved':
      return 'badge badge-low';
    case 'UnderReview':
      return 'badge badge-high';
    case 'Submitted':
      return 'badge badge-info';
    case 'InProgress':
      return 'badge badge-moderate';
    default:
      return 'badge badge-neutral';
  }
}

export function findingBadgeClass(status: RiskFindingStatus): string {
  switch (status) {
    case 'Open':
      return 'badge badge-critical';
    case 'InRemediation':
      return 'badge badge-high';
    case 'Mitigated':
    case 'Closed':
      return 'badge badge-low';
    default:
      return 'badge badge-neutral';
  }
}

export function actionBadgeClass(status: CorrectiveActionStatus): string {
  switch (status) {
    case 'Completed':
      return 'badge badge-low';
    case 'PendingVerification':
      return 'badge badge-info';
    case 'InProgress':
    case 'Assigned':
      return 'badge badge-moderate';
    case 'Reopened':
      return 'badge badge-critical';
    case 'Cancelled':
      return 'badge badge-neutral';
    default:
      return 'badge badge-neutral';
  }
}

export function roleDisplayName(role: string): string {
  return formatEnum(role);
}
