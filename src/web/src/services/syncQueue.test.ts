import { beforeEach, describe, expect, it, vi } from 'vitest';

type QueueRecord = {
  id: string;
  sale: {
    externalId: string;
    cashTendered: number;
    items: Array<{ productId: string; quantity: number }>;
  };
  status: 'PENDING' | 'IN_FLIGHT' | 'SYNCED' | 'ERROR';
  createdAt: number;
  error?: string;
};

let storeRecords: QueueRecord[] = [];

vi.mock('idb', () => ({
  openDB: vi.fn(async () => ({
    put: async (_storeName: string, value: QueueRecord) => {
      const index = storeRecords.findIndex((record) => record.id === value.id);
      if (index >= 0) {
        storeRecords[index] = value;
        return value.id;
      }

      storeRecords.push(value);
      return value.id;
    },
    get: async (_storeName: string, id: string) => storeRecords.find((record) => record.id === id),
    getAll: async () => [...storeRecords],
    count: async (_storeName: string) => storeRecords.filter((record) => record.status === 'PENDING').length,
    createObjectStore: vi.fn(),
  })),
}));

describe('syncQueue service', () => {
  beforeEach(() => {
    vi.resetModules();
    vi.clearAllMocks();
    storeRecords = [];
  });

  it('enqueues sales as pending and returns FIFO pending items', async () => {
    const { enqueue, getAllPending, getPendingCount } = await import('./syncQueue');

    const firstId = await enqueue({
      externalId: 'sale-1',
      cashTendered: 10,
      items: [{ productId: '1', quantity: 1 }],
    });

    const secondId = await enqueue({
      externalId: 'sale-2',
      cashTendered: 20,
      items: [{ productId: '2', quantity: 2 }],
    });

    const pending = await getAllPending();

    expect(pending.map((record) => record.id)).toEqual([firstId, secondId]);
    expect(pending.every((record) => record.status === 'PENDING')).toBe(true);
    expect(await getPendingCount()).toBe(2);
  });

  it('updates item status through sync lifecycle', async () => {
    const { enqueue, getById, markError, markInFlight, markPending, markSynced } = await import('./syncQueue');

    const id = await enqueue({
      externalId: 'sale-1',
      cashTendered: 10,
      items: [{ productId: '1', quantity: 1 }],
    });

    await markInFlight(id);
    expect((await getById(id))?.status).toBe('IN_FLIGHT');

    await markPending(id);
    expect((await getById(id))?.status).toBe('PENDING');

    await markError(id, 'Bad request');
    expect(await getById(id)).toMatchObject({ status: 'ERROR', error: 'Bad request' });

    await markSynced(id);
    expect((await getById(id))?.status).toBe('SYNCED');
  });

  it('resets in-flight items to pending on startup', async () => {
    storeRecords = [
      {
        id: 'queued-1',
        sale: {
          externalId: 'sale-1',
          cashTendered: 10,
          items: [{ productId: '1', quantity: 1 }],
        },
        status: 'IN_FLIGHT',
        createdAt: 1,
      },
      {
        id: 'queued-2',
        sale: {
          externalId: 'sale-2',
          cashTendered: 20,
          items: [{ productId: '2', quantity: 2 }],
        },
        status: 'ERROR',
        createdAt: 2,
        error: 'Validation failed',
      },
    ];

    const { getAllPending, getById } = await import('./syncQueue');

    const pending = await getAllPending();

    expect(pending).toHaveLength(1);
    expect(pending[0]?.id).toBe('queued-1');
    expect((await getById('queued-1'))?.status).toBe('PENDING');
    expect((await getById('queued-2'))?.status).toBe('ERROR');
  });
});
