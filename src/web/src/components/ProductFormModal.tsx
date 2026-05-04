import { useQueryClient } from '@tanstack/react-query';
import { useEffect, useState } from 'react';
import { useCategories } from '../hooks/useCategories';
import { useCreateProduct, useUpdateProduct } from '../hooks/useProducts';
import type { CreateProductRequest, ProductDetailDto } from '../types/inventory';
import type { UnitType } from '../types/product';

interface Props {
  mode: 'add' | 'edit';
  product?: ProductDetailDto;
  isOpen: boolean;
  onClose: () => void;
  onSuccess: () => void;
  storeId?: string | null;
}

export function ProductFormModal({ mode, product, isOpen, onClose, onSuccess, storeId }: Props) {
  const [barcode, setBarcode] = useState('');
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [price, setPrice] = useState('');
  const [unitType, setUnitType] = useState<UnitType>('Unit');
  const [taxRate, setTaxRate] = useState('0');
  const [categoryId, setCategoryId] = useState('');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [apiError, setApiError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  const { data: categories } = useCategories();
  const createProduct = useCreateProduct();
  const updateProduct = useUpdateProduct();
  const queryClient = useQueryClient();

  useEffect(() => {
    if (isOpen && mode === 'edit' && product) {
      setBarcode(product.barcode ?? '');
      setName(product.name);
      setDescription(product.description ?? '');
      setPrice(storeId ? String(product.basePrice ?? product.price) : String(product.price));
      setUnitType(product.unitType);
      setTaxRate(String(product.taxRate));
      setCategoryId(product.categoryId);
      setErrors({});
      setApiError(null);
    }
  }, [isOpen, mode, product, storeId]);

  useEffect(() => {
    if (isOpen && mode === 'add') {
      setBarcode('');
      setName('');
      setDescription('');
      setPrice('');
      setUnitType('Unit');
      setTaxRate('0');
      setCategoryId('');
      setErrors({});
      setApiError(null);
    }
  }, [isOpen, mode]);

  useEffect(() => {
    if (!isOpen) return;
    const handler = (e: KeyboardEvent) => {
      if (e.key === 'Escape') { e.preventDefault(); onClose(); }
    };
    window.addEventListener('keydown', handler);
    return () => window.removeEventListener('keydown', handler);
  }, [isOpen, onClose]);

  const handleSubmit = async (e: React.FormEvent) => {
    e.preventDefault();
    const newErrors: Record<string, string> = {};
    if (!name.trim()) newErrors.name = 'El nombre es requerido';
    if (!price || parseFloat(price) <= 0) newErrors.price = 'El precio debe ser mayor a 0';
    if (!categoryId) newErrors.categoryId = 'La categoría es requerida';
    if (Object.keys(newErrors).length > 0) { setErrors(newErrors); return; }

    const formData: CreateProductRequest = {
      barcode: barcode || '',
      name: name.trim(),
      description: description.trim() || null,
      price: storeId && mode === 'edit' && product ? (product.basePrice ?? parseFloat(price)) : parseFloat(price),
      unitType,
      taxRate: parseFloat(taxRate) || 0,
      categoryId,
    };

    try {
      setIsSubmitting(true);
      setApiError(null);
      const productId = product?.id;
      if (mode === 'add') {
        await createProduct.mutateAsync(formData);
      } else {
        if (!productId) throw new Error('Product is required');
        await updateProduct.mutateAsync({ id: productId, data: formData });
        if (storeId) {
          queryClient.invalidateQueries({ queryKey: ['store-inventory', storeId] });
          queryClient.invalidateQueries({ queryKey: ['dashboard', 'stats'] });
        }
      }
      onSuccess();
      onClose();
    } catch (err: unknown) {
      const message = err instanceof Error ? err.message : 'An error occurred';
      setApiError(message);
    } finally {
      setIsSubmitting(false);
    }
  };

  if (!isOpen) return null;

  const inputClass = 'w-full px-3 py-2 bg-surface-container rounded-lg border border-outline-variant/30 text-on-surface focus:outline-none focus:border-primary/50 focus:ring-1 focus:ring-primary/30';
  const labelClass = 'block text-sm font-medium text-on-surface-variant mb-1';

  return (
    <div id="pos-product-form-modal" className="fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in">
      <button type="button" aria-label="Cerrar modal" onClick={onClose} className="absolute inset-0" />
      <div className="relative z-10 bg-surface-container-lowest w-full max-w-lg rounded-xl shadow-lg animate-modal-in overflow-y-auto max-h-[90vh]">
        <div className="flex items-center justify-between px-6 py-4 border-b border-outline-variant/20">
          <h2 className="text-lg font-bold text-on-surface font-headline">
            {mode === 'add' ? 'Agregar Producto' : 'Editar Producto'}
          </h2>
          <button
            type="button"
            onClick={onClose}
            className="p-1.5 rounded-md hover:bg-surface-container text-on-surface-variant hover:text-on-surface transition-colors"
          >
            <span className="material-symbols-outlined text-[20px]">close</span>
          </button>
        </div>

        {apiError && (
          <div className="mx-6 mt-4 p-3 bg-error/10 rounded-lg">
            <p className="text-error text-sm">{apiError}</p>
          </div>
        )}

        <form onSubmit={handleSubmit} className="px-6 py-4 flex flex-col gap-4">
          <div>
            <label htmlFor="product-barcode" className={labelClass}>Código de Barras</label>
            <input id="product-barcode" type="text" value={barcode} onChange={e => setBarcode(e.target.value)} className={inputClass} placeholder="e.g. 7891234567890" />
          </div>

          <div>
            <label htmlFor="product-name" className={labelClass}>Nombre <span className="text-error">*</span></label>
            <input id="product-name" type="text" value={name} onChange={e => setName(e.target.value)} className={inputClass} placeholder="Nombre del producto" />
            {errors.name && <p className="text-error text-sm mt-1">{errors.name}</p>}
          </div>

          <div>
            <label htmlFor="product-description" className={labelClass}>Descripción</label>
            <textarea id="product-description" value={description} onChange={e => setDescription(e.target.value)} className={`${inputClass} resize-none h-20`} placeholder="Descripción opcional" />
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label htmlFor="product-price" className={labelClass}>
                {storeId && mode === 'edit' ? 'Precio Base (catálogo)' : 'Precio'} <span className="text-error">*</span>
              </label>
              <input
                id="product-price"
                type="number"
                min="0"
                step="0.01"
                value={price}
                onChange={e => setPrice(e.target.value)}
                className={`${inputClass} ${storeId && mode === 'edit' ? 'opacity-60 cursor-not-allowed' : ''}`}
                placeholder="0.00"
                readOnly={!!storeId && mode === 'edit'}
              />
              {errors.price && <p className="text-error text-sm mt-1">{errors.price}</p>}
              {storeId && mode === 'edit' && (
                <p className="text-xs text-on-surface-variant mt-1">
                  Usa el botón de precio en el inventario para editar el precio de esta tienda.
                </p>
              )}
              {!storeId && mode === 'edit' && product?.basePrice !== undefined && product.basePrice !== parseFloat(price || '0') && (
                <p className="text-xs text-on-surface-variant mt-1">
                  Precio base: ${product.basePrice.toFixed(2)}
                </p>
              )}
            </div>
            <div>
              <label htmlFor="product-tax-rate" className={labelClass}>Tasa de Impuesto</label>
              <input id="product-tax-rate" type="number" min="0" step="0.01" value={taxRate} onChange={e => setTaxRate(e.target.value)} className={inputClass} placeholder="0.00" />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label htmlFor="product-unit-type" className={labelClass}>Tipo de Unidad <span className="text-error">*</span></label>
              <select id="product-unit-type" value={unitType} onChange={e => setUnitType(e.target.value as UnitType)} className={inputClass}>
                <option value="Unit">Unidad</option>
                <option value="Weight">Peso</option>
              </select>
            </div>
          </div>

          <div>
            <label htmlFor="product-category" className={labelClass}>Categoría <span className="text-error">*</span></label>
            <select id="product-category" value={categoryId} onChange={e => setCategoryId(e.target.value)} className={inputClass}>
              <option value="">Selecciona una categoría...</option>
              {categories?.map(cat => (
                <option key={cat.id} value={cat.id}>{cat.name}</option>
              ))}
            </select>
            {errors.categoryId && <p className="text-error text-sm mt-1">{errors.categoryId}</p>}
          </div>

          <div className="flex gap-3 justify-end pt-2">
            <button
              type="button"
              onClick={onClose}
              className="px-4 py-2 rounded-lg text-on-surface-variant hover:bg-surface-container transition-colors font-medium text-sm"
            >
              Cancelar
            </button>
            <button
              type="submit"
              disabled={isSubmitting}
              className="px-4 py-2 bg-primary text-on-primary rounded-lg font-medium text-sm hover:bg-primary/90 disabled:opacity-50 disabled:cursor-not-allowed transition-colors"
            >
              {isSubmitting ? 'Guardando...' : mode === 'add' ? 'Agregar Producto' : 'Guardar Cambios'}
            </button>
          </div>
        </form>
      </div>
    </div>
  );
}

export default ProductFormModal;
