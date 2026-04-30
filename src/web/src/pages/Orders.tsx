import { OrderDetailModal } from '../components/OrderDetailModal';
import { Receipt } from '../components/Receipt';
import { useAuth } from '../context/AuthContext';
import { useSaleByExternalId } from '../hooks/useSaleByExternalId';
import { useOrders, useUpdateOrderStatus } from '../hooks/useOrders';
import type { EcommerceOrderStatus } from '../types/storefront';
import { formatMoney } from '../utils/money';
import { useState } from 'react';

const STATUS_OPTIONS: { value: EcommerceOrderStatus | ''; label: string }[] = [
  { value: '', label: 'Todos los Pedidos' },
  { value: 'PendingPayment', label: 'Pendiente de Pago' },
  { value: 'Paid', label: 'Pagado' },
  { value: 'Fulfilled', label: 'Entregado' },
  { value: 'Cancelled', label: 'Cancelado' },
];

export function Orders() {
  const { storeId } = useAuth();
  const [statusFilter, setStatusFilter] = useState<EcommerceOrderStatus | ''>('');
  const [page, setPage] = useState(1);
  const PAGE_SIZE = 20;

  const { data, isLoading, isError } = useOrders({
    status: statusFilter || undefined,
    page,
    pageSize: PAGE_SIZE,
    storeId,
  });

  const updateStatus = useUpdateOrderStatus();
  const [selectedOrderIdForReceipt, setSelectedOrderIdForReceipt] = useState<string | null>(null);
  const [showReceiptModal, setShowReceiptModal] = useState(false);
  const [selectedOrderIdForDetail, setSelectedOrderIdForDetail] = useState<string | null>(null);
  const [showDetailModal, setShowDetailModal] = useState(false);

  const handleMarkAsPaid = async (orderId: string) => {
    if (!confirm('¿Marcar este pedido como pagado? Se descontará stock.')) return;
    try {
      await updateStatus.mutateAsync({ id: orderId, status: 'Paid' });
    } catch (err) {
      alert('Error al actualizar pedido: ' + (err instanceof Error ? err.message : 'Error desconocido'));
    }
  };

  const handleMarkAsFulfilled = async (orderId: string) => {
    if (!confirm('¿Marcar este pedido como entregado?')) return;
    try {
      await updateStatus.mutateAsync({ id: orderId, status: 'Fulfilled' });
    } catch (err) {
      alert('Error al actualizar pedido: ' + (err instanceof Error ? err.message : 'Error desconocido'));
    }
  };

  const handleCancelOrder = async (orderId: string) => {
    if (!confirm('¿Cancelar este pedido?')) return;
    try {
      await updateStatus.mutateAsync({ id: orderId, status: 'Cancelled' });
    } catch (err) {
      alert('Error al actualizar pedido: ' + (err instanceof Error ? err.message : 'Error desconocido'));
    }
  };

  const totalOrders = data?.totalCount ?? 0;
  const totalPages = data?.totalPages ?? 1;
  const start = (page - 1) * PAGE_SIZE + 1;
  const end = Math.min(page * PAGE_SIZE, totalOrders);

  const getStatusBadge = (status: string) => {
    const styles: Record<string, string> = {
      PendingPayment: 'bg-amber-100 text-amber-800',
      Paid: 'bg-green-100 text-green-800',
      Fulfilled: 'bg-blue-100 text-blue-800',
      Cancelled: 'bg-red-100 text-red-800',
    };
    return styles[status] || 'bg-gray-100 text-gray-800';
  };

  const getStatusLabel = (status: string) => {
    const labels: Record<string, string> = {
      PendingPayment: 'Pendiente de Pago',
      Paid: 'Pagado',
      Fulfilled: 'Entregado',
      Cancelled: 'Cancelado',
    };
    return labels[status] || status;
  };

  if (!storeId) {
    return (
      <div id="page-orders" className="flex flex-col items-center justify-center p-12 gap-4 text-center">
        <span className="material-symbols-outlined text-5xl text-on-surface-variant">store_off</span>
        <h2 className="text-xl font-semibold text-on-surface">Sin tienda asignada</h2>
        <p className="text-sm text-on-surface-variant max-w-sm">
          Tu cuenta no tiene una tienda configurada. Contacta al administrador para asignarte una tienda.
        </p>
      </div>
    );
  }

  return (
    <div id="page-orders" className="flex flex-col gap-6 p-6">
      {/* Header */}
      <div>
        <h1 className="text-2xl font-bold font-headline text-on-surface">Pedidos</h1>
        <p className="text-sm text-on-surface-variant mt-0.5">Administrar pedidos de la tienda online</p>
      </div>
      {/* Stats */}
      <div className="flex gap-4">
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-amber-100 text-amber-600 flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">pending</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Pendiente de Pago</p>
            <p className="text-2xl font-bold font-headline text-on-surface">
      {data?.items.filter((o) => o.status === 'PendingPayment').length ?? 0}
            </p>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-green-100 text-green-600 flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">check_circle</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Pagado</p>
            <p className="text-2xl font-bold font-headline text-on-surface">
              {data?.items.filter((o) => o.status === 'Paid').length ?? 0}
            </p>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-blue-100 text-blue-600 flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">local_shipping</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Entregado</p>
            <p className="text-2xl font-bold font-headline text-on-surface">
              {data?.items.filter((o) => o.status === 'Fulfilled').length ?? 0}
            </p>
          </div>
        </div>
      </div>

      {/* Filter */}
      <div className="flex gap-3">
        <select
          value={statusFilter}
          onChange={e => {
            setStatusFilter(e.target.value as EcommerceOrderStatus | '');
            setPage(1);
          }}
          className="px-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/50 min-w-[180px]"
        >
          {STATUS_OPTIONS.map(opt => (
            <option key={opt.value} value={opt.value}>{opt.label}</option>
          ))}
        </select>
      </div>

      {/* Orders table */}
      <div className="bg-surface-container-lowest rounded-xl border border-outline-variant/20 overflow-hidden">
        <table className="w-full">
          <thead className="bg-surface-container/50">
            <tr>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">ID Pedido</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Cliente</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Entrega</th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">Total</th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">Estado</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Fecha</th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">Acciones</th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr><td colSpan={7} className="text-center py-12 text-on-surface-variant">Cargando...</td></tr>
            )}
            {isError && (
              <tr><td colSpan={7} className="text-center py-12 text-error">Error al cargar pedidos</td></tr>
            )}
            {!isLoading && !isError && data?.items.map(order => (
              <tr
                key={order.id}
                className="border-t border-outline-variant/10 hover:bg-surface-container/30 transition-colors"
              >
                <td className="px-4 py-3">
                  <span className="font-mono text-xs text-on-surface">{order.id.slice(0, 8)}...</span>
                </td>
                <td className="px-4 py-3">
                  <div>
                    <p className="text-sm font-medium text-on-surface">{order.customerName}</p>
                    <p className="text-xs text-on-surface-variant">{order.customerEmail}</p>
                  </div>
                </td>
                <td className="px-4 py-3 text-sm text-on-surface-variant">
                  {order.fulfillmentMethod}
                </td>
                <td className="px-4 py-3 text-sm text-right font-medium text-on-surface">
                  {formatMoney(order.total)}
                </td>
                <td className="px-4 py-3 text-center">
                  <span className={`inline-flex items-center px-2.5 py-1 rounded-full text-xs font-medium ${getStatusBadge(order.status)}`}>
                    {getStatusLabel(order.status)}
                  </span>
                </td>
                <td className="px-4 py-3 text-sm text-on-surface-variant">
                  {new Date(order.createdAt).toLocaleDateString()}
                </td>
                <td className="px-4 py-3">
                  <div className="flex items-center justify-center gap-1">
                    <button
                      onClick={(e) => { e.stopPropagation(); setSelectedOrderIdForDetail(order.id); setShowDetailModal(true); }}
                      className="px-2.5 py-1 rounded-md bg-surface-container text-on-surface-variant hover:bg-primary/10 hover:text-primary text-xs font-medium transition-colors"
                      title="Ver detalle del pedido"
                      type="button"
                    >
                      Ver detalle
                    </button>
                    {order.status === 'PendingPayment' && (
                      <button
                        onClick={(e) => { e.stopPropagation(); handleMarkAsPaid(order.id); }}
                        disabled={updateStatus.isPending}
                        className="px-2.5 py-1 rounded-md bg-green-100 text-green-700 hover:bg-green-200 text-xs font-medium disabled:opacity-50"
                        title="Mark as paid"
                        type="button"
                      >
                        Pagar
                      </button>
                    )}
                    {order.status === 'Paid' && (
                      <>
                        <button
                          onClick={(e) => { e.stopPropagation(); handleMarkAsFulfilled(order.id); }}
                          disabled={updateStatus.isPending}
                          className="px-2.5 py-1 rounded-md bg-blue-100 text-blue-700 hover:bg-blue-200 text-xs font-medium disabled:opacity-50"
                          title="Marcar como entregado"
                          type="button"
                        >
                          Entregar
                        </button>
                        <button
                          onClick={(e) => { e.stopPropagation(); setSelectedOrderIdForReceipt(order.id); setShowReceiptModal(true); }}
                          className="px-2.5 py-1 rounded-md bg-purple-100 text-purple-700 hover:bg-purple-200 text-xs font-medium"
                          title="Imprimir recibo"
                          type="button"
                        >
                          Imprimir Recibo
                        </button>
                      </>
                    )}
                    {(order.status === 'PendingPayment' || order.status === 'Paid') && (
                      <button
                        onClick={(e) => { e.stopPropagation(); handleCancelOrder(order.id); }}
                        disabled={updateStatus.isPending}
                        className="px-2.5 py-1 rounded-md bg-red-100 text-red-700 hover:bg-red-200 text-xs font-medium disabled:opacity-50"
                        title="Cancelar pedido"
                        type="button"
                      >
                        Cancelar
                      </button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
            {!isLoading && !isError && data?.items.length === 0 && (
              <tr><td colSpan={7} className="text-center py-12 text-on-surface-variant">No se encontraron pedidos</td></tr>
            )}
          </tbody>
        </table>
      </div>

      {/* Pagination */}
      {totalOrders > 0 && (
        <div className="flex items-center justify-between">
          <span className="text-sm text-on-surface-variant">
            Mostrando {start}–{end} de {totalOrders} pedidos
          </span>
          <div className="flex items-center gap-2">
            <button
              onClick={() => setPage(p => p - 1)}
              disabled={page <= 1}
              className="p-2 rounded-lg border border-outline-variant/30 text-on-surface-variant hover:bg-surface-container disabled:opacity-40 disabled:cursor-not-allowed transition-colors"
              type="button"
            >
              <span className="material-symbols-outlined text-[18px]">chevron_left</span>
            </button>
            <span className="text-sm text-on-surface font-medium px-2">Página {page} de {totalPages}</span>
            <button
              onClick={() => setPage(p => p + 1)}
              disabled={page >= totalPages}
              className="p-2 rounded-lg border border-outline-variant/30 text-on-surface-variant hover:bg-surface-container disabled:opacity-40 disabled:cursor-not-allowed transition-colors"
              type="button"
            >
              <span className="material-symbols-outlined text-[18px]">chevron_right</span>
            </button>
          </div>
        </div>
      )}
      {showReceiptModal && selectedOrderIdForReceipt && (
        <SaleReceiptModal orderId={selectedOrderIdForReceipt} onClose={() => { setShowReceiptModal(false); setSelectedOrderIdForReceipt(null); }} />
      )}
      {showDetailModal && selectedOrderIdForDetail && (
        <OrderDetailModal
          orderId={selectedOrderIdForDetail}
          isOpen={showDetailModal}
          onClose={() => { setShowDetailModal(false); setSelectedOrderIdForDetail(null); }}
          onMarkAsPaid={() => handleMarkAsPaid(selectedOrderIdForDetail)}
          onMarkAsFulfilled={() => handleMarkAsFulfilled(selectedOrderIdForDetail)}
          onCancel={() => handleCancelOrder(selectedOrderIdForDetail)}
          onPrintReceipt={() => {
            setShowDetailModal(false);
            setSelectedOrderIdForDetail(null);
            setSelectedOrderIdForReceipt(selectedOrderIdForDetail);
            setShowReceiptModal(true);
          }}
          isUpdating={updateStatus.isPending}
        />
      )}
    </div>
  );
}

function SaleReceiptModal({ orderId, onClose }: { orderId: string; onClose: () => void }) {
  const { data: sale, isLoading, error } = useSaleByExternalId(orderId);

  if (isLoading) {
    return (
      <div id="pos-sale-receipt-modal" className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center">
        <div className="bg-surface-container-lowest rounded-xl p-8 text-center">
          <span className="material-symbols-outlined text-4xl text-on-surface-variant animate-spin">progress_activity</span>
          <p className="mt-2 text-on-surface-variant">Cargando recibo...</p>
        </div>
      </div>
    );
  }

  if (error || !sale) {
    return (
      <div id="pos-sale-receipt-modal" className="fixed inset-0 z-50 bg-black/40 flex items-center justify-center">
        <div className="bg-surface-container-lowest rounded-xl p-8 text-center max-w-sm">
          <span className="material-symbols-outlined text-4xl text-error mb-2 block">error</span>
          <p className="text-error font-medium">No se encontró el recibo</p>
          <p className="text-sm text-on-surface-variant mt-1">El recibo puede no existir aún. Intenta más tarde.</p>
          <button onClick={onClose} className="mt-4 px-4 py-2 rounded-lg bg-primary text-on-primary font-medium" type="button">Cerrar</button>
        </div>
      </div>
    );
  }

  return <Receipt id="pos-sale-receipt-modal" sale={sale} onNewSale={onClose} />;
}

export default Orders;
