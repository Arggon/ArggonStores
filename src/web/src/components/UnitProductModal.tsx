import { useCallback, useEffect, useRef, useState } from 'react';
import type { ProductDto } from '../types/product';
import { getProductPrice } from '../types/product';
import { formatMoney } from '../utils/money';

export interface UnitProductModalProps {
  product: ProductDto | null;
  onConfirm: (quantity: number) => void;
  onCancel: () => void;
}

export function UnitProductModal({ product, onConfirm, onCancel }: UnitProductModalProps) {
  const [quantity, setQuantity] = useState(1);
  const inputRef = useRef<HTMLInputElement>(null);

  useEffect(() => {
    if (product) {
      setQuantity(1);
      requestAnimationFrame(() => inputRef.current?.focus());
    }
  }, [product]);

  const handleAdd = useCallback(() => {
    onConfirm(quantity);
  }, [onConfirm, quantity]);

  useEffect(() => {
    if (!product) return;

    const handleKeyDown = (e: KeyboardEvent) => {
      if (e.key === 'Enter') {
        e.preventDefault();
        handleAdd();
      } else if (e.key === 'Escape') {
        e.preventDefault();
        onCancel();
      }
    };

    window.addEventListener('keydown', handleKeyDown);
    return () => window.removeEventListener('keydown', handleKeyDown);
  }, [product, handleAdd, onCancel]);

  if (!product) {
    return null;
  }

  const unitPrice = getProductPrice(product);
  const subtotal = unitPrice * quantity;
  const inStock = product.stock > 0;

  const handleDecrement = () => {
    if (quantity > 1) {
      setQuantity(q => q - 1);
    }
  };

  const handleIncrement = () => {
    if (quantity < 99) {
      setQuantity(q => q + 1);
    }
  };

  const handleQuantityChange = (e: React.ChangeEvent<HTMLInputElement>) => {
    const val = parseInt(e.target.value, 10);
    if (!isNaN(val)) {
      if (val >= 1 && val <= 99) {
        setQuantity(val);
      }
    }
  };

  return (
    <div id="pos-unit-product-modal" className="fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in">
      <div className="bg-surface-container-lowest w-full max-w-2xl rounded-xl overflow-hidden shadow-[0px_20px_40px_rgba(25,28,30,0.12)] border border-outline-variant/10 flex flex-col md:flex-row animate-modal-in">
        {/* Left: Product Image */}
        <div className="w-full md:w-1/2 aspect-square relative bg-surface-container">
          <div className="w-full h-full flex items-center justify-center bg-gradient-to-br from-primary-fixed to-surface-container text-9xl font-bold text-primary/50 uppercase">
            {product.name.charAt(0)}
          </div>
          <div className="absolute top-4 left-4">
            {inStock ? (
              <span className="bg-primary-fixed text-primary text-[10px] px-2 py-1 rounded-full font-bold uppercase tracking-widest font-label">En Stock</span>
            ) : (
              <span className="bg-error text-on-error text-[10px] px-2 py-1 rounded-full font-bold uppercase tracking-widest font-label">Sin Stock</span>
            )}
          </div>
          <button type="button" 
            onClick={onCancel}
            className="absolute top-4 right-4 w-10 h-10 rounded-full bg-surface-container-lowest/80 backdrop-blur-sm flex items-center justify-center text-on-surface hover:bg-white transition-colors"
          >
            <span className="material-symbols-outlined">close</span>
          </button>
        </div>
        {/* Right: Product Details */}
        <div className="w-full md:w-1/2 p-8 flex flex-col">
          <div className="mb-auto">
            <div className="flex items-center gap-2 mb-2">
              <span className="text-primary font-headline text-xs font-bold uppercase tracking-widest">{product.category.name}</span>
            </div>
            <h1 className="font-headline text-3xl font-extrabold text-on-surface leading-tight mb-1">{product.name}</h1>
            {product.barcode && (
              <div className="flex items-center gap-3 mb-6">
                <span className="text-on-surface-variant text-sm font-mono bg-surface-container px-2 py-0.5 rounded">SKU: {product.barcode}</span>
              </div>
            )}
            <div className="flex items-baseline gap-1 mb-8">
              <span className="text-4xl font-headline font-extrabold text-on-surface">{formatMoney(unitPrice)}</span>
            </div>
            {/* Quantity Selector */}
            <div className="flex flex-col gap-3 mb-8">
              <label htmlFor="unit-product-quantity" className="text-xs font-bold uppercase tracking-widest text-on-surface-variant font-label">Ajustar Cantidad</label>
              <div className="flex items-center bg-surface-container rounded-xl p-1 w-fit">
                <button type="button" 
                  onClick={handleDecrement}
                  className="w-12 h-12 rounded-lg flex items-center justify-center text-on-surface hover:bg-surface-container-highest transition-all active:scale-90"
                >
                  <span className="material-symbols-outlined">remove</span>
                </button>
                <input 
                  id="unit-product-quantity"
                  ref={inputRef}
                  className="w-20 bg-transparent border-none text-center font-headline text-xl font-bold focus:ring-0 text-on-surface" 
                  type="number" 
                  value={quantity} 
                  onChange={handleQuantityChange}
                  min="1"
                  max="99"
                  step="1" 
                />
                <button type="button" 
                  onClick={handleIncrement}
                  className="w-12 h-12 rounded-lg flex items-center justify-center text-on-surface hover:bg-surface-container-highest transition-all active:scale-90"
                >
                  <span className="material-symbols-outlined">add</span>
                </button>
              </div>
            </div>
          </div>
          {/* Action Button */}
          <div className="flex flex-col gap-3">
            <div className="flex justify-between items-center px-1 mb-2">
              <span className="text-sm font-medium text-on-surface-variant">Subtotal Estimado</span>
              <span className="font-headline font-bold text-lg text-on-surface">{formatMoney(subtotal)}</span>
            </div>
            <button type="button" 
              onClick={handleAdd}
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
