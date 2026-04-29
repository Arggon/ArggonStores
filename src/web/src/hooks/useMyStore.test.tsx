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
import { useMyStore } from './useMyStore';

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return ({ children }: { children: React.ReactNode }) => (
    <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
  );
}

const mockApiGet = vi.mocked(apiClient.get);

describe('useMyStore', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('does not call apiClient.get when storeId is null', async () => {
    const wrapper = createWrapper();
    renderHook(() => useMyStore(null), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).not.toHaveBeenCalled();
    });
  });

  it('calls apiClient.get with /stores/{storeId} and returns store data including subdomain when storeId is provided', async () => {
    const mockStore = {
      id: 'store-1',
      name: 'Test Store',
      subdomain: 'test-store',
      address: '123 Main St',
      isActive: true,
    };

    mockApiGet.mockResolvedValue(mockStore);

    const wrapper = createWrapper();
    const { result } = renderHook(() => useMyStore('store-1'), { wrapper });

    await waitFor(() => {
      expect(mockApiGet).toHaveBeenCalledWith('/stores/store-1');
    });

    await waitFor(() => {
      expect(result.current.data).toEqual(mockStore);
    });

    expect(result.current.data?.subdomain).toBe('test-store');
  });

  it('reflects error state when API errors', async () => {
    mockApiGet.mockRejectedValue(new Error('API Error'));

    const wrapper = createWrapper();
    const { result } = renderHook(() => useMyStore('store-1'), { wrapper });

    await waitFor(() => {
      expect(result.current.isError).toBe(true);
    });

    expect(result.current.error).toBeDefined();
  });
});
