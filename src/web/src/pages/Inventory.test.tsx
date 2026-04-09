import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';
import React from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';

vi.mock('../hooks/useProducts', () => ({
  useProducts: vi.fn(() => ({
    data: {
      items: [
        {
          id: 'p1',
          name: 'Milk',
          barcode: '123',
          price: 2.99,
          stock: 50,
          isActive: true,
          category: { name: 'Dairy' },
          unitType: 'Unit',
          taxRate: 0.07,
        },
      ],
      totalCount: 1,
      totalPages: 1,
      page: 1,
      pageSize: 20,
    },
    isLoading: false,
    isError: false,
  })),
  useDeleteProduct: vi.fn(() => ({ mutateAsync: vi.fn() })),
  useProductDetail: vi.fn(() => ({ data: undefined })),
}));

vi.mock('../hooks/useCategories', () => ({
  useCategories: vi.fn(() => ({ data: [] })),
}));

vi.mock('../components/ProductFormModal', () => ({
  ProductFormModal: () => null,
}));

vi.mock('../components/CategoryManager', () => ({
  CategoryManager: () => null,
}));

import { Inventory } from './Inventory';

function createWrapper() {
  const queryClient = new QueryClient({
    defaultOptions: { queries: { retry: false } },
  });
  return ({ children }: { children: React.ReactNode }) => (
    <QueryClientProvider client={queryClient}>
      <MemoryRouter>{children}</MemoryRouter>
    </QueryClientProvider>
  );
}

describe('Inventory', () => {
  it('renders stats cards with Total Products and Low Stock Items', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Total Products')).toBeInTheDocument();
    expect(screen.getByText('Low Stock Items')).toBeInTheDocument();
  });

  it('renders the product name from mocked data', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Milk')).toBeInTheDocument();
  });

  it('renders the search input with correct placeholder', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByPlaceholderText('Search by name or barcode...')).toBeInTheDocument();
  });

  it('renders the Inventory page heading', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByText('Inventory')).toBeInTheDocument();
  });

  it('renders Add Product button', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><Inventory /></Wrapper>);

    expect(screen.getByRole('button', { name: /add product/i })).toBeInTheDocument();
  });
});
