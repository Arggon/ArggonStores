import { render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { useState } from 'react';
import { beforeEach, describe, expect, it, vi } from 'vitest';

const mockCreateSale = vi.fn();
const mockEnqueueAndTrySync = vi.fn();

const mockUnitProduct = {
  id: 'prod-1',
  name: 'Milk',
  barcode: '123456789',
  unitType: 'Unit',
  taxRate: 0.07,
  price: 2.99,
};

const mockWeightProduct = {
  id: 'prod-2',
  name: 'Bananas',
  barcode: '20002',
  unitType: 'Weight',
  taxRate: 0.05,
  price: 1.29,
};

const buildCashSaleRequest = () => ({
  externalId: 'sale-12345678',
  cashTendered: 10,
  items: mockCart.items.map((item) => ({
    productId: item.productId,
    quantity: item.unitType === 'Weight' ? (item.weight ?? 0) : item.quantity,
  })),
});

type CashSaleRequest = ReturnType<typeof buildCashSaleRequest>;

const checkoutTestFlags = globalThis as typeof globalThis & {
  __useRealCheckoutPanel?: boolean;
  __useRealNumericKeypad?: boolean;
  __useRealCashPaymentModal?: boolean;
};

const mockCart = {
  items: [] as Array<{
    productId: string;
    productName: string;
    barcode: string | null;
    unitPrice: number;
    quantity: number;
    weight?: number;
    unitType: 'Unit' | 'Weight';
    taxRate: number;
    lineTotal: number;
  }>,
  addItem: vi.fn((product: any, weight?: number, quantity = 1) => {
    const nextItem = {
      productId: String(product.id),
      productName: product.name,
      barcode: product.barcode ?? null,
      unitPrice: product.price,
      quantity,
      weight,
      unitType: product.unitType,
      taxRate: product.taxRate,
      lineTotal: product.unitType === 'Weight' ? (product.price * (weight ?? 0)) : product.price * quantity,
    };
    mockCart.items.push(nextItem);
  }),
  clearCart: vi.fn(() => {
    mockCart.items = [];
  }),
  getSubTotal: vi.fn(() => mockCart.items.reduce((sum, item) => sum + item.lineTotal, 0)),
  getTaxTotal: vi.fn(() =>
    mockCart.items.reduce(
      (sum, item) => sum + Math.round((item.lineTotal * item.taxRate + Number.EPSILON) * 100) / 100,
      0,
    ),
  ),
  getTotal: vi.fn(() => {
    const subTotal = mockCart.items.reduce((sum, item) => sum + item.lineTotal, 0);
    const taxTotal = mockCart.items.reduce(
      (sum, item) => sum + Math.round((item.lineTotal * item.taxRate + Number.EPSILON) * 100) / 100,
      0,
    );

    return subTotal + taxTotal;
  }),
  removeItem: vi.fn((index: number) => {
    mockCart.items.splice(index, 1);
  }),
  updateQuantity: vi.fn((index: number, qty: number) => {
    if (mockCart.items[index]) {
      mockCart.items[index].quantity = qty;
      mockCart.items[index].lineTotal = mockCart.items[index].unitPrice * qty;
    }
  }),
};

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(() => ({
    user: { id: 'user-1', username: 'cashier1', fullName: 'Cashier One' },
    token: 'tok',
    storeId: 'store-1',
  })),
}));

vi.mock('../hooks/useCart', () => ({
  useCart: vi.fn(() => mockCart),
}));

vi.mock('../hooks/useSale', () => ({
  useSale: vi.fn(() => ({
    createSale: mockCreateSale,
  })),
}));

vi.mock('../components/ProductSearch', () => ({
  ProductSearch: ({
    onProductSelect,
    onWeightRequired,
  }: {
    onProductSelect: (product: typeof mockUnitProduct) => void;
    onWeightRequired: (product: typeof mockWeightProduct) => void;
  }) => (
    <div>
      <h2>Product Search</h2>
      <button type="button" onClick={() => onProductSelect(mockUnitProduct)}>
        Add Milk
      </button>
      <button type="button" onClick={() => onWeightRequired(mockWeightProduct)}>
        Add Bananas
      </button>
    </div>
  ),
}));

vi.mock('../components/CartItemsGrid', () => ({
  CartItemsGrid: ({ cart }: { cart: typeof mockCart }) => (
    <div>
      <h2>Cart Items</h2>
      <div>Items: {cart.items.length}</div>
      {cart.items.map((item) => (
        <div key={`${item.productId}-${item.quantity}`}>{item.productName}</div>
      ))}
    </div>
  ),
}));

vi.mock('../components/Cart', () => ({
  Cart: ({ cart }: { cart: typeof mockCart }) => (
    <aside>
      <h2>Cart</h2>
      <div>Cart total: {cart.getTotal().toFixed(2)}</div>
    </aside>
  ),
}));

vi.mock('../components/CheckoutPanel', async () => {
  const actual = await vi.importActual<typeof import('../components/CheckoutPanel')>('../components/CheckoutPanel');

  return {
    CheckoutPanel: (props: Parameters<typeof actual.CheckoutPanel>[0]) =>
      checkoutTestFlags.__useRealCheckoutPanel ? (
        <actual.CheckoutPanel {...props} />
      ) : (
        <section>
          <h2>Checkout Panel</h2>
          <div>Cash tendered: {props.cashTendered}</div>
          <button type="button" onClick={props.onPayClick}>
            Pay
          </button>
        </section>
      ),
  };
});

vi.mock('../components/UnitProductModal', () => ({
  UnitProductModal: ({ product, onConfirm, onCancel }: { product: typeof mockUnitProduct | null; onConfirm: (quantity: number) => void; onCancel: () => void }) =>
    product ? (
      <div>
        <h2>Unit Product Modal</h2>
        <button type="button" onClick={() => onConfirm(2)}>
          Confirm Unit Product
        </button>
        <button type="button" onClick={onCancel}>
          Cancel Unit Product
        </button>
      </div>
    ) : null,
}));

vi.mock('../components/WeightEntryModal', () => ({
  WeightEntryModal: ({
    product,
    onConfirm,
    onCancel,
  }: {
    product: typeof mockWeightProduct | null;
    onConfirm: (weight: number) => void;
    onCancel: () => void;
  }) =>
    product ? (
      <div>
        <h2>Weight Entry Modal</h2>
        <div>{product.name}</div>
        <button type="button" onClick={() => onConfirm(1.5)}>
          Confirm Weight
        </button>
        <button type="button" onClick={onCancel}>
          Cancel Weight
        </button>
      </div>
    ) : null,
}));

vi.mock('../components/CashPaymentModal', async () => {
  const actual = await vi.importActual<typeof import('../components/CashPaymentModal')>('../components/CashPaymentModal');

  return {
    CashPaymentModal: (props: { isOpen: boolean; onComplete: (saleRequest: CashSaleRequest) => Promise<void>; onCancel: () => void }) => {
      if (checkoutTestFlags.__useRealCashPaymentModal) {
        return <actual.CashPaymentModal {...props} total={mockCart.getTotal()} cart={mockCart} />;
      }

      const [paymentError, setPaymentError] = useState<string | null>(null);

      return props.isOpen ? (
        <div>
          <h2>Cash Payment Modal</h2>
          {paymentError ? <div role="alert">{paymentError}</div> : null}
          <button
            type="button"
            onClick={() => {
              void props.onComplete(buildCashSaleRequest()).catch(() => {
                setPaymentError('Payment failed');
              });
            }}
          >
            Complete Payment
          </button>
          <button type="button" onClick={props.onCancel}>
            Cancel Payment
          </button>
        </div>
      ) : null;
    },
  };
});

vi.mock('../components/Receipt', () => ({
  Receipt: ({ sale, onNewSale }: { sale: { receiptNumber: string }; onNewSale: () => void }) => (
    <div>
      <h2>Receipt</h2>
      <div>Receipt #{sale.receiptNumber}</div>
      <button type="button" onClick={onNewSale}>
        Nueva Venta
      </button>
    </div>
  ),
}));

vi.mock('../components/ui/NumericKeypad', async () => {
  const actual = await vi.importActual<typeof import('../components/ui/NumericKeypad')>('../components/ui/NumericKeypad');

  return {
    NumericKeypad: (props: Parameters<typeof actual.NumericKeypad>[0]) =>
      checkoutTestFlags.__useRealNumericKeypad ? <actual.NumericKeypad {...props} /> : null,
  };
});

vi.mock('../components/ui/Toast', () => ({
  Toast: ({ message, type }: { message: string; type?: 'success' | 'error' }) => (
    <div role={type === 'error' ? 'alert' : 'status'}>{message}</div>
  ),
}));

import { Checkout } from './Checkout';

describe('Checkout', () => {
  beforeEach(() => {
    vi.restoreAllMocks();
    vi.clearAllMocks();
    mockCart.items = [];
    checkoutTestFlags.__useRealCheckoutPanel = false;
    checkoutTestFlags.__useRealNumericKeypad = false;
    checkoutTestFlags.__useRealCashPaymentModal = false;
  });

  it('renders the main checkout layout', () => {
    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    expect(screen.getByText('Product Search')).toBeInTheDocument();
    expect(screen.getByText('Cart')).toBeInTheDocument();
    expect(screen.getByText('Checkout Panel')).toBeInTheDocument();
    expect(screen.getByText('Cart Items')).toBeInTheDocument();
  });

  it('adds a product to the cart through the selection flow', async () => {
    const user = userEvent.setup();
    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));

    expect(mockCart.addItem).toHaveBeenCalledWith(mockUnitProduct, undefined, 2);
    expect(screen.getByText('Milk')).toBeInTheDocument();
    expect(screen.getByText('Items: 1')).toBeInTheDocument();
  });

  it('adds a weighted product to the cart through the weight entry flow', async () => {
    const user = userEvent.setup();
    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Bananas' }));
    expect(screen.getByText('Weight Entry Modal')).toBeInTheDocument();
    expect(screen.getByText('Bananas')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Confirm Weight' }));

    await waitFor(() => expect(mockCart.addItem).toHaveBeenCalledWith(mockWeightProduct, 1.5));
    expect(screen.getByText('Bananas')).toBeInTheDocument();
    expect(screen.getByText('Items: 1')).toBeInTheDocument();
  });

  it('opens the payment modal and completes the sale', async () => {
    const user = userEvent.setup();
    mockCreateSale.mockResolvedValueOnce({
      id: 'sale-12345678',
      externalId: 'sale-12345678',
      receiptNumber: 'T001-2026',
      items: [],
      subTotal: 0,
      taxTotal: 0,
      total: 0,
      cashTendered: 10,
      changeGiven: 10,
      cashierName: 'Cashier One',
      createdAt: '2026-04-30T00:00:00Z',
    });

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));

    const expectedCashSaleRequest = buildCashSaleRequest();

    await user.click(screen.getByRole('button', { name: 'Pay' }));
    expect(screen.getByText('Cash Payment Modal')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: 'Complete Payment' }));

    await waitFor(() =>
      expect(mockCreateSale).toHaveBeenCalledWith(
        expect.objectContaining(expectedCashSaleRequest),
      ),
    );
    expect(mockCart.clearCart).toHaveBeenCalled();
    expect(screen.getByText('Receipt')).toBeInTheDocument();
    expect(screen.getByText('Receipt #T001-2026')).toBeInTheDocument();
  });

  it('sends the correct quantity for weighted items when completing cash payment', async () => {
    const user = userEvent.setup();
    mockCreateSale.mockResolvedValueOnce({
      id: 'sale-12345678',
      externalId: 'sale-12345678',
      receiptNumber: 'T001-2026',
      items: [],
      subTotal: 0,
      taxTotal: 0,
      total: 0,
      cashTendered: 10,
      changeGiven: 10,
      cashierName: 'Cashier One',
      createdAt: '2026-04-30T00:00:00Z',
    });

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Bananas' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Weight' }));
    await user.click(screen.getByRole('button', { name: 'Pay' }));
    await user.click(screen.getByRole('button', { name: 'Complete Payment' }));

    await waitFor(() =>
      expect(mockCreateSale).toHaveBeenCalledWith(
        expect.objectContaining({
          items: expect.arrayContaining([
            expect.objectContaining({
              productId: mockWeightProduct.id,
              quantity: 1.5,
            }),
          ]),
        }),
      ),
    );
  });

  it('shows entered cash and change in the real checkout panel', async () => {
    const user = userEvent.setup();
    checkoutTestFlags.__useRealCheckoutPanel = true;
    checkoutTestFlags.__useRealNumericKeypad = true;

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));
    await user.click(screen.getByRole('button', { name: /PAGAR AHORA/i }));
    await user.click(screen.getByRole('button', { name: '2' }));
    await user.click(screen.getByRole('button', { name: '0' }));

    expect(screen.getByText('Recibido')).toBeInTheDocument();
    expect(screen.getByText('$20.00')).toBeInTheDocument();
    expect(screen.getByText('Cambio')).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByText((_, element) => element?.textContent === '$13.60')).toBeInTheDocument();
    });
  });

  it('queues the sale locally after createSale fails when offline', async () => {
    const user = userEvent.setup();
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(false);
    mockCreateSale.mockRejectedValueOnce(new Error('Network down'));

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));
    const expectedCashSaleRequest = buildCashSaleRequest();
    await user.click(screen.getByRole('button', { name: 'Pay' }));
    await user.click(screen.getByRole('button', { name: 'Complete Payment' }));

    await waitFor(() => expect(mockEnqueueAndTrySync).toHaveBeenCalledWith(expectedCashSaleRequest));
    expect(mockCreateSale).toHaveBeenCalledWith(expectedCashSaleRequest);
    expect(screen.getByText('Venta en cola sin conexión como PENDIENTE-sale-123')).toBeInTheDocument();
  });

  it('queues the sale locally when a network error happens online', async () => {
    const user = userEvent.setup();
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true);
    mockCreateSale.mockRejectedValueOnce(new TypeError('fetch failed'));

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));
    const expectedCashSaleRequest = buildCashSaleRequest();
    await user.click(screen.getByRole('button', { name: 'Pay' }));
    await user.click(screen.getByRole('button', { name: 'Complete Payment' }));

    await waitFor(() => expect(mockEnqueueAndTrySync).toHaveBeenCalledWith(expectedCashSaleRequest));
    expect(mockCreateSale).toHaveBeenCalledWith(expectedCashSaleRequest);
    expect(screen.getByText(/pendiente/i)).toBeInTheDocument();
  });

  it('queues a weighted sale offline with the exact weight quantity preserved', async () => {
    const user = userEvent.setup();
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true);
    mockCreateSale.mockRejectedValueOnce(new Error('fetch failed'));

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Bananas' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Weight' }));

    const expectedCashSaleRequest = buildCashSaleRequest();

    await user.click(screen.getByRole('button', { name: 'Pay' }));
    await user.click(screen.getByRole('button', { name: 'Complete Payment' }));

    await waitFor(() => expect(mockEnqueueAndTrySync).toHaveBeenCalledWith(expectedCashSaleRequest));
    expect(mockCreateSale).toHaveBeenCalledWith(expectedCashSaleRequest);
    expect(mockEnqueueAndTrySync).toHaveBeenCalledWith(
      expect.objectContaining({
        items: expect.arrayContaining([
          expect.objectContaining({
            productId: mockWeightProduct.id,
            quantity: 1.5,
          }),
        ]),
      }),
    );
    expect(screen.getByText('Venta en cola sin conexión como PENDIENTE-sale-123')).toBeInTheDocument();
  });

  it('shows the last sync error toast when present', () => {
    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError="No se pudo sincronizar" />);

    expect(screen.getByRole('alert')).toHaveTextContent('No se pudo sincronizar');
  });

  it('clears the cart and closes payment modal after starting a new sale', async () => {
    const user = userEvent.setup();
    mockCreateSale.mockResolvedValueOnce({
      id: 'sale-12345678',
      externalId: 'sale-12345678',
      receiptNumber: 'T001-2026',
      items: [],
      subTotal: 0,
      taxTotal: 0,
      total: 0,
      cashTendered: 10,
      changeGiven: 10,
      cashierName: 'Cashier One',
      createdAt: '2026-04-30T00:00:00Z',
    });

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));
    await user.click(screen.getByRole('button', { name: 'Pay' }));
    await user.click(screen.getByRole('button', { name: 'Complete Payment' }));

    await waitFor(() => expect(screen.getByText('Receipt')).toBeInTheDocument());

    await user.click(screen.getByRole('button', { name: 'Nueva Venta' }));

    expect(mockCart.clearCart).toHaveBeenCalledTimes(2);
    expect(screen.queryByText('Cash Payment Modal')).not.toBeInTheDocument();
    expect(screen.getByText('Cart total: 0.00')).toBeInTheDocument();
  });

  it('shows an error state in the real cash payment modal when payment creation fails', async () => {
    const user = userEvent.setup();
    vi.spyOn(navigator, 'onLine', 'get').mockReturnValue(true);
    mockCreateSale.mockRejectedValueOnce(new Error('Server down'));
    checkoutTestFlags.__useRealNumericKeypad = true;
    checkoutTestFlags.__useRealCashPaymentModal = true;

    render(<Checkout enqueueAndTrySync={mockEnqueueAndTrySync} lastSyncError={null} />);

    await user.click(screen.getByRole('button', { name: 'Add Milk' }));
    await user.click(screen.getByRole('button', { name: 'Confirm Unit Product' }));
    await user.click(screen.getByRole('button', { name: '2' }));
    await user.click(screen.getByRole('button', { name: '0' }));
    await user.click(screen.getByRole('button', { name: 'Pay' }));
    await user.click(screen.getByRole('button', { name: 'Completar Venta' }));

    expect(mockEnqueueAndTrySync).not.toHaveBeenCalled();
    expect(await screen.findByRole('alert')).toHaveTextContent('Server down');
    expect(screen.queryByText('Receipt')).not.toBeInTheDocument();
    expect(screen.getByText('Monto a Pagar')).toBeInTheDocument();
    expect(mockCreateSale).toHaveBeenCalledTimes(1);
  });
});
