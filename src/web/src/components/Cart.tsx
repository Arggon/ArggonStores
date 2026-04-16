import type { UseCartResult } from '../hooks/useCart';
import { formatMoney } from '../utils/money';
import { Button } from './ui/Button';

export interface CartProps {
  cart: UseCartResult;
}

function getItemSummary(quantity: number, unitPrice: number, weight?: number) {
  if (typeof weight === 'number') {
    return `${weight}kg × ${formatMoney(unitPrice)}/kg`;
  }

  return `×${quantity} @ ${formatMoney(unitPrice)}`;
}

export function Cart({ cart }: CartProps) {
  const subTotal = cart.getSubTotal();
  const taxTotal = cart.getTaxTotal();
  const total = cart.getTotal();

  const keyedItems = cart.items.reduce<Array<{ item: UseCartResult['items'][number]; key: string }>>((collection, item) => {
    const signature = `${item.productId}-${item.unitType}-${item.weight ?? item.quantity}-${item.lineTotal}`;
    const duplicateCount = collection.filter((entry) => entry.key.startsWith(signature)).length;

    collection.push({
      item,
      key: `${signature}-${duplicateCount + 1}`,
    });

    return collection;
  }, []);

  return (
    <section className="flex h-full min-h-[36rem] flex-col overflow-hidden rounded-3xl bg-surface-container-lowest shadow-2xl">
      <div className="bg-surface-container-low px-6 py-5 rounded-t-3xl">
        <p className="text-xs font-semibold uppercase tracking-[0.3em] text-on-surface-variant">Current sale</p>
        <h2 className="mt-2 text-2xl font-black text-on-surface">Cart</h2>
      </div>

      <div className="flex-1 overflow-y-auto px-4 py-4">
        {cart.items.length === 0 ? (
          <div className="flex h-full min-h-64 items-center justify-center rounded-2xl bg-surface-container-low px-6 text-center text-lg font-medium text-on-surface-variant">
            Scan a product to begin
          </div>
        ) : (
          <ul className="space-y-3">
            {keyedItems.map(({ item, key }) => (
              <li
                key={key}
                className="rounded-2xl bg-surface-container-low p-4 shadow-sm group animate-fade-in transition-all duration-200"
              >
                <div className="flex items-start justify-between gap-4">
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-lg font-bold text-on-surface">{item.productName}</p>
                    <p className="mt-1 text-sm font-medium text-on-surface-variant">
                      {getItemSummary(item.quantity, item.unitPrice, item.weight)}
                    </p>
                  </div>

                  <div className="flex items-start gap-3">
                    <p className="text-right text-lg font-black text-on-surface">{formatMoney(item.lineTotal)}</p>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={`Remove ${item.productName}`}
                      className="rounded-full px-3 text-on-surface-variant hover:text-error opacity-0 group-hover:opacity-100 transition-opacity"
                      onClick={() => cart.removeItem(cart.items.indexOf(item))}
                    >
                      ×
                    </Button>
                  </div>
                </div>
              </li>
            ))}
          </ul>
        )}
      </div>

      <div className="bg-inverse-surface px-6 py-5 rounded-b-3xl">
        <dl className="space-y-3 text-sm">
          <div className="flex items-center justify-between">
            <dt className="uppercase tracking-[0.2em] text-surface-container-high">Subtotal</dt>
            <dd className="text-base font-semibold text-surface-container-lowest">{formatMoney(subTotal)}</dd>
          </div>
          <div className="flex items-center justify-between">
            <dt className="uppercase tracking-[0.2em] text-surface-container-high">Tax</dt>
            <dd className="text-base font-semibold text-surface-container-lowest">{formatMoney(taxTotal)}</dd>
          </div>
          <div className="flex items-center justify-between pt-3 mt-3">
            <dt className="text-lg font-bold uppercase tracking-[0.2em] text-surface-container-lowest">Total</dt>
            <dd className="text-3xl font-black text-surface-container-lowest">{formatMoney(total)}</dd>
          </div>
        </dl>

        <Button
          id="pos-clear-cart"
          type="button"
          variant="ghost"
          className="mt-5 w-full text-secondary hover:bg-secondary/10"
          onClick={cart.clearCart}
        >
          Clear Cart
        </Button>

      </div>
    </section>
  );
}
