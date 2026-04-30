// @vitest-environment jsdom
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { cleanup, fireEvent, render, screen, waitFor, within } from '@testing-library/react';
import type React from 'react';
import { MemoryRouter } from 'react-router-dom';
import { afterEach, beforeEach, describe, expect, it, vi } from 'vitest';

let mockStoreId: string | undefined = 'store-1';
const mockUpdateInventoryMutateAsync = vi.fn();
const mockRefetch = vi.fn();
vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(() => ({ storeId: mockStoreId, user: { id: '1', username: 'test' }, token: 'tok' })),
}));


const stableInventoryData = [
  {
    id: 'p1',
    name: 'Milk',
    barcode: '123',
    price: 2.99,
    stock: 50,
    isActive: true,
    categoryId: 'cat-1',
    category: { name: 'Dairy' },
    unitType: 'Unit',
    taxRate: 0.07,
    minStock: 10,
  },
];

const stableCategoriesData = [
  { id: 'cat-1', name: 'Dairy' },
];

const storeInventoryState = {
  data: stableInventoryData,
  isLoading: false,
  isError: false,
  refetch: mockRefetch,
};

vi.mock('../hooks/useStoreInventory', () => ({
  useStoreInventory: vi.fn(() => storeInventoryState),
  useUpdateStoreInventory: vi.fn(() => ({
    mutateAsync: mockUpdateInventoryMutateAsync,
    isPending: false,
  })),
}));

vi.mock('../hooks/useProducts', () => ({
  useDeleteProduct: vi.fn(() => ({ mutateAsync: vi.fn() })),
  useProductDetail: vi.fn((productId?: string | null) => ({
    data: productId === 'p1'
      ? {
          id: 'p1',
          barcode: '123',
          name: 'Milk',
          description: 'Whole milk',
          price: 2.99,
          unitType: 'Unit',
          taxRate: 0.07,
          categoryId: 'cat-1',
        }
      : undefined,
  })),
}));

vi.mock('../hooks/useCategories', () => ({
  useCategories: vi.fn(() => ({
    data: stableCategoriesData,
  })),
}));

vi.mock('../components/ProductFormModal', () => ({
  ProductFormModal: ({ isOpen, mode, product }: { isOpen: boolean; mode: 'add' | 'edit'; product?: { name?: string } }) => (
    isOpen ? (
      <div data-testid="product-form-modal">
        <span>{mode === 'add' ? 'Agregar Producto' : 'Editar Producto'}</span>
        <span>{product?.name ?? 'Sin producto'}</span>
      </div>
    ) : null
  ),
}));

vi.mock('../components/CategoryManager', () => ({
  CategoryManager: () => null,
}));

import { Inventory } from './Inventory';

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return ({ children, initialEntries = ['/inventory'] }: { children: React.ReactNode; initialEntries?: string[] }) => (
    <QueryClientProvider client={queryClient}>
      <MemoryRouter initialEntries={initialEntries}>{children}</MemoryRouter>
    </QueryClientProvider>
  );
}

describe('Inventory', () => {
  afterEach(() => {
    cleanup();
  });

  beforeEach(() => {
    mockStoreId = 'store-1';
    mockUpdateInventoryMutateAsync.mockReset();
    mockRefetch.mockReset();
    storeInventoryState.data = stableInventoryData;
    storeInventoryState.isLoading = false;
    storeInventoryState.isError = false;
  });

  it('renders stats cards with Total Products and Low Stock Items', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Total de Productos')).toBeInTheDocument();
    expect(screen.getByText('Items con Stock Bajo')).toBeInTheDocument();
  });

  it('renders the product name from mocked data', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Milk')).toBeInTheDocument();
  });

  it('renders the search input with correct placeholder', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByPlaceholderText('Buscar por nombre o código...')).toBeInTheDocument();
  });

  it('renders the Inventory page heading', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Inventario')).toBeInTheDocument();
  });

  it('renders Add Product button', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByRole('button', { name: /agregar producto/i })).toBeInTheDocument();
  });

  it('shows the no store assigned state when storeId is missing', () => {
    mockStoreId = undefined;
    const Wrapper = createWrapper();

    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Sin tienda asignada')).toBeInTheDocument();
    expect(screen.getByText(/tu cuenta no tiene una tienda configurada/i)).toBeInTheDocument();
  });

  it('opens the stock edit modal from the stock URL param', () => {
    const Wrapper = createWrapper();

    render(
      <Wrapper initialEntries={['/inventory?stock=p1']}>
        <Inventory />
      </Wrapper>
    );

    expect(screen.getByText('Editar Stock: Milk')).toBeInTheDocument();
    expect(screen.getByDisplayValue('50')).toBeInTheDocument();
  });

  it('opens the product edit modal from the edit URL param', () => {
    const Wrapper = createWrapper();

    render(
      <Wrapper initialEntries={['/inventory?edit=p1']}>
        <Inventory />
      </Wrapper>
    );

    const modal = screen.getByTestId('product-form-modal');
    expect(modal).toBeInTheDocument();
    expect(within(modal).getByText('Editar Producto')).toBeInTheDocument();
    expect(within(modal).getByText('Milk')).toBeInTheDocument();
  });

  it('saves stock edits and closes the modal', async () => {
    mockUpdateInventoryMutateAsync.mockResolvedValueOnce(undefined);
    const Wrapper = createWrapper();

    render(
      <Wrapper>
        <Inventory />
      </Wrapper>
    );

    fireEvent.click(screen.getByTitle('Editar stock'));
    expect(screen.getByDisplayValue('50')).toBeInTheDocument();

    fireEvent.change(screen.getByDisplayValue('50'), { target: { value: '42' } });
    fireEvent.click(screen.getByRole('button', { name: 'Guardar' }));

    await waitFor(() => {
      expect(mockUpdateInventoryMutateAsync).toHaveBeenCalledWith({
        storeId: 'store-1',
        productId: 'p1',
        stock: 42,
        minStock: 10,
      });
    });

    await waitFor(() => {
      expect(screen.queryByText('Editar Stock: Milk')).not.toBeInTheDocument();
    });
  });

  it('shows the loading state', () => {
    storeInventoryState.isLoading = true;
    storeInventoryState.data = [];

    const Wrapper = createWrapper();

    render(
      <Wrapper>
        <Inventory />
      </Wrapper>
    );

    expect(screen.getByText('Cargando...')).toBeInTheDocument();
  });
});
