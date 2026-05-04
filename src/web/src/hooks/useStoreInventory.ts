import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { apiClient } from '../services/api';
import type { ProductDto } from '../types/product';

interface StoreInventoryResponseItem {
  productId: string;
  productName: string;
  stock: number;
  minStock: number;
  updatedAt: string;
}

interface StoreProductItem extends ProductDto {
  categoryId?: string;
}

export interface StoreInventoryItem extends Omit<ProductDto, 'id' | 'name' | 'stock'> {
  id: string;
  name: string;
  stock: number;
  minStock: number;
  updatedAt: string;
  categoryId?: string;
}

export function useStoreInventory(storeId: string | null) {
  return useQuery({
    queryKey: ['store-inventory', storeId],
    queryFn: async () => {
      const [inventory, products] = await Promise.all([
        apiClient.get<StoreInventoryResponseItem[]>(`/stores/${storeId}/inventory`),
        apiClient.get<StoreProductItem[]>(`/stores/${storeId}/products`),
      ]);

      const productMap = new Map(products.map(product => [String(product.id), product]));

      return inventory.map((item): StoreInventoryItem => {
        const product = productMap.get(item.productId);

        return {
          id: item.productId,
          name: item.productName,
          barcode: product?.barcode ?? null,
          price: product?.price,
          basePrice: product?.basePrice,
          unitPrice: product?.unitPrice,
          unitType: product?.unitType ?? 'Unit',
          taxRate: product?.taxRate ?? 0,
          stock: item.stock,
          minStock: item.minStock,
          updatedAt: item.updatedAt,
          isActive: product?.isActive ?? true,
          category: product?.category ?? { name: '—' },
          categoryId: product?.categoryId,
        };
      });
    },
    enabled: !!storeId,
  });
}

export function useUpdateStoreInventory() {
  const queryClient = useQueryClient();
  return useMutation({
    mutationFn: ({ storeId, productId, stock, minStock }: { storeId: string; productId: string; stock: number; minStock: number }) =>
      apiClient.put(`/stores/${storeId}/inventory/${productId}`, { stock, minStock }),
    onSuccess: (_data, variables) => {
      queryClient.invalidateQueries({ queryKey: ['store-inventory', variables.storeId] });
      queryClient.invalidateQueries({ queryKey: ['dashboard', 'stats'] });
    },
  });
}
