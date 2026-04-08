import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { UseCartResult } from '../hooks/useCart';
import { CashPaymentModal } from './CashPaymentModal';
import { formatMoney } from '../utils/money';

describe('CashPaymentModal', () => {
  const mockCart: UseCartResult = {
    items: [{ productId: '1', productName: 'Milk', barcode: '123', unitType: 'Unit', unitPrice: 5, taxRate: 0.08, quantity: 2, lineTotal: 10 }],
    addItem: vi.fn(),
    removeItem: vi.fn(),
    updateQuantity: vi.fn(),
    clearCart: vi.fn(),
    getSubTotal: vi.fn(),
    getTaxTotal: vi.fn(),
    getTotal: vi.fn(),
  };

  it('returns null when isOpen is false', () => {
    const { container } = render(<CashPaymentModal isOpen={false} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    expect(container).toBeEmptyDOMElement();
  });

  it('shows Amount Due when isOpen is true', async () => {
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    expect(screen.getByText('Amount Due')).toBeInTheDocument();
    expect(screen.getByText(formatMoney(10))).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Complete Sale' })).toHaveFocus();
    });
  });

  it('Complete Sale disabled when cash < total', async () => {
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    
    // Simulate entry of "5"
    fireEvent.click(screen.getByText('5'));
    await userEvent.setup().keyboard('{Enter}');

    const completeBtn = screen.getByRole('button', { name: 'Complete Sale' });
    expect(completeBtn).toHaveAttribute('aria-disabled', 'true');
    // Change Due is now shown in the sidebar (CheckoutPanel), not in this modal
    expect(screen.queryByText('Change Due')).not.toBeInTheDocument();
    expect(screen.queryByText('Insufficient')).not.toBeInTheDocument();
  });

  it('Complete Sale enabled and calls onComplete when cash >= total', async () => {
    const onComplete = vi.fn().mockResolvedValue(undefined);
    render(<CashPaymentModal isOpen={true} total={10} onComplete={onComplete} onCancel={vi.fn()} cart={mockCart} />);

    // Enter "20"
    fireEvent.click(screen.getByText('2'));
    fireEvent.click(screen.getByText('0'));
    await userEvent.setup().keyboard('{Enter}');

    const completeBtn = screen.getByRole('button', { name: 'Complete Sale' });
    expect(completeBtn).not.toBeDisabled();
    // Change Due is now shown in the sidebar (CheckoutPanel), not in this modal
    expect(screen.queryByText('Change Due')).not.toBeInTheDocument();
    expect(screen.getAllByText(formatMoney(10)).length).toBeGreaterThanOrEqual(1);

    fireEvent.click(completeBtn);

    await waitFor(() => {
      expect(onComplete).toHaveBeenCalledWith({
        externalId: expect.any(String),
        cashTendered: 20,
        items: [{ productId: '1', quantity: 2 }],
      });
    });
  });

  it('cancels on Escape', async () => {
    const onCancel = vi.fn();
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={onCancel} cart={mockCart} externalCashTendered={10} />);

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Complete Sale' })).toHaveFocus();
    });
    await userEvent.setup().keyboard('{Escape}');

    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it('submits on Enter when complete sale is focused and cash is sufficient', async () => {
    const onComplete = vi.fn().mockResolvedValue(undefined);
    render(<CashPaymentModal isOpen={true} total={10} onComplete={onComplete} onCancel={vi.fn()} cart={mockCart} externalCashTendered={10} />);

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Complete Sale' })).toHaveFocus();
    });
    await userEvent.setup().keyboard('{Enter}');

    await waitFor(() => {
      expect(onComplete).toHaveBeenCalledWith({
        externalId: expect.any(String),
        cashTendered: 10,
        items: [{ productId: '1', quantity: 2 }],
      });
    });
  });
});
