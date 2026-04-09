import { renderHook, waitFor } from '@testing-library/react';
import React from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';

vi.mock('../services/api', () => ({
  apiClient: {
    get: vi.fn(),
    post: vi.fn(),
    put: vi.fn(),
    del: vi.fn(),
  },
}));

import { apiClient } from '../services/api';
import { useProducts, useCreateProduct } from './useProducts';

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return ({ children }: { children: React.ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
}

const mockApiGet = vi.mocked(apiClient.get);
const mockApiPost = vi.mocked(apiClient.post);

describe('useProducts', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('calls /products with search and page params', async () => {
    mockApiGet.mockResolvedValue({
      items: [],
      totalCount: 0,
      totalPages: 1,
      page: 2,
      pageSize: 20,
    });

    const wrapper = createWrapper();
    renderHook(() => useProducts({ search: 'milk', page: 2 }), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).toHaveBeenCalledWith(
        expect.stringContaining('search=milk')
      );
    });

    const calledUrl = mockApiGet.mock.calls[0][0] as string;
    expect(calledUrl).toContain('page=2');
  });

  it('calls /products with no query string when no params', async () => {
    mockApiGet.mockResolvedValue({
      items: [],
      totalCount: 0,
      totalPages: 1,
      page: 1,
      pageSize: 20,
    });

    const wrapper = createWrapper();
    renderHook(() => useProducts(), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).toHaveBeenCalledWith('/products');
    });
  });

  it('calls /products with categoryId param', async () => {
    mockApiGet.mockResolvedValue({
      items: [],
      totalCount: 0,
      totalPages: 1,
      page: 1,
      pageSize: 20,
    });

    const wrapper = createWrapper();
    renderHook(() => useProducts({ categoryId: 'cat-123' }), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).toHaveBeenCalledWith(
        expect.stringContaining('categoryId=cat-123')
      );
    });
  });

  it('calls POST /products on useCreateProduct mutateAsync', async () => {
    mockApiPost.mockResolvedValue({
      id: 'p1',
      name: 'Test Product',
      barcode: '12345',
      price: 9.99,
      description: null,
      unitType: 'Unit',
      taxRate: 0.07,
      categoryId: 'cat1',
      categoryName: 'Dairy',
      stock: 5,
      isActive: true,
      createdAt: '2024-01-01',
      updatedAt: '2024-01-01',
    });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCreateProduct(), { wrapper });

    await result.current.mutateAsync({
      barcode: '12345',
      name: 'Test Product',
      description: null,
      price: 9.99,
      unitType: 'Unit',
      taxRate: 0.07,
      categoryId: 'cat1',
      stock: 5,
    });

    expect(mockApiPost).toHaveBeenCalledWith('/products', expect.objectContaining({ name: 'Test Product' }));
  });
});
