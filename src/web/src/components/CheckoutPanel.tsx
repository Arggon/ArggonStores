import type { UseCartResult } from '../hooks/useCart';
import { Button } from './ui/Button';
import { formatMoney } from '../utils/money';

interface CheckoutPanelProps {
  cart: UseCartResult;
  onPayClick: () => void;
  onCancelClick: () => void;
  cashTendered?: number;
}

export function CheckoutPanel({ cart, onPayClick, onCancelClick, cashTendered }: CheckoutPanelProps) {
  const handleCancel = () => {
    if (window.confirm("Cancel this transaction? All items will be removed.")) {
      cart.clearCart();
      onCancelClick();
    }
  };

  return (
    <div className="bg-surface-container-low rounded-3xl p-6 shadow-sm">
      <dl className="space-y-3">
        <div className="flex items-center justify-between">
          <dt className="text-sm font-label uppercase tracking-widest text-on-surface-variant">Subtotal</dt>
          <dd className="text-sm font-semibold text-on-surface font-headline">{formatMoney(cart.getSubTotal())}</dd>
        </div>
        <div className="flex items-center justify-between">
          <dt className="text-sm font-label uppercase tracking-widest text-on-surface-variant">Tax</dt>
          <dd className="text-sm font-semibold text-on-surface font-headline">{formatMoney(cart.getTaxTotal())}</dd>
        </div>
        <div className="bg-surface-container-high h-px" />
        <div className="flex items-center justify-between pt-3 mt-3">
          <dt className="text-base font-label uppercase tracking-widest text-on-surface-variant">Total</dt>
          <dd className="text-2xl font-extrabold text-on-surface font-headline">{formatMoney(cart.getTotal())}</dd>
        </div>
        {cashTendered !== undefined && cashTendered > 0 && cart.items.length > 0 && (
          <>
            <div className="bg-surface-container-high h-px mt-3" />
            <div className="flex items-center justify-between pt-3">
              <dt className="text-sm font-label uppercase tracking-widest text-on-surface-variant">Tendered</dt>
              <dd className="text-sm text-on-surface-variant">{formatMoney(cashTendered)}</dd>
            </div>
            <div className="flex items-center justify-between pt-1">
              <dt className="text-sm font-label uppercase tracking-widest text-on-surface-variant">Change Due</dt>
              <dd className={`text-2xl font-headline font-black ${cashTendered >= cart.getTotal() ? 'text-primary' : 'text-error'}`}>
                {cashTendered >= cart.getTotal() ? formatMoney(cashTendered - cart.getTotal()) : 'Insufficient'}
              </dd>
            </div>
          </>
        )}
      </dl>

      <Button
        variant="gradient"
        className="w-full py-4 text-xl font-extrabold mt-6"
        onClick={onPayClick}
        disabled={cart.items.length === 0}
      >
        <span className="material-symbols-outlined text-[20px] mr-2">payment</span>
        PAY NOW
      </Button>

      {cart.items.length > 0 && (
        <Button
          variant="ghost"
          className="w-full mt-2 text-on-surface-variant"
          onClick={handleCancel}
        >
          Cancel Transaction
        </Button>
      )}
    </div>
  );
}
