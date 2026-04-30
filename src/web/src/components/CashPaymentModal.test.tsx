import { fireEvent, render, screen, waitFor } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { describe, expect, it, vi } from 'vitest';

import type { UseCartResult } from '../hooks/useCart';
import { formatMoney } from '../utils/money';
import { CashPaymentModal } from './CashPaymentModal';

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

  it('shows Monto a Pagar when isOpen is true', async () => {
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    expect(screen.getByText('Monto a Pagar')).toBeInTheDocument();
    expect(screen.getByText(formatMoney(10))).toBeInTheDocument();
    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Completar Venta' })).toHaveFocus();
    });
  });

  it('Complete Sale disabled when cash < total', async () => {
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    
    // Simulate entry of "5"
    fireEvent.click(screen.getByText('5'));
    await userEvent.setup().keyboard('{Enter}');

    const completeBtn = screen.getByRole('button', { name: 'Completar Venta' });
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

    const completeBtn = screen.getByRole('button', { name: 'Completar Venta' });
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

  it('submits weighted items using weight as quantity', async () => {
    const onComplete = vi.fn().mockResolvedValue(undefined);
    const weightedCart: UseCartResult = {
      ...mockCart,
      items: [
        {
          productId: 'banana-id',
          productName: 'Bananas',
          barcode: '456',
          unitType: 'Weight',
          unitPrice: 4,
          taxRate: 0.08,
          quantity: 1,
          weight: 1.5,
          lineTotal: 6,
        },
      ],
    };

    render(<CashPaymentModal isOpen={true} total={20} onComplete={onComplete} onCancel={vi.fn()} cart={weightedCart} />);

    fireEvent.click(screen.getByText('2'));
    fireEvent.click(screen.getByText('0'));
    await userEvent.setup().keyboard('{Enter}');

    const completeBtn = screen.getByRole('button', { name: 'Completar Venta' });
    fireEvent.click(completeBtn);

    await waitFor(() => {
      expect(onComplete).toHaveBeenCalledWith({
        externalId: expect.any(String),
        cashTendered: 20,
        items: [{ productId: 'banana-id', quantity: 1.5 }],
      });
    });

    const submittedItems = onComplete.mock.calls[0][0].items[0];
    expect(submittedItems).not.toHaveProperty('unitPrice');
    expect(submittedItems).not.toHaveProperty('lineTotal');
  });

  it('cancels on Escape', async () => {
    const onCancel = vi.fn();
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={onCancel} cart={mockCart} externalCashTendered={10} />);

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Completar Venta' })).toHaveFocus();
    });
    await userEvent.setup().keyboard('{Escape}');

    expect(onCancel).toHaveBeenCalledTimes(1);
  });

  it('does not cancel on Escape when keypad button has focus', () => {
    const onCancel = vi.fn();
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={onCancel} cart={mockCart} />);

    fireEvent.click(screen.getByRole('button', { name: '1' }));
    expect(document.getElementById('pos-cash-payment-keypad')).toHaveFocus();

    fireEvent.keyDown(window, { key: 'Escape' });

    expect(onCancel).not.toHaveBeenCalled();
  });

  it('submits on Enter when complete sale is focused and cash is sufficient', async () => {
    const onComplete = vi.fn().mockResolvedValue(undefined);
    render(<CashPaymentModal isOpen={true} total={10} onComplete={onComplete} onCancel={vi.fn()} cart={mockCart} externalCashTendered={10} />);

    await waitFor(() => {
      expect(screen.getByRole('button', { name: 'Completar Venta' })).toHaveFocus();
    });
    await userEvent.setup().keyboard('{Enter}');

    await waitFor(() => {
      expect(onComplete).toHaveBeenCalledTimes(1);
      expect(onComplete).toHaveBeenCalledWith({
        externalId: expect.any(String),
        cashTendered: 10,
        items: [{ productId: '1', quantity: 2 }],
      });
    });
  });

  it('does not cancel on Enter when cancel button is focused', async () => {
    const onComplete = vi.fn().mockResolvedValue(undefined);
    const onCancel = vi.fn();
    render(<CashPaymentModal isOpen={true} total={10} onComplete={onComplete} onCancel={onCancel} cart={mockCart} />);

    const cancelButton = screen.getByRole('button', { name: 'Cancelar' });
    cancelButton.focus();
    expect(cancelButton).toHaveFocus();
    await userEvent.setup().keyboard('{Enter}');

    expect(onCancel).not.toHaveBeenCalled();
  });

  it('does not submit on Enter when keypad button has focus', () => {
    const onComplete = vi.fn().mockResolvedValue(undefined);
    render(<CashPaymentModal isOpen={true} total={10} onComplete={onComplete} onCancel={vi.fn()} cart={mockCart} />);

    fireEvent.click(screen.getByRole('button', { name: '2' }));
    fireEvent.click(screen.getByRole('button', { name: '0' }));
    expect(document.getElementById('pos-cash-payment-keypad')).toHaveFocus();

    fireEvent.keyDown(window, { key: 'Enter' });

    expect(onComplete).not.toHaveBeenCalled();
  });
});
