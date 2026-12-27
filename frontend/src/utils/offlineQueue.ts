import type { InspectionItemResponse, RiskCategory } from '../types/api';

export interface QueuedChecklistUpdate {
  itemId: string;
  assetId?: string | null;
  category: RiskCategory;
  prompt: string;
  response: InspectionItemResponse;
  observationNotes: string;
  sortOrder: number;
  queuedAt: string;
  status?: 'pending' | 'conflict';
  conflictMessage?: string;
}

const DB_NAME = 'riskops_offline_db';
const STORE_NAME = 'checklist_queue';

export function legacyOfflineQueueKey(inspectionId: string, scopeKey = 'anon'): string {
  return `riskops.offline.inspection.${scopeKey}.${inspectionId}`;
}

function compositeKey(scopeKey: string, inspectionId: string): string {
  return `${scopeKey}::${inspectionId}`;
}

function openDb(): Promise<IDBDatabase | null> {
  if (typeof indexedDB === 'undefined') return Promise.resolve(null);
  return new Promise((resolve) => {
    try {
      const req = indexedDB.open(DB_NAME, 1);
      req.onupgradeneeded = () => {
        const db = req.result;
        if (!db.objectStoreNames.contains(STORE_NAME)) {
          db.createObjectStore(STORE_NAME);
        }
      };
      req.onsuccess = () => resolve(req.result);
      req.onerror = () => resolve(null);
    } catch {
      resolve(null);
    }
  });
}

function readLegacyLocalStorage(inspectionId: string, scopeKey: string): QueuedChecklistUpdate[] {
  try {
    const raw = localStorage.getItem(legacyOfflineQueueKey(inspectionId, scopeKey));
    if (!raw) return [];
    const parsed = JSON.parse(raw);
    return Array.isArray(parsed) ? parsed : [];
  } catch {
    return [];
  }
}

export async function readOfflineQueueAsync(inspectionId?: string, scopeKey = 'anon'): Promise<QueuedChecklistUpdate[]> {
  if (!inspectionId) return [];
  const legacy = readLegacyLocalStorage(inspectionId, scopeKey);
  const db = await openDb();
  if (!db) return legacy;

  const key = compositeKey(scopeKey, inspectionId);
  const existing = await new Promise<QueuedChecklistUpdate[]>((resolve) => {
    try {
      const tx = db.transaction(STORE_NAME, 'readonly');
      const req = tx.objectStore(STORE_NAME).get(key);
      req.onsuccess = () => resolve(Array.isArray(req.result) ? req.result : []);
      req.onerror = () => resolve([]);
    } catch {
      resolve([]);
    }
  });

  if (legacy.length > 0) {
    const merged = [...existing];
    for (const item of legacy) {
      if (!merged.some((m) => m.itemId === item.itemId)) {
        merged.push(item);
      }
    }
    await writeOfflineQueueAsync(inspectionId, merged, scopeKey);
    try {
      localStorage.removeItem(legacyOfflineQueueKey(inspectionId, scopeKey));
    } catch {
      // Ignore storage errors
    }
    return merged;
  }

  return existing;
}

export async function writeOfflineQueueAsync(
  inspectionId: string,
  queue: QueuedChecklistUpdate[],
  scopeKey = 'anon',
): Promise<void> {
  const db = await openDb();
  if (!db) {
    try {
      if (queue.length === 0) {
        localStorage.removeItem(legacyOfflineQueueKey(inspectionId, scopeKey));
      } else {
        localStorage.setItem(legacyOfflineQueueKey(inspectionId, scopeKey), JSON.stringify(queue));
      }
    } catch {
      // Ignore storage quota errors
    }
    return;
  }

  const key = compositeKey(scopeKey, inspectionId);
  await new Promise<void>((resolve) => {
    try {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      const store = tx.objectStore(STORE_NAME);
      if (queue.length === 0) {
        store.delete(key);
      } else {
        store.put(queue, key);
      }
      tx.oncomplete = () => resolve();
      tx.onerror = () => resolve();
    } catch {
      resolve();
    }
  });
}

export async function purgeOfflineQueuesForLogoutAsync(): Promise<void> {
  try {
    for (let i = localStorage.length - 1; i >= 0; i--) {
      const k = localStorage.key(i);
      if (k && k.startsWith('riskops.offline.inspection.')) {
        localStorage.removeItem(k);
      }
    }
  } catch {
    // Ignore storage errors
  }

  const db = await openDb();
  if (!db) return;
  await new Promise<void>((resolve) => {
    try {
      const tx = db.transaction(STORE_NAME, 'readwrite');
      tx.objectStore(STORE_NAME).clear();
      tx.oncomplete = () => resolve();
      tx.onerror = () => resolve();
    } catch {
      resolve();
    }
  });
}
