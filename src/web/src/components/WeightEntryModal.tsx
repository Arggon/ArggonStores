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

  const handleAddToCart = () => {
    const validationMessage = validateWeight(numericWeight);

    if (validationMessage) {
      setError(validationMessage);
      return;
    }

    setError(null);
    onConfirm(numericWeight);
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-slate-950/55 p-4 backdrop-blur-sm">
      <div className="w-full max-w-xl overflow-hidden rounded-[2rem] border border-slate-200 bg-white shadow-[0_30px_120px_rgba(15,23,42,0.35)]">
        <div className="border-b border-slate-200 bg-[linear-gradient(135deg,_#0f172a,_#1e293b)] px-6 py-5 text-white">
          <p className="text-xs font-semibold uppercase tracking-[0.3em] text-slate-300">Produce scale</p>
          <h2 className="mt-2 text-2xl font-black">Add weighed item</h2>
        </div>

        <div className="space-y-6 px-6 py-6">
          <div className="rounded-[1.5rem] border border-emerald-100 bg-emerald-50 px-5 py-4">
            <p className="text-sm font-semibold uppercase tracking-[0.2em] text-emerald-700">Selected product</p>
            <div className="mt-2 flex flex-wrap items-end justify-between gap-3">
              <p className="text-3xl font-black text-slate-900">{product.name}</p>
              <p className="text-lg font-bold text-emerald-700">{formatMoney(unitPrice)}/kg</p>
            </div>
          </div>

          <div>
            <div className="mb-3 flex items-center justify-between">
              <p className="text-sm font-semibold uppercase tracking-[0.2em] text-slate-500">Weight</p>
              <p className="text-lg font-bold text-slate-900">{draftWeight || '0'} kg</p>
            </div>

            <NumericKeypad
              onChange={(value) => {
                setDraftWeight(value);
                setError(null);
              }}
              onValue={(value) => {
                setDraftWeight(value);
                setError(null);
              }}
              onCancel={onCancel}
              initialValue={draftWeight}
            />
          </div>

          {error && <p className="text-sm font-semibold text-red-600">{error}</p>}

          <div className="grid grid-cols-2 gap-3">
            <Button type="button" variant="ghost" className="border border-slate-200" onClick={onCancel}>
              Cancel
            </Button>
            <Button type="button" variant="primary" onClick={handleAddToCart}>
              Add to Cart
            </Button>
          </div>
        </div>
      </div>
    </div>
  );
}

