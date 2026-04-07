import { useState } from 'react';
import { Button } from './ui/Button';
import { NumericKeypad } from './ui/NumericKeypad';
import { useSale } from '../hooks/useSale';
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
  const { createSale, isPending } = useSale();

  if (!isOpen) return null;

  const handleComplete = async () => {
    try {
      const externalId = crypto.randomUUID();
      const items = cart.items.map(i => ({
        productId: i.productId.toString(),
        quantity: i.quantity,
        weight: i.weight
      }));
      const res = await createSale({ externalId, cashierId: 'cashier1', cashTendered, items });
      onComplete(res);
    } catch (e) {
      console.error(e);
    }
  };

  return (
    <div>
      <h2>Amount Due: {total}</h2>
      <NumericKeypad onValue={(v) => setCashTendered(Number(v))} initialValue="" onChange={() => {}} onCancel={onCancel} />
      <p>Change Due: {cashTendered >= total ? cashTendered - total : 'Insufficient'}</p>
      <Button disabled={cashTendered < total || isPending} onClick={handleComplete}>
        Complete Sale
      </Button>
      <Button onClick={onCancel}>Cancel</Button>
    </div>
  );
}
