import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { Sale } from '../types/sale';

export function useSaleByExternalId(externalId: string) {
  const { data, isLoading, error } = useQuery<Sale, Error>({
    queryKey: ['sale', externalId],
    queryFn: async () => {
      return apiClient.get<Sale>(`/sales/by-external-id/${externalId}`);
    },
    enabled: !!externalId,
  });

  return {
    data,
    isLoading,
    error: error ?? null,
  };
}
