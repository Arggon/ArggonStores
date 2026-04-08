import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import type { ProductDto } from '../types/product';
import { WeightEntryModal } from './WeightEntryModal';

function createProduct(overrides: Partial<ProductDto> = {}): ProductDto {
  return {
    id: 2,
    name: 'Bananas',
    barcode: '20002',
    unitPrice: 1.29,
    unitType: 'Weight',
    taxRate: 0.05,
    stock: 100,
    isActive: true,
    category: {
      id: 11,
      name: 'Produce',
    },
    ...overrides,
  };
}

describe('WeightEntryModal', () => {
  it('does not render when product is null', () => {
    render(<WeightEntryModal product={null} onConfirm={vi.fn()} onCancel={vi.fn()} />);

    expect(screen.queryByText('Add weighed item')).not.toBeInTheDocument();
  });

  it('renders product details and confirms a valid weight entered through the keypad', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();

    render(<WeightEntryModal product={createProduct()} onConfirm={onConfirm} onCancel={vi.fn()} />);

    expect(screen.getByText('Add weighed item')).toBeInTheDocument();
    expect(screen.getByText('Bananas')).toBeInTheDocument();
    expect(screen.getByText('$1.29/kg')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '1' }));
    await user.click(screen.getByRole('button', { name: '.' }));
    await user.click(screen.getByRole('button', { name: '5' }));
    await user.click(screen.getByRole('button', { name: /Add to Cart/i }));

    expect(onConfirm).toHaveBeenCalledWith(1.5);
  });

  it('validates weight boundaries and supports cancel', async () => {
    const user = userEvent.setup();
    const onCancel = vi.fn();
    const onConfirm = vi.fn();

    render(<WeightEntryModal product={createProduct()} onConfirm={onConfirm} onCancel={onCancel} />);

    await user.click(screen.getByRole('button', { name: /Add to Cart/i }));
    expect(screen.getByText('Enter a weight greater than 0.')).toBeInTheDocument();

    await user.click(screen.getByRole('button', { name: '1' }));
    await user.click(screen.getByRole('button', { name: '0' }));
    await user.click(screen.getByRole('button', { name: '1' }));
    await user.click(screen.getByRole('button', { name: /Add to Cart/i }));

    expect(screen.getByText('Weight cannot exceed 100.')).toBeInTheDocument();
    expect(onConfirm).not.toHaveBeenCalled();

    await user.click(screen.getAllByRole('button', { name: /Cancel/i })[0]);
    expect(onCancel).toHaveBeenCalledTimes(1);
  });
});
