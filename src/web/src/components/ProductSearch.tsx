import { useEffect, useRef, useState } from 'react';

import { useBarcodeScan } from '../hooks/useBarcodeScan';
import { useProductSearch } from '../hooks/useProductSearch';
import type { ProductDto } from '../types/product';
import { getProductPrice } from '../types/product';
import { formatMoney } from '../utils/money';
import { Input } from './ui/Input';
import { Toast } from './ui/Toast';

interface ProductSearchProps {
  onProductSelect: (product: ProductDto) => void;
  onWeightRequired: (product: ProductDto) => void;
}

export function ProductSearch({ onProductSelect, onWeightRequired }: ProductSearchProps) {
  const [searchTerm, setSearchTerm] = useState('');
  const [showNotFoundToast, setShowNotFoundToast] = useState(false);
  const inputRef = useRef<HTMLInputElement>(null);
  
  const { products, isLoading } = useProductSearch(searchTerm);

  const handleProductAction = (product: ProductDto) => {
    setSearchTerm('');
    if (product.unitType === 'Weight') {
      onWeightRequired(product);
    } else {
      onProductSelect(product);
    }
  };

  useBarcodeScan(
    (product) => handleProductAction(product),
    () => setShowNotFoundToast(true)
  );

  useEffect(() => {
    inputRef.current?.focus();
  }, []);

  return (
    <div id="pos-product-search-root" className="relative w-full">
      <div className="glass-search w-full">
        <div className="relative">
          <span className="material-symbols-outlined pointer-events-none absolute left-4 top-1/2 -translate-y-1/2 text-[20px] text-outline">
            search
          </span>
          <Input
            id="pos-product-search"
            ref={inputRef}
            type="text"
            placeholder="Escanea código o busca por nombre..."
            value={searchTerm}
            onChange={(e) => setSearchTerm(e.target.value)}
            className="w-full [&>input]:rounded-2xl [&>input]:bg-transparent [&>input]:border-none [&>input]:pl-12 [&>input]:text-on-surface [&>input::placeholder]:text-outline [&>input]:focus:ring-primary"
            autoFocus
          />
        </div>
      </div>
      
      {searchTerm.trim().length > 0 && (
        <div className="absolute top-full left-0 right-0 z-50 mt-2 max-h-96 overflow-y-auto rounded-2xl bg-surface-container-lowest shadow-[0px_20px_40px_rgba(25,28,30,0.1)] animate-fade-in">
          {isLoading ? (
            <div className="p-4 text-center text-on-surface-variant">Buscando...</div>
          ) : products.length > 0 ? (
             <ul className="flex flex-col gap-1 p-1">
                {products.map((product) => (
                  <li key={product.id}>
                    <button
                      type="button"
                      className="flex w-full items-center justify-between p-4 text-left hover:bg-surface-container-low"
                      onClick={() => handleProductAction(product)}
                    >
                      <div className="flex flex-col">
                        <span className="font-semibold">{product.name}</span>
                        <span className="text-sm text-on-surface-variant">
                          {formatMoney(getProductPrice(product))}{product.unitType === 'Weight' ? '/kg' : ' each'}
                        </span>
                      </div>
                      <span className="rounded-lg bg-surface-container px-2 py-1 text-xs font-medium text-on-surface-variant">
                        {product.unitType === 'Weight' ? 'KG' : 'Unit'}
                      </span>
                    </button>
                  </li>
                ))}
              </ul>
           ) : (
            <div className="p-4 text-center text-on-surface-variant">No se encontraron productos</div>
          )}
        </div>
      )}

      {showNotFoundToast && (
        <Toast
          message="Producto no encontrado"
          type="error"
          onClose={() => setShowNotFoundToast(false)}
        />
      )}
    </div>
  );
}


