import DonutChart from '../components/dashboard/DonutChart';
import { useNavigate } from 'react-router-dom';
import { useDashboardStats } from '../hooks/useDashboardStats';
import { formatMoney } from '../utils/money';
import { useState } from 'react';

const CATEGORY_COLORS = [
  'var(--color-primary)',
  'var(--color-inverse-surface)',
  'var(--color-secondary)',
  'var(--color-outline-variant)',
];

const relativeTime = (dateStr: string) => {
  const diff = Date.now() - new Date(dateStr).getTime();
  const mins = Math.floor(diff / 60000);
  if (mins < 60) return `${mins}m ago`;
  const hrs = Math.floor(mins / 60);
  if (hrs < 24) return `${hrs}h ago`;
  return `${Math.floor(hrs / 24)}d ago`;
};

export default function Dashboard() {
  const navigate = useNavigate();
  const { data, isLoading, isError, refetch } = useDashboardStats();
  const [activeTab, setActiveTab] = useState<'All' | 'Inbound' | 'Outbound'>('All');

  if (isLoading) {
    return (
      <div id="page-dashboard" className="flex items-center justify-center h-64">
        <span className="text-on-surface-variant">Cargando panel...</span>
      </div>
    );
  }

  if (isError || !data) {
    return (
      <div id="page-dashboard" className="flex flex-col items-center gap-4 h-64 justify-center">
        <span className="text-error">Error al cargar datos del panel</span>
        <button
          onClick={() => refetch()}
          className="px-4 py-2 bg-primary text-on-primary rounded-lg text-sm"
          type="button"
        >
          Reintentar
        </button>
      </div>
    );
  }

  const filteredMovements = data.recentMovements.filter((m) => {
    if (activeTab === 'All') return true;
    return m.type === activeTab;
  });

  const donutData = data.stockByCategory.map((cat, i) => ({
    name: cat.categoryName,
    value: cat.totalStock,
    percentage: Math.round(cat.percentage),
    color: CATEGORY_COLORS[i] ?? 'var(--color-outline)',
  }));

  return (
    <div id="page-dashboard" className="flex flex-col gap-6 p-6">
      {/* Header */}
      <div>
        <h1 className="text-2xl font-bold font-headline text-on-surface">Panel de Inventario</h1>
        <p className="text-sm text-on-surface-variant mt-0.5">Resumen de tu stock y movimientos</p>
      </div>

      {/* KPI Cards */}
      <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-4 gap-6">
        {/* Total SKU */}
        <div className="bg-surface-container-lowest p-6 rounded-xl border border-outline-variant/20 flex flex-col justify-between">
          <div className="flex items-start justify-between mb-4">
            <div className="w-10 h-10 rounded-full bg-primary/10 text-primary flex items-center justify-center">
              <span className="material-symbols-outlined text-[20px]">category</span>
            </div>
            <span className="px-2 py-1 bg-green-100 text-green-700 text-xs font-bold rounded-full">
              +12%
            </span>
          </div>
          <div>
            <p className="text-3xl font-bold font-headline text-on-surface">{data.totalSkuCount}</p>
            <p className="text-xs font-bold uppercase tracking-widest text-on-surface-variant mt-1">Total SKU</p>
          </div>
        </div>

        {/* Inventory Value */}
        <div className="bg-surface-container-lowest p-6 rounded-xl border border-outline-variant/20 flex flex-col justify-between">
          <div className="flex items-start justify-between mb-4">
            <div className="w-10 h-10 rounded-full bg-primary/10 text-primary flex items-center justify-center">
              <span className="material-symbols-outlined text-[20px]">payments</span>
            </div>
            <span className="px-2 py-1 bg-surface-container text-on-surface-variant text-xs font-bold rounded-full">
              Estable
            </span>
          </div>
          <div>
            <p className="text-3xl font-bold font-headline text-on-surface">{formatMoney(data.inventoryValue)}</p>
            <p className="text-xs font-bold uppercase tracking-widest text-on-surface-variant mt-1">Valor del Inventario</p>
          </div>
        </div>

        {/* Low Stock */}
        <div className="bg-secondary/5 p-6 rounded-xl border border-secondary/20 flex flex-col justify-between">
          <div className="flex items-start justify-between mb-4">
            <div className="w-10 h-10 rounded-full bg-secondary/10 text-secondary flex items-center justify-center">
              <span className="material-symbols-outlined text-[20px]">report_problem</span>
            </div>
            <span className="px-2 py-1 bg-secondary/10 text-secondary text-xs font-bold rounded-full">
              Alerta
            </span>
          </div>
          <div>
            <p className="text-3xl font-bold font-headline text-secondary">{data.lowStockCount}</p>
            <p className="text-xs font-bold uppercase tracking-widest text-secondary mt-1">Stock Bajo</p>
          </div>
        </div>

        {/* Out of Stock */}
        <div className="bg-slate-900 p-6 rounded-xl border border-slate-800 flex flex-col justify-between">
          <div className="flex items-start justify-between mb-4">
            <div className="w-10 h-10 rounded-full bg-white/10 text-white flex items-center justify-center">
              <span className="material-symbols-outlined text-[20px]">block</span>
            </div>
            <span className="px-2 py-1 bg-error/20 text-error-container text-xs font-bold rounded-full">
              Inmediato
            </span>
          </div>
          <div>
            <p className="text-3xl font-bold font-headline text-white">{data.outOfStockCount}</p>
            <p className="text-xs font-bold uppercase tracking-widest text-white/70 mt-1">Sin Stock</p>
          </div>
        </div>
      </div>

      {/* Main Grid */}
      <div className="grid grid-cols-1 lg:grid-cols-3 gap-8">
        {/* Left Column (2/3) */}
        <div className="lg:col-span-2 space-y-8">
          {/* Critical Stock Alerts */}
          <div className="bg-surface-container-lowest p-8 rounded-xl border border-outline-variant/20">
            <h2 className="text-lg font-bold font-headline text-on-surface mb-6">Alertas de Stock Crítico</h2>
            {data.criticalStockAlerts.length === 0 ? (
              <div className="text-center py-8 text-on-surface-variant">Sin alertas de stock crítico</div>
            ) : (
              <div className="space-y-4">
                {data.criticalStockAlerts.slice(0, 5).map((alert) => (
                  <div key={alert.productId} className="flex items-center justify-between p-4 bg-surface-container-low rounded-xl">
                    <div className="flex items-center gap-4">
                      <div className="w-12 h-12 bg-primary-fixed text-primary rounded-lg flex items-center justify-center font-bold text-xl shrink-0">
                        {alert.name.charAt(0).toUpperCase()}
                      </div>
                      <div>
                        <p className="font-bold text-on-surface">{alert.name}</p>
                        <p className="text-xs text-on-surface-variant">{alert.barcode || 'No barcode'}</p>
                      </div>
                    </div>
                    <div className="flex items-center gap-6">
                      <div className="text-right">
                        <p className="text-secondary font-bold">{alert.currentStock} restante</p>
                        <p className="text-xs text-on-surface-variant">Mín: {alert.minStock}</p>
                      </div>
                      <span className="px-2.5 py-1 bg-surface-container text-on-surface-variant text-xs font-medium rounded-md hidden sm:inline-block">
                        {alert.categoryName}
                      </span>
                      <button
                        onClick={() => navigate(`/inventory/products?stock=${alert.productId}`)}
                        className="bg-primary text-on-primary text-xs font-bold px-4 py-2 rounded-lg hover:bg-primary/90 transition-colors"
                        type="button"
                      >
                        Reabastecer
                      </button>
                    </div>
                  </div>
                ))}
              </div>
            )}
          </div>

          {/* Recent Movements */}
          <div className="bg-surface-container-lowest p-8 rounded-xl border border-outline-variant/20">
            <div className="flex items-center justify-between mb-6">
              <h2 className="text-lg font-bold font-headline text-on-surface">Movimientos Recientes</h2>
              <div className="flex bg-surface-container-low p-1 rounded-lg">
                {(['All', 'Inbound', 'Outbound'] as const).map((tab) => (
                  <button
                    key={tab}
                    onClick={() => setActiveTab(tab)}
                    className={`px-4 py-1.5 text-sm rounded-md transition-colors ${
                      activeTab === tab
                        ? 'bg-surface-container text-on-surface font-bold shadow-sm'
                        : 'text-on-surface-variant hover:text-on-surface'
                    }`}
                    type="button"
                  >
                    {tab === 'Inbound' ? 'Entrada' : tab === 'Outbound' ? 'Salida' : 'Todos'}
                  </button>
                ))}
              </div>
            </div>

            <div className="overflow-x-auto">
              <table className="w-full">
                <thead>
                  <tr>
                    <th className="text-left px-4 py-3 text-[10px] uppercase tracking-widest text-on-surface-variant border-b border-outline-variant/10">Producto</th>
                    <th className="text-left px-4 py-3 text-[10px] uppercase tracking-widest text-on-surface-variant border-b border-outline-variant/10">Tipo</th>
                    <th className="text-right px-4 py-3 text-[10px] uppercase tracking-widest text-on-surface-variant border-b border-outline-variant/10">Cantidad</th>
                    <th className="text-left px-4 py-3 text-[10px] uppercase tracking-widest text-on-surface-variant border-b border-outline-variant/10">Hora</th>
                    <th className="text-left px-4 py-3 text-[10px] uppercase tracking-widest text-on-surface-variant border-b border-outline-variant/10">Usuario</th>
                  </tr>
                </thead>
                <tbody>
                  {filteredMovements.length === 0 ? (
                    <tr>
                      <td colSpan={5} className="text-center py-8 text-on-surface-variant">
                        Sin movimientos recientes
                      </td>
                    </tr>
                  ) : (
                    filteredMovements.map((movement) => (
                      <tr key={movement.id} className="border-b border-outline-variant/5 last:border-0">
                        <td className="px-4 py-3 font-bold text-sm text-on-surface">{movement.productName}</td>
                        <td className="px-4 py-3">
                          {movement.type === 'Inbound' ? (
                            <div className="flex items-center gap-1 text-green-600 text-sm font-medium">
                              <span className="material-symbols-outlined text-[16px]">arrow_downward</span>
                              Entrada
                            </div>
                          ) : (
                            <div className="flex items-center gap-1 text-red-600 text-sm font-medium">
                              <span className="material-symbols-outlined text-[16px]">arrow_upward</span>
                              Salida
                            </div>
                          )}
                        </td>
                        <td className="px-4 py-3 text-right font-mono text-sm">
                          <span className={movement.type === 'Inbound' ? 'text-green-600' : 'text-red-600'}>
                            {movement.type === 'Inbound' ? '+' : '-'}{movement.quantity}
                          </span>
                        </td>
                        <td className="px-4 py-3 text-sm text-on-surface-variant">{relativeTime(movement.createdAt)}</td>
                        <td className="px-4 py-3 text-sm text-on-surface-variant">{movement.userName}</td>
                      </tr>
                    ))
                  )}
                </tbody>
              </table>
            </div>
          </div>
        </div>

        {/* Right Column (1/3) */}
        <div className="space-y-8">
          {/* Stock by Category */}
          <div className="bg-surface-container-lowest p-8 rounded-xl border border-outline-variant/20">
            <h2 className="text-lg font-bold font-headline text-on-surface mb-6">Stock por Categoría</h2>
            <DonutChart data={donutData} size={240} />
          </div>

          {/* Inventory Summary */}
          <div className="bg-surface-container-lowest p-8 rounded-xl border border-outline-variant/20">
            <h2 className="text-sm font-bold font-headline uppercase tracking-widest text-on-surface-variant opacity-70 mb-6">
              Resumen de Inventario
            </h2>
            <div className="space-y-4">
              <div className="p-4 bg-surface-container-low rounded-xl">
                <p className="text-sm text-on-surface-variant mb-1">Tasa de Rotación</p>
                <div className="flex items-end justify-between">
                  <p className="text-xl font-bold text-on-surface">{data.turnoverRate.toFixed(1)}x</p>
                  <p className={`text-sm font-medium ${data.turnoverRateChange >= 0 ? 'text-green-600' : 'text-red-600'}`}>
                    {data.turnoverRateChange >= 0 ? '+' : ''}{data.turnoverRateChange.toFixed(1)} vs mes anterior
                  </p>
                </div>
              </div>
            </div>
          </div>
        </div>
      </div>
    </div>
  );
}
