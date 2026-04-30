import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { fireEvent, render, screen } from '@testing-library/react';
import type React from 'react';
import { MemoryRouter } from 'react-router-dom';

const mockSale = {
  id: 's1',
  externalId: 'ext-1',
  receiptNumber: 'T001-2026',
  cashierName: 'John Doe',
  subTotal: 8.00,
  taxTotal: 0.78,
  total: 8.78,
  cashTendered: 10.00,
  changeGiven: 1.22,
  status: 'Completado',
  createdAt: '2026-04-09T10:30:00Z',
  items: [
    { id: 'i1', productId: 'p1', productName: 'Milk', barcode: '123', unitPrice: 2.99, quantity: 2, taxRate: 0.07, lineTotal: 5.98 },
    { id: 'i2', productId: 'p2', productName: 'Bread', barcode: '456', unitPrice: 2.99, quantity: 1, taxRate: 0.07, lineTotal: 2.99 },
  ],
};

const mockStats = {
  totalRevenue: 150.00,
  transactionCount: 12,
  averageSale: 12.50,
  revenueChangePercent: 15.5,
  transactionChangePercent: -5.2,
  avgSaleChangePercent: null,
  lowStockCount: 3,
};

const mockPaginatedData = {
  items: [mockSale],
  totalCount: 1,
  totalPages: 1,
  page: 1,
  pageSize: 20,
};

let mockUseSalesReturn: { data: typeof mockPaginatedData | undefined; isLoading: boolean; isError: boolean } = {
  data: mockPaginatedData,
  isLoading: false,
  isError: false,
};

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(() => ({ storeId: 'store-1', user: { id: '1', username: 'test' }, token: 'tok' })),
}));

vi.mock('../hooks/useSales', () => ({
  useSales: vi.fn(() => mockUseSalesReturn),
  useSalesStats: vi.fn(() => ({ data: mockStats })),
}));

import { SalesHistory } from './SalesHistory';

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

describe('SalesHistory', () => {
  beforeEach(() => {
    mockUseSalesReturn = { data: mockPaginatedData, isLoading: false, isError: false };
  });

  it('renders Sales History heading', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('Historial de Ventas')).toBeInTheDocument();
  });

  it('renders 3 stats card labels', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('Ingresos Totales')).toBeInTheDocument();
    expect(screen.getByText('Transacciones')).toBeInTheDocument();
    expect(screen.getByText('Venta Promedio')).toBeInTheDocument();
  });

  it('renders stats values with formatted money', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getAllByText('$150.00').length).toBeGreaterThan(0);
    expect(screen.getAllByText('$12.50').length).toBeGreaterThan(0);
  });

  it('renders sales table with receipt number', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('T001-2026')).toBeInTheDocument();
  });

  it('renders cashier name in table', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('John Doe')).toBeInTheDocument();
  });

  it('renders pagination text when sales exist', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText(/Mostrando 1/i)).toBeInTheDocument();
  });

  it('shows empty state when no sales', () => {
    mockUseSalesReturn = {
      data: { items: [], totalCount: 0, totalPages: 1, page: 1, pageSize: 20 },
      isLoading: false,
      isError: false,
    };
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('No se encontraron ventas')).toBeInTheDocument();
  });

  it('shows loading state', () => {
    mockUseSalesReturn = { data: undefined, isLoading: true, isError: false };
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('Cargando...')).toBeInTheDocument();
  });

  it('renders insight cards', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    expect(screen.getByText('Rendimiento de Este Mes')).toBeInTheDocument();
    expect(screen.getByText('Alerta de Stock Bajo')).toBeInTheDocument();
  });

  it('shows sale details when a sale record is clicked', () => {
    const Wrapper = createWrapper();
    render(<Wrapper><SalesHistory /></Wrapper>);

    fireEvent.click(screen.getByRole('button', { name: /view details for receipt t001-2026/i }));

    expect(screen.getByText('Detalles de Venta')).toBeInTheDocument();
    expect(screen.getByText('Resumen de Pago')).toBeInTheDocument();
    expect(screen.getByText('Efectivo Recibido')).toBeInTheDocument();
    expect(screen.getByText('Cambio')).toBeInTheDocument();
    expect(screen.getByText('Milk')).toBeInTheDocument();
    expect(screen.getByText('Bread')).toBeInTheDocument();
    expect(screen.getByText('Completado')).toBeInTheDocument();
  });
});
