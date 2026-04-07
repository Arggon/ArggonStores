import { useState } from 'react';
import { Button } from './ui/Button';
import { NumericKeypad } from './ui/NumericKeypad';
import { useSale } from '../hooks/useSale';
import { Toast } from './ui/Toast';
import { formatMoney } from '../utils/money';
import type { UseCartResult } from '../hooks/useCart';
import type { CreateSaleResponse } from '../types/sale';

interface CashPaymentModalProps {
  isOpen: boolean;
  total: number;
  onComplete: (saleResponse: CreateSaleResponse) => void;
  onCancel: () => void;
  cart: UseCartResult;
}

export function CashPaymentModal({ isOpen, total, onComplete, onCancel, cart }: CashPaymentModalProps) {
  const [cashTendered, setCashTendered] = useState(0);
  const [errorMsg, setErrorMsg] = useState<string | null>(null);
  const { createSale, isPending } = useSale();

  if (!isOpen) return null;

  const handleComplete = async () => {
    try {
      setErrorMsg(null);
      const externalId = crypto.randomUUID();
      const items = cart.items.map(i => ({
        productId: i.productId.toString(),
        quantity: i.unitType === 'Weight' ? (i.weight ?? 0) : i.quantity
      }));
      const res = await createSale({ externalId, cashTendered, items });
      onComplete(res);
    } catch (e: any) {
      setErrorMsg(e.message || 'An error occurred while creating the sale');
    }
  };

  return (
    <div>
      {errorMsg && <Toast message={errorMsg} type="error" onClose={() => setErrorMsg(null)} />}
      <h2>Amount Due: {formatMoney(total)}</h2>
      <NumericKeypad onValue={(v) => setCashTendered(Number(v))} initialValue="" onChange={() => {}} onCancel={onCancel} />
      <p>Change Due: {cashTendered >= total ? formatMoney(cashTendered - total) : 'Insufficient'}</p>
      <Button disabled={cashTendered < total || isPending} onClick={handleComplete}>
        Complete Sale
      </Button>
      <Button onClick={onCancel}>Cancel</Button>
    </div>
  );
}
