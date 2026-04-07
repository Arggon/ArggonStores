import { act, renderHook, waitFor } from '@testing-library/react';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

import { useSyncQueue } from './useSyncQueue';

const getAllPending = vi.fn();
const getPendingCount = vi.fn();
const enqueue = vi.fn();
const markError = vi.fn();
const markInFlight = vi.fn();
const markPending = vi.fn();
const markSynced = vi.fn();
const mockPost = vi.fn();

let mockIsOnline = true;

vi.mock('../services/syncQueue', () => ({
  enqueue: (...args: unknown[]) => enqueue(...args),
  getAllPending: (...args: unknown[]) => getAllPending(...args),
  getPendingCount: (...args: unknown[]) => getPendingCount(...args),
  markError: (...args: unknown[]) => markError(...args),
  markInFlight: (...args: unknown[]) => markInFlight(...args),
  markPending: (...args: unknown[]) => markPending(...args),
  markSynced: (...args: unknown[]) => markSynced(...args),
}));

vi.mock('../services/api', () => ({
  ApiError: class extends Error {
    status: number;

    constructor(status: number, message: string) {
      super(message);
      this.status = status;
    }
  },
  apiClient: {
    post: (...args: unknown[]) => mockPost(...args),
  },
}));

vi.mock('./useOnlineStatus', () => ({
  useOnlineStatus: () => ({ isOnline: mockIsOnline }),
}));

describe('useSyncQueue', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    vi.useRealTimers();
    mockIsOnline = true;
    getAllPending.mockResolvedValue([]);
    getPendingCount.mockResolvedValue(0);
  });

  afterEach(() => {
    vi.useRealTimers();
  });

  it('processes pending sales sequentially when online', async () => {
    getAllPending.mockResolvedValue([
      {
        id: 'queue-1',
        sale: { externalId: 'sale-1', cashTendered: 10, items: [] },
        status: 'PENDING',
        createdAt: 1,
      },
      {
        id: 'queue-2',
        sale: { externalId: 'sale-2', cashTendered: 20, items: [] },
        status: 'PENDING',
        createdAt: 2,
      },
    ]);
    mockPost.mockResolvedValue({ ok: true });

    const { result } = renderHook(() => useSyncQueue());

    await waitFor(() => {
      expect(markInFlight).toHaveBeenNthCalledWith(1, 'queue-1');
      expect(mockPost).toHaveBeenNthCalledWith(1, '/sales', { externalId: 'sale-1', cashTendered: 10, items: [] });
      expect(markSynced).toHaveBeenNthCalledWith(1, 'queue-1');
      expect(markInFlight).toHaveBeenNthCalledWith(2, 'queue-2');
      expect(mockPost).toHaveBeenNthCalledWith(2, '/sales', { externalId: 'sale-2', cashTendered: 20, items: [] });
      expect(markSynced).toHaveBeenNthCalledWith(2, 'queue-2');
    });

    expect(result.current.isSyncing).toBe(false);
  });

  it('handles duplicate, validation, server, and network failures correctly', async () => {
    getAllPending.mockResolvedValue([
      { id: 'duplicate', sale: { externalId: 'dup', cashTendered: 10, items: [] }, status: 'PENDING', createdAt: 1 },
      { id: 'bad', sale: { externalId: 'bad', cashTendered: 10, items: [] }, status: 'PENDING', createdAt: 2 },
      { id: 'server', sale: { externalId: 'server', cashTendered: 10, items: [] }, status: 'PENDING', createdAt: 3 },
      { id: 'network', sale: { externalId: 'network', cashTendered: 10, items: [] }, status: 'PENDING', createdAt: 4 },
    ]);

    mockPost
      .mockRejectedValueOnce(new Error('409 duplicate'))
      .mockRejectedValueOnce(new Error('400 invalid payload'))
      .mockRejectedValueOnce(new Error('500 unavailable'))
      .mockRejectedValueOnce(new TypeError('Failed to fetch'));

    const { result } = renderHook(() => useSyncQueue());

    await waitFor(() => {
      expect(markSynced).toHaveBeenCalledWith('duplicate');
      expect(markError).toHaveBeenCalledWith('bad', '400 invalid payload');
      expect(markPending).toHaveBeenCalledWith('server');
      expect(markPending).toHaveBeenCalledWith('network');
    });

    expect(result.current.lastSyncError).toBe('400 invalid payload');
  });

  it('enqueues and immediately tries to sync when online', async () => {
    enqueue.mockResolvedValue('queued-id');
    getAllPending.mockResolvedValue([
      {
        id: 'queued-id',
        sale: { externalId: 'sale-1', cashTendered: 12, items: [{ productId: '1', quantity: 1 }] },
        status: 'PENDING',
        createdAt: 1,
      },
    ]);
    mockPost.mockResolvedValue({ ok: true });

    const { result } = renderHook(() => useSyncQueue());

    await act(async () => {
      await result.current.enqueueAndTrySync({
        externalId: 'sale-1',
        cashTendered: 12,
        items: [{ productId: '1', quantity: 1 }],
      });
    });

    expect(enqueue).toHaveBeenCalledWith({
      externalId: 'sale-1',
      cashTendered: 12,
      items: [{ productId: '1', quantity: 1 }],
    });

    await waitFor(() => {
      expect(markSynced).toHaveBeenCalledWith('queued-id');
    });
  });

  it('does not process the queue while offline until connectivity returns', async () => {
    mockIsOnline = false;

    const { rerender } = renderHook(() => useSyncQueue());

    expect(getAllPending).not.toHaveBeenCalled();

    mockIsOnline = true;
    getAllPending.mockResolvedValue([]);
    rerender();

    await waitFor(() => {
      expect(getAllPending).toHaveBeenCalled();
    });
  });

});
