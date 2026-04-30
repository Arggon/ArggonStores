import { render, screen, fireEvent } from '@testing-library/react';
import { PendingOrdersSidebar } from '../components/PendingOrdersSidebar';
import type { StorefrontOrder } from '../types/storefront';

const mockOrder: StorefrontOrder = {
  id: 'order-123-456-789',
  sourceCartId: 'cart-1',
  customerName: 'Juan Pérez',
  customerEmail: 'juan@example.com',
  customerPhone: '+1234567890',
  fulfillmentMethod: 'Pickup',
  shippingAddressLine1: null,
  shippingAddressLine2: null,
  city: null,
  stateOrProvince: null,
  postalCode: null,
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

import { useOrders } from '../hooks/useOrders';

const mockUseOrders = useOrders as ReturnType<typeof vi.fn>;

describe('PendingOrdersSidebar', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('opens order detail modal when card is clicked', () => {
    mockUseOrders.mockImplementation((params: { status?: string }) => {
      if (params?.status === 'PendingPayment') {
        return { data: { items: [mockOrder], totalCount: 1, totalPages: 1 }, isLoading: false, isError: false };
      }
      return { data: { items: [], totalCount: 0, totalPages: 1 }, isLoading: false, isError: false };
    });

    render(<PendingOrdersSidebar />);

    const card = screen.getByText('Juan Pérez').closest('button');
    expect(card).toBeTruthy();
    fireEvent.click(card!);

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByText('Detalle del Pedido')).toBeInTheDocument();
  });

  it('opens order detail modal when Ver Detalle text is clicked', () => {
    mockUseOrders.mockImplementation((params: { status?: string }) => {
      if (params?.status === 'PendingPayment') {
        return { data: { items: [mockOrder], totalCount: 1, totalPages: 1 }, isLoading: false, isError: false };
      }
      return { data: { items: [], totalCount: 0, totalPages: 1 }, isLoading: false, isError: false };
    });

    render(<PendingOrdersSidebar />);

    const detailButton = screen.getByText(/Ver Detalle/i).closest('button');
    expect(detailButton).toBeTruthy();
    fireEvent.click(detailButton!);

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByText('Detalle del Pedido')).toBeInTheDocument();
  });

  it('shows empty state when no orders', () => {
    mockUseOrders.mockReturnValue({
      data: { items: [], totalCount: 0, totalPages: 1 },
      isLoading: false,
      isError: false,
    });

    render(<PendingOrdersSidebar />);

    expect(screen.getByText(/Sin pedidos pendientes/i)).toBeInTheDocument();
  });
});
