import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { renderHook, waitFor } from '@testing-library/react';
import React from 'react';

vi.mock('../services/api', () => ({
  apiClient: {
    get: vi.fn(),
    post: vi.fn(),
    put: vi.fn(),
    del: vi.fn(),
  },
}));

import { apiClient } from '../services/api';
import { useStoreInventory, useUpdateStoreInventory } from './useStoreInventory';

function createWrapper(queryClient: QueryClient) {
  return ({ children }: { children: React.ReactNode }) =>
    React.createElement(QueryClientProvider, { client: queryClient }, children);
}

const mockApiGet = vi.mocked(apiClient.get);
const mockApiPut = vi.mocked(apiClient.put);

describe('useStoreInventory', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('does not fetch when storeId is null', async () => {
    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const wrapper = createWrapper(queryClient);

    renderHook(() => useStoreInventory(null), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).not.toHaveBeenCalled();
    });
  });

  it('fetches inventory and products and merges them into store inventory items', async () => {
    mockApiGet
      .mockResolvedValueOnce([
        {
          productId: 'p1',
          productName: 'Milk',
          stock: 12,
          minStock: 4,
          updatedAt: '2024-01-02T10:00:00Z',
        },
      ])
      .mockResolvedValueOnce([
        {
          id: 'p1',
          barcode: '1234567890123',
          price: 9.99,
          unitPrice: 9.99,
          unitType: 'Unit',
          taxRate: 0.21,
          isActive: false,
          category: { name: 'Dairy' },
          categoryId: 'cat-1',
        },
      ]);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const wrapper = createWrapper(queryClient);

    const { result } = renderHook(() => useStoreInventory('store-1'), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).toHaveBeenCalledWith('/stores/store-1/inventory');
      expect(mockApiGet).toHaveBeenCalledWith('/stores/store-1/products');
    });

    await waitFor(() => {
      expect(result.current.data).toHaveLength(1);
    });

    expect(result.current.data?.[0]).toMatchObject({
      id: 'p1',
      name: 'Milk',
      barcode: '1234567890123',
      price: 9.99,
      unitPrice: 9.99,
      unitType: 'Unit',
      taxRate: 0.21,
      stock: 12,
      minStock: 4,
      updatedAt: '2024-01-02T10:00:00Z',
      isActive: false,
      category: { name: 'Dairy' },
      categoryId: 'cat-1',
    });
  });

  it('uses product defaults when inventory has no matching product', async () => {
    mockApiGet
      .mockResolvedValueOnce([
        {
          productId: 'missing',
          productName: 'Unknown Item',
          stock: 2,
          minStock: 1,
          updatedAt: '2024-01-02T10:00:00Z',
        },
      ])
      .mockResolvedValueOnce([]);

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const wrapper = createWrapper(queryClient);

    const { result } = renderHook(() => useStoreInventory('store-1'), { wrapper });

    await waitFor(() => {
      expect(result.current.data?.[0]).toBeDefined();
    });

    expect(result.current.data?.[0]).toMatchObject({
      id: 'missing',
      name: 'Unknown Item',
      barcode: null,
      unitType: 'Unit',
      taxRate: 0,
      isActive: true,
      category: { name: '—' },
    });
  });

  it('updates store inventory and invalidates related queries', async () => {
    mockApiPut.mockResolvedValue({});

    const queryClient = new QueryClient({
      defaultOptions: { queries: { retry: false } },
    });
    const invalidateQueriesSpy = vi.spyOn(queryClient, 'invalidateQueries');
    const wrapper = createWrapper(queryClient);

    const { result } = renderHook(() => useUpdateStoreInventory(), { wrapper });

    await result.current.mutateAsync({
      storeId: 'store-1',
      productId: 'p1',
      stock: 20,
      minStock: 5,
    });

    expect(mockApiPut).toHaveBeenCalledWith('/stores/store-1/inventory/p1', { stock: 20, minStock: 5 });
    expect(invalidateQueriesSpy).toHaveBeenCalledWith({ queryKey: ['store-inventory', 'store-1'] });
    expect(invalidateQueriesSpy).toHaveBeenCalledWith({ queryKey: ['dashboard', 'stats'] });
  });
});
