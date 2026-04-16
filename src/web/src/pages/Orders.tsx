import { useState } from 'react';
import { useOrders, useUpdateOrderStatus } from '../hooks/useOrders';
import { formatMoney } from '../utils/money';
import type { EcommerceOrderStatus } from '../types/storefront';

const STATUS_OPTIONS: { value: EcommerceOrderStatus | ''; label: string }[] = [
  { value: '', label: 'All Orders' },
  { value: 'PendingPayment', label: 'Pending Payment' },
  { value: 'Paid', label: 'Paid' },
  { value: 'Fulfilled', label: 'Fulfilled' },
  { value: 'Cancelled', label: 'Cancelled' },
];

export function Orders() {
  const [statusFilter, setStatusFilter] = useState<EcommerceOrderStatus | ''>('');
  const [page, setPage] = useState(1);
  const PAGE_SIZE = 20;

  const { data, isLoading, isError } = useOrders({
    status: statusFilter || undefined,
    page,
    pageSize: PAGE_SIZE,
  });

  const updateStatus = useUpdateOrderStatus();

  const handleMarkAsPaid = async (orderId: string) => {
    if (!confirm('Mark this order as paid? Stock will be deducted.')) return;
    try {
      await updateStatus.mutateAsync({ id: orderId, status: 'Paid' });
    } catch (err) {
      alert('Failed to update order: ' + (err instanceof Error ? err.message : 'Unknown error'));
    }
  };

  const handleMarkAsFulfilled = async (orderId: string) => {
    if (!confirm('Mark this order as fulfilled?')) return;
    try {
      await updateStatus.mutateAsync({ id: orderId, status: 'Fulfilled' });
    } catch (err) {
      alert('Failed to update order: ' + (err instanceof Error ? err.message : 'Unknown error'));
    }
  };

  const handleCancelOrder = async (orderId: string) => {
    if (!confirm('Cancel this order?')) return;
    try {
      await updateStatus.mutateAsync({ id: orderId, status: 'Cancelled' });
    } catch (err) {
      alert('Failed to update order: ' + (err instanceof Error ? err.message : 'Unknown error'));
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

  return (
    <div className="flex flex-col gap-6 p-6">
      {/* Header */}
      <div>
        <h1 className="text-2xl font-bold font-headline text-on-surface">Orders</h1>
        <p className="text-sm text-on-surface-variant mt-0.5">Manage online store orders</p>
      </div>

      {/* Stats */}
      <div className="flex gap-4">
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-amber-100 text-amber-600 flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">pending</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Pending Payment</p>
            <p className="text-2xl font-bold font-headline text-on-surface">
              {data?.items.filter(o => o.status === 'PendingPayment').length ?? 0}
            </p>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-green-100 text-green-600 flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">check_circle</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Paid</p>
            <p className="text-2xl font-bold font-headline text-on-surface">
              {data?.items.filter(o => o.status === 'Paid').length ?? 0}
            </p>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-blue-100 text-blue-600 flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">local_shipping</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Fulfilled</p>
            <p className="text-2xl font-bold font-headline text-on-surface">
              {data?.items.filter(o => o.status === 'Fulfilled').length ?? 0}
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
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Order ID</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Customer</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Fulfillment</th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">Total</th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">Status</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Date</th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">Actions</th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr><td colSpan={7} className="text-center py-12 text-on-surface-variant">Loading...</td></tr>
            )}
            {isError && (
              <tr><td colSpan={7} className="text-center py-12 text-error">Failed to load orders</td></tr>
            )}
            {!isLoading && !isError && data?.items.map(order => (
              <tr key={order.id} className="border-t border-outline-variant/10 hover:bg-surface-container/30 transition-colors">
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
                    {order.status}
                  </span>
                </td>
                <td className="px-4 py-3 text-sm text-on-surface-variant">
                  {new Date(order.createdAt).toLocaleDateString()}
                </td>
                <td className="px-4 py-3">
                  <div className="flex items-center justify-center gap-1">
                    {order.status === 'PendingPayment' && (
                      <button
                        onClick={() => handleMarkAsPaid(order.id)}
                        disabled={updateStatus.isPending}
                        className="px-2.5 py-1 rounded-md bg-green-100 text-green-700 hover:bg-green-200 text-xs font-medium disabled:opacity-50"
                        title="Mark as paid"
                        type="button"
                      >
                        Pay
                      </button>
                    )}
                    {order.status === 'Paid' && (
                      <button
                        onClick={() => handleMarkAsFulfilled(order.id)}
                        disabled={updateStatus.isPending}
                        className="px-2.5 py-1 rounded-md bg-blue-100 text-blue-700 hover:bg-blue-200 text-xs font-medium disabled:opacity-50"
                        title="Mark as fulfilled"
                        type="button"
                      >
                        Fulfill
                      </button>
                    )}
                    {(order.status === 'PendingPayment' || order.status === 'Paid') && (
                      <button
                        onClick={() => handleCancelOrder(order.id)}
                        disabled={updateStatus.isPending}
                        className="px-2.5 py-1 rounded-md bg-red-100 text-red-700 hover:bg-red-200 text-xs font-medium disabled:opacity-50"
                        title="Cancel order"
                        type="button"
                      >
                        Cancel
                      </button>
                    )}
                  </div>
                </td>
              </tr>
            ))}
            {!isLoading && !isError && data?.items.length === 0 && (
              <tr><td colSpan={7} className="text-center py-12 text-on-surface-variant">No orders found</td></tr>
            )}
          </tbody>
        </table>
      </div>

      {/* Pagination */}
      {totalOrders > 0 && (
        <div className="flex items-center justify-between">
          <span className="text-sm text-on-surface-variant">
            Showing {start}–{end} of {totalOrders} orders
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
            <span className="text-sm text-on-surface font-medium px-2">Page {page} of {totalPages}</span>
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
    </div>
  );
}

export default Orders;