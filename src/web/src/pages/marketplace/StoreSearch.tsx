import { useState } from 'react';
import { useQuery } from '@tanstack/react-query';
import { useNavigate } from 'react-router-dom';
import { publicApiClient } from '../../services/api';
import { SearchBar } from '../../components/marketplace/SearchBar';
import { StoreCard } from '../../components/marketplace/StoreCard';
import type { Store } from '../../components/marketplace/StoreCard';

interface StoresResponse {
  stores: Store[];
}

export function StoreSearch() {
  const navigate = useNavigate();
  const [searchQuery, setSearchQuery] = useState('');

  const { data, isLoading, error } = useQuery<StoresResponse>({
    queryKey: ['public-stores'],
    queryFn: () => publicApiClient.get<StoresResponse>('/public/stores'),
  });

  const filteredStores = data?.stores?.filter((store) => {
    if (!searchQuery) return store.isActive;
    const query = searchQuery.toLowerCase();
    return (
      store.isActive &&
      (store.name.toLowerCase().includes(query) ||
        store.address.toLowerCase().includes(query))
    );
  }) ?? [];

  return (
    <div className="min-h-screen bg-surface">
      <header className="bg-white border-b border-gray-200 sticky top-0 z-10">
        <div className="max-w-6xl mx-auto px-4 py-4">
          <button
            onClick={() => navigate('/marketplace')}
            className="flex items-center gap-2 text-on-surface-variant hover:text-on-surface mb-4"
          >
            <span className="material-symbols-outlined">arrow_back</span>
            Volver
          </button>
          <SearchBar
            initialValue={searchQuery}
            onSearch={setSearchQuery}
            placeholder="Buscar por nombre o dirección..."
          />
        </div>
      </header>

      <main className="max-w-6xl mx-auto px-4 py-8">
        <div className="mb-4">
          <p className="text-sm text-on-surface-variant">
            {filteredStores.length} {filteredStores.length === 1 ? 'tienda' : 'tiendas'} encontrada{filteredStores.length !== 1 ? 's' : ''}
          </p>
        </div>

        {isLoading ? (
          <div className="text-center py-8 text-on-surface-variant">Cargando...</div>
        ) : error ? (
          <div className="text-center py-8 text-red-500">Error al cargar tiendas</div>
        ) : filteredStores.length === 0 ? (
          <div className="text-center py-8 text-on-surface-variant">
            {searchQuery
              ? 'No se encontraron tiendas que coincidan con tu búsqueda'
              : 'No hay tiendas disponibles'}
          </div>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
            {filteredStores.map((store) => (
              <StoreCard key={store.id} store={store} />
            ))}
          </div>
        )}
      </main>
    </div>
  );
}