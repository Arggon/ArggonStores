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

    expect(screen.queryByRole('heading', { name: 'Bananas' })).not.toBeInTheDocument();
  });

  it('renders product details and confirms a valid weight entered through the keypad', async () => {
    const user = userEvent.setup();
    const onConfirm = vi.fn();

    render(<WeightEntryModal product={createProduct()} onConfirm={onConfirm} onCancel={vi.fn()} />);

    expect(screen.getByText('Bananas')).toBeInTheDocument();
    expect(screen.getByText('$1.29')).toBeInTheDocument();
    expect(screen.getByText('/ kg')).toBeInTheDocument();

    const weightInput = screen.getByRole('spinbutton');
    await user.clear(weightInput);
    await user.type(weightInput, '1.5');
    await user.click(screen.getByRole('button', { name: /Agregar al Carrito/i }));

    expect(onConfirm).toHaveBeenCalledWith(1.5);
  });

  it('validates weight boundaries and supports cancel', async () => {
    const user = userEvent.setup();
    const onCancel = vi.fn();
    const onConfirm = vi.fn();

    render(<WeightEntryModal product={createProduct()} onConfirm={onConfirm} onCancel={onCancel} />);

    await user.click(screen.getByRole('button', { name: /Agregar al Carrito/i }));
    expect(screen.getByText('Ingresa un peso mayor a 0.')).toBeInTheDocument();

    const weightInput = screen.getByRole('spinbutton');
    await user.clear(weightInput);
    await user.type(weightInput, '101');
    await user.click(screen.getByRole('button', { name: /Agregar al Carrito/i }));

    expect(screen.getByText('El peso no puede exceder 100.')).toBeInTheDocument();
    expect(onConfirm).not.toHaveBeenCalled();

    await user.click(screen.getByRole('button', { name: /Cancelar y Volver/i }));
    expect(onCancel).toHaveBeenCalledTimes(1);
  });
});
