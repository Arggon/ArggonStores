import { describe, it, expect, vi } from 'vitest';
import { renderHook, act } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { useSale } from './useSale';
import { apiClient } from '../services/api';

vi.mock('../services/api', () => ({
  apiClient: {
    post: vi.fn(),
  },
}));

describe('useSale', () => {
  it('should call apiClient.post on createSale', async () => {
    const queryClient = new QueryClient();
    const wrapper = ({ children }: { children: React.ReactNode }) => (
      <QueryClientProvider client={queryClient}>{children}</QueryClientProvider>
    );

    const { result } = renderHook(() => useSale(), { wrapper });

    const mockResponse = { id: '1', externalId: '2', receiptNumber: '3', total: 10, change: 0 };
    vi.mocked(apiClient.post).mockResolvedValue(mockResponse);

    let res;
    await act(async () => {
      res = await result.current.createSale({ externalId: 'ext', cashierId: 'cashier', cashTendered: 10, items: [] });
    });

    expect(apiClient.post).toHaveBeenCalledWith('/sales', { externalId: 'ext', cashierId: 'cashier', cashTendered: 10, items: [] });
    expect(res).toEqual(mockResponse);
  });
});