import type { UseCartResult } from '../hooks/useCart';
import { formatMoney } from '../utils/money';

export interface CartItemsGridProps {
  cart: UseCartResult;
}

function ProductImage({ name }: { name: string }) {
  return (
    <div className="w-full h-32 bg-gradient-to-br from-primary-fixed to-surface-container flex items-center justify-center">
      <span className="text-5xl font-black text-primary/20 uppercase">
        {name.charAt(0)}
      </span>
    </div>
  );
}

function getItemSummary(quantity: number, unitPrice: number, weight?: number) {
  if (typeof weight === 'number') {
    return `${weight}kg × ${formatMoney(unitPrice)}/kg`;
  }
  return `×${quantity} @ ${formatMoney(unitPrice)}`;
}

export function CartItemsGrid({ cart }: CartItemsGridProps) {
  const handleItemClick = (index: number, item: UseCartResult['items'][number]) => {
    if (item.unitType === 'Weight') {
      cart.updateQuantity(index, (item.weight ?? 0) + 1);
    } else {
      cart.updateQuantity(index, item.quantity + 1);
    }
  };

  if (cart.items.length === 0) {
    return (
      <div className="flex h-full min-h-64 items-center justify-center rounded-2xl bg-surface-container-low px-6 text-center text-lg font-medium text-on-surface-variant">
        Escanea un producto para comenzar
      </div>
    );
  }

  const keyedItems = cart.items.reduce<Array<{ item: UseCartResult['items'][number]; key: string; index: number }>>((collection, item, idx) => {
    const signature = `${item.productId}-${item.unitType}-${item.weight ?? item.quantity}-${item.lineTotal}`;
    const duplicateCount = collection.filter((entry) => entry.key.startsWith(signature)).length;

    collection.push({
      item,
      key: `${signature}-${duplicateCount + 1}`,
      index: idx,
    });

    return collection;
  }, []);

  return (
    <div id="pos-cart-items-grid" className="grid grid-cols-2 sm:grid-cols-3 md:grid-cols-4 lg:grid-cols-5 gap-4">
      {keyedItems.map(({ item, key, index }) => (
        <button
          type="button"
          key={key}
          className="group rounded-2xl bg-surface-container-low overflow-hidden shadow-sm hover:shadow-md hover:bg-surface-container-high transition-all duration-200 cursor-pointer text-left"
          onClick={() => handleItemClick(index, item)}
        >
          <ProductImage name={item.productName} />
          <div className="p-3">
            <p className="truncate text-sm font-bold text-on-surface">{item.productName}</p>
            <p className="mt-1 text-xs font-medium text-on-surface-variant">
              {getItemSummary(item.quantity, item.unitPrice, item.weight)}
            </p>
            <p className="mt-2 text-right text-sm font-black text-on-surface">
              {formatMoney(item.lineTotal)}
            </p>
          </div>
        </button>
      ))}
    </div>
  );
}
