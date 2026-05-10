import { useMutation, useQuery } from '@tanstack/react-query';
import { publicApiClient, publicPostWithHeaders } from '../services/api';
import type { PaginatedResponse } from '../types/product';
import type {
  CreateOrUpdateCartRequest,
  CreateStoreOrderRequest,
  StorefrontCart,
  StorefrontOrder,
  StorefrontProduct,
} from '../types/storefront';

interface UseStorefrontProductsParams {
  search?: string;
  page?: number;
  pageSize?: number;
  categoryId?: string;
}

export function useStorefrontProducts(
  params: UseStorefrontProductsParams = {},
  subdomain?: string,
) {
  const query = new URLSearchParams();

  if (subdomain) query.set('subdomain', subdomain);
  if (params.search) query.set('search', params.search);
  if (params.page !== undefined) query.set('page', String(params.page));
  if (params.pageSize !== undefined) query.set('pageSize', String(params.pageSize));
  if (params.categoryId) query.set('categoryId', params.categoryId);

  const queryString = query.toString();
  const url = `/storefront/products${queryString ? `?${queryString}` : ''}`;

  return useQuery({
    queryKey: ['storefront-products', subdomain, params],
    queryFn: () => publicApiClient.get<PaginatedResponse<StorefrontProduct>>(url),
  });
}

export function useUpsertStorefrontCart(subdomain?: string) {
  return useMutation({
    mutationFn: (data: CreateOrUpdateCartRequest) => {
      const queryParams = subdomain ? `?subdomain=${subdomain}` : '';
      return publicApiClient.post<StorefrontCart>(`/storefront/carts${queryParams}`, data);
    },
  });
}

export function useCreateStorefrontOrder(subdomain?: string) {
  return useMutation({
    mutationFn: (data: CreateStoreOrderRequest) => {
      const queryParams = subdomain ? `?subdomain=${subdomain}` : '';
      return publicApiClient.post<StorefrontOrder>(`/storefront/orders${queryParams}`, data);
    },
  });
}

export function useGetStorefrontOrder(orderId: string, enabled = true) {
  return useQuery({
    queryKey: ['storefront-order', orderId],
    queryFn: () => publicApiClient.get<StorefrontOrder>(`/storefront/orders/${orderId}`),
    enabled: !!orderId && enabled,
  });
}

export function useCreateStorefrontOrderPaymentPreference() {
  return useMutation({
    mutationFn: ({ orderId, token }: { orderId: string; token: string }) => {
      if (!token) throw new Error('Order token is required');
      return publicPostWithHeaders<{ init_point: string; preference_id: string }>(
        `/storefront/orders/${orderId}/payment-preference`,
        {},
        { 'X-Order-Token': token }
      );
    },
  });
}
