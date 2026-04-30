import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent } from '@testing-library/react';
import { CheckoutPanel } from './CheckoutPanel';

describe('CheckoutPanel', () => {
  it('disables Pay button when cart is empty', () => {
    const cart = {
      items: [],
      getSubTotal: () => 0,
      getTaxTotal: () => 0,
      getTotal: () => 0,
      clearCart: vi.fn(),
    } as any;

    render(<CheckoutPanel cart={cart} onPayClick={vi.fn()} />);
    const payBtn = screen.getByRole('button', { name: /PAGAR AHORA/i });
    expect(payBtn).toBeDisabled();
  });

  it('enables Pay button when cart has items and calls onPayClick', () => {
    const onPayClick = vi.fn();
    const cart = {
      items: [{ productId: '1', quantity: 1 }],
      getSubTotal: () => 10,
      getTaxTotal: () => 1,
      getTotal: () => 11,
      clearCart: vi.fn(),
    } as any;

    render(<CheckoutPanel cart={cart} onPayClick={onPayClick} />);
    const payBtn = screen.getByRole('button', { name: /PAGAR AHORA/i });
    expect(payBtn).not.toBeDisabled();
    fireEvent.click(payBtn);
    expect(onPayClick).toHaveBeenCalled();
  });

  it('shows received cash and change when cashTendered covers total', () => {
    const cart = {
      items: [{ productId: '1', quantity: 1 }],
      getSubTotal: () => 10,
      getTaxTotal: () => 1,
      getTotal: () => 11,
      clearCart: vi.fn(),
    } as any;

    render(<CheckoutPanel cart={cart} onPayClick={vi.fn()} cashTendered={20} />);

    expect(screen.getByText(/Recibido/i)).toBeInTheDocument();
    expect(screen.getByText(/Cambio/i)).toBeInTheDocument();
    expect(screen.getByText(/20\.00/)).toBeInTheDocument();
    expect(screen.getByText(/9\.00/)).toBeInTheDocument();
  });

  it('shows Insuficiente when cashTendered is below total', () => {
    const cart = {
      items: [{ productId: '1', quantity: 1 }],
      getSubTotal: () => 90,
      getTaxTotal: () => 10,
      getTotal: () => 100,
      clearCart: vi.fn(),
    } as any;

    render(<CheckoutPanel cart={cart} onPayClick={vi.fn()} cashTendered={50} />);

    expect(screen.getByText(/Recibido/i)).toBeInTheDocument();
    expect(screen.getByText(/Cambio/i)).toBeInTheDocument();
    expect(screen.getByText(/50\.00/)).toBeInTheDocument();
    expect(screen.getByText(/Insuficiente/i)).toBeInTheDocument();
  });
});
