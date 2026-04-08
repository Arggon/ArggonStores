import { useState } from 'react';

import type { UseCartResult } from '../hooks/useCart';
import type { CreateSaleRequest } from '../types/sale';
import { formatMoney } from '../utils/money';
import { Button } from './ui/Button';
import { NumericKeypad } from './ui/NumericKeypad';
import { Toast } from './ui/Toast';

interface CashPaymentModalProps {
  isOpen: boolean;
  total: number;
  onComplete: (saleRequest: CreateSaleRequest) => Promise<void>;
  onCancel: () => void;
  cart: UseCartResult;
  externalCashTendered?: number;
}

export function CashPaymentModal({ isOpen, total, onComplete, onCancel, cart, externalCashTendered }: CashPaymentModalProps) {
  const [internalCashTendered, setInternalCashTendered] = useState(0);
  const cashTendered = externalCashTendered !== undefined ? externalCashTendered : internalCashTendered;
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  if (!isOpen) return null;

  const handleComplete = async () => {
    try {
      setIsSubmitting(true);
      setErrorMsg(null);
      const externalId = crypto.randomUUID();
      const items = cart.items.map(i => ({
        productId: i.productId.toString(),
        quantity: i.unitType === 'Weight' ? (i.weight ?? 0) : i.quantity
      }));
      await onComplete({ externalId, cashTendered, items });
    } catch (error) {
      setErrorMsg(error instanceof Error ? error.message : 'An error occurred while creating the sale');
    } finally {
      setIsSubmitting(false);
    }
  };

  return (
    <div className="fixed inset-0 z-50 flex items-center justify-center bg-on-surface/40 backdrop-blur-sm p-4 animate-fade-in">
      <div className="w-full max-w-lg glass-modal rounded-3xl shadow-[0px_30px_60px_rgba(25,28,30,0.15)] p-8 animate-modal-in">
        {errorMsg && <Toast message={errorMsg} type="error" onClose={() => setErrorMsg(null)} />}

        {/* Header */}
        <div className="text-center mb-6">
          <p className="text-sm font-label uppercase tracking-widest text-on-surface-variant mb-1">Amount Due</p>
          <p className="text-4xl font-headline font-black text-primary">{formatMoney(total)}</p>
        </div>

        {/* Cash Tendered */}
        <div className="mb-4">
          <p className="text-sm font-label uppercase tracking-widest text-on-surface-variant mb-2">Cash Tendered</p>
          {externalCashTendered !== undefined ? (
            <div className="bg-surface-container-low rounded-2xl p-4 text-3xl font-mono text-on-surface text-right">
              {externalCashTendered > 0 ? formatMoney(externalCashTendered) : '—'}
            </div>
          ) : (
            <NumericKeypad
              onValue={(v) => setInternalCashTendered(Number(v))}
              initialValue=""
              onChange={() => {}}
              onCancel={onCancel}
            />
          )}
        </div>

        {/* Divider */}
        <div className="bg-surface-container-high h-px my-4" />

        {/* Change Due */}
        <div className="flex items-center justify-between mb-6">
          <p className="text-sm font-label uppercase tracking-widest text-on-surface-variant">Change Due</p>
          <p className={`text-3xl font-headline font-black ${cashTendered >= total ? 'text-primary' : 'text-error'}`}>
            {cashTendered >= total ? formatMoney(cashTendered - total) : 'Insufficient'}
          </p>
        </div>

        {/* Actions */}
        <Button
          variant="gradient"
          className="w-full py-4 text-xl font-extrabold"
          disabled={cashTendered < total || isSubmitting}
          onClick={handleComplete}
        >
          Complete Sale
        </Button>
        <Button
          variant="ghost"
          className="w-full mt-2 text-on-surface-variant"
          onClick={onCancel}
        >
          Cancel
        </Button>
      </div>
    </div>
  );
}
