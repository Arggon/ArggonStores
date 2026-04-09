import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { PaginatedResponse } from '../types/product';
import type { Sale, SalesStats } from '../types/sale';

interface UseSalesParams {
  search?: string;
  page?: number;
  pageSize?: number;
  fromDate?: string;
  toDate?: string;
}

export function useSales(params: UseSalesParams = {}) {
  const query = new URLSearchParams();
  if (params.search) query.set('search', params.search);
  if (params.page !== undefined) query.set('page', String(params.page));
  if (params.pageSize !== undefined) query.set('pageSize', String(params.pageSize));
  if (params.fromDate) query.set('fromDate', params.fromDate);
  if (params.toDate) query.set('toDate', params.toDate);
  const queryString = query.toString();
  const url = `/sales${queryString ? `?${queryString}` : ''}`;

  return useQuery({
    queryKey: ['sales', params],
    queryFn: () => apiClient.get<PaginatedResponse<Sale>>(url),
  });
}

export function useSalesStats() {
  return useQuery({
    queryKey: ['salesStats'],
    queryFn: () => apiClient.get<SalesStats>('/sales/stats'),
  });
}
