import { Link, useNavigate } from 'react-router-dom';
import { useQuery } from '@tanstack/react-query';
import { publicApiClient } from '../../services/api';
import { SearchBar } from '../../components/marketplace/SearchBar';
import { StoreCard } from '../../components/marketplace/StoreCard';
import type { Store } from '../../components/marketplace/StoreCard';

export function MarketplaceHomepage() {
  const navigate = useNavigate();
  const { data, isLoading, error } = useQuery<Store[]>({
    queryKey: ['public-stores'],
    queryFn: async () => {
      const response = await publicApiClient.get<Store[]>('/public/stores');
      console.log('API Response:', response);
      return response;
    },
  });

  console.log('Data:', data, 'isLoading:', isLoading, 'error:', error);

  const featuredStores = data
    ?.filter((s) => s.isActive)
    ?.slice(0, 6) ?? [];

  return (
    <div id="page-homepage" className="min-h-screen bg-surface">
      <section className="bg-gradient-to-b from-primary/10 to-surface py-16 px-4">
        <div className="max-w-4xl mx-auto text-center">
          <h1 className="text-4xl md:text-5xl font-bold text-on-surface mb-4">
            Encuentra tu tienda cercana
          </h1>
          <p className="text-lg text-on-surface-variant mb-8">
            Descubre tiendas locales cerca de ti
          </p>
          <div className="max-w-xl mx-auto">
            <SearchBar 
              showLinkToSearch 
              placeholder="Buscar tiendas o productos..." 
              onSubmit={(query) => {
                if (query.trim()) {
                  navigate(`/marketplace/stores?search=${encodeURIComponent(query.trim())}`);
                } else {
                  navigate('/marketplace/stores');
                }
              }}
            />
          </div>
          <div className="mt-6 flex justify-center">
            <Link
              to="/marketplace/start-selling"
              className="inline-flex items-center gap-2 px-6 py-3 rounded-lg bg-primary text-primary-foreground font-medium hover:opacity-90 transition-opacity"
            >
              <span className="material-symbols-outlined">storefront</span>
              Empieza a vender
            </Link>
          </div>
        </div>
      </section>

      <section className="py-12 px-4 max-w-6xl mx-auto">
        <div className="flex items-center justify-between mb-6">
          <h2 className="text-2xl font-bold text-on-surface">Tiendas Destacadas</h2>
          <Link
            to="/marketplace/stores"
            className="text-primary font-medium hover:underline"
          >
            Ver todas →
          </Link>
        </div>

        {isLoading ? (
          <div className="text-center py-8 text-on-surface-variant">Cargando...</div>
        ) : error ? (
          <div className="text-center py-8 text-red-500">
            Error al cargar tiendas
          </div>
        ) : featuredStores.length === 0 ? (
          <div className="text-center py-8 text-on-surface-variant">
            No hay tiendas disponibles
          </div>
        ) : (
          <div className="grid grid-cols-1 md:grid-cols-2 lg:grid-cols-3 gap-4">
            {featuredStores.map((store) => (
              <StoreCard key={store.id} store={store} />
            ))}
          </div>
        )}

        {featuredStores.length > 0 && (
          <div className="text-center mt-8">
            <Link
              to="/marketplace/stores"
              className="inline-flex items-center gap-2 px-6 py-3 rounded-lg bg-surface-container font-medium text-on-surface hover:bg-surface-container-high transition-colors"
            >
              <span className="material-symbols-outlined">grid_view</span>
              Explorar Todas las Tiendas
            </Link>
          </div>
        )}
      </section>

      <footer className="py-8 px-4 border-t border-surface-container">
        <div className="max-w-6xl mx-auto text-center">
          <p className="text-sm text-on-surface-variant">© 2024 ArggonStores</p>
        </div>
      </footer>
    </div>
  );
}
