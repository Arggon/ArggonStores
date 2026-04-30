import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { Cart } from './Cart';

function createCartOverrides() {
  return {
    items: [
      {
        productId: 1,
        productName: 'Whole Milk 1L',
        barcode: '10001',
        unitType: 'Unit' as const,
        unitPrice: 3.99,
        taxRate: 0.07,
        quantity: 2,
        lineTotal: 7.98,
      },
      {
        productId: 2,
        productName: 'Bananas',
        barcode: '20002',
        unitType: 'Weight' as const,
        unitPrice: 1.29,
        taxRate: 0.05,
        quantity: 1,
        weight: 1.5,
        lineTotal: 1.94,
      },
    ],
    addItem: vi.fn(),
    removeItem: vi.fn(),
    updateQuantity: vi.fn(),
    clearCart: vi.fn(),
    getSubTotal: vi.fn(() => 9.92),
    getTaxTotal: vi.fn(() => 0.66),
    getTotal: vi.fn(() => 10.58),
  };
}

describe('Cart', () => {
  it('shows empty state when cart has no items', () => {
    render(
      <Cart
        cart={{
          items: [],
          addItem: vi.fn(),
          removeItem: vi.fn(),
          updateQuantity: vi.fn(),
          clearCart: vi.fn(),
          getSubTotal: () => 0,
          getTaxTotal: () => 0,
          getTotal: () => 0,
        }}
      />,
    );

    expect(screen.getByText('Escanea un producto para comenzar')).toBeInTheDocument();
    expect(screen.getByText('Subtotal')).toBeInTheDocument();
    expect(screen.getByText('Impuesto')).toBeInTheDocument();
    expect(screen.getByText('Total')).toBeInTheDocument();
  });

  it('renders unit and weighable items with totals', () => {
    render(<Cart cart={createCartOverrides()} />);

    expect(screen.getByText('Whole Milk 1L')).toBeInTheDocument();
    expect(screen.getByText('×2 @ $3.99')).toBeInTheDocument();
    expect(screen.getByText('$7.98')).toBeInTheDocument();

    expect(screen.getByText('Bananas')).toBeInTheDocument();
    expect(screen.getByText('1.5kg × $1.29/kg')).toBeInTheDocument();
    expect(screen.getByText('$1.94')).toBeInTheDocument();

    expect(screen.getByText('$9.92')).toBeInTheDocument();
    expect(screen.getByText('$0.66')).toBeInTheDocument();
    expect(screen.getByText('$10.58')).toBeInTheDocument();
  });

  it('removes individual lines and clears the cart', async () => {
    const user = userEvent.setup();
    const cart = createCartOverrides();

    render(<Cart cart={cart} />);

    await user.click(screen.getByRole('button', { name: 'Remove Whole Milk 1L' }));
    expect(cart.removeItem).toHaveBeenCalledWith(0);

    await user.click(screen.getByRole('button', { name: 'Vaciar Carrito' }));
    expect(cart.clearCart).toHaveBeenCalledTimes(1);
  });
});
