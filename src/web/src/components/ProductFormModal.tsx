import { useEffect, useState } from 'react';
import type { UnitType } from '../types/product';
import type { ProductDetailDto, CreateProductRequest } from '../types/inventory';
import { useCreateProduct, useUpdateProduct } from '../hooks/useProducts';
import { useCategories } from '../hooks/useCategories';

interface Props {
  mode: 'add' | 'edit';
  product?: ProductDetailDto;
  isOpen: boolean;
  onClose: () => void;
  onSuccess: () => void;
}

export function ProductFormModal({ mode, product, isOpen, onClose, onSuccess }: Props) {
  const [barcode, setBarcode] = useState('');
  const [name, setName] = useState('');
  const [description, setDescription] = useState('');
  const [price, setPrice] = useState('');
  const [unitType, setUnitType] = useState<UnitType>('Unit');
  const [taxRate, setTaxRate] = useState('0');
  const [categoryId, setCategoryId] = useState('');
  const [stock, setStock] = useState('0');
  const [errors, setErrors] = useState<Record<string, string>>({});
  const [apiError, setApiError] = useState<string | null>(null);
  const [isSubmitting, setIsSubmitting] = useState(false);

  const { data: categories } = useCategories();
  const createProduct = useCreateProduct();
  const updateProduct = useUpdateProduct();

  useEffect(() => {
    if (isOpen && mode === 'edit' && product) {
      setBarcode(product.barcode ?? '');
      setName(product.name);
      setDescription(product.description ?? '');
      setPrice(String(product.price));
      setUnitType(product.unitType);
      setTaxRate(String(product.taxRate));
      setCategoryId(product.categoryId);
      setStock(String(product.stock));
      setErrors({});
      setApiError(null);
    }
  }, [isOpen, mode, product]);

  useEffect(() => {
    if (isOpen && mode === 'add') {
      setBarcode('');
      setName('');
      setDescription('');
      setPrice('');
      setUnitType('Unit');
      setTaxRate('0');
      setCategoryId('');
      setStock('0');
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
    if (parseInt(stock, 10) < 0) newErrors.stock = 'El stock debe ser 0 o mayor';
    if (Object.keys(newErrors).length > 0) { setErrors(newErrors); return; }

    const formData: CreateProductRequest = {
      barcode: barcode || '',
      name: name.trim(),
      description: description.trim() || null,
      price: parseFloat(price),
      unitType,
      taxRate: parseFloat(taxRate) || 0,
      categoryId,
      stock: parseInt(stock, 10) || 0,
    };

    try {
      setIsSubmitting(true);
      setApiError(null);
      if (mode === 'add') {
        await createProduct.mutateAsync(formData);
      } else {
        await updateProduct.mutateAsync({ id: product!.id, data: formData });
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
    <div
      onClick={onClose}
      className="fixed inset-0 z-50 flex items-center justify-center p-4 backdrop-blur-md bg-on-surface/20 animate-fade-in"
    >
      <div
        onClick={e => e.stopPropagation()}
        className="bg-surface-container-lowest w-full max-w-lg rounded-xl shadow-lg animate-modal-in overflow-y-auto max-h-[90vh]"
      >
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
            <label className={labelClass}>Código de Barras</label>
            <input type="text" value={barcode} onChange={e => setBarcode(e.target.value)} className={inputClass} placeholder="e.g. 7891234567890" />
          </div>

          <div>
            <label className={labelClass}>Nombre <span className="text-error">*</span></label>
            <input type="text" value={name} onChange={e => setName(e.target.value)} className={inputClass} placeholder="Nombre del producto" />
            {errors.name && <p className="text-error text-sm mt-1">{errors.name}</p>}
          </div>

          <div>
            <label className={labelClass}>Descripción</label>
            <textarea value={description} onChange={e => setDescription(e.target.value)} className={`${inputClass} resize-none h-20`} placeholder="Descripción opcional" />
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className={labelClass}>Precio <span className="text-error">*</span></label>
              <input type="number" min="0" step="0.01" value={price} onChange={e => setPrice(e.target.value)} className={inputClass} placeholder="0.00" />
              {errors.price && <p className="text-error text-sm mt-1">{errors.price}</p>}
            </div>
            <div>
              <label className={labelClass}>Tasa de Impuesto</label>
              <input type="number" min="0" step="0.01" value={taxRate} onChange={e => setTaxRate(e.target.value)} className={inputClass} placeholder="0.00" />
            </div>
          </div>

          <div className="grid grid-cols-2 gap-3">
            <div>
              <label className={labelClass}>Tipo de Unidad <span className="text-error">*</span></label>
              <select value={unitType} onChange={e => setUnitType(e.target.value as UnitType)} className={inputClass}>
                <option value="Unit">Unidad</option>
                <option value="Weight">Peso</option>
              </select>
            </div>
            <div>
              <label className={labelClass}>Stock <span className="text-error">*</span></label>
              <input type="number" min="0" value={stock} onChange={e => setStock(e.target.value)} className={inputClass} />
              {errors.stock && <p className="text-error text-sm mt-1">{errors.stock}</p>}
            </div>
          </div>

          <div>
            <label className={labelClass}>Categoría <span className="text-error">*</span></label>
            <select value={categoryId} onChange={e => setCategoryId(e.target.value)} className={inputClass}>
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
