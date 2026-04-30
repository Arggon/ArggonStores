import { render, screen, fireEvent } from '@testing-library/react';
import { OrderDetailModal } from './OrderDetailModal';
import type { StorefrontOrder } from '../types/storefront';

const mockOrder: StorefrontOrder = {
  id: 'order-123-456-789',
  sourceCartId: 'cart-1',
  customerName: 'Juan Pérez',
  customerEmail: 'juan@example.com',
  customerPhone: '+1234567890',
  fulfillmentMethod: 'Delivery',
  shippingAddressLine1: '123 Main St',
  shippingAddressLine2: 'Apt 4B',
  city: 'Buenos Aires',
  stateOrProvince: 'CABA',
  postalCode: '1000',
  notes: 'Dejar en portería',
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
  useOrderDetail: vi.fn(),
}));

import { useOrderDetail } from '../hooks/useOrders';

const mockUseOrderDetail = useOrderDetail as ReturnType<typeof vi.fn>;

describe('OrderDetailModal', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  it('returns null when not open', () => {
    mockUseOrderDetail.mockReturnValue({ data: null, isLoading: false, isError: false });
    const { container } = render(
      <OrderDetailModal orderId="order-1" isOpen={false} onClose={vi.fn()} />
    );
    expect(container.firstChild).toBeNull();
  });

  it('shows loading state', () => {
    mockUseOrderDetail.mockReturnValue({ data: null, isLoading: true, isError: false });
    render(<OrderDetailModal orderId="order-1" isOpen={true} onClose={vi.fn()} />);
    expect(screen.getByText(/Cargando detalle del pedido/i)).toBeInTheDocument();
  });

  it('shows error state', () => {
    mockUseOrderDetail.mockReturnValue({ data: null, isLoading: false, isError: true });
    render(<OrderDetailModal orderId="order-1" isOpen={true} onClose={vi.fn()} />);
    expect(screen.getByText(/Error al cargar el pedido/i)).toBeInTheDocument();
  });

  it('renders order details', () => {
    mockUseOrderDetail.mockReturnValue({ data: mockOrder, isLoading: false, isError: false });
    render(<OrderDetailModal orderId="order-1" isOpen={true} onClose={vi.fn()} />);

    expect(screen.getByRole('dialog')).toBeInTheDocument();
    expect(screen.getByText(/Juan Pérez/i)).toBeInTheDocument();
    expect(screen.getByText(/juan@example.com/i)).toBeInTheDocument();
    expect(screen.getByText(/123 Main St/i)).toBeInTheDocument();
    expect(screen.getByText(/Leche/i)).toBeInTheDocument();
    expect(screen.getByText(/Dejar en portería/i)).toBeInTheDocument();
  });

  it('shows Pagar and Cancelar buttons for PendingPayment', () => {
    mockUseOrderDetail.mockReturnValue({ data: mockOrder, isLoading: false, isError: false });
    render(
      <OrderDetailModal
        orderId="order-1"
        isOpen={true}
        onClose={vi.fn()}
        onMarkAsPaid={vi.fn()}
        onCancel={vi.fn()}
      />
    );

    expect(screen.getByRole('button', { name: /Marcar como Pagado/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Cancelar Pedido/i })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Marcar como Entregado/i })).not.toBeInTheDocument();
  });

  it('shows Entregar, Imprimir Recibo and Cancelar buttons for Paid', () => {
    mockUseOrderDetail.mockReturnValue({
      data: { ...mockOrder, status: 'Paid', paymentStatus: 'Paid' },
      isLoading: false,
      isError: false,
    });
    render(
      <OrderDetailModal
        orderId="order-1"
        isOpen={true}
        onClose={vi.fn()}
        onMarkAsFulfilled={vi.fn()}
        onPrintReceipt={vi.fn()}
        onCancel={vi.fn()}
      />
    );

    expect(screen.getByRole('button', { name: /Marcar como Entregado/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Imprimir Recibo/i })).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Cancelar Pedido/i })).toBeInTheDocument();
    expect(screen.queryByRole('button', { name: /Marcar como Pagado/i })).not.toBeInTheDocument();
  });

  it('disables action buttons when isUpdating', () => {
    mockUseOrderDetail.mockReturnValue({ data: mockOrder, isLoading: false, isError: false });
    render(
      <OrderDetailModal
        orderId="order-1"
        isOpen={true}
        onClose={vi.fn()}
        onMarkAsPaid={vi.fn()}
        onCancel={vi.fn()}
        isUpdating={true}
      />
    );

    expect(screen.getByRole('button', { name: /Marcar como Pagado/i })).toBeDisabled();
    expect(screen.getByRole('button', { name: /Cancelar Pedido/i })).toBeDisabled();
  });

  it('calls onClose when icon close button clicked', () => {
    const onClose = vi.fn();
    mockUseOrderDetail.mockReturnValue({ data: mockOrder, isLoading: false, isError: false });
    render(<OrderDetailModal orderId="order-1" isOpen={true} onClose={onClose} />);

    fireEvent.click(screen.getAllByRole('button', { name: /Cerrar/i })[0]);
    expect(onClose).toHaveBeenCalledTimes(1);
  });

  it('calls onMarkAsPaid when clicked', () => {
    const onMarkAsPaid = vi.fn();
    mockUseOrderDetail.mockReturnValue({ data: mockOrder, isLoading: false, isError: false });
    render(
      <OrderDetailModal
        orderId="order-1"
        isOpen={true}
        onClose={vi.fn()}
        onMarkAsPaid={onMarkAsPaid}
      />
    );

    fireEvent.click(screen.getByRole('button', { name: /Marcar como Pagado/i }));
    expect(onMarkAsPaid).toHaveBeenCalledTimes(1);
  });

  it('has dialog role and aria-modal', () => {
    mockUseOrderDetail.mockReturnValue({ data: mockOrder, isLoading: false, isError: false });
    render(<OrderDetailModal orderId="order-1" isOpen={true} onClose={vi.fn()} />);

    const dialog = screen.getByRole('dialog');
    expect(dialog).toHaveAttribute('aria-modal', 'true');
    expect(dialog).toHaveAttribute('aria-labelledby', 'order-detail-title');
  });
});
