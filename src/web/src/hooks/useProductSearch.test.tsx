import { renderHook, waitFor } from '@testing-library/react';
import { useProductSearch } from './useProductSearch';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { apiClient } from '../services/api';

vi.mock('../services/api', () => ({
  apiClient: {
    get: vi.fn(),
  },
}));

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: false } },
});

const wrapper = ({ children }: { children: React.ReactNode }) => (
  <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
);

describe('useProductSearch', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    queryClient.clear();
  });

  it('skips query when searchTerm is empty', () => {
    renderHook(() => useProductSearch(''), { wrapper });
    expect(apiClient.get).not.toHaveBeenCalled();
  });

  it('debounces the search term and fetches data', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({ items: [{ id: 1, name: 'Milk' }] } as any);
    
    const { result, rerender } = renderHook((props) => useProductSearch(props.searchTerm), {
      initialProps: { searchTerm: 'mi' },
      wrapper,
    });

    rerender({ searchTerm: 'milk' });

    await waitFor(() => {
      expect(apiClient.get).toHaveBeenCalledWith('/products?search=milk');
      expect(result.current.products).toEqual([{ id: 1, name: 'Milk' }]);
    });
  });
});
