import { useEffect, useState } from 'react';
import { useSearchParams } from 'react-router-dom';
import { useProducts, useDeleteProduct, useProductDetail } from '../hooks/useProducts';
import { useCategories } from '../hooks/useCategories';
import { formatMoney } from '../utils/money';
import { ProductFormModal } from '../components/ProductFormModal';
import { CategoryManager } from '../components/CategoryManager';
import { ProductPicker } from '../components/ProductPicker';
import { useAuth } from '../context/AuthContext';

export function Inventory() {
  const { storeId } = useAuth();

  // State
  const [search, setSearch] = useState('');
  const [debouncedSearch, setDebouncedSearch] = useState('');
  const [selectedCategoryId, setSelectedCategoryId] = useState<string>('');
  const [page, setPage] = useState(1);
  const [showCategoryManager, setShowCategoryManager] = useState(false);
  const [searchParams, setSearchParams] = useSearchParams();
  const PAGE_SIZE = 20;

  // Debounce search
  useEffect(() => {
    const timer = setTimeout(() => setDebouncedSearch(search), 300);
    return () => clearTimeout(timer);
  }, [search]);

  useEffect(() => {
    const editId = searchParams.get('edit');
    if (editId) {
      setModalMode('edit');
      setEditingProductId(editId);
      setModalOpen(true);
      // Clear the param from URL so it doesn't persist on modal close
      setSearchParams(prev => {
        const next = new URLSearchParams(prev);
        next.delete('edit');
        return next;
      }, { replace: true });
    }
  }, [searchParams, setSearchParams]);

  // Data fetching
  const { data, isLoading, isError } = useProducts({
    search: debouncedSearch || undefined,
    categoryId: selectedCategoryId || undefined,
    page,
    pageSize: PAGE_SIZE,
    includeInactive: true, // Manager needs to see inactive products
    storeId,
  });
  const { data: categories } = useCategories();
  const deleteProduct = useDeleteProduct();
  const [modalOpen, setModalOpen] = useState(false);
  const [modalMode, setModalMode] = useState<'add' | 'edit'>('add');
  const [editingProductId, setEditingProductId] = useState<string | null>(null);
  const [pickerOpen, setPickerOpen] = useState(false);
  const { data: editingProduct } = useProductDetail(editingProductId);

  // Computed stats
  const totalProducts = data?.totalCount ?? 0;
  const lowStockCount = (data?.items ?? []).filter(p => p.stock < 10).length;

  // Pagination helpers
  const start = (page - 1) * PAGE_SIZE + 1;
  const end = Math.min(page * PAGE_SIZE, totalProducts);
  const hasPrev = page > 1;
  const hasNext = page < (data?.totalPages ?? 1);

  const handleAddProduct = () => {
    setPickerOpen(true);
  };

  const handleAddNewProduct = () => {
    setModalMode('add');
    setEditingProductId(null);
    setModalOpen(true);
  };

  const handleProductsAdded = () => {
    setPickerOpen(false);
  };

  const handleEditProduct = (id: string) => {
    setModalMode('edit');
    setEditingProductId(id);
    setModalOpen(true);
  };
  const handleDeleteProduct = async (id: string) => {
    if (confirm('¿Eliminar este producto? Esta acción lo marcará como inactivo.')) {
      await deleteProduct.mutateAsync(id);
    }
  };

  if (!storeId) {
    return (
      <div className="flex flex-col items-center justify-center p-12 gap-4 text-center">
        <span className="material-symbols-outlined text-5xl text-on-surface-variant">store_off</span>
        <h2 className="text-xl font-semibold text-on-surface">Sin tienda asignada</h2>
        <p className="text-sm text-on-surface-variant max-w-sm">
          Tu cuenta no tiene una tienda configurada. Contacta al administrador para asignarte una tienda.
        </p>
      </div>
    );
  }

  return (
    <div className="flex flex-col gap-6 p-6">
      {/* Header row */}
      <div className="flex items-center justify-between">
        <div>
          <h1 className="text-2xl font-bold font-headline text-on-surface">Inventario</h1>
          <p className="text-sm text-on-surface-variant mt-0.5">Administra tus productos y stock</p>
        </div>
        <button
          onClick={() => setShowCategoryManager(prev => !prev)}
          className="flex items-center gap-2 px-4 py-2.5 bg-surface-container text-on-surface rounded-lg font-medium text-sm hover:bg-surface-container/70 border border-outline-variant/30 transition-colors"
          type="button"
        >
          <span className="material-symbols-outlined text-[18px]">category</span>
          {showCategoryManager ? 'Ocultar Categorías' : 'Administrar Categorías'}
        </button>
        <button
          onClick={handleAddProduct}
          className="flex items-center gap-2 px-4 py-2.5 bg-primary text-on-primary rounded-lg font-medium text-sm hover:bg-primary/90 transition-colors"
          type="button"
        >
          <span className="material-symbols-outlined text-[18px]">add</span>
          Agregar Producto
        </button>
      </div>

      {/* Stats cards */}
      <div className="flex gap-4">
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-primary/10 text-primary flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">inventory_2</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Total de Productos</p>
            <p className="text-2xl font-bold font-headline text-on-surface">{totalProducts}</p>
          </div>
        </div>
        <div className="bg-surface-container-lowest rounded-xl p-5 flex items-center gap-4 border border-outline-variant/20 flex-1">
          <div className="w-12 h-12 rounded-full bg-error/10 text-error flex items-center justify-center shrink-0">
            <span className="material-symbols-outlined">warning</span>
          </div>
          <div>
            <p className="text-sm text-on-surface-variant font-medium">Items con Stock Bajo</p>
            <p className="text-2xl font-bold font-headline text-on-surface">{lowStockCount}</p>
          </div>
        </div>
      </div>

      {/* Search + Filter bar */}
      <div className="flex gap-3">
        <div className="relative flex-1">
          <span className="material-symbols-outlined absolute left-3 top-1/2 -translate-y-1/2 text-on-surface-variant text-[20px]">search</span>
          <input
            type="text"
            placeholder="Buscar por nombre o código..."
            value={search}
            onChange={e => {
              setSearch(e.target.value);
              setPage(1);
            }}
            className="w-full pl-10 pr-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface placeholder:text-on-surface-variant/60 focus:outline-none focus:border-primary/50 focus:ring-1 focus:ring-primary/30"
          />
        </div>
        <select
          value={selectedCategoryId}
          onChange={e => {
            setSelectedCategoryId(e.target.value);
            setPage(1);
          }}
          className="px-4 py-2.5 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/50 min-w-[180px]"
        >
          <option value="">Todas las Categorías</option>
          {categories?.map(cat => (
            <option key={cat.id} value={cat.id}>{cat.name}</option>
          ))}
        </select>
      </div>

      {showCategoryManager && <CategoryManager />}

      {/* Product table */}
      <div className="bg-surface-container-lowest rounded-xl border border-outline-variant/20 overflow-hidden">
        <table className="w-full">
          <thead className="bg-surface-container/50">
            <tr>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Producto</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Código</th>
              <th className="text-left px-4 py-3 text-sm font-semibold text-on-surface-variant">Categoría</th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">Precio</th>
              <th className="text-right px-4 py-3 text-sm font-semibold text-on-surface-variant">Stock</th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">Estado</th>
              <th className="text-center px-4 py-3 text-sm font-semibold text-on-surface-variant">Acciones</th>
            </tr>
          </thead>
          <tbody>
            {isLoading && (
              <tr><td colSpan={7} className="text-center py-12 text-on-surface-variant">Cargando...</td></tr>
            )}
            {isError && (
              <tr><td colSpan={7} className="text-center py-12 text-error">Error al cargar productos</td></tr>
            )}
            {!isLoading && !isError && data?.items.map(product => (
              <tr key={String(product.id)} className="border-t border-outline-variant/10 hover:bg-surface-container/30 transition-colors">
                {/* Name with letter avatar */}
                <td className="px-4 py-3">
                  <div className="flex items-center gap-3">
                    <div className="w-8 h-8 rounded-full bg-primary-fixed text-primary flex items-center justify-center text-sm font-bold shrink-0">
                      {product.name.charAt(0).toUpperCase()}
                    </div>
                    <span className="font-medium text-on-surface text-sm">{product.name}</span>
                  </div>
                </td>
                {/* Barcode */}
                <td className="px-4 py-3 font-mono text-xs text-on-surface-variant">{product.barcode ?? '—'}</td>
                {/* Category */}
                <td className="px-4 py-3 text-sm text-on-surface-variant">
                  {(product.category as { name: string })?.name ?? '—'}
                </td>
                {/* Price */}
                <td className="px-4 py-3 text-sm text-on-surface text-right">{formatMoney(product.price ?? product.unitPrice ?? 0)}</td>
                {/* Stock — red if low */}
                <td className={`px-4 py-3 text-sm text-right font-medium ${product.stock < 10 ? 'text-error' : 'text-on-surface'}`}>
                  {product.stock}
                </td>
                {/* Status badge */}
                <td className="px-4 py-3 text-center">
                  <span className={`inline-flex items-center px-2.5 py-1 rounded-full text-xs font-medium ${
                    product.isActive
                      ? 'bg-primary/10 text-primary'
                      : 'bg-error/10 text-error'
                  }`}>
                    {product.isActive ? 'Activo' : 'Inactivo'}
                  </span>
                </td>
                {/* Actions */}
                <td className="px-4 py-3">
                  <div className="flex items-center justify-center gap-1">
                    <button
                      onClick={() => handleEditProduct(String(product.id))}
                      className="p-1.5 rounded-md hover:bg-surface-container text-on-surface-variant hover:text-on-surface transition-colors"
                      title="Edit product"
                      type="button"
                    >
                      <span className="material-symbols-outlined text-[18px]">edit</span>
                    </button>
                    <button
                      onClick={() => handleDeleteProduct(String(product.id))}
                      className="p-1.5 rounded-md hover:bg-error/10 text-on-surface-variant hover:text-error transition-colors"
                      title="Delete product"
                      type="button"
                    >
                      <span className="material-symbols-outlined text-[18px]">delete</span>
                    </button>
                  </div>
                </td>
              </tr>
            ))}
            {!isLoading && !isError && data?.items.length === 0 && (
              <tr><td colSpan={7} className="text-center py-12 text-on-surface-variant">No se encontraron productos</td></tr>
            )}
          </tbody>
        </table>
      </div>

      {/* Pagination */}
      {totalProducts > 0 && (
        <div className="flex items-center justify-between">
          <span className="text-sm text-on-surface-variant">
            Mostrando {start}–{end} de {totalProducts} productos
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
            <span className="text-sm text-on-surface font-medium px-2">Página {page} de {data?.totalPages ?? 1}</span>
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

      <ProductFormModal
        mode={modalMode}
        product={editingProduct ?? undefined}
        isOpen={modalOpen}
        onClose={() => setModalOpen(false)}
        onSuccess={() => { setModalOpen(false); }}
      />

      <ProductPicker
        isOpen={pickerOpen}
        onClose={() => setPickerOpen(false)}
        onAddNew={handleAddNewProduct}
        onProductsAdded={handleProductsAdded}
        storeId={storeId}
      />
    </div>
  );
}

export default Inventory;
