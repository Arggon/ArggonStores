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
        <p className="text-xs font-semibold uppercase tracking-[0.3em] text-on-surface-variant">Venta actual</p>
        <h2 className="mt-2 text-2xl font-black text-on-surface">Carrito</h2>
      </div>

      <div className="flex-1 overflow-y-auto px-4 py-4">
        {cart.items.length === 0 ? (
          <div className="flex h-full min-h-64 items-center justify-center rounded-2xl bg-surface-container-low px-6 text-center text-lg font-medium text-on-surface-variant">
            Escanea un producto para comenzar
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

                  <div className="flex items-center gap-2">
                    <div className="flex items-center gap-1 bg-surface-container-high rounded-lg px-1">
                      <button
                        type="button"
                        className="w-7 h-7 flex items-center justify-center text-on-surface-variant hover:text-on-surface hover:bg-surface-container-highest rounded transition-colors"
                        onClick={() => {
                          const idx = cart.items.indexOf(item);
                          if (item.unitType === 'Weight') {
                            const newWeight = Math.max(0.1, (item.weight ?? 0) - 0.5);
                            cart.updateQuantity(idx, newWeight);
                          } else {
                            const newQty = item.quantity - 1;
                            if (newQty <= 0) {
                              cart.removeItem(idx);
                            } else {
                              cart.updateQuantity(idx, newQty);
                            }
                          }
                        }}
                      >
                        <span className="text-lg font-bold">−</span>
                      </button>
                      <input
                        type="number"
                        className="w-12 text-center text-sm font-bold text-on-surface bg-transparent border-none focus:ring-0 p-0 [-moz-appearance:textfield] [&::-webkit-outer-spin-button]:appearance-none [&::-webkit-inner-spin-button]:appearance-none]"
                        defaultValue={item.unitType === 'Weight' ? item.weight : item.quantity}
                        onKeyDown={(e) => {
                          if (e.key === 'Enter') {
                            e.preventDefault();
                            const idx = cart.items.indexOf(item);
                            const val = Number(e.currentTarget.value);
                            if (item.unitType === 'Weight') {
                              if (val <= 0) {
                                cart.removeItem(idx);
                              } else {
                                cart.updateQuantity(idx, val);
                              }
                            } else {
                              if (val <= 0) {
                                cart.removeItem(idx);
                              } else {
                                cart.updateQuantity(idx, val);
                              }
                            }
                            e.currentTarget.blur();
                          }
                        }}
                        onBlur={(e) => {
                          const idx = cart.items.indexOf(item);
                          const val = Number(e.target.value);
                          if (item.unitType === 'Weight') {
                            if (val <= 0) {
                              cart.removeItem(idx);
                            } else {
                              cart.updateQuantity(idx, val);
                            }
                          } else {
                            if (val <= 0) {
                              cart.removeItem(idx);
                            } else {
                              cart.updateQuantity(idx, val);
                            }
                          }
                        }}
                        step={item.unitType === 'Weight' ? 0.1 : 1}
                        min={0}
                      />
                      <button
                        type="button"
                        className="w-7 h-7 flex items-center justify-center text-on-surface-variant hover:text-on-surface hover:bg-surface-container-highest rounded transition-colors"
                        onClick={() => {
                          const idx = cart.items.indexOf(item);
                          if (item.unitType === 'Weight') {
                            cart.updateQuantity(idx, (item.weight ?? 0) + 0.5);
                          } else {
                            cart.updateQuantity(idx, item.quantity + 1);
                          }
                        }}
                      >
                        <span className="text-lg font-bold">+</span>
                      </button>
                    </div>
                    <p className="text-right text-lg font-black text-on-surface w-20">{formatMoney(item.lineTotal)}</p>
                    <Button
                      type="button"
                      variant="ghost"
                      size="sm"
                      aria-label={`Remove ${item.productName}`}
                      className="rounded-full px-2 text-on-surface-variant hover:text-error transition-colors"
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
            <dt className="uppercase tracking-[0.2em] text-surface-container-high">Impuesto</dt>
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
          Vaciar Carrito
        </Button>

      </div>
    </section>
  );
}
