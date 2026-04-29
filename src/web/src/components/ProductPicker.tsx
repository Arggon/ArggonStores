import { useMutation, useQuery, useQueryClient } from '@tanstack/react-query';
import { useMemo, useState } from 'react';
import { apiClient } from '../services/api';
import type { ProductDto } from '../types/product';

interface ProductCatalogItem {
  id: string;
  barcode: string;
  name: string;
  price: number;
  unitType: string;
  category?: { name: string };
}

interface SelectProductsRequest {
  productIds: string[];
}

interface ProductPickerProps {
  isOpen: boolean;
  onClose: () => void;
  onAddNew: () => void;
  onProductsAdded: () => void;
  storeId: string;
}

export function ProductPicker({ isOpen, onClose, onAddNew, onProductsAdded, storeId }: ProductPickerProps) {
  const [searchTerm, setSearchTerm] = useState('');
  const [selectedIds, setSelectedIds] = useState<Set<string>>(new Set());
  const [apiError, setApiError] = useState<string | null>(null);
  const queryClient = useQueryClient();

  const { data: catalog, isLoading: catalogLoading } = useQuery({
    queryKey: ['product-catalog'],
    queryFn: () => apiClient.get<ProductCatalogItem[]>('/products/catalog'),
    enabled: isOpen,
  });

  const saveMutation = useMutation({
    mutationFn: (data: SelectProductsRequest) =>
      apiClient.post<ProductDto[]>(`/stores/${storeId}/products`, data),
    onSuccess: () => {
      queryClient.invalidateQueries({ queryKey: ['store-inventory', storeId] });
      queryClient.invalidateQueries({ queryKey: ['dashboard', 'stats'] });
      setSelectedIds(new Set());
      setSearchTerm('');
      onProductsAdded();
      onClose();
    },
    onError: (error: Error) => {
      setApiError(error.message || 'Error al agregar productos');
    },
  });

  const filteredCatalog = useMemo(() => {
    if (!catalog) return [];
    if (!searchTerm.trim()) return catalog;
    
    const lowerSearch = searchTerm.toLowerCase();
    return catalog.filter(
      (product) =>
        product.name.toLowerCase().includes(lowerSearch) ||
        (product.barcode?.toLowerCase().includes(lowerSearch))
    );
  }, [catalog, searchTerm]);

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
    setApiError(null);
    if (selectedIds.size === 0) return;
    saveMutation.mutate({ productIds: Array.from(selectedIds) });
  };

  if (!isOpen) return null;

  return (
    // biome-ignore lint/a11y/useKeyWithClickEvents: Modal backdrop
    // biome-ignore lint/a11y/noStaticElementInteractions: Modal backdrop
      <div
        onClick={onClose}
        id="pos-product-picker"
        className="fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in"
      >
      {/* biome-ignore lint/a11y/useKeyWithClickEvents: Modal content */}
      {/* biome-ignore lint/a11y/noStaticElementInteractions: Modal content */}
      <div
        onClick={(e) => e.stopPropagation()}
        className="bg-surface-container-lowest w-full max-w-4xl rounded-xl shadow-lg animate-modal-in flex flex-col max-h-[90vh]"
      >
        <div className="flex items-center justify-between px-6 py-4 border-b border-outline-variant/20 shrink-0">
          <div>
            <h2 className="text-xl font-bold text-on-surface font-headline">
              Catálogo Global de Productos
            </h2>
            <p className="text-sm text-on-surface-variant mt-0.5">
              Selecciona productos para agregar a tu inventario
            </p>
          </div>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-md hover:bg-surface-container text-on-surface-variant hover:text-on-surface transition-colors"
          >
            <span className="material-symbols-outlined text-[20px]">close</span>
          </button>
        </div>

        <div className="p-6 shrink-0 flex flex-col gap-4 border-b border-outline-variant/20">
          <div className="relative">
            <span className="material-symbols-outlined absolute left-3 top-1/2 -translate-y-1/2 text-on-surface-variant">
              search
            </span>
            <input
              type="text"
              placeholder="Buscar por nombre o código de barras..."
              value={searchTerm}
              onChange={(e) => setSearchTerm(e.target.value)}
              className="w-full pl-10 pr-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/50 focus:ring-1 focus:ring-primary/30"
            />
          </div>

          {apiError && (
            <div className="p-3 bg-error/10 rounded-lg">
              <p className="text-error text-sm">{apiError}</p>
            </div>
          )}
        </div>

        <div className="flex-1 overflow-y-auto p-6 bg-surface-container-lowest">
          {catalogLoading ? (
            <div className="flex justify-center items-center h-32">
              <div className="animate-spin rounded-full h-8 w-8 border-b-2 border-primary"></div>
            </div>
          ) : filteredCatalog.length > 0 ? (
            <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
              {filteredCatalog.map((product) => {
                const isSelected = selectedIds.has(String(product.id));
                return (
                  <button
                    type="button"
                    key={String(product.id)}
                    onClick={() => handleToggle(String(product.id))}
                    className={`relative p-4 rounded-xl border cursor-pointer transition-all text-left ${
                      isSelected
                        ? 'border-primary bg-primary/5 shadow-sm'
                        : 'border-outline-variant/30 hover:border-primary/50 hover:bg-surface-container/50'
                    }`}
                  >
                    <div className="flex justify-between items-start mb-2">
                      <h3 className="font-semibold text-on-surface line-clamp-2 pr-6">
                        {product.name}
                      </h3>
                      <div className={`absolute top-4 right-4 w-5 h-5 rounded-full border flex items-center justify-center ${
                        isSelected ? 'bg-primary border-primary text-on-primary' : 'border-outline-variant'
                      }`}>
                        {isSelected && <span className="material-symbols-outlined text-[14px]">check</span>}
                      </div>
                    </div>
                    
                    <div className="flex flex-col gap-1 mt-3">
                      <div className="flex items-center gap-1.5 text-sm text-on-surface-variant">
                        <span className="material-symbols-outlined text-[16px]">barcode</span>
                        <span className="font-mono">{product.barcode || 'Sin código'}</span>
                      </div>
                      <div className="flex items-center gap-1.5 text-sm text-on-surface-variant">
                        <span className="material-symbols-outlined text-[16px]">category</span>
                        <span>{product.category?.name || 'Sin categoría'}</span>
                      </div>
                      <div className="flex items-center justify-between mt-2 pt-2 border-t border-outline-variant/20">
                        <span className="font-medium text-primary">
                          ${product.price.toFixed(2)}
                        </span>
                        <span className="text-xs px-2 py-1 rounded-md bg-surface-container text-on-surface-variant">
                          {product.unitType === 'Weight' ? 'KG' : 'Unidad'}
                        </span>
                      </div>
                    </div>
                  </button>
                );
              })}
            </div>
          ) : (
            <div className="text-center py-12">
              <div className="inline-flex items-center justify-center w-12 h-12 rounded-full bg-surface-container mb-4">
                <span className="material-symbols-outlined text-on-surface-variant text-2xl">
                  inventory_2
                </span>
              </div>
              <h3 className="text-lg font-medium text-on-surface mb-1">
                No se encontraron productos
              </h3>
              <p className="text-on-surface-variant text-sm mb-6">
                {searchTerm
                  ? 'Intenta con otros términos de búsqueda'
                  : 'El catálogo global está vacío'}
              </p>
            </div>
          )}
        </div>

        <div className="p-6 border-t border-outline-variant/20 shrink-0 bg-surface-container-lowest rounded-b-xl flex flex-col sm:flex-row items-center justify-between gap-4">
          <button
            type="button"
            onClick={() => {
              onClose();
              onAddNew();
            }}
            className="flex items-center gap-2 px-4 py-2.5 text-primary hover:bg-primary/10 rounded-lg font-medium text-sm transition-colors w-full sm:w-auto justify-center"
          >
            <span className="material-symbols-outlined text-[18px]">add_circle</span>
            ¿Producto no encontrado? Agregar nuevo
          </button>

          <div className="flex items-center gap-3 w-full sm:w-auto">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2.5 rounded-lg text-on-surface-variant hover:bg-surface-container transition-colors font-medium text-sm flex-1 sm:flex-none"
            >
              Cancelar
            </button>
            <button
              type="button"
              onClick={handleSave}
              disabled={selectedIds.size === 0 || saveMutation.isPending}
              className="flex items-center justify-center gap-2 px-6 py-2.5 bg-primary text-on-primary rounded-lg font-medium text-sm hover:bg-primary/90 transition-colors disabled:opacity-50 disabled:cursor-not-allowed flex-1 sm:flex-none"
            >
              {saveMutation.isPending ? (
                <>
                  <div className="animate-spin rounded-full h-4 w-4 border-b-2 border-on-primary"></div>
                  Agregando...
                </>
              ) : (
                <>
                  <span className="material-symbols-outlined text-[18px]">add_shopping_cart</span>
                  Agregar Seleccionados ({selectedIds.size})
                </>
              )}
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}

export default ProductPicker;
