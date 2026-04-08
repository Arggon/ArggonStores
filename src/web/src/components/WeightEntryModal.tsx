import { useEffect, useMemo, useState } from 'react';

import type { ProductDto } from '../types/product';
import { getProductPrice } from '../types/product';
import { formatMoney } from '../utils/money';
import { Button } from './ui/Button';
import { NumericKeypad } from './ui/NumericKeypad';

export interface WeightEntryModalProps {
  product: ProductDto | null;
  onConfirm: (weight: number) => void;
  onCancel: () => void;
}

function validateWeight(weight: number) {
  if (weight <= 0) {
    return 'Enter a weight greater than 0.';
  }

  if (weight > 100) {
    return 'Weight cannot exceed 100.';
  }

  return null;
}

export function WeightEntryModal({ product, onConfirm, onCancel }: WeightEntryModalProps) {
  const [draftWeight, setDraftWeight] = useState('');
  const [error, setError] = useState<string | null>(null);

  useEffect(() => {
    if (product) {
      setDraftWeight('');
      setError(null);
    }
  }, [product]);

  const numericWeight = useMemo(() => Number(draftWeight), [draftWeight]);

  if (!product) {
    return null;
  }

  const unitPrice = getProductPrice(product);

  const handleAddToCart = (weightToValidate = numericWeight) => {
    const validationMessage = validateWeight(weightToValidate);

    if (validationMessage) {
      setError(validationMessage);
      return;
    }

    setError(null);
    onConfirm(weightToValidate);
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-on-surface/40 p-4 backdrop-blur-sm animate-fade-in">
      <div className="w-full max-w-xl overflow-hidden rounded-3xl glass-modal shadow-[0px_30px_60px_rgba(25,28,30,0.15)] animate-modal-in">
        <div className="bg-gradient-to-br from-inverse-surface to-on-surface-variant px-6 py-5 text-white">
          <p className="text-xs font-semibold uppercase tracking-[0.3em] text-inverse-primary/70">Produce scale</p>
          <h2 className="mt-2 text-2xl font-black">Add weighed item</h2>
        </div>

        <div className="space-y-6 px-6 py-6">
          <div className="rounded-2xl bg-primary-fixed px-5 py-4">
            <p className="text-sm font-semibold uppercase tracking-[0.2em] text-primary">Selected product</p>
            <div className="mt-2 flex flex-wrap items-end justify-between gap-3">
              <p className="text-3xl font-black text-on-surface">{product.name}</p>
              <p className="text-lg font-bold text-primary">{formatMoney(unitPrice)}/kg</p>
            </div>
          </div>

          <div>
            <div className="mb-3 flex items-center justify-between">
              <p className="text-sm font-semibold uppercase tracking-[0.2em] text-on-surface-variant">Weight</p>
              <p className="text-lg font-bold text-on-surface">{draftWeight || '0'} kg</p>
            </div>

            <NumericKeypad
              onChange={(value) => {
                setDraftWeight(value);
                setError(null);
              }}
              onValue={(value) => {
                setDraftWeight(value);
                setError(null);
                handleAddToCart(Number(value));
              }}
              onCancel={onCancel}
              initialValue={draftWeight}
            />
          </div>

          {error && <p className="text-sm font-semibold text-error">{error}</p>}

          <div className="grid grid-cols-2 gap-3">
            <Button type="button" variant="ghost" className="text-on-surface-variant" onClick={onCancel}>
              Cancel
              <kbd className="ml-2 text-xs font-mono px-1.5 py-0.5 rounded bg-on-surface-variant/20 text-on-surface-variant/70">Esc</kbd>
            </Button>
            <Button type="button" variant="primary" onClick={() => handleAddToCart()}>
              Add to Cart
              <kbd className="ml-2 text-xs font-mono px-1.5 py-0.5 rounded bg-white/20 text-white/70">↵</kbd>
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}

