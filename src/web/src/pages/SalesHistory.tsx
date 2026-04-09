import { useState, useEffect } from 'react';
import { Link } from 'react-router-dom';
import { useSales, useSalesStats } from '../hooks/useSales';
import { formatMoney } from '../utils/money';

export function SalesHistory() {
  // State
  const [search, setSearch] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const PAGE_SIZE = 20;

  // Debounce search
  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search), 300);
    return () => clearTimeout(timer);
  }, [search]);

  // Reset to page 1 when search/filter changes
  useEffect(() => { setPage(1); }, [debouncedSearch, fromDate, toDate]);

  // Data fetching
  const { data, isLoading, isError } = useSales({
    search: debouncedSearch || undefined,
    page,
    pageSize: PAGE_SIZE,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
  });
  const { data: stats } = useSalesStats();

  // Computed stats
  const totalSales = data?.totalCount ?? 0;

  // Pagination helpers
  const start = (page - 1) * PAGE_SIZE + 1;
  const end = Math.min(page * PAGE_SIZE, totalSales);
  const hasPrev = page > 1;
  const hasNext = page < (data?.totalPages ?? 1);

  return (
    <div className="flex flex-col gap-6 p-6">
      {/* Header row */}
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold font-headline text-on-surface">Sales History</h1>
          <p className="text-sm text-on-surface-variant mt-0.5">View transaction history and insights</p>
        </div>
      </div>

      {/* Stats cards */}
      <div className="flex gap-4">
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-primary/10 text-primary flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">trending_up</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Total Revenue</p>
            <div className="flex items-center gap-2">
              <p className="text-2xl font-bold font-headline text-on-surface">{formatMoney(stats?.totalRevenue ?? 0)}</p>
              {stats?.revenueChangePercent != null ? (
                <span className={`text-xs font-medium ${stats.revenueChangePercent > 0 ? 'text-primary' : 'text-error'}`}>
                  {stats.revenueChangePercent > 0 ? '↑' : '↓'} {Math.abs(stats.revenueChangePercent).toFixed(1)}%
                </span>
              ) : (
                <span className="text-xs text-on-surface-variant">— N/A</span>
              )}
            </div>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-tertiary/10 text-tertiary flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">receipt_long</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Transactions</p>
            <div className="flex items-center gap-2">
              <p className="text-2xl font-bold font-headline text-on-surface">{stats?.transactionCount ?? 0}</p>
              {stats?.transactionChangePercent != null ? (
                <span className={`text-xs font-medium ${stats.transactionChangePercent > 0 ? 'text-primary' : 'text-error'}`}>
                  {stats.transactionChangePercent > 0 ? '↑' : '↓'} {Math.abs(stats.transactionChangePercent).toFixed(1)}%
                </span>
              ) : (
                <span className="text-xs text-on-surface-variant">— N/A</span>
              )}
            </div>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-secondary/10 text-secondary flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">paid</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Average Sale</p>
            <div className="flex items-center gap-2">
              <p className="text-2xl font-bold font-headline text-on-surface">{formatMoney(stats?.averageSale ?? 0)}</p>
              {stats?.avgSaleChangePercent != null ? (
                <span className={`text-xs font-medium ${stats.avgSaleChangePercent > 0 ? 'text-primary' : 'text-error'}`}>
                  {stats.avgSaleChangePercent > 0 ? '↑' : '↓'} {Math.abs(stats.avgSaleChangePercent).toFixed(1)}%
                </span>
              ) : (
                <span className="text-xs text-on-surface-variant">— N/A</span>
              )}
            </div>
          </div>
        </div>
      </div>

      {/* Search + Filter bar */}
      <div className="flex gap-3">
        <div className="relative flex-1">
          <span className="material-symbols-outlined absolute left-3 top-1/2 -translate-y-1/2 text-on-surface-variant text-[20px]">search</span>
          <input
            type="text"
            placeholder="Search by receipt # or cashier..."
            value={search}
            onChange={e => setSearch(e.target.value)}
            className="w-full pl-10 pr-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface placeholder:text-on-surface-variant/60 focus:outline-none focus:border-primary/50 focus:ring-1 focus:ring-primary/30"
          />
        </div>
        <input
          type="date"
          value={fromDate}
          onChange={e => setFromDate(e.target.value)}
          className="px-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/50"
        />
        <input
          type="date"
          value={toDate}
          onChange={e => setToDate(e.target.value)}
          className="px-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/50"
        />
      </div>

      {/* Sales table */}
      <div className="bg-surface-container-lowest rounded-xl border border-outline-variant/20 overflow-hidden">
        <table className="w-full">
          <thead className="bg-surface-container/50">
            <tr>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Receipt #</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Date/Time</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Items</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Cashier</th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">Total</th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr><td colSpan={5} className="text-center py-12 text-on-surface-variant">Loading...</td></tr>
            )}
            {isError && (
              <tr><td colSpan={5} className="text-center py-12 text-error">Failed to load sales</td></tr>
            )}
            {!isLoading && !isError && data?.items.map(sale => (
              <tr key={String(sale.id)} className="border-t border-outline-variant/10 hover:bg-surface-container/30 transition-colors">
                {/* Receipt # */}
                <td className="px-4 py-3 font-mono text-xs text-on-surface-variant">{sale.receiptNumber}</td>
                {/* Date/Time */}
                <td className="px-4 py-3">
                  <div className="text-xs text-on-surface-variant">
                    {new Date(sale.createdAt).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' })}
                  </div>
                  <div className="text-xs text-on-surface-variant">
                    {new Date(sale.createdAt).toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })}
                  </div>
                </td>
                {/* Items */}
                <td className="px-4 py-3 text-sm text-on-surface-variant">
                  {sale.items.length} items
                </td>
                {/* Cashier */}
                <td className="px-4 py-3">
                  <div className="flex items-center gap-3">
                    <div className="w-8 h-8 rounded-full bg-primary-fixed text-primary flex items-center justify-center text-sm font-bold shrink-0">
                      {sale.cashierName.charAt(0).toUpperCase()}
                    </div>
                    <span className="font-medium text-on-surface text-sm">{sale.cashierName}</span>
                  </div>
                </td>
                {/* Total */}
                <td className="px-4 py-3 text-sm text-on-surface text-right font-medium">{formatMoney(sale.total)}</td>
              </tr>
            ))}
            {!isLoading && !isError && data?.items.length === 0 && (
              <tr><td colSpan={5} className="text-center py-12 text-on-surface-variant">No sales found</td></tr>
            )}
          </tbody>
        </table>
      </div>

      {/* Pagination */}
      {totalSales > 0 && (
        <div className="flex items-center justify-between">
          <span className="text-sm text-on-surface-variant">
            Showing {start}–{end} of {totalSales} sales
          </span>
          <div className="flex items-center gap-2">
            <button
              onClick={() => setPage(p => p - 1)}
              disabled={!hasPrev}
              className="p-2 rounded-lg border border-outline-variant/30 text-on-surface-variant hover:bg-surface-container disabled:opacity-40 disabled:cursor-not-allowed transition-colors"
              type="button"
            >
              <span className="material-symbols-outlined text-[18px]">chevron_left</span>
            </button>
            <span className="text-sm text-on-surface font-medium px-2">Page {page} of {data?.totalPages ?? 1}</span>
            <button
              onClick={() => setPage(p => p + 1)}
              disabled={!hasNext}
              className="p-2 rounded-lg border border-outline-variant/30 text-on-surface-variant hover:bg-surface-container disabled:opacity-40 disabled:cursor-not-allowed transition-colors"
              type="button"
            >
              <span className="material-symbols-outlined text-[18px]">chevron_right</span>
            </button>
          </div>
        </div>
      )}

      {/* Insight cards */}
      <div className="flex gap-4">
        <div className="bg-primary/5 border border-primary/20 rounded-xl p-5 flex-1">
          <h3 className="text-sm font-semibold text-primary mb-2">This Month's Performance</h3>
          <div className="flex items-baseline gap-3 mb-1">
            <span className="text-2xl font-bold font-headline text-on-surface">{formatMoney(stats?.totalRevenue ?? 0)}</span>
            <span className="text-sm text-on-surface-variant">{stats?.transactionCount ?? 0} transactions</span>
          </div>
          <p className="text-sm text-on-surface-variant">
            {stats?.revenueChangePercent != null
              ? `Revenue is ${stats.revenueChangePercent > 0 ? 'up' : 'down'} ${Math.abs(stats.revenueChangePercent).toFixed(1)}% vs last month`
              : 'No previous data to compare'}
          </p>
        </div>
        <div className="bg-error/5 border border-error/20 rounded-xl p-5 flex-1">
          <div className="flex items-center gap-2 mb-2">
            <span className="material-symbols-outlined text-error text-[20px]">warning</span>
            <h3 className="text-sm font-semibold text-error">Low Stock Alert</h3>
          </div>
          <p className="text-sm text-on-surface-variant mb-3">
            <span className="font-bold text-on-surface">{stats?.lowStockCount ?? 0}</span> products are below the minimum stock threshold.
          </p>
          <Link to="/inventory" className="text-primary text-sm font-medium hover:underline">View Inventory →</Link>
        </div>
      </div>
    </div>
  );
}

export default SalesHistory;
