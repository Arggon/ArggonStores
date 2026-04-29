import { useQuery } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { Store } from '../components/marketplace/StoreCard';

export function useMyStore(storeId: string | null) {
  return useQuery<Store>({
    queryKey: ['my-store', storeId],
    queryFn: () => apiClient.get<Store>(`/stores/${storeId}`),
    enabled: !!storeId,
  });
}
