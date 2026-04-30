import { render, screen, fireEvent } from '@testing-library/react';
import { Orders } from '../pages/Orders';
import type { StorefrontOrder } from '../types/storefront';

const mockOrder: StorefrontOrder = {
  id: 'order-123-456-789',
  sourceCartId: 'cart-1',
  customerName: 'Juan Pérez',
  customerEmail: 'juan@example.com',
  customerPhone: '+1234567890',
  fulfillmentMethod: 'Delivery',
  shippingAddressLine1: '123 Main St',
  shippingAddressLine2: null,
  city: 'Buenos Aires',
  stateOrProvince: 'CABA',
  postalCode: '1000',
  notes: null,
  subTotal: 100,
  taxTotal: 21,
  total: 121,
  status: 'PendingPayment',
  paymentStatus: 'Pending',
  createdAt: '2024-01-15T10:30:00Z',
  updatedAt: '2024-01-15T10:30:00Z',
  items: [
    {
      productId: 'prod-1',
      productName: 'Leche',
      barcode: '1234567890123',
      unitPrice: 50,
      quantity: 2,
      taxRate: 21,
      lineSubTotal: 100,
      lineTaxTotal: 21,
      lineTotal: 121,
    },
  ],
};

vi.mock('../hooks/useOrders', () => ({
  useOrders: vi.fn(),
  useOrderDetail: vi.fn(() => ({ data: mockOrder, isLoading: false, isError: false })),
  useUpdateOrderStatus: vi.fn(() => ({ mutateAsync: vi.fn().mockResolvedValue({}), isPending: false })),
}));

vi.mock('../hooks/useSaleByExternalId', () => ({
  useSaleByExternalId: vi.fn(() => ({ data: null, isLoading: false, error: null })),
}));

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(() => ({ storeId: 'store-1', role: 'Manager', user: { id: 'user-1', name: 'Test' } })),
}));

import { useOrders } from '../hooks/useOrders';

const mockUseOrders = useOrders as ReturnType<typeof vi.fn>;

describe('Orders page', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('renders order data in the table', () => {
    mockUseOrders.mockReturnValue({
      data: { items: [mockOrder], totalCount: 1, totalPages: 1 },
      isLoading: false,
      isError: false,
    });

    render(<Orders />);

    expect(screen.getByText('Juan Pérez')).toBeInTheDocument();
    expect(screen.getByText('juan@example.com')).toBeInTheDocument();
    expect(screen.getByText('$121.00')).toBeInTheDocument();
    expect(screen.getAllByText('Pendiente de Pago').length).toBeGreaterThanOrEqual(1);
  });

  it('opens order detail modal when Ver detalle button is clicked', () => {
    mockUseOrders.mockReturnValue({
      data: { items: [mockOrder], totalCount: 1, totalPages: 1 },
      isLoading: false,
      isError: false,
    });

    render(<Orders />);

    const detailButton = screen.getByRole('button', { name: /Ver detalle/i });
    fireEvent.click(detailButton);

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByText('Detalle del Pedido')).toBeInTheDocument();
  });

  it('shows empty state when no orders', () => {
    mockUseOrders.mockReturnValue({
      data: { items: [], totalCount: 0, totalPages: 1 },
      isLoading: false,
      isError: false,
    });

    render(<Orders />);

    expect(screen.getByText(/No se encontraron pedidos/i)).toBeInTheDocument();
  });
});
