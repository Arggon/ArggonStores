import { useQuery } from '@tanstack/react-query'
import { apiClient } from '../services/api'
import type { DashboardStats } from '../types/dashboard'

export function useDashboardStats() {
  return useQuery<DashboardStats>({
    queryKey: ['dashboard', 'stats'],
    queryFn: () => apiClient.get<DashboardStats>('/dashboard/stats'),
    staleTime: 30 * 1000,
    refetchInterval: 60 * 1000,
  })
}
