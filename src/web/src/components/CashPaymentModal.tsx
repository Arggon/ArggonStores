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
    <div>
      {errorMsg && <Toast message={errorMsg} type="error" onClose={() => setErrorMsg(null)} />}
      <h2>Amount Due: {formatMoney(total)}</h2>
      {externalCashTendered === undefined && (
        <NumericKeypad onValue={(v) => setInternalCashTendered(Number(v))} initialValue="" onChange={() => {}} onCancel={onCancel} />
      )}
      <p>Change Due: {cashTendered >= total ? formatMoney(cashTendered - total) : 'Insufficient'}</p>
      <Button disabled={cashTendered < total || isSubmitting} onClick={handleComplete}>
        Complete Sale
      </Button>
      <Button onClick={onCancel}>Cancel</Button>
    </div>
  );
}
