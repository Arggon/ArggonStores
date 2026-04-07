import type { UseCartResult } from '../hooks/useCart';
import { Button } from './ui/Button';
import { formatMoney } from '../utils/money';

interface CheckoutPanelProps {
  cart: UseCartResult;
  onPayClick: () => void;
  onCancelClick: () => void;
}

export function CheckoutPanel({ cart, onPayClick, onCancelClick }: CheckoutPanelProps) {
  const handleCancel = () => {
    if (window.confirm("Cancel this transaction? All items will be removed.")) {
      cart.clearCart();
      onCancelClick();
    }
  };

  return (
    <div>
      <p>Subtotal: {formatMoney(cart.getSubTotal())}</p>
      <p>Tax: {formatMoney(cart.getTaxTotal())}</p>
      <p>Total: {formatMoney(cart.getTotal())}</p>
      <Button variant="primary" onClick={onPayClick} disabled={cart.items.length === 0}>
        Pay
      </Button>
      {cart.items.length > 0 && (
        <Button variant="danger" onClick={handleCancel}>
          Cancel Transaction
        </Button>
      )}
    </div>
  );
}
