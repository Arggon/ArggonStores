import { useEffect, useRef } from 'react';
import { useOrderDetail } from '../hooks/useOrders';
import type { EcommerceOrderStatus } from '../types/storefront';
import { formatMoney } from '../utils/money';

interface OrderDetailModalProps {
  orderId: string | null;
  isOpen: boolean;
  onClose: () => void;
  onMarkAsPaid?: () => void;
  onMarkAsFulfilled?: () => void;
  onCancel?: () => void;
  onPrintReceipt?: () => void;
  isUpdating?: boolean;
}

export function OrderDetailModal({
  orderId,
  isOpen,
  onClose,
  onMarkAsPaid,
  onMarkAsFulfilled,
  onCancel,
  onPrintReceipt,
  isUpdating = false,
}: OrderDetailModalProps) {
  const { data: order, isLoading, isError } = useOrderDetail(orderId ?? '');
  const closeButtonRef = useRef<HTMLButtonElement>(null);
  const modalRef = useRef<HTMLDivElement>(null);
  const previousFocusRef = useRef<HTMLElement | null>(null);

  useEffect(() => {
    if (isOpen) {
      previousFocusRef.current = document.activeElement as HTMLElement;
      const timeoutId = setTimeout(() => {
        closeButtonRef.current?.focus();
      }, 0);
      return () => {
        clearTimeout(timeoutId);
        previousFocusRef.current?.focus();
      };
    }
  }, [isOpen]);

  useEffect(() => {
    if (!isOpen) return;

    const handler = (e: KeyboardEvent) => {
      if (e.key === 'Escape') {
        e.preventDefault();
        onClose();
        return;
      }

      if (e.key !== 'Tab' || !modalRef.current) return;

      const focusableElements = modalRef.current.querySelectorAll<HTMLElement>(
        'button, [href], input, select, textarea, [tabindex]:not([tabindex="-1"])'
      );
      const focusable = Array.from(focusableElements).filter(
        (el) => !el.hasAttribute('disabled') && !el.getAttribute('aria-hidden')
      );
      if (focusable.length === 0) return;

      const first = focusable[0];
      const last = focusable[focusable.length - 1];

      if (e.shiftKey) {
        if (document.activeElement === first) {
          e.preventDefault();
          last.focus();
        }
      } else {
        if (document.activeElement === last) {
          e.preventDefault();
          first.focus();
        }
      }
    };

    window.addEventListener('keydown', handler);
    return () => window.removeEventListener('keydown', handler);
  }, [isOpen, onClose]);

  const getStatusBadge = (status: EcommerceOrderStatus) => {
    const styles: Record<string, string> = {
      PendingPayment: 'bg-amber-100 text-amber-800',
      Paid: 'bg-green-100 text-green-800',
      Fulfilled: 'bg-blue-100 text-blue-800',
      Cancelled: 'bg-red-100 text-red-800',
      Draft: 'bg-gray-100 text-gray-800',
    };
    return styles[status] || 'bg-gray-100 text-gray-800';
  };

  const getStatusLabel = (status: string) => {
    const labels: Record<string, string> = {
      PendingPayment: 'Pendiente de Pago',
      Paid: 'Pagado',
      Fulfilled: 'Entregado',
      Cancelled: 'Cancelado',
      Draft: 'Borrador',
    };
    return labels[status] || status;
  };

  const getPaymentStatusBadge = (status: string) => {
    const styles: Record<string, string> = {
      Pending: 'bg-amber-100 text-amber-800',
      Authorized: 'bg-blue-100 text-blue-800',
      Paid: 'bg-green-100 text-green-800',
      Failed: 'bg-red-100 text-red-800',
      Refunded: 'bg-purple-100 text-purple-800',
      Cancelled: 'bg-gray-100 text-gray-800',
    };
    return styles[status] || 'bg-gray-100 text-gray-800';
  };

  const getPaymentStatusLabel = (status: string) => {
    const labels: Record<string, string> = {
      Pending: 'Pendiente',
      Authorized: 'Autorizado',
      Paid: 'Pagado',
      Failed: 'Fallido',
      Refunded: 'Reembolsado',
      Cancelled: 'Cancelado',
    };
    return labels[status] || status;
  };

  if (!isOpen) return null;

  return (
    <div
      id="order-detail-modal"
      className="fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in"
    >
      {/* biome-ignore lint/a11y/noStaticElementInteractions: Backdrop click to close modal */}
      {/* biome-ignore lint/a11y/useKeyWithClickEvents: Escape key handler provides keyboard close */}
      <div
        onClick={onClose}
        className="absolute inset-0"
      />
      <div
        ref={modalRef}
        className="relative z-10 bg-surface-container-lowest w-full max-w-2xl rounded-xl shadow-lg animate-modal-in overflow-y-auto max-h-[90vh] flex flex-col"
        role="dialog"
        aria-modal="true"
        aria-labelledby="order-detail-title"
      >
        <div className="flex items-center justify-between px-6 py-4 border-b border-outline-variant/20 shrink-0">
          <h2 id="order-detail-title" className="text-lg font-bold text-on-surface font-headline flex items-center gap-2">
            <span className="material-symbols-outlined text-[22px]">receipt_long</span>
            Detalle del Pedido
          </h2>
          <button
            ref={closeButtonRef}
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-md hover:bg-surface-container text-on-surface-variant hover:text-on-surface transition-colors"
            aria-label="Cerrar"
          >
            <span className="material-symbols-outlined text-[20px]">close</span>
          </button>
        </div>

        <div className="px-6 py-5 flex flex-col gap-5 overflow-y-auto">
          {isLoading && (
            <div className="flex flex-col items-center justify-center py-12 gap-3">
              <span className="material-symbols-outlined text-4xl text-on-surface-variant animate-spin">
                progress_activity
              </span>
              <p className="text-on-surface-variant">Cargando detalle del pedido...</p>
            </div>
          )}

          {isError && (
            <div className="flex flex-col items-center justify-center py-12 gap-3">
              <span className="material-symbols-outlined text-4xl text-error">error</span>
              <p className="text-error font-medium">Error al cargar el pedido</p>
              <p className="text-sm text-on-surface-variant">
                No se pudo obtener la información del pedido. Intenta más tarde.
              </p>
            </div>
          )}

          {!isLoading && !isError && order && (
            <>
              <div className="flex flex-wrap items-center gap-3">
                <span className="font-mono text-sm text-on-surface-variant bg-surface-container px-2 py-1 rounded">
                  #{order.id.slice(0, 12).toUpperCase()}
                </span>
                <span
                  className={`inline-flex items-center px-2.5 py-1 rounded-full text-xs font-medium ${getStatusBadge(order.status)}`}
                >
                  {getStatusLabel(order.status)}
                </span>
                <span
                  className={`inline-flex items-center px-2.5 py-1 rounded-full text-xs font-medium ${getPaymentStatusBadge(order.paymentStatus)}`}
                >
                  Pago: {getPaymentStatusLabel(order.paymentStatus)}
                </span>
                <span className="text-xs text-on-surface-variant ml-auto">
                  {new Date(order.createdAt).toLocaleString('es-ES', {
                    day: '2-digit',
                    month: '2-digit',
                    year: 'numeric',
                    hour: '2-digit',
                    minute: '2-digit',
                  })}
                </span>
              </div>

              <div className="grid grid-cols-1 md:grid-cols-2 gap-4">
                <div className="bg-surface-container rounded-xl p-4 border border-outline-variant/20">
                  <h3 className="text-sm font-semibold text-on-surface-variant mb-3 flex items-center gap-2">
                    <span className="material-symbols-outlined text-[18px]">person</span>
                    Cliente
                  </h3>
                  <div className="flex flex-col gap-1.5">
                    <p className="text-sm font-medium text-on-surface">{order.customerName}</p>
                    <p className="text-sm text-on-surface-variant flex items-center gap-1.5">
                      <span className="material-symbols-outlined text-[16px]">mail</span>
                      {order.customerEmail}
                    </p>
                    {order.customerPhone && (
                      <p className="text-sm text-on-surface-variant flex items-center gap-1.5">
                        <span className="material-symbols-outlined text-[16px]">phone</span>
                        {order.customerPhone}
                      </p>
                    )}
                  </div>
                </div>

                <div className="bg-surface-container rounded-xl p-4 border border-outline-variant/20">
                  <h3 className="text-sm font-semibold text-on-surface-variant mb-3 flex items-center gap-2">
                    <span className="material-symbols-outlined text-[18px]">
                      {order.fulfillmentMethod === 'Delivery' ? 'local_shipping' : 'store'}
                    </span>
                    {order.fulfillmentMethod === 'Delivery' ? 'Envío a Domicilio' : 'Retiro en Tienda'}
                  </h3>
                  <div className="flex flex-col gap-1.5">
                    {order.fulfillmentMethod === 'Delivery' ? (
                      <>
                        {order.shippingAddressLine1 && (
                          <p className="text-sm text-on-surface">{order.shippingAddressLine1}</p>
                        )}
                        {order.shippingAddressLine2 && (
                          <p className="text-sm text-on-surface-variant">{order.shippingAddressLine2}</p>
                        )}
                        <p className="text-sm text-on-surface-variant">
                          {order.city}
                          {order.stateOrProvince ? `, ${order.stateOrProvince}` : ''}
                          {order.postalCode ? ` ${order.postalCode}` : ''}
                        </p>
                      </>
                    ) : (
                      <p className="text-sm text-on-surface-variant">
                        El cliente retirará el pedido en la tienda.
                      </p>
                    )}
                  </div>
                </div>
              </div>

              {order.notes && (
                <div className="bg-surface-container rounded-xl p-4 border border-outline-variant/20">
                  <h3 className="text-sm font-semibold text-on-surface-variant mb-2 flex items-center gap-2">
                    <span className="material-symbols-outlined text-[18px]">notes</span>
                    Notas
                  </h3>
                  <p className="text-sm text-on-surface whitespace-pre-wrap">{order.notes}</p>
                </div>
              )}

              <div>
                <h3 className="text-sm font-semibold text-on-surface-variant mb-3 flex items-center gap-2">
                  <span className="material-symbols-outlined text-[18px]">shopping_basket</span>
                  Productos
                </h3>
                <div className="bg-surface-container rounded-xl border border-outline-variant/20 overflow-hidden">
                  <table className="w-full">
                    <thead className="bg-surface-container/50">
                      <tr>
                        <th className="text-left px-4 py-2.5 text-xs font-semibold text-on-surface-variant">
                          Producto
                        </th>
                        <th className="text-left px-4 py-2.5 text-xs font-semibold text-on-surface-variant hidden sm:table-cell">
                          Código
                        </th>
                        <th className="text-center px-4 py-2.5 text-xs font-semibold text-on-surface-variant">
                          Cant.
                        </th>
                        <th className="text-right px-4 py-2.5 text-xs font-semibold text-on-surface-variant hidden sm:table-cell">
                          Precio
                        </th>
                        <th className="text-right px-4 py-2.5 text-xs font-semibold text-on-surface-variant">
                          Total
                        </th>
                      </tr>
                    </thead>
                    <tbody>
                      {order.items.map((item) => (
                        <tr
                          key={item.productId}
                          className="border-t border-outline-variant/10"
                        >
                          <td className="px-4 py-2.5">
                            <p className="text-sm font-medium text-on-surface">{item.productName}</p>
                          </td>
                          <td className="px-4 py-2.5 hidden sm:table-cell">
                            <span className="font-mono text-xs text-on-surface-variant">
                              {item.barcode}
                            </span>
                          </td>
                          <td className="px-4 py-2.5 text-center text-sm text-on-surface">
                            {item.quantity}
                          </td>
                          <td className="px-4 py-2.5 text-right text-sm text-on-surface-variant hidden sm:table-cell">
                            {formatMoney(item.unitPrice)}
                          </td>
                          <td className="px-4 py-2.5 text-right text-sm font-medium text-on-surface">
                            {formatMoney(item.lineTotal)}
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
              </div>

              <div className="bg-surface-container rounded-xl p-4 border border-outline-variant/20">
                <div className="flex justify-between text-sm text-on-surface-variant mb-1">
                  <span>Subtotal</span>
                  <span>{formatMoney(order.subTotal)}</span>
                </div>
                <div className="flex justify-between text-sm text-on-surface-variant mb-2">
                  <span>Impuestos</span>
                  <span>{formatMoney(order.taxTotal)}</span>
                </div>
                <div className="flex justify-between text-base font-bold text-on-surface pt-2 border-t border-outline-variant/20">
                  <span>Total</span>
                  <span>{formatMoney(order.total)}</span>
                </div>
              </div>

              {order.processedBy && (
                <p className="text-xs text-on-surface-variant text-right">
                  Procesado por: {order.processedBy}
                  {order.paidAt && (
                    <span className="ml-2">
                      | Pagado el:{' '}
                      {new Date(order.paidAt).toLocaleString('es-ES', {
                        day: '2-digit',
                        month: '2-digit',
                        year: 'numeric',
                        hour: '2-digit',
                        minute: '2-digit',
                      })}
                    </span>
                  )}
                </p>
              )}
            </>
          )}
        </div>

        {!isLoading && !isError && order && (
          <div className="px-6 py-4 border-t border-outline-variant/20 shrink-0 flex flex-wrap items-center justify-end gap-2">
            {order.status === 'PendingPayment' && onMarkAsPaid && (
              <button
                type="button"
                onClick={onMarkAsPaid}
                disabled={isUpdating}
                className="px-4 py-2 rounded-lg bg-green-100 text-green-700 hover:bg-green-200 text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              >
                Marcar como Pagado
              </button>
            )}
            {order.status === 'Paid' && onMarkAsFulfilled && (
              <button
                type="button"
                onClick={onMarkAsFulfilled}
                disabled={isUpdating}
                className="px-4 py-2 rounded-lg bg-blue-100 text-blue-700 hover:bg-blue-200 text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              >
                Marcar como Entregado
              </button>
            )}
            {order.status === 'Paid' && onPrintReceipt && (
              <button
                type="button"
                onClick={onPrintReceipt}
                disabled={isUpdating}
                className="px-4 py-2 rounded-lg bg-purple-100 text-purple-700 hover:bg-purple-200 text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              >
                Imprimir Recibo
              </button>
            )}
            {(order.status === 'PendingPayment' || order.status === 'Paid') && onCancel && (
              <button
                type="button"
                onClick={onCancel}
                disabled={isUpdating}
                className="px-4 py-2 rounded-lg bg-red-100 text-red-700 hover:bg-red-200 text-sm font-medium transition-colors disabled:opacity-50 disabled:cursor-not-allowed"
              >
                Cancelar Pedido
              </button>
            )}
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 rounded-lg text-on-surface-variant hover:bg-surface-container transition-colors font-medium text-sm"
            >
              Cerrar
            </button>
          </div>
        )}
      </div>
    </div>
  );
}

export default OrderDetailModal;
