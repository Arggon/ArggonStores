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
    <div className="relative w-full max-w-2xl mx-auto">
      <Input
        ref={inputRef}
        type="text"
        placeholder="Scan barcode or search by name..."
        value={searchTerm}
        onChange={(e) => setSearchTerm(e.target.value)}
        className="w-full text-xl"
        autoFocus
      />
      
      {searchTerm.trim().length > 0 && (
        <div className="absolute top-full left-0 right-0 mt-2 bg-white rounded-md shadow-lg border border-gray-200 z-50 max-h-96 overflow-y-auto">
          {isLoading ? (
            <div className="p-4 text-center text-gray-500">Searching...</div>
          ) : products.length > 0 ? (
             <ul className="divide-y divide-gray-100">
               {products.map((product) => (
                 <li key={product.id}>
                   <button
                     type="button"
                     className="flex w-full items-center justify-between p-4 text-left hover:bg-gray-50"
                     onClick={() => handleProductAction(product)}
                   >
                     <div className="flex flex-col">
                       <span className="font-semibold">{product.name}</span>
                       <span className="text-sm text-gray-500">
                         {formatMoney(getProductPrice(product))}{product.unitType === 'Weight' ? '/kg' : ' each'}
                       </span>
                     </div>
                     <span className="px-2 py-1 bg-gray-100 text-gray-800 text-xs font-medium rounded">
                       {product.unitType === 'Weight' ? 'KG' : 'Unit'}
                     </span>
                   </button>
                 </li>
               ))}
             </ul>
          ) : (
            <div className="p-4 text-center text-gray-500">No products found</div>
          )}
        </div>
      )}

      {showNotFoundToast && (
        <Toast
          message="Product not found"
          type="error"
          onClose={() => setShowNotFoundToast(false)}
        />
      )}
    </div>
  );
}


