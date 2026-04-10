import { renderHook, waitFor } from '@testing-library/react'
import { QueryClient, QueryClientProvider } from '@tanstack/react-query'
import React from 'react'
import { useDashboardStats } from '../hooks/useDashboardStats'
import type { DashboardStats } from '../types/dashboard'

vi.mock('../services/api', () => ({
  apiClient: {
    get: vi.fn(),
  },
}))

import { apiClient } from '../services/api'

const mockStats: DashboardStats = {
  totalSkuCount: 10,
  inventoryValue: 5000,
  lowStockCount: 1,
  outOfStockCount: 0,
  criticalStockAlerts: [],
  recentMovements: [],
  stockByCategory: [],
  turnoverRate: 2.0,
  turnoverRateChange: 0.1,
}

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  })
  return ({ children }: { children: React.ReactNode }) => (
    React.createElement(QueryClientProvider, { client: queryClient }, children)
  )
}

describe('useDashboardStats', () => {
  it('calls the correct endpoint /dashboard/stats', async () => {
    vi.mocked(apiClient.get).mockResolvedValueOnce(mockStats)
    const wrapper = createWrapper()
    const { result } = renderHook(() => useDashboardStats(), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))

    expect(apiClient.get).toHaveBeenCalledWith('/dashboard/stats')
  })

  it('returns data with correct types after successful fetch', async () => {
    vi.mocked(apiClient.get).mockResolvedValueOnce(mockStats)
    const wrapper = createWrapper()
    const { result } = renderHook(() => useDashboardStats(), { wrapper })

    await waitFor(() => expect(result.current.isSuccess).toBe(true))

    expect(typeof result.current.data?.totalSkuCount).toBe('number')
    expect(result.current.data?.totalSkuCount).toBe(10)
  })
})
