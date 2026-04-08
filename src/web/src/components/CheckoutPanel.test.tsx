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
    const payBtn = screen.getByRole('button', { name: /PAY NOW/i });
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
    const payBtn = screen.getByRole('button', { name: /PAY NOW/i });
    expect(payBtn).not.toBeDisabled();
    fireEvent.click(payBtn);
    expect(onPayClick).toHaveBeenCalled();
  });

  it('does not render a cancel transaction button', () => {
    const cart = {
      items: [],
      getSubTotal: () => 0,
      getTaxTotal: () => 0,
      getTotal: () => 0,
      clearCart: vi.fn(),
    } as any;

    render(<CheckoutPanel cart={cart} onPayClick={vi.fn()} />);
    expect(screen.queryByRole('button', { name: 'Cancel Transaction' })).not.toBeInTheDocument();
  });
});
