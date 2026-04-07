import { useEffect, useRef } from 'react';
import { apiClient } from '../services/api';
import type { ProductDto } from '../types/product';

export function useBarcodeScan(
  onProductFound: (product: ProductDto) => void,
  onNotFound: () => void
) {
  const buffer = useRef('');
  const lastKeyTime = useRef(Date.now());

  useEffect(() => {
    const handleKeyDown = async (e: KeyboardEvent) => {
      const currentTime = Date.now();
      
      if (currentTime - lastKeyTime.current > 50) {
        buffer.current = '';
      }

      if (e.key === 'Enter' && buffer.current.length >= 4) {
        const barcode = buffer.current;
        buffer.current = '';
        
        try {
          const product = await apiClient.get<ProductDto>('/products/barcode/' + encodeURIComponent(barcode));
          onProductFound(product);
        } catch (error: any) {
          onNotFound();
        }
        return;
      }

      if (e.key.length === 1) {
        buffer.current += e.key;
      }
      
      lastKeyTime.current = currentTime;
    };

    document.addEventListener('keydown', handleKeyDown);
    return () => document.removeEventListener('keydown', handleKeyDown);
  }, [onProductFound, onNotFound]);
}

