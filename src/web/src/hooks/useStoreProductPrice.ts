import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../services/api';

export interface PriceHistoryItem {
  id: string;
  productId: string;
  storeId: string;
  price: number;
  changedAt: string;
  changedByUserName?: string | null;
}

export function useUpdateStoreProductPrice() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ storeId, productId, price }: { storeId: string; productId: string; price: number }) =>
      apiClient.put(`/stores/${storeId}/products/${productId}/price`, { price }),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['store-inventory', variables.storeId] });
      queryClient.invalidateQueries({ queryKey: ['products'] });
      queryClient.invalidateQueries({ queryKey: ['product', variables.productId] });
      queryClient.invalidateQueries({ queryKey: ['price-history', variables.storeId, variables.productId] });
    },
  });
}

export function usePriceHistory(storeId: string | null, productId: string | null) {
  return useQuery({
    queryKey: ['price-history', storeId, productId],
    queryFn: async () => {
      const response = await apiClient.get<PriceHistoryItem[]>(
        `/stores/${storeId}/products/${productId}/price-history`
      );
      return response;
    },
    enabled: !!storeId && !!productId,
  });
}
