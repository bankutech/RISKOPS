import { useEffect, useState } from 'react';
import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { Bell, CheckCheck, SlidersHorizontal } from 'lucide-react';
import { apiRequest } from '../api/client';
import type {
  NotificationDto,
  NotificationListResponse,
  NotificationPreferenceDto,
  UnreadCountResponse,
} from '../types/api';
import { formatDateTime } from '../utils/format';
import { useToast } from './ToastContext';
import { ModalDialog } from './UiPrimitives';

export function NotificationCenter() {
  const navigate = useNavigate();
  const qc = useQueryClient();
  const { notify } = useToast();
  const [open, setOpen] = useState(false);
  const [prefsOpen, setPrefsOpen] = useState(false);
  const [prefsForm, setPrefsForm] = useState<NotificationPreferenceDto>({
    inspectionAssignmentsEnabled: true,
    actionAssignmentsEnabled: true,
    escalationAlertsEnabled: true,
    announcementsEnabled: true,
  });

  const { data: unreadData } = useQuery({
    queryKey: ['notifications-unread-count'],
    queryFn: ({ signal }) => apiRequest<UnreadCountResponse>('/api/v1/notifications/unread-count', { signal }),
    refetchInterval: 60_000,
    staleTime: 15_000,
  });

  const { data: listData, isLoading } = useQuery({
    queryKey: ['notifications-list'],
    queryFn: ({ signal }) => apiRequest<NotificationListResponse>('/api/v1/notifications?pageSize=20', { signal }),
    enabled: open,
    staleTime: 0,
  });

  const { data: prefsData } = useQuery({
    queryKey: ['notification-preferences'],
    queryFn: ({ signal }) => apiRequest<NotificationPreferenceDto>('/api/v1/notifications/preferences', { signal }),
    enabled: prefsOpen,
  });

  useEffect(() => {
    if (prefsData) setPrefsForm(prefsData);
  }, [prefsData]);

  const markRead = useMutation({
    mutationFn: (id: string) => apiRequest<NotificationDto>(`/api/v1/notifications/${id}/read`, { method: 'POST' }),
    onSuccess: () => {
      void qc.invalidateQueries({ queryKey: ['notifications-list'] });
      void qc.invalidateQueries({ queryKey: ['notifications-unread-count'] });
    },
  });

  const markAllRead = useMutation({
    mutationFn: () => apiRequest<{ updated: number }>('/api/v1/notifications/read-all', { method: 'POST' }),
    onSuccess: () => {
      notify('All notifications marked read.', 'success');
      void qc.invalidateQueries({ queryKey: ['notifications-list'] });
      void qc.invalidateQueries({ queryKey: ['notifications-unread-count'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Failed to update notifications.', 'error'),
  });

  const savePrefs = useMutation({
    mutationFn: () =>
      apiRequest<NotificationPreferenceDto>('/api/v1/notifications/preferences', {
        method: 'PUT',
        body: JSON.stringify({
          inspectionAssignmentsEnabled: prefsForm.inspectionAssignmentsEnabled,
          actionAssignmentsEnabled: prefsForm.actionAssignmentsEnabled,
          escalationAlertsEnabled: prefsForm.escalationAlertsEnabled,
          announcementsEnabled: prefsForm.announcementsEnabled,
        }),
      }),
    onSuccess: () => {
      notify('Notification preferences saved.', 'success');
      setPrefsOpen(false);
      void qc.invalidateQueries({ queryKey: ['notification-preferences'] });
    },
    onError: (err) => notify(err instanceof Error ? err.message : 'Could not save preferences.', 'error'),
  });

  const unreadCount = listData?.unreadCount ?? unreadData?.unreadCount ?? 0;

  const handleOpenItem = (item: NotificationDto) => {
    if (!item.isRead) markRead.mutate(item.id);
    if (item.linkUrl && item.linkUrl.startsWith('/') && !item.linkUrl.startsWith('//')) {
      setOpen(false);
      navigate(item.linkUrl);
    }
  };

  return (
    <>
      <button
        type="button"
        className="btn btn-sm notif-bell-btn"
        aria-label={unreadCount > 0 ? `Notifications (${unreadCount} unread)` : 'Notifications'}
        title="Notifications"
        onClick={() => setOpen(true)}
      >
        <Bell size={14} aria-hidden="true" />
        {unreadCount > 0 && <span className="notif-badge mono">{unreadCount > 99 ? '99+' : unreadCount}</span>}
      </button>

      <ModalDialog
        open={open}
        onClose={() => setOpen(false)}
        title={`Notifications${unreadCount > 0 ? ` (${unreadCount} unread)` : ''}`}
        footer={
          <div style={{ display: 'flex', justifyContent: 'space-between', width: '100%', gap: 8, flexWrap: 'wrap' }}>
            <button
              type="button"
              className="btn btn-sm"
              onClick={() => {
                setOpen(false);
                setPrefsOpen(true);
              }}
            >
              <SlidersHorizontal size={13} aria-hidden="true" /> Preferences
            </button>
            <div style={{ display: 'flex', gap: 8 }}>
              {unreadCount > 0 && (
                <button type="button" className="btn btn-sm" disabled={markAllRead.isPending} onClick={() => markAllRead.mutate()}>
                  <CheckCheck size={13} aria-hidden="true" /> Mark All Read
                </button>
              )}
              <button type="button" className="btn btn-sm" onClick={() => setOpen(false)}>Close</button>
            </div>
          </div>
        }
      >
        {isLoading && <p style={{ fontSize: 12.5, color: 'var(--text-muted)' }}>Loading notifications...</p>}
        {!isLoading && (!listData || listData.items.length === 0) && (
          <p style={{ fontSize: 12.5, color: 'var(--text-muted)', margin: 0 }}>
            You are all caught up. Assignment alerts, escalations, and organization announcements appear here.
          </p>
        )}
        {!isLoading && listData && listData.items.length > 0 && (
          <div className="notif-list">
            {listData.items.map((n) => (
              <button
                key={n.id}
                type="button"
                className={`notif-item ${n.isRead ? 'read' : 'unread'}`}
                onClick={() => handleOpenItem(n)}
              >
                <div className="notif-item-head">
                  <span className="notif-item-title">{n.title}</span>
                  <span
                    className={`badge ${
                      n.severity === 'Critical' ? 'badge-critical'
                        : n.severity === 'Warning' ? 'badge-moderate'
                          : 'badge-info'
                    }`}
                  >
                    {n.severity}
                  </span>
                </div>
                <p className="notif-item-msg">{n.message}</p>
                <div className="notif-item-meta">
                  {formatDateTime(n.createdAt)} · {n.isRead ? 'Read' : 'Unread'}
                </div>
              </button>
            ))}
          </div>
        )}
      </ModalDialog>

      <ModalDialog
        open={prefsOpen}
        onClose={() => setPrefsOpen(false)}
        title="Notification Preferences"
        footer={
          <>
            <button type="button" className="btn" onClick={() => setPrefsOpen(false)}>Cancel</button>
            <button type="button" className="btn btn-primary" disabled={savePrefs.isPending} onClick={() => savePrefs.mutate()}>
              Save Preferences
            </button>
          </>
        }
      >
        <div style={{ display: 'flex', flexDirection: 'column', gap: 10 }}>
          <label className="notif-pref-row">
            <input
              type="checkbox"
              checked={prefsForm.inspectionAssignmentsEnabled}
              onChange={(e) => setPrefsForm((p) => ({ ...p, inspectionAssignmentsEnabled: e.target.checked }))}
            />
            <span>Inspection assignments, submissions, and review outcomes</span>
          </label>
          <label className="notif-pref-row">
            <input
              type="checkbox"
              checked={prefsForm.actionAssignmentsEnabled}
              onChange={(e) => setPrefsForm((p) => ({ ...p, actionAssignmentsEnabled: e.target.checked }))}
            />
            <span>Corrective action assignments, completions, and reopenings</span>
          </label>
          <label className="notif-pref-row">
            <input
              type="checkbox"
              checked={prefsForm.escalationAlertsEnabled}
              onChange={(e) => setPrefsForm((p) => ({ ...p, escalationAlertsEnabled: e.target.checked }))}
            />
            <span>Overdue escalation tier alerts</span>
          </label>
          <label className="notif-pref-row">
            <input
              type="checkbox"
              checked={prefsForm.announcementsEnabled}
              onChange={(e) => setPrefsForm((p) => ({ ...p, announcementsEnabled: e.target.checked }))}
            />
            <span>Administrator organization-wide announcements</span>
          </label>
        </div>
      </ModalDialog>
    </>
  );
}
