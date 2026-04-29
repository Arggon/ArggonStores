import { useCallback, useEffect, useMemo, useRef, useState } from 'react';

import type { ProductDto } from '../types/product';
import { getProductPrice } from '../types/product';
import { formatMoney } from '../utils/money';

export interface WeightEntryModalProps {
  product: ProductDto | null;
  onConfirm: (weight: number) => void;
  onCancel: () => void;
}

function validateWeight(weight: number) {
  if (weight <= 0) {
    return 'Ingresa un peso mayor a 0.';
  }

  if (weight > 100) {
    return 'El peso no puede exceder 100.';
  }

  return null;
}

export function WeightEntryModal({ product, onConfirm, onCancel }: WeightEntryModalProps) {
  const [draftWeight, setDraftWeight] = useState('');
  const [error, setError] = useState<string | null>(null);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (product) {
      setDraftWeight('');
      setError(null);
      requestAnimationFrame(() => inputRef.current?.focus());
    }
  }, [product]);

  const numericWeight = useMemo(() => Number(draftWeight), [draftWeight]);

  const handleAddToCart = useCallback(() => {
    const validationMessage = validateWeight(numericWeight);

    if (validationMessage) {
      setError(validationMessage);
      return;
    }

    setError(null);
    onConfirm(numericWeight);
  }, [numericWeight, onConfirm]);

  useEffect(() => {
    if (!product) return;

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Enter') {
        e.preventDefault();
        handleAddToCart();
      } else if (e.key === 'Escape') {
        e.preventDefault();
        onCancel();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [product, handleAddToCart, onCancel]);

  if (!product) {
    return null;
  }

  const unitPrice = getProductPrice(product);
  const estimatedSubtotal = numericWeight > 0 ? numericWeight * unitPrice : 0;

  const handleIncrement = () => {
    const current = Number(draftWeight) || 0;
    setDraftWeight((current + 0.1).toFixed(1));
    setError(null);
  };

  const handleDecrement = () => {
    const current = Number(draftWeight) || 0;
    const next = Math.max(0, current - 0.1);
    setDraftWeight(next > 0 ? next.toFixed(1) : '');
    setError(null);
  };

  const handleInputChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    setDraftWeight(e.target.value);
    setError(null);
  };

  const inStock = product.stock > 0;

  return (
    <div id="pos-weight-entry-modal" className="fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in">
      <div className="bg-surface-container-lowest w-full max-w-2xl rounded-xl overflow-hidden shadow-[0px_20px_40px_rgba(25,28,30,0.12)] border border-outline-variant/10 flex flex-col md:flex-row animate-modal-in">
        <div className="w-full md:w-1/2 aspect-square relative bg-surface-container">
          <div className="w-full h-full flex items-center justify-center bg-gradient-to-br from-primary-fixed to-surface-container">
            <span className="text-9xl font-black text-primary/20 uppercase">
              {product.name.charAt(0)}
            </span>
          </div>
          <div className="absolute top-4 left-4">
            {inStock ? (
              <span className="bg-primary-fixed text-primary text-[10px] px-2 py-1 rounded-full font-bold uppercase tracking-widest font-label">
                En Stock
              </span>
            ) : (
              <span className="bg-error-container text-error text-[10px] px-2 py-1 rounded-full font-bold uppercase tracking-widest font-label">
                Sin Stock
              </span>
            )}
          </div>
          <button type="button" 
            onClick={onCancel}
            className="absolute top-4 right-4 w-10 h-10 rounded-full bg-surface-container-lowest/80 backdrop-blur-sm flex items-center justify-center text-on-surface hover:bg-white transition-colors"
          >
            <span className="material-symbols-outlined">close</span>
          </button>
        </div>
        
        <div className="w-full md:w-1/2 p-8 flex flex-col">
          <div className="mb-auto">
            <div className="flex items-center gap-2 mb-2">
              <span className="text-primary font-headline text-xs font-bold uppercase tracking-widest">
                {product.category.name}
              </span>
            </div>
            <h1 className="font-headline text-3xl font-extrabold text-on-surface leading-tight mb-1">
              {product.name}
            </h1>
            <div className="flex items-center gap-3 mb-6">
              <span className="text-on-surface-variant text-sm font-mono bg-surface-container px-2 py-0.5 rounded">
                SKU: {product.barcode || 'N/A'}
              </span>
            </div>
            <div className="flex items-baseline gap-1 mb-8">
              <span className="text-4xl font-headline font-extrabold text-on-surface">
                {formatMoney(unitPrice)}
              </span>
              <span className="text-on-surface-variant font-medium">/ kg</span>
            </div>
            
            <div className="flex flex-col gap-3 mb-8">
                <label htmlFor="weight-entry-input" className="text-xs font-bold uppercase tracking-widest text-on-surface-variant font-label">
                  Seleccionar Peso (kg)
                </label>
              <div className="flex items-center bg-surface-container rounded-xl p-1 w-full max-w-[240px] relative">
                  <button type="button" 
                    onClick={handleDecrement}
                    className="w-12 h-12 rounded-lg flex items-center justify-center text-on-surface hover:bg-surface-container-highest transition-all active:scale-90"
                  >
                  <span className="material-symbols-outlined">remove</span>
                </button>
                <div className="flex-1 flex items-center justify-center gap-1">
                    <input 
                      id="weight-entry-input"
                      ref={inputRef}
                      className="w-24 bg-transparent border-none text-right font-headline text-2xl font-bold focus:ring-0 text-on-surface p-0" 
                      type="number" 
                    value={draftWeight} 
                    onChange={handleInputChange}
                    placeholder="0"
                    min="0.1" 
                    step="0.1" 
                  />
                  <span className="text-on-surface-variant font-headline font-bold text-lg pr-4">kg</span>
                </div>
                <button type="button" 
                  onClick={handleIncrement}
                  className="w-12 h-12 rounded-lg flex items-center justify-center text-on-surface hover:bg-surface-container-highest transition-all active:scale-90"
                >
                  <span className="material-symbols-outlined">add</span>
                </button>
              </div>
              {error && <p className="text-sm font-semibold text-error">{error}</p>}
            </div>
          </div>
          
          <div className="flex flex-col gap-3">
            <div className="flex justify-between items-center px-1 mb-2">
              <span className="text-sm font-medium text-on-surface-variant">Subtotal Estimado</span>
              <span className="font-headline font-bold text-lg text-on-surface">
                {formatMoney(estimatedSubtotal)}
              </span>
            </div>
            <button type="button" 
              onClick={handleAddToCart}
              className="w-full h-14 bg-gradient-to-br from-primary to-primary-container text-on-primary rounded-xl font-headline font-bold text-lg flex items-center justify-center gap-3 shadow-lg shadow-primary/20 active:scale-[0.98] transition-transform"
            >
              <span className="material-symbols-outlined">shopping_cart</span>
              Agregar al Carrito
            </button>
            <button type="button" 
              onClick={onCancel}
              className="w-full h-12 text-secondary font-headline font-bold text-sm flex items-center justify-center gap-2 hover:bg-secondary/5 rounded-xl transition-colors"
            >
              Cancelar y Volver
            </button>
          </div>
        </div>
      </div>
    </div>
  );
}
