import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { PaginatedResponse, ProductDto } from '../types/product';
import type { CreateProductRequest, ProductDetailDto, UpdateProductRequest } from '../types/inventory';

interface UseProductsParams {
  search?: string;
  categoryId?: string;
  page?: number;
  pageSize?: number;
  includeInactive?: boolean;
  storeId?: string | null;
}

export function useProducts(params: UseProductsParams = {}) {
  const query = new URLSearchParams();
  if (params.search) query.set('search', params.search);
  if (params.categoryId) query.set('categoryId', params.categoryId);
  if (params.page !== undefined) query.set('page', String(params.page));
  if (params.pageSize !== undefined) query.set('pageSize', String(params.pageSize));
  if (params.includeInactive) query.set('includeInactive', 'true');
  if (params.storeId) query.set('storeId', params.storeId);
  const queryString = query.toString();
  const url = `/products${queryString ? `?${queryString}` : ''}`;

  return useQuery({
    queryKey: ['products', params],
    queryFn: () => apiClient.get<PaginatedResponse<ProductDto>>(url),
    enabled: params.storeId !== null,
  });
}

export function useProductDetail(id: string | null) {
  return useQuery({
    queryKey: ['product', id],
    queryFn: () => apiClient.get<ProductDetailDto>(`/products/${id}`),
    enabled: !!id,
  });
}

export function useCreateProduct() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (data: CreateProductRequest) => apiClient.post<ProductDetailDto>('/products', data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['products'] });
    },
  });
}

export function useUpdateProduct() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ id, data }: { id: string; data: UpdateProductRequest }) =>
      apiClient.put<ProductDetailDto>(`/products/${id}`, data),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['products'] });
      queryClient.invalidateQueries({ queryKey: ['product', variables.id] });
    },
  });
}

export function useDeleteProduct() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: (id: string) => apiClient.del(`/products/${id}`),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['products'] });
    },
  });
}
