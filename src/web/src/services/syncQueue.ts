import { openDB } from 'idb';

import type { CreateSaleRequest } from '../types/sale';

export const syncQueueStatuses = {
  pending: 'PENDING',
  inFlight: 'IN_FLIGHT',
  synced: 'SYNCED',
  error: 'ERROR',
} as const;

export type SyncQueueStatus = typeof syncQueueStatuses[keyof typeof syncQueueStatuses];

export interface PendingSaleRecord {
  id: string;
  sale: CreateSaleRequest;
  status: SyncQueueStatus;
  createdAt: number;
  error?: string;
}

const DB_NAME = 'arggon-pos-sync';
const STORE_NAME = 'pendingSales';
const DB_VERSION = 1;

const dbPromise = openDB(DB_NAME, DB_VERSION, {
  upgrade(db) {
    if (!db.objectStoreNames.contains(STORE_NAME)) {
      db.createObjectStore(STORE_NAME, { keyPath: 'id' });
    }
  },
});

let crashRecoveryPromise: Promise<void> | null = null;

async function ensureCrashRecovery() {
  if (!crashRecoveryPromise) {
    crashRecoveryPromise = resetInFlightToPending().catch((error: unknown) => {
      crashRecoveryPromise = null;
      throw error;
    });
  }

  await crashRecoveryPromise;
}

async function getDb() {
  await ensureCrashRecovery();
  return dbPromise;
}

function createQueuedSaleRecord(sale: CreateSaleRequest): PendingSaleRecord {
  return {
    id: crypto.randomUUID(),
    sale,
    status: syncQueueStatuses.pending,
    createdAt: Date.now(),
  };
}

async function updateRecord(id: string, updater: (record: PendingSaleRecord) => PendingSaleRecord) {
  const db = await getDb();
  const record = await db.get(STORE_NAME, id) as PendingSaleRecord | undefined;

  if (!record) {
    throw new Error(`Queued sale ${id} not found`);
  }

  await db.put(STORE_NAME, updater(record));
}

export async function enqueue(sale: CreateSaleRequest): Promise<string> {
  const db = await getDb();
  const record = createQueuedSaleRecord(sale);
  await db.put(STORE_NAME, record);
  return record.id;
}

export async function getById(id: string): Promise<PendingSaleRecord | undefined> {
  const db = await getDb();
  return db.get(STORE_NAME, id) as Promise<PendingSaleRecord | undefined>;
}

export async function markInFlight(id: string) {
  await updateRecord(id, (record) => ({
    ...record,
    status: syncQueueStatuses.inFlight,
    error: undefined,
  }));
}

export async function markPending(id: string) {
  await updateRecord(id, (record) => ({
    ...record,
    status: syncQueueStatuses.pending,
    error: undefined,
  }));
}

export async function markSynced(id: string) {
  await updateRecord(id, (record) => ({
    ...record,
    status: syncQueueStatuses.synced,
    error: undefined,
  }));
}

export async function markError(id: string, error: string) {
  await updateRecord(id, (record) => ({
    ...record,
    status: syncQueueStatuses.error,
    error,
  }));
}

export async function getPendingCount(): Promise<number> {
  const db = await getDb();
  const allRecords = await db.getAll(STORE_NAME) as PendingSaleRecord[];
  return allRecords.filter((record) => record.status === syncQueueStatuses.pending).length;
}

export async function getAllPending(): Promise<PendingSaleRecord[]> {
  const db = await getDb();
  const allRecords = await db.getAll(STORE_NAME) as PendingSaleRecord[];

  return allRecords
    .filter((record) => record.status === syncQueueStatuses.pending)
    .sort((left, right) => left.createdAt - right.createdAt);
}

export async function resetInFlightToPending() {
  const db = await dbPromise;
  const records = await db.getAll(STORE_NAME) as PendingSaleRecord[];

  await Promise.all(
    records
      .filter((record) => record.status === syncQueueStatuses.inFlight)
      .map((record) => db.put(STORE_NAME, { ...record, status: syncQueueStatuses.pending, error: undefined })),
  );
}
