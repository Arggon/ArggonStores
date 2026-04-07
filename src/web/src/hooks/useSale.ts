import { useMutation } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { CreateSaleRequest, CreateSaleResponse } from '../types/sale';

export function useSale() {
  const { mutateAsync: createSale, isPending, error } = useMutation({
    mutationFn: async (request: CreateSaleRequest) => {
      return apiClient.post<CreateSaleResponse>('/sales', request);
    },
  });

  return { createSale, isPending, error };
}
