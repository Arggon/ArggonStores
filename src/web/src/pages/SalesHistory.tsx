import { useAuth } from '../context/AuthContext';
import { useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { useSales, useSalesStats } from '../hooks/useSales';
import { formatMoney } from '../utils/money';

export function SalesHistory() {
  const { storeId } = useAuth();

  const [search, setSearch] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [fromDate, setFromDate] = useState('');
  const [toDate, setToDate] = useState('');
  const [page, setPage] = useState(1);
  const [selectedSaleId, setSelectedSaleId] = useState<string | null>(null);
  const PAGE_SIZE = 20;

  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search), 300);
    return () => clearTimeout(timer);
  }, [search]);

  const { data, isLoading, isError } = useSales({
    search: debouncedSearch || undefined,
    page,
    pageSize: PAGE_SIZE,
    fromDate: fromDate || undefined,
    toDate: toDate || undefined,
    storeId,
  });
  const { data: stats } = useSalesStats(storeId);

  const totalSales = data?.totalCount ?? 0;
  const selectedSale = data?.items.find(sale => sale.id === selectedSaleId) ?? null;

  const start = (page - 1) * PAGE_SIZE + 1;
  const end = Math.min(page * PAGE_SIZE, totalSales);
  const hasPrev = page > 1;
  const hasNext = page < (data?.totalPages ?? 1);

  useEffect(() => {
    if (!selectedSaleId) return;

    if (!data?.items.some((sale) => sale.id === selectedSaleId)) {
      setSelectedSaleId(null);
    }
  }, [data?.items, selectedSaleId]);

  if (!storeId) {
    return (
      <div id="page-sales-history" className="flex flex-col items-center justify-center p-12 gap-4 text-center">
        <span className="material-symbols-outlined text-5xl text-on-surface-variant">store_off</span>
        <h2 className="text-xl font-semibold text-on-surface">Sin tienda asignada</h2>
        <p className="text-sm text-on-surface-variant max-w-sm">
          Tu cuenta no tiene una tienda configurada. Contacta al administrador para asignarte una tienda.
        </p>
      </div>
    );
  }

  return (
    <div id="page-sales-history" className="flex flex-col gap-6 p-6">
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold font-headline text-on-surface">Historial de Ventas</h1>
          <p className="mt-0.5 text-sm text-on-surface-variant">Ver historial de transacciones y análisis</p>
        </div>
      </div>

      <div className="flex gap-4">
        <div className="bg-surface-container-lowest flex flex-1 items-center gap-4 rounded-xl border border-outline-variant/20 p-5">
          <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-full bg-primary/10 text-primary">
            <span className="material-symbols-outlined">trending_up</span>
          </div>
          <div>
            <p className="text-sm font-medium text-on-surface-variant">Ingresos Totales</p>
            <div className="flex items-center gap-2">
              <p className="font-headline text-2xl font-bold text-on-surface">{formatMoney(stats?.totalRevenue ?? 0)}</p>
              {stats?.revenueChangePercent != null ? (
                <span className={stats.revenueChangePercent > 0 ? 'text-xs font-medium text-primary' : 'text-xs font-medium text-error'}>
                  {stats.revenueChangePercent > 0 ? '↑' : '↓'} {Math.abs(stats.revenueChangePercent).toFixed(1)}%
                </span>
              ) : (
                <span className="text-xs text-on-surface-variant">— N/A</span>
              )}
            </div>
          </div>
        </div>
        <div className="bg-surface-container-lowest flex flex-1 items-center gap-4 rounded-xl border border-outline-variant/20 p-5">
          <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-full bg-tertiary/10 text-tertiary">
            <span className="material-symbols-outlined">receipt_long</span>
          </div>
          <div>
            <p className="text-sm font-medium text-on-surface-variant">Transacciones</p>
            <div className="flex items-center gap-2">
              <p className="font-headline text-2xl font-bold text-on-surface">{stats?.transactionCount ?? 0}</p>
              {stats?.transactionChangePercent != null ? (
                <span className={stats.transactionChangePercent > 0 ? 'text-xs font-medium text-primary' : 'text-xs font-medium text-error'}>
                  {stats.transactionChangePercent > 0 ? '↑' : '↓'} {Math.abs(stats.transactionChangePercent).toFixed(1)}%
                </span>
              ) : (
                <span className="text-xs text-on-surface-variant">— N/A</span>
              )}
            </div>
          </div>
        </div>
        <div className="bg-surface-container-lowest flex flex-1 items-center gap-4 rounded-xl border border-outline-variant/20 p-5">
          <div className="flex h-12 w-12 shrink-0 items-center justify-center rounded-full bg-secondary/10 text-secondary">
            <span className="material-symbols-outlined">paid</span>
          </div>
          <div>
            <p className="text-sm font-medium text-on-surface-variant">Venta Promedio</p>
            <div className="flex items-center gap-2">
              <p className="font-headline text-2xl font-bold text-on-surface">{formatMoney(stats?.averageSale ?? 0)}</p>
              {stats?.avgSaleChangePercent != null ? (
                <span className={stats.avgSaleChangePercent > 0 ? 'text-xs font-medium text-primary' : 'text-xs font-medium text-error'}>
                  {stats.avgSaleChangePercent > 0 ? '↑' : '↓'} {Math.abs(stats.avgSaleChangePercent).toFixed(1)}%
                </span>
              ) : (
                <span className="text-xs text-on-surface-variant">— N/A</span>
              )}
            </div>
          </div>
        </div>
      </div>

      <div className="flex gap-3">
        <div className="relative flex-1">
          <span className="material-symbols-outlined absolute left-3 top-1/2 -translate-y-1/2 text-[20px] text-on-surface-variant">search</span>
          <input
            type="text"
            placeholder="Buscar por # de recibo o cajero..."
            value={search}
            onChange={(event) => {
              setSearch(event.target.value);
              setPage(1);
            }}
            className="w-full rounded-lg border border-outline-variant/30 bg-surface-container py-2.5 pl-10 pr-4 text-on-surface placeholder:text-on-surface-variant/60 focus:border-primary/50 focus:outline-none focus:ring-1 focus:ring-primary/30"
          />
        </div>
        <input
          type="date"
          value={fromDate}
          onChange={(event) => {
            setFromDate(event.target.value);
            setPage(1);
          }}
          className="rounded-lg border border-outline-variant/30 bg-surface-container px-4 py-2.5 text-on-surface focus:border-primary/50 focus:outline-none"
        />
        <input
          type="date"
          value={toDate}
          onChange={(event) => {
            setToDate(event.target.value);
            setPage(1);
          }}
          className="rounded-lg border border-outline-variant/30 bg-surface-container px-4 py-2.5 text-on-surface focus:border-primary/50 focus:outline-none"
        />
      </div>

      <div className="overflow-hidden rounded-xl border border-outline-variant/20 bg-surface-container-lowest">
        <table className="w-full">
          <thead className="bg-surface-container/50">
            <tr>
              <th className="px-4 py-3 text-left text-sm font-semibold text-on-surface-variant">Recibo #</th>
              <th className="px-4 py-3 text-left text-sm font-semibold text-on-surface-variant">Fecha/Hora</th>
              <th className="px-4 py-3 text-left text-sm font-semibold text-on-surface-variant">Items</th>
              <th className="px-4 py-3 text-left text-sm font-semibold text-on-surface-variant">Cajero</th>
              <th className="px-4 py-3 text-right text-sm font-semibold text-on-surface-variant">Total</th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr>
                <td colSpan={5} className="py-12 text-center text-on-surface-variant">Cargando...</td>
              </tr>
            )}
            {isError && (
              <tr>
                <td colSpan={5} className="py-12 text-center text-error">Error al cargar ventas</td>
              </tr>
            )}
            {!isLoading && !isError && data?.items.map(sale => (
              <tr
                key={sale.id}
                aria-selected={selectedSaleId === sale.id}
                className={`border-t border-outline-variant/10 transition-colors ${selectedSaleId === sale.id ? 'bg-primary/10' : 'hover:bg-surface-container/30'}`}
                onClick={() => setSelectedSaleId(sale.id)}
              >
                <td className="px-4 py-3">
                  <button
                    type="button"
                    aria-label={`View details for receipt ${sale.receiptNumber}`}
                    className="rounded font-mono text-xs text-on-surface-variant hover:text-on-surface focus:outline-none focus:ring-2 focus:ring-primary/40"
                    onClick={event => {
                      event.stopPropagation();
                      setSelectedSaleId(sale.id);
                    }}
                  >
                    {sale.receiptNumber}
                  </button>
                </td>
                <td className="px-4 py-3">
                  <div className="text-xs text-on-surface-variant">
                    {new Date(sale.createdAt).toLocaleDateString('en-US', { month: 'short', day: 'numeric', year: 'numeric' })}
                  </div>
                  <div className="text-xs text-on-surface-variant">
                    {new Date(sale.createdAt).toLocaleTimeString('en-US', { hour: 'numeric', minute: '2-digit' })}
                  </div>
                </td>
                <td className="px-4 py-3 text-sm text-on-surface-variant">{sale.items.length} artículos</td>
                <td className="px-4 py-3">
                  <div className="flex items-center gap-3">
                    <div className="flex h-8 w-8 shrink-0 items-center justify-center rounded-full bg-primary-fixed text-sm font-bold text-primary">
                      {sale.cashierName.charAt(0).toUpperCase()}
                    </div>
                    <span className="text-sm font-medium text-on-surface">{sale.cashierName}</span>
                  </div>
                </td>
                <td className="px-4 py-3 text-right text-sm font-medium text-on-surface">{formatMoney(sale.total)}</td>
              </tr>
            ))}
            {!isLoading && !isError && data?.items.length === 0 && (
              <tr>
                <td colSpan={5} className="py-12 text-center text-on-surface-variant">No se encontraron ventas</td>
              </tr>
            )}
          </tbody>
        </table>
      </div>

      <div className="overflow-hidden rounded-xl border border-outline-variant/20 bg-surface-container-lowest">
        <div className="flex items-center justify-between gap-4 border-b border-outline-variant/10 px-5 py-4">
          <div>
            <h2 className="font-headline text-lg font-bold text-on-surface">Detalles de Venta</h2>
            <p className="text-sm text-on-surface-variant">
              {selectedSale ? `Recibo ${selectedSale.receiptNumber}` : 'Selecciona una venta para ver sus detalles.'}
            </p>
          </div>
          {selectedSale && (
            <span className="rounded-full bg-primary/10 px-3 py-1 text-xs font-medium text-primary">
              {selectedSale.status}
            </span>
          )}
        </div>

        {!selectedSale ? (
          <div className="px-5 py-10 text-sm text-on-surface-variant">
            Haz clic en cualquier venta en la tabla de arriba para ver sus artículos, resumen de pago y detalles del cajero.
          </div>
        ) : (
          <div className="flex flex-col gap-6 px-5 py-5">
            <div className="grid gap-4 md:grid-cols-3">
              <div className="rounded-xl bg-surface-container p-4">
                <p className="text-xs uppercase tracking-wide text-on-surface-variant">Cajero</p>
                <p className="mt-2 text-base font-semibold text-on-surface">{selectedSale.cashierName}</p>
              </div>
              <div className="rounded-xl bg-surface-container p-4">
                <p className="text-xs uppercase tracking-wide text-on-surface-variant">Creado</p>
                <p className="mt-2 text-base font-semibold text-on-surface">
                  {new Date(selectedSale.createdAt).toLocaleString('en-US', {
                    month: 'short',
                    day: 'numeric',
                    year: 'numeric',
                    hour: 'numeric',
                    minute: '2-digit',
                  })}
                </p>
              </div>
              <div className="rounded-xl bg-surface-container p-4">
                <p className="text-xs uppercase tracking-wide text-on-surface-variant">Items</p>
                <p className="mt-2 text-base font-semibold text-on-surface">
                  {selectedSale.items.length} {selectedSale.items.length === 1 ? 'item' : 'items'}
                </p>
              </div>
            </div>

            <div className="grid gap-6 lg:grid-cols-[minmax(0,2fr)_minmax(280px,1fr)]">
              <div className="overflow-hidden rounded-xl border border-outline-variant/20">
                <table className="w-full">
                  <thead className="bg-surface-container/50">
                    <tr>
                      <th className="px-4 py-3 text-left text-sm font-semibold text-on-surface-variant">Producto</th>
                      <th className="px-4 py-3 text-left text-sm font-semibold text-on-surface-variant">Código</th>
                      <th className="px-4 py-3 text-right text-sm font-semibold text-on-surface-variant">Cant</th>
                      <th className="px-4 py-3 text-right text-sm font-semibold text-on-surface-variant">P. Unit</th>
                      <th className="px-4 py-3 text-right text-sm font-semibold text-on-surface-variant">Total</th>
                    </tr>
                  </thead>
                  <tbody>
                    {selectedSale.items.map((item) => (
                      <tr key={item.id} className="border-t border-outline-variant/10">
                        <td className="px-4 py-3">
                          <div className="font-medium text-on-surface">{item.productName}</div>
                          <div className="text-xs text-on-surface-variant">Tax {(item.taxRate * 100).toFixed(0)}%</div>
                        </td>
                        <td className="px-4 py-3 font-mono text-xs text-on-surface-variant">{item.barcode}</td>
                        <td className="px-4 py-3 text-right text-sm text-on-surface">{item.quantity}</td>
                        <td className="px-4 py-3 text-right text-sm text-on-surface">{formatMoney(item.unitPrice)}</td>
                        <td className="px-4 py-3 text-right text-sm font-medium text-on-surface">{formatMoney(item.lineTotal)}</td>
                      </tr>
                    ))}
                  </tbody>
                </table>
              </div>

              <div className="rounded-xl bg-surface-container p-4">
                <h3 className="text-sm font-semibold text-on-surface">Resumen de Pago</h3>
                <div className="mt-4 space-y-3 text-sm">
                  <div className="flex items-center justify-between text-on-surface-variant">
                    <span>Subtotal</span>
                    <span className="text-on-surface">{formatMoney(selectedSale.subTotal)}</span>
                  </div>
                  <div className="flex items-center justify-between text-on-surface-variant">
                    <span>Impuesto</span>
                    <span className="text-on-surface">{formatMoney(selectedSale.taxTotal)}</span>
                  </div>
                  <div className="flex items-center justify-between border-t border-outline-variant/20 pt-3 font-semibold text-on-surface">
                    <span>Total</span>
                    <span>{formatMoney(selectedSale.total)}</span>
                  </div>
                  <div className="flex items-center justify-between text-on-surface-variant">
                    <span>Efectivo Recibido</span>
                    <span className="text-on-surface">{formatMoney(selectedSale.cashTendered)}</span>
                  </div>
                  <div className="flex items-center justify-between text-on-surface-variant">
                    <span>Cambio</span>
                    <span className="text-on-surface">{formatMoney(selectedSale.changeGiven)}</span>
                  </div>
                </div>
              </div>
            </div>
          </div>
        )}
      </div>

      {totalSales > 0 && (
        <div className="flex items-center justify-between">
<span className="text-sm text-on-surface-variant">
              Mostrando {start}–{end} de {totalSales} ventas
            </span>
            <div className="flex items-center gap-2">
                <button
                onClick={() => setPage((current) => current - 1)}
                disabled={!hasPrev}
                className="rounded-lg border border-outline-variant/30 p-2 text-on-surface-variant transition-colors hover:bg-surface-container disabled:cursor-not-allowed disabled:opacity-40"
                type="button"
              >
                <span className="material-symbols-outlined text-[18px]">chevron_left</span>
              </button>
              <span className="px-2 text-sm font-medium text-on-surface">Página {page} de {data?.totalPages ?? 1}</span>
              <button
                onClick={() => setPage((current) => current + 1)}
                disabled={!hasNext}
                className="rounded-lg border border-outline-variant/30 p-2 text-on-surface-variant transition-colors hover:bg-surface-container disabled:cursor-not-allowed disabled:opacity-40"
                type="button"
              >
                <span className="material-symbols-outlined text-[18px]">chevron_right</span>
              </button>
            </div>
        </div>
      )}

      <div className="flex gap-4">
        <div className="flex-1 rounded-xl border border-primary/20 bg-primary/5 p-5">
          <h3 className="mb-2 text-sm font-semibold text-primary">Rendimiento de Este Mes</h3>
          <div className="mb-1 flex items-baseline gap-3">
            <span className="font-headline text-2xl font-bold text-on-surface">{formatMoney(stats?.totalRevenue ?? 0)}</span>
            <span className="text-sm text-on-surface-variant">{stats?.transactionCount ?? 0} transacciones</span>
          </div>
          <p className="text-sm text-on-surface-variant">
            {stats?.revenueChangePercent != null
              ? `Los ingresos están ${stats.revenueChangePercent > 0 ? 'arriba' : 'abajo'} ${Math.abs(stats.revenueChangePercent).toFixed(1)}% vs mes anterior`
              : 'Sin datos anteriores para comparar'}
          </p>
        </div>
        <div className="flex-1 rounded-xl border border-error/20 bg-error/5 p-5">
          <div className="mb-2 flex items-center gap-2">
            <span className="material-symbols-outlined text-[20px] text-error">warning</span>
            <h3 className="text-sm font-semibold text-error">Alerta de Stock Bajo</h3>
          </div>
          <p className="mb-3 text-sm text-on-surface-variant">
            <span className="font-bold text-on-surface">{stats?.lowStockCount ?? 0}</span> productos están por debajo del umbral mínimo de stock.
          </p>
          <Link to="/inventory" className="text-sm font-medium text-primary hover:underline">Ver Inventario →</Link>
        </div>
      </div>
    </div>
  );
}

export default SalesHistory;
