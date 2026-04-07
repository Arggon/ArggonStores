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
    <section className="flex h-full min-h-[36rem] flex-col overflow-hidden rounded-[2rem] border border-slate-200 bg-white shadow-[0_28px_80px_rgba(15,23,42,0.12)]">
      <div className="border-b border-slate-200 bg-[radial-gradient(circle_at_top_left,_rgba(59,130,246,0.18),_transparent_55%),linear-gradient(135deg,_#ffffff,_#f8fafc)] px-6 py-5">
        <p className="text-xs font-semibold uppercase tracking-[0.3em] text-slate-500">Current sale</p>
        <h2 className="mt-2 text-2xl font-black text-slate-900">Cart</h2>
      </div>

      <div className="flex-1 overflow-y-auto px-4 py-4">
        {cart.items.length === 0 ? (
          <div className="flex h-full min-h-64 items-center justify-center rounded-[1.5rem] border border-dashed border-slate-300 bg-slate-50 px-6 text-center text-lg font-medium text-slate-500">
            Scan a product to begin
          </div>
        ) : (
          <ul className="space-y-3">
            {keyedItems.map(({ item, key }) => (
              <li
                key={key}
                className="rounded-[1.5rem] border border-slate-200 bg-slate-50/80 p-4 shadow-sm"
              >
                <div className="flex items-start justify-between gap-4">
                  <div className="min-w-0 flex-1">
                    <p className="truncate text-lg font-bold text-slate-900">{item.productName}</p>
                    <p className="mt-1 text-sm font-medium text-slate-500">
                      {getItemSummary(item.quantity, item.unitPrice, item.weight)}
                    </p>
                  </div>

                  <div className="flex items-start gap-3">
                    <p className="text-right text-lg font-black text-slate-900">{formatMoney(item.lineTotal)}</p>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={`Remove ${item.productName}`}
                      className="rounded-full border border-slate-200 px-3 text-slate-500 hover:bg-red-50 hover:text-red-600"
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

      <div className="border-t border-slate-200 bg-slate-950 px-6 py-5 text-white">
        <dl className="space-y-3 text-sm">
          <div className="flex items-center justify-between">
            <dt className="uppercase tracking-[0.2em] text-slate-400">Subtotal</dt>
            <dd className="text-base font-semibold">{formatMoney(subTotal)}</dd>
          </div>
          <div className="flex items-center justify-between">
            <dt className="uppercase tracking-[0.2em] text-slate-400">Tax</dt>
            <dd className="text-base font-semibold">{formatMoney(taxTotal)}</dd>
          </div>
          <div className="flex items-center justify-between border-t border-slate-800 pt-3">
            <dt className="text-lg font-bold uppercase tracking-[0.2em] text-white">Total</dt>
            <dd className="text-3xl font-black">{formatMoney(total)}</dd>
          </div>
        </dl>

        <Button
          type="button"
          variant="danger"
          className="mt-5 w-full"
          onClick={cart.clearCart}
        >
          Clear Cart
        </Button>
      </div>
    </section>
  );
}
