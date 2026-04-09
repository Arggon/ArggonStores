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
import { useCategories, useCreateCategory } from './useCategories';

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

describe('useCategories', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('fetches /categories and returns data', async () => {
    mockApiGet.mockResolvedValue([
      { id: 'c1', name: 'Dairy', parentCategoryId: null, parentName: null, productCount: 3 },
    ]);

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCategories(), { wrapper });

    await waitFor(() => {
      expect(result.current.data).toBeDefined();
    });

    expect(mockApiGet).toHaveBeenCalledWith('/categories');
  });

  it('returns the categories data from the API', async () => {
    const categories = [
      { id: 'c1', name: 'Dairy', parentCategoryId: null, parentName: null, productCount: 3 },
      { id: 'c2', name: 'Bakery', parentCategoryId: null, parentName: null, productCount: 5 },
    ];
    mockApiGet.mockResolvedValue(categories);

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCategories(), { wrapper });

    await waitFor(() => {
      expect(result.current.data).toHaveLength(2);
    });

    expect(result.current.data?.[0].name).toBe('Dairy');
  });

  it('calls POST /categories with useCreateCategory mutateAsync', async () => {
    mockApiPost.mockResolvedValue({
      id: 'c2',
      name: 'Snacks',
      parentCategoryId: null,
      parentName: null,
      productCount: 0,
    });

    const wrapper = createWrapper();
    const { result } = renderHook(() => useCreateCategory(), { wrapper });

    await result.current.mutateAsync({ name: 'Snacks', parentCategoryId: null });

    expect(mockApiPost).toHaveBeenCalledWith('/categories', { name: 'Snacks', parentCategoryId: null });
  });
});
