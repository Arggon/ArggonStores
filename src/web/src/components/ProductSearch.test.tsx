import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { ProductSearch } from './ProductSearch';
import { describe, it, expect, vi, beforeEach } from 'vitest';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { apiClient } from '../services/api';

vi.mock('../services/api', () => ({
  apiClient: {
    get: vi.fn(),
  },
}));

const queryClient = new QueryClient({
  defaultOptions: { queries: { retry: false } },
});

const renderWithClient = (ui: React.ReactElement) => {
  return render(
    <QueryClientProvider client={queryClient}>
      {ui}
    </QueryClientProvider>
  );
};

describe('ProductSearch', () => {
  beforeEach(() => {
    vi.clearAllMocks();
    queryClient.clear();
  });

  it('renders input correctly', () => {
    renderWithClient(<ProductSearch onProductSelect={vi.fn()} onWeightRequired={vi.fn()} />);
    expect(screen.getByPlaceholderText(/Escanea código o busca por nombre/i)).toBeDefined();
  });

  it('calls onProductSelect when unitType is Unit', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({
      items: [{ id: 1, name: 'Milk', unitPrice: 3.99, unitType: 'Unit' }]
    } as any);

    const onProductSelect = vi.fn();
    renderWithClient(<ProductSearch onProductSelect={onProductSelect} onWeightRequired={vi.fn()} />);

    const input = screen.getByPlaceholderText(/Escanea código o busca por nombre/i);
    fireEvent.change(input, { target: { value: 'milk' } });

    await waitFor(() => {
      expect(screen.getByText('Milk')).toBeDefined();
    });

    fireEvent.click(screen.getByText('Milk'));
    
    expect(onProductSelect).toHaveBeenCalledWith(expect.objectContaining({ name: 'Milk' }));
    expect(input.getAttribute('value')).toBe('');
  });

  it('calls onWeightRequired when unitType is Weight', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({
      items: [{ id: 2, name: 'Banana', unitPrice: 1.5, unitType: 'Weight' }]
    } as any);

    const onWeightRequired = vi.fn();
    renderWithClient(<ProductSearch onProductSelect={vi.fn()} onWeightRequired={onWeightRequired} />);

    const input = screen.getByPlaceholderText(/Escanea código o busca por nombre/i);
    fireEvent.change(input, { target: { value: 'banana' } });

    await waitFor(() => {
      expect(screen.getByText('Banana')).toBeDefined();
    });

    fireEvent.click(screen.getByText('Banana'));
    
    expect(onWeightRequired).toHaveBeenCalledWith(expect.objectContaining({ name: 'Banana' }));
  });

  it('handles barcode scan valid', async () => {
    vi.mocked(apiClient.get).mockResolvedValue({ id: 1, name: 'Milk', unitType: 'Unit' } as any);
    const onProductSelect = vi.fn();
    
    renderWithClient(<ProductSearch onProductSelect={onProductSelect} onWeightRequired={vi.fn()} />);

    const chars = '123456'.split('');
    chars.forEach(char => document.dispatchEvent(new KeyboardEvent('keydown', { key: char })));
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));

    await waitFor(() => {
      expect(onProductSelect).toHaveBeenCalledWith(expect.objectContaining({ name: 'Milk' }));
    });
  });

  it('handles barcode scan invalid', async () => {
    vi.mocked(apiClient.get).mockRejectedValue(new Error('Not found'));
    
    renderWithClient(<ProductSearch onProductSelect={vi.fn()} onWeightRequired={vi.fn()} />);

    const chars = '000000'.split('');
    chars.forEach(char => document.dispatchEvent(new KeyboardEvent('keydown', { key: char })));
    document.dispatchEvent(new KeyboardEvent('keydown', { key: 'Enter' }));

    await waitFor(() => {
      expect(screen.getByText('Producto no encontrado')).toBeDefined();
    });
  });
});
