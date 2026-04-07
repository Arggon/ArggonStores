import { useState } from 'react';
import { Cart } from '../components/Cart';
import { ProductSearch } from '../components/ProductSearch';
import { WeightEntryModal } from '../components/WeightEntryModal';
import { CheckoutPanel } from '../components/CheckoutPanel';
import { CashPaymentModal } from '../components/CashPaymentModal';
import { Receipt } from '../components/Receipt';
import { Toast } from '../components/ui/Toast';
import { useAuth } from '../context/AuthContext';
import { useCart } from '../hooks/useCart';
import { useSale } from '../hooks/useSale';
import { roundMoney } from '../utils/money';
import type { CartItem } from '../types/cart';
import type { ProductDto } from '../types/product';
import type { CreateSaleRequest, CreateSaleResponse } from '../types/sale';

interface CheckoutProps {
  enqueueAndTrySync: (sale: CreateSaleRequest) => Promise<void>;
  lastSyncError: string | null;
}

function isNetworkError(error: unknown) {
  return error instanceof TypeError || (error instanceof Error && error.message.toLowerCase().includes('fetch'));
}

function buildOfflineReceipt(saleRequest: CreateSaleRequest, cartItems: CartItem[], cashierName: string): CreateSaleResponse {
  const subTotal = roundMoney(cartItems.reduce((sum, item) => sum + item.lineTotal, 0));
  const taxTotal = roundMoney(cartItems.reduce((sum, item) => sum + (item.lineTotal * item.taxRate), 0));
  const total = roundMoney(subTotal + taxTotal);

  return {
    id: saleRequest.externalId,
    externalId: saleRequest.externalId,
    receiptNumber: `PENDING-${saleRequest.externalId.slice(0, 8)}`,
    items: cartItems.map((item, index) => ({
      id: `${saleRequest.externalId}-${index}`,
      productId: item.productId.toString(),
      productName: item.productName,
      barcode: item.barcode ?? '',
      unitPrice: item.unitPrice,
      quantity: item.unitType === 'Weight' ? (item.weight ?? 0) : item.quantity,
      taxRate: item.taxRate,
      lineTotal: item.lineTotal,
    })),
    subTotal,
    taxTotal,
    total,
    cashTendered: saleRequest.cashTendered,
    changeGiven: roundMoney(saleRequest.cashTendered - total),
    cashierName,
    createdAt: new Date().toISOString(),
  };
}

export function Checkout({ enqueueAndTrySync, lastSyncError }: CheckoutProps) {
  const cart = useCart();
  const { createSale } = useSale();
  const { user } = useAuth();
  const [weightedProduct, setWeightedProduct] = useState<ProductDto | null>(null);
  const [showPayModal, setShowPayModal] = useState(false);
  const [completedSale, setCompletedSale] = useState<CreateSaleResponse | null>(null);
  const [statusMessage, setStatusMessage] = useState<string | null>(null);

  const handleProductSelect = (product: ProductDto) => {
    cart.addItem(product);
  };

  const handleWeightRequired = (product: ProductDto) => {
    setWeightedProduct(product);
  };

  const handleCompleteSale = async (saleRequest: CreateSaleRequest) => {
    try {
      const response = await createSale(saleRequest);
      setCompletedSale(response);
      setShowPayModal(false);
      setStatusMessage(`Sale #${response.receiptNumber} completed`);
      cart.clearCart();
      return;
    } catch (error) {
      if (!navigator.onLine || isNetworkError(error)) {
        await enqueueAndTrySync(saleRequest);
        setCompletedSale(buildOfflineReceipt(
          saleRequest,
          [...cart.items],
          user?.displayName || user?.username || 'Cashier',
        ));
        setShowPayModal(false);
        setStatusMessage(`Sale queued offline as PENDING-${saleRequest.externalId.slice(0, 8)}`);
        cart.clearCart();
        return;
      }

      throw error;
    }
  };

  if (completedSale) {
    return (
      <>
        {statusMessage && <Toast message={statusMessage} type="success" onClose={() => setStatusMessage(null)} />}
        {lastSyncError && <Toast message={lastSyncError} type="error" onClose={() => undefined} />}
        <Receipt 
        sale={completedSale} 
        onNewSale={() => {
          setCompletedSale(null);
          cart.clearCart();
        }} 
        />
      </>
    );
  }

  return (
    <div className="grid h-full gap-6 lg:grid-cols-[minmax(0,1.15fr)_minmax(22rem,0.85fr)]">
      {statusMessage && <Toast message={statusMessage} type="success" onClose={() => setStatusMessage(null)} />}
      {lastSyncError && <Toast message={lastSyncError} type="error" onClose={() => undefined} />}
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
        onComplete={handleCompleteSale}
        onCancel={() => setShowPayModal(false)}
        cart={cart}
      />
    </div>
  );
}

