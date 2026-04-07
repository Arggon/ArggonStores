import { describe, it, expect, vi } from 'vitest';
import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { CashPaymentModal } from './CashPaymentModal';
import { useSale } from '../hooks/useSale';
import { formatMoney } from '../utils/money';

vi.mock('../hooks/useSale', () => ({
  useSale: vi.fn(),
}));

describe('CashPaymentModal', () => {
  const mockCart = {
    items: [{ productId: '1', quantity: 2, unitType: 'Unit' }],
  } as any;

  it('returns null when isOpen is false', () => {
    vi.mocked(useSale).mockReturnValue({ createSale: vi.fn(), isPending: false } as any);
    const { container } = render(<CashPaymentModal isOpen={false} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    expect(container).toBeEmptyDOMElement();
  });

  it('shows Amount Due when isOpen is true', () => {
    vi.mocked(useSale).mockReturnValue({ createSale: vi.fn(), isPending: false } as any);
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    expect(screen.getByText(`Amount Due: ${formatMoney(10)}`)).toBeInTheDocument();
  });

  it('Complete Sale disabled when cash < total', () => {
    vi.mocked(useSale).mockReturnValue({ createSale: vi.fn(), isPending: false } as any);
    render(<CashPaymentModal isOpen={true} total={10} onComplete={vi.fn()} onCancel={vi.fn()} cart={mockCart} />);
    
    // Simulate entry of "5"
    fireEvent.click(screen.getByText('5'));
    fireEvent.click(screen.getByText('Enter'));

    const completeBtn = screen.getByRole('button', { name: 'Complete Sale' });
    expect(completeBtn).toBeDisabled();
    expect(screen.getByText('Change Due: Insufficient')).toBeInTheDocument();
  });

  it('Complete Sale enabled and calls onComplete when cash >= total', async () => {
    const createSale = vi.fn().mockResolvedValue({ id: 'sale-1' });
    vi.mocked(useSale).mockReturnValue({ createSale, isPending: false } as any);

    const onComplete = vi.fn();
    render(<CashPaymentModal isOpen={true} total={10} onComplete={onComplete} onCancel={vi.fn()} cart={mockCart} />);

    // Enter "20"
    fireEvent.click(screen.getByText('2'));
    fireEvent.click(screen.getByText('0'));
    fireEvent.click(screen.getByText('Enter'));

    const completeBtn = screen.getByRole('button', { name: 'Complete Sale' });
    expect(completeBtn).not.toBeDisabled();
    expect(screen.getByText(`Change Due: ${formatMoney(10)}`)).toBeInTheDocument();

    fireEvent.click(completeBtn);

    await waitFor(() => {
      expect(createSale).toHaveBeenCalledWith({
        externalId: expect.any(String),
        cashTendered: 20,
        items: [{ productId: '1', quantity: 2 }]
      });
      expect(onComplete).toHaveBeenCalledWith({ id: 'sale-1' });
    });
  });
});