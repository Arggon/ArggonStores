import { useMemo, useState } from 'react';
import {
  useCategories,
  useCreateCategory,
  useDeleteCategory,
  useUpdateCategory,
} from '../hooks/useCategories';
import type {
  CategoryListDto,
  CreateCategoryRequest,
  UpdateCategoryRequest,
} from '../types/inventory';

export function CategoryManager() {
  const { data: categories } = useCategories();
  const createCategory = useCreateCategory();
  const updateCategory = useUpdateCategory();
  const deleteCategory = useDeleteCategory();

  const [showForm, setShowForm] = useState(false);
  const [editingCategory, setEditingCategory] = useState<CategoryListDto | null>(null);
  const [formName, setFormName] = useState('');
  const [formParentId, setFormParentId] = useState<string>('');
  const [formError, setFormError] = useState('');
  const [deleteError, setDeleteError] = useState<string>('');

  const parentOptions = useMemo(
    () => (categories ?? []).filter(category => category.id !== editingCategory?.id),
    [categories, editingCategory?.id],
  );

  const openCreateForm = () => {
    setShowForm(true);
    setEditingCategory(null);
    setFormName('');
    setFormParentId('');
    setFormError('');
  };

  const openEditForm = (category: CategoryListDto) => {
    setEditingCategory(category);
    setFormName(category.name);
    setFormParentId(category.parentCategoryId ?? '');
    setShowForm(true);
    setFormError('');
  };

  const cancelForm = () => {
    setShowForm(false);
    setEditingCategory(null);
    setFormName('');
    setFormParentId('');
    setFormError('');
  };

  const handleSubmit = async () => {
    const trimmedName = formName.trim();
    if (!trimmedName) {
      setFormError('El nombre de la categoría es requerido');
      return;
    }

    setFormError('');
    try {
      const payload = {
        name: trimmedName,
        parentCategoryId: formParentId || null,
      } satisfies CreateCategoryRequest | UpdateCategoryRequest;

      if (editingCategory) {
        await updateCategory.mutateAsync({ id: editingCategory.id, data: payload });
      } else {
        await createCategory.mutateAsync(payload);
      }

      cancelForm();
    } catch (err: unknown) {
      setFormError(err instanceof Error ? err.message : 'Error al guardar categoría');
    }
  };

  const handleDelete = async (id: string) => {
    setDeleteError('');
    if (!window.confirm('¿Estás seguro de que quieres eliminar esta categoría?')) {
      return;
    }

    try {
      await deleteCategory.mutateAsync(id);
    } catch (err: unknown) {
      setDeleteError(err instanceof Error ? err.message : 'Error al eliminar');
    }
  };

  return (
    <div id="pos-category-manager" className="bg-surface-container-lowest rounded-xl border border-outline-variant/20 p-4">
      <div className="flex items-center justify-between gap-3">
        <h2 className="text-lg font-semibold text-on-surface">Categorías</h2>
        <button
          type="button"
          onClick={openCreateForm}
          className="flex items-center gap-2 px-4 py-2.5 bg-primary text-on-primary rounded-lg font-medium text-sm hover:bg-primary/90 transition-colors"
        >
          <span className="material-symbols-outlined text-[18px]">add</span>
          Agregar Categoría
        </button>
      </div>

      {deleteError && <p className="mt-3 text-sm text-error">{deleteError}</p>}

      {showForm && (
        <div className="mt-4 rounded-lg border border-outline-variant/30 bg-surface-container p-4">
          <div className="grid gap-3 md:grid-cols-2">
            <label className="grid gap-1.5 md:col-span-1">
              <span className="text-sm font-medium text-on-surface">Nombre</span>
              <input
                type="text"
                value={formName}
                onChange={e => setFormName(e.target.value)}
                className="w-full rounded-lg border border-outline-variant/30 bg-surface-container-lowest px-3 py-2.5 text-on-surface focus:outline-none focus:border-primary/50"
                placeholder="Nombre de categoría"
              />
            </label>

            <label className="grid gap-1.5 md:col-span-1">
              <span className="text-sm font-medium text-on-surface">Categoría Padre</span>
              <select
                value={formParentId}
                onChange={e => setFormParentId(e.target.value)}
                className="w-full rounded-lg border border-outline-variant/30 bg-surface-container-lowest px-3 py-2.5 text-on-surface focus:outline-none focus:border-primary/50"
              >
                <option value="">Ninguna</option>
                {parentOptions.map(category => (
                  <option key={category.id} value={category.id}>
                    {category.name}
                  </option>
                ))}
              </select>
            </label>
          </div>

          {formError && <p className="mt-2 text-sm text-error">{formError}</p>}

          <div className="mt-4 flex items-center justify-end gap-2">
            <button
              type="button"
              onClick={cancelForm}
              className="rounded-lg border border-outline-variant/30 px-4 py-2.5 text-sm font-medium text-on-surface hover:bg-surface-container transition-colors"
            >
              Cancelar
            </button>
            <button
              type="button"
              onClick={handleSubmit}
              className="rounded-lg px-4 py-2.5 text-sm font-medium bg-primary text-on-primary hover:bg-primary/90 transition-colors"
            >
              {editingCategory ? 'Actualizar' : 'Crear'}
            </button>
          </div>
        </div>
      )}

      <div className="mt-4 divide-y divide-outline-variant/10">
        {(categories ?? []).length === 0 ? (
          <p className="py-6 text-sm text-on-surface-variant">Aún no hay categorías</p>
        ) : (
          (categories ?? []).map(category => (
            <div key={category.id} className="flex items-center justify-between gap-3 py-3">
              <div className="min-w-0">
                <p className="font-medium text-on-surface">{category.name}</p>
                <p className="text-sm text-on-surface-variant">
                  {category.parentName ? `↳ ${category.parentName}` : 'Categoría raíz'} · {category.productCount} productos
                </p>
              </div>

              <div className="flex items-center gap-1 shrink-0">
                <button
                  type="button"
                  onClick={() => openEditForm(category)}
                  className="rounded-md p-1.5 text-on-surface-variant hover:bg-surface-container hover:text-on-surface transition-colors"
                  title="Editar categoría"
                >
                  <span className="material-symbols-outlined text-[18px]">edit</span>
                </button>
                <button
                  type="button"
                  onClick={() => handleDelete(category.id)}
                  className="rounded-md p-1.5 text-on-surface-variant hover:bg-error/10 hover:text-error transition-colors"
                  title="Eliminar categoría"
                >
                  <span className="material-symbols-outlined text-[18px]">delete</span>
                </button>
              </div>
            </div>
          ))
        )}
      </div>
    </div>
  );
}

export default CategoryManager;
