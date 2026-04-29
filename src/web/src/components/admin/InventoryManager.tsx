import { useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { apiClient } from '../../services/api';

interface InventoryItem {
  productId: string;
  productName: string;
  stock: number;
  minStock: number;
  updatedAt: string;
}

interface UpdateInventoryRequest {
  stock: number;
  minStock: number;
}

interface InventoryManagerProps {
  storeId: string;
}

export function InventoryManager({ storeId }: InventoryManagerProps) {
  const [inventory, setInventory] = useState<Map<string, InventoryItem>>(new Map());
  const [message, setMessage] = useState<{ type: 'success' | 'error'; text: string } | null>(null);
  const [savedMessage, setSavedMessage] = useState<string | null>(null);

  const { data, isLoading } = useQuery({
    queryKey: ['store-inventory', storeId],
    queryFn: () => apiClient.get<InventoryItem[]>(`/stores/${storeId}/inventory`),
  });

  useEffect(() => {
    if (data) {
      const map = new Map<string, InventoryItem>();
      data.forEach((item) => {
        map.set(item.productId, item);
      });
      setInventory(map);
    }
  }, [data]);

  const updateMutation = useMutation({
    mutationFn: ({ productId, request }: { productId: string; request: UpdateInventoryRequest }) =>
      apiClient.put<InventoryItem>(`/stores/${storeId}/inventory/${productId}`, request),
    onSuccess: (updatedItem) => {
      setInventory(prev => {
        const next = new Map(prev);
        next.set(updatedItem.productId, updatedItem);
        return next;
      });
      setSavedMessage(`Guardado: ${updatedItem.productName}`);
      setTimeout(() => setSavedMessage(null), 2000);
    },
    onError: (error: Error) => {
      setMessage({ type: 'error', text: error.message });
      setTimeout(() => setMessage(null), 3000);
    },
  });

  const handleStockChange = (productId: string, field: 'stock' | 'minStock', value: string) => {
    const numValue = parseInt(value, 10) || 0;
    setInventory(prev => {
      const item = prev.get(productId);
      if (!item) return prev;
      const next = new Map(prev);
      next.set(productId, { ...item, [field]: numValue });
      return next;
    });
  };

  const handleSave = (productId: string) => {
    const item = inventory.get(productId);
    if (!item) return;
    setMessage(null);
    updateMutation.mutate({
      productId,
      request: { stock: item.stock, minStock: item.minStock },
    });
  };

  return (
    <div id="admin-inventory-manager" className="flex flex-col gap-6 p-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold font-headline text-on-surface">
            Inventario de Tienda
          </h1>
          <p className="text-sm text-on-surface-variant mt-0.5">
            Gestiona el stock de productos en tu tienda
          </p>
        </div>
      </div>

      {(message || savedMessage) && (
        <div
          className={`p-4 rounded-lg text-sm ${
            message?.type === 'error'
              ? 'bg-red-10 text-red-600'
              : 'bg-green-10 text-green-600'
          }`}
        >
          {message?.text ?? savedMessage}
        </div>
      )}

      <div className="bg-surface-container-lowest rounded-xl border border-outline-variant/20 overflow-hidden">
        <table className="w-full">
          <thead className="bg-surface-container/50">
            <tr>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Producto
              </th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Stock
              </th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Stock M&iacute;n.
              </th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Acci&oacute;n
              </th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr>
                <td colSpan={4} className="text-center py-12 text-on-surface-variant">
                  Cargando...
                </td>
              </tr>
            )}
            {!isLoading &&
              data?.map((item) => (
                <tr
                  key={item.productId}
                  className="border-t border-outline-variant/10 hover:bg-surface-container/30 transition-colors"
                >
                  <td className="px-4 py-3">
                    <span className="font-medium text-on-surface text-sm">
                      {item.productName}
                    </span>
                  </td>
                  <td className="px-4 py-3 text-right">
                    <input
                      type="number"
                      value={inventory.get(item.productId)?.stock ?? item.stock}
                      onChange={(e) => handleStockChange(item.productId, 'stock', e.target.value)}
                      className="w-20 px-2 py-1 text-right bg-surface-container rounded border border-outline-variant/30 text-on-surface text-sm focus:outline-none focus:border-primary/50"
                      min="0"
                    />
                  </td>
                  <td className="px-4 py-3 text-right">
                    <input
                      type="number"
                      value={inventory.get(item.productId)?.minStock ?? item.minStock}
                      onChange={(e) => handleStockChange(item.productId, 'minStock', e.target.value)}
                      className="w-20 px-2 py-1 text-right bg-surface-container rounded border border-outline-variant/30 text-on-surface text-sm focus:outline-none focus:border-primary/50"
                      min="0"
                    />
                  </td>
                  <td className="px-4 py-3">
                    <div className="flex items-center justify-center gap-1">
                      <button
                        onClick={() => handleSave(item.productId)}
                        disabled={updateMutation.isPending}
                        className="p-1.5 rounded-md hover:bg-surface-container text-primary hover:text-primary transition-colors disabled:opacity-50"
                        title="Guardar"
                        type="button"
                      >
                        <span className="material-symbols-outlined text-[18px]">save</span>
                      </button>
                    </div>
                  </td>
                </tr>
              ))}
            {!isLoading && data?.length === 0 && (
              <tr>
                <td colSpan={4} className="text-center py-12 text-on-surface-variant">
                  No hay productos en el inventario
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export default InventoryManager;
