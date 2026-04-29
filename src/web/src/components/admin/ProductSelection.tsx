import { useMutation, useQuery } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { apiClient } from '../../services/api';
import type { ProductDto } from '../../types/product';

interface ProductCatalogItem {
  id: string;
  barcode: string;
  name: string;
  price: number;
  unitType: string;
}

interface SelectProductsRequest {
  productIds: string[];
}

interface ProductSelectionProps {
  storeId: string;
}

export function ProductSelection({ storeId }: ProductSelectionProps) {
  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());
  const [initialized, setInitialized] = useState(false);
  const [message, setMessage] = useState<{ type: 'success' | 'error'; text: string } | null>(null);

  const { data: catalog, isLoading: catalogLoading } = useQuery({
    queryKey: ['product-catalog'],
    queryFn: () => apiClient.get<ProductCatalogItem[]>('/products/catalog'),
  });

  const { data: storeProducts, isLoading: storeProductsLoading } = useQuery({
    queryKey: ['store-products', storeId],
    queryFn: () => apiClient.get<ProductDto[]>(`/stores/${storeId}/products`),
  });

  useEffect(() => {
    if (storeProducts && !initialized) {
      setSelectedIds(new Set(storeProducts.map((p) => String(p.id))));
      setInitialized(true);
    }
  }, [storeProducts, initialized]);

  const saveMutation = useMutation({
    mutationFn: (data: SelectProductsRequest) =>
      apiClient.post<ProductDto[]>(`/stores/${storeId}/products`, data),
    onSuccess: (data) => {
      setSelectedIds(new Set(data.map((p) => String(p.id))));
      setMessage({ type: 'success', text: 'Productos guardados correctamente' });
      setTimeout(() => setMessage(null), 3000);
    },
    onError: (error: Error) => {
      setMessage({ type: 'error', text: error.message });
      setTimeout(() => setMessage(null), 3000);
    },
  });

  const handleToggle = (id: string) => {
    setSelectedIds((prev) => {
      const next = new Set(prev);
      if (next.has(id)) {
        next.delete(id);
      } else {
        next.add(id);
      }
      return next;
    });
  };

  const handleSave = () => {
    setMessage(null);
    saveMutation.mutate({ productIds: Array.from(selectedIds) });
  };

  const isLoading = catalogLoading || storeProductsLoading;

  return (
    <div id="admin-product-selection" className="flex flex-col gap-6 p-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold font-headline text-on-surface">
            Selecci&oacute;n de Productos
          </h1>
          <p className="text-sm text-on-surface-variant mt-0.5">
            Selecciona los productos disponibles en tu tienda
          </p>
        </div>
        <button
          onClick={handleSave}
          disabled={saveMutation.isPending}
          className="flex items-center gap-2 px-4 py-2.5 bg-primary text-on-primary rounded-lg font-medium text-sm hover:bg-primary/90 transition-colors disabled:opacity-50"
          type="button"
        >
          <span className="material-symbols-outlined text-[18px]">save</span>
          {saveMutation.isPending ? 'Guardando...' : 'Guardar'}
        </button>
      </div>

      {message && (
        <div
          className={`p-4 rounded-lg text-sm ${
            message.type === 'success'
              ? 'bg-green-10 text-green-600'
              : 'bg-red-10 text-red-600'
          }`}
        >
          {message.text}
        </div>
      )}

      <div className="bg-surface-container-lowest rounded-xl border border-outline-variant/20 overflow-hidden">
        <table className="w-full">
          <thead className="bg-surface-container/50">
            <tr>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant w-12">
                Sel.
              </th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Producto
              </th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">
                C&oacute;digo
              </th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Precio
              </th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">
                Tipo
              </th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr>
                <td colSpan={5} className="text-center py-12 text-on-surface-variant">
                  Cargando...
                </td>
              </tr>
            )}
            {!isLoading &&
              catalog?.map((product) => (
                <tr
                  key={String(product.id)}
                  className="border-t border-outline-variant/10 hover:bg-surface-container/30 transition-colors"
                >
                  <td className="px-4 py-3">
                    <input
                      type="checkbox"
                      checked={selectedIds.has(String(product.id))}
                      onChange={() => handleToggle(String(product.id))}
                      className="w-5 h-5 rounded border-outline text-primary focus:ring-primary"
                    />
                  </td>
                  <td className="px-4 py-3">
                    <span className="font-medium text-on-surface text-sm">
                      {product.name}
                    </span>
                  </td>
                  <td className="px-4 py-3 font-mono text-xs text-on-surface-variant">
                    {product.barcode ?? '—'}
                  </td>
                  <td className="px-4 py-3 text-sm text-on-surface text-right">
                    ${product.price.toFixed(2)}
                  </td>
                  <td className="px-4 py-3 text-sm text-on-surface-variant">
                    {product.unitType}
                  </td>
                </tr>
              ))}
            {!isLoading && catalog?.length === 0 && (
              <tr>
                <td colSpan={5} className="text-center py-12 text-on-surface-variant">
                  No hay productos en el cat&aacute;logo
                </td>
              </tr>
            )}
          </tbody>
        </table>
      </div>
    </div>
  );
}

export default ProductSelection;
