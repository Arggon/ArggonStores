import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { PaginatedResponse } from '../types/product';
import type { StorefrontOrder, EcommerceOrderStatus } from '../types/storefront';

interface UseOrdersParams {
  status?: EcommerceOrderStatus;
  page?: number;
  pageSize?: number;
  storeId?: string | null;
}

export function useOrders(params: UseOrdersParams = {}) {
  const query = new URLSearchParams();
  if (params.status) query.set('status', params.status);
  if (params.page !== undefined) query.set('page', String(params.page));
  if (params.pageSize !== undefined) query.set('pageSize', String(params.pageSize));
  if (params.storeId) query.set('storeId', params.storeId);
  const queryString = query.toString();
  const url = `/storefront/orders${queryString ? `?${queryString}` : ''}`;

  return useQuery({
    queryKey: ['orders', params],
    queryFn: () => apiClient.get<PaginatedResponse<StorefrontOrder>>(url),
    enabled: params.storeId !== null,
  });
}

export function useOrderDetail(id: string) {
  return useQuery({
    queryKey: ['order', id],
    queryFn: () => apiClient.get<StorefrontOrder>(`/storefront/orders/${id}`),
    enabled: !!id,
  });
}

export function useUpdateOrderStatus() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, status }: { id: string; status: string }) =>
      apiClient.put<StorefrontOrder>(`/storefront/orders/${id}/status`, { status }),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['orders'] });
      queryClient.invalidateQueries({ queryKey: ['order', variables.id] });
    },
  });
}