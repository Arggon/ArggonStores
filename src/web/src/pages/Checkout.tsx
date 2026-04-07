import { useState, useEffect } from 'react';
import { Cart } from '../components/Cart';
import { ProductSearch } from '../components/ProductSearch';
import { WeightEntryModal } from '../components/WeightEntryModal';
import { CheckoutPanel } from '../components/CheckoutPanel';
import { CashPaymentModal } from '../components/CashPaymentModal';
import { Toast } from '../components/ui/Toast';
import { useCart } from '../hooks/useCart';
import type { ProductDto } from '../types/product';
import type { CreateSaleResponse } from '../types/sale';

export function Checkout() {
  const cart = useCart();
  const [weightedProduct, setWeightedProduct] = useState<ProductDto | null>(null);
  const [showPayModal, setShowPayModal] = useState(false);
  const [completedSale, setCompletedSale] = useState<CreateSaleResponse | null>(null);

  useEffect(() => {
    if (completedSale) {
      const timer = setTimeout(() => {
        setCompletedSale(null);
      }, 3000);
      return () => clearTimeout(timer);
    }
  }, [completedSale]);

  const handleProductSelect = (product: ProductDto) => {
    cart.addItem(product);
  };

  const handleWeightRequired = (product: ProductDto) => {
    setWeightedProduct(product);
  };

  return (
    <div className="grid h-full gap-6 lg:grid-cols-[minmax(0,1.15fr)_minmax(22rem,0.85fr)]">
      {completedSale && (
        <Toast 
          message={`Sale #${completedSale.receiptNumber} completed`} 
          type="success" 
          onClose={() => setCompletedSale(null)} 
        />
      )}
      <section className="rounded-[2rem] border border-slate-200 bg-white p-6 shadow-[0_28px_80px_rgba(15,23,42,0.08)]">
        <div className="mb-6 rounded-[1.5rem] border border-slate-200 bg-[radial-gradient(circle_at_top_right,_rgba(59,130,246,0.16),_transparent_48%),linear-gradient(135deg,_#ffffff,_#f8fafc)] px-5 py-5">
          <p className="text-xs font-semibold uppercase tracking-[0.3em] text-slate-500">Grocery POS</p>
          <h1 className="mt-2 text-3xl font-black text-slate-900">Checkout</h1>
          <p className="mt-2 max-w-2xl text-sm text-slate-500">
            Search products, scan duplicates to increment quantities, and capture variable weights for produce.
          </p>
        </div>

        <ProductSearch onProductSelect={handleProductSelect} onWeightRequired={handleWeightRequired} />
      </section>

      <div>
        <Cart cart={cart} />
        <CheckoutPanel cart={cart} onPayClick={() => setShowPayModal(true)} onCancelClick={() => {}} />
      </div>

      <WeightEntryModal
        product={weightedProduct}
        onCancel={() => setWeightedProduct(null)}
        onConfirm={(weight) => {
          if (weightedProduct) {
            cart.addItem(weightedProduct, weight);
          }
          setWeightedProduct(null);
        }}
      />
      <CashPaymentModal
        isOpen={showPayModal}
        total={cart.getTotal()}
        onComplete={(res) => {
          setCompletedSale(res);
          setShowPayModal(false);
          cart.clearCart();
        }}
        onCancel={() => setShowPayModal(false)}
        cart={cart}
      />
    </div>
  );
}

