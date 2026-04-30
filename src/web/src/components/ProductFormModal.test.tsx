import { render, screen, fireEvent, waitFor } from '@testing-library/react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';

vi.mock('../hooks/useProducts', () => ({
  useCreateProduct: vi.fn(() => ({ mutateAsync: vi.fn().mockResolvedValue({}) })),
  useUpdateProduct: vi.fn(() => ({ mutateAsync: vi.fn().mockResolvedValue({}) })),
  useProductDetail: vi.fn(() => ({ data: undefined })),
}));

vi.mock('../hooks/useCategories', () => ({
  useCategories: vi.fn(() => ({
    data: [{ id: 'cat1', name: 'Dairy', parentCategoryId: null, parentName: null, productCount: 5 }],
  })),
}));

import { useCreateProduct } from '../hooks/useProducts';
import { ProductFormModal } from './ProductFormModal';

const mockUseCreateProduct = useCreateProduct as ReturnType<typeof vi.fn>;
describe('ProductFormModal', () => {
  const renderWithQueryClient = (ui: React.ReactElement) => {
    const queryClient = new QueryClient();
    return render(<QueryClientProvider client={queryClient}>{ui}</QueryClientProvider>);
  };

  it('renders "Agregar Producto" title in add mode', () => {
    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    expect(screen.getByRole('heading', { name: 'Agregar Producto' })).toBeInTheDocument();
  });

  it('shows empty name field in add mode', () => {
    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    const nameInput = screen.getByPlaceholderText('Nombre del producto');
    expect((nameInput as HTMLInputElement).value).toBe('');
  });

  it('renders "Editar Producto" title in edit mode with pre-filled fields', () => {
    const product = {
      id: 'p1',
      name: 'Milk',
      barcode: '123',
      price: 2.99,
      description: null,
      unitType: 'Unit' as const,
      taxRate: 0.07,
      categoryId: 'cat1',
      categoryName: 'Dairy',
      stock: 10,
      isActive: true,
      createdAt: '2024-01-01',
      updatedAt: '2024-01-01',
    };

    renderWithQueryClient(
      <ProductFormModal
        mode="edit"
        product={product}
        isOpen={true}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    expect(screen.getByText('Editar Producto')).toBeInTheDocument();
    const nameInput = screen.getByPlaceholderText('Nombre del producto');
    expect((nameInput as HTMLInputElement).value).toBe('Milk');
  });

  it('shows validation error when name is empty on submit', async () => {
    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    const submitButton = screen.getByRole('button', { name: /agregar producto/i });
    fireEvent.click(submitButton);

    await waitFor(() => {
      expect(screen.getByText('El nombre es requerido')).toBeInTheDocument();
    });
  });

  it('calls onClose when Escape key is pressed', () => {
    const onClose = vi.fn();

    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={onClose}
        onSuccess={vi.fn()}
      />
    );

    fireEvent.keyDown(window, { key: 'Escape' });

    expect(onClose).toHaveBeenCalled();
  });

  it('calls mutateAsync on valid form submission in add mode', async () => {
    const mutateAsync = vi.fn().mockResolvedValue({});
    mockUseCreateProduct.mockReturnValue({ mutateAsync });

    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    fireEvent.change(screen.getByPlaceholderText('Nombre del producto'), { target: { value: 'Test Product' } });
    fireEvent.change(screen.getAllByPlaceholderText('0.00')[0], { target: { value: '5.99' } });

    const categorySelect = screen.getAllByRole('combobox')[1];
    fireEvent.change(categorySelect, { target: { value: 'cat1' } });

    const submitButton = screen.getByRole('button', { name: /agregar producto/i });
    fireEvent.click(submitButton);

    await waitFor(() => {
      expect(mutateAsync).toHaveBeenCalled();
    });
  });

  it('returns null when isOpen is false', () => {
    const { container } = renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={false}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    expect(container.firstChild).toBeNull();
  });

  it('shows price validation error when price is not set', async () => {
    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={vi.fn()}
        onSuccess={vi.fn()}
      />
    );

    fireEvent.change(screen.getByPlaceholderText('Nombre del producto'), { target: { value: 'Some Product' } });

    const submitButton = screen.getByRole('button', { name: /agregar producto/i });
    fireEvent.click(submitButton);

    await waitFor(() => {
      expect(screen.getByText('El precio debe ser mayor a 0')).toBeInTheDocument();
    });
  });

  it('calls onClose when Cancel button is clicked', () => {
    const onClose = vi.fn();

    renderWithQueryClient(
      <ProductFormModal
        mode="add"
        isOpen={true}
        onClose={onClose}
        onSuccess={vi.fn()}
      />
    );

    fireEvent.click(screen.getByRole('button', { name: /cancelar/i }));

    expect(onClose).toHaveBeenCalled();
  });
});
