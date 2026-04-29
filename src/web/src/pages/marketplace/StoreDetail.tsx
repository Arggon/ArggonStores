import { useQuery } from '@tanstack/react-query';
import { useNavigate, useParams } from 'react-router-dom';
import { publicApiClient } from '../../services/api';
import { MapPlaceholder } from '../../components/marketplace/MapPlaceholder';
import type { Store } from '../../components/marketplace/StoreCard';

interface StoreDetailResponse {
  store: Store;
}

export function StoreDetail() {
  const { subdomain } = useParams<{ subdomain: string }>();
  const navigate = useNavigate();

  const { data, isLoading, error } = useQuery<StoreDetailResponse>({
    queryKey: ['public-store', subdomain],
    queryFn: () => publicApiClient.get<StoreDetailResponse>(`/public/stores/${subdomain}`),
    enabled: !!subdomain,
  });

  const store = data?.store;

  if (isLoading) {
    return (
      <div id="page-store-detail" className="min-h-screen bg-surface flex items-center justify-center">
        <div className="text-on-surface-variant">Cargando...</div>
      </div>
    );
  }

  if (error || !store) {
    return (
      <div id="page-store-detail" className="min-h-screen bg-surface flex flex-col items-center justify-center px-4">
        <span className="material-symbols-outlined text-6xl text-on-surface-variant mb-4">
          error
        </span>
        <p className="text-on-surface mb-4">Tienda no encontrada</p>
        <button type="button"
          onClick={() => navigate('/marketplace/stores')}
          className="text-primary hover:underline"
        >
          Volver a tiendas
        </button>
      </div>
    );
  }

  const storefrontUrl = `https://${store.subdomain}.arggonstores.com`;

  return (
    <div id="page-store-detail" className="min-h-screen bg-surface">
      <header className="bg-white border-b border-gray-200 sticky top-0 z-10">
        <div className="max-w-4xl mx-auto px-4 py-4">
          <button type="button"
            onClick={() => navigate('/marketplace/stores')}
            className="flex items-center gap-2 text-on-surface-variant hover:text-on-surface"
          >
            <span className="material-symbols-outlined">arrow_back</span>
            Volver
          </button>
        </div>
      </header>

      <main className="max-w-4xl mx-auto px-4 py-8">
        <div className="bg-white rounded-lg shadow-sm border border-gray-200 overflow-hidden">
          <div className="p-6">
            <div className="flex items-start gap-4">
              <div className="w-24 h-24 rounded-lg bg-surface-container flex items-center justify-center overflow-hidden shrink-0">
                {store.logo ? (
                  <img
                    src={store.logo}
                    alt={store.name}
                    className="w-full h-full object-cover"
                  />
                ) : (
                  <span className="material-symbols-outlined text-5xl text-on-surface-variant">
                    store
                  </span>
                )}
              </div>
              <div className="flex-1">
                <h1 className="text-2xl font-bold text-on-surface">{store.name}</h1>
                <p className="text-on-surface-variant mt-1">{store.address}</p>
              </div>
            </div>
          </div>

          <div className="border-t border-gray-100 p-6">
            <h2 className="text-lg font-semibold text-on-surface mb-4">Información de Contacto</h2>
            <div className="space-y-3">
              {store.phone && (
                <div className="flex items-center gap-3">
                  <span className="material-symbols-outlined text-on-surface-variant">
                    phone
                  </span>
                  <span className="text-on-surface">{store.phone}</span>
                </div>
              )}
              <div className="flex items-center gap-3">
                <span className="material-symbols-outlined text-on-surface-variant">location_on</span>
                <span className="text-on-surface">{store.address}</span>
              </div>
            </div>
          </div>

          <div className="border-t border-gray-100 p-6">
            <h2 className="text-lg font-semibold text-on-surface mb-4">Ubicación</h2>
            <MapPlaceholder
              latitude={store.latitude}
              longitude={store.longitude}
              address={store.address}
            />
          </div>

          <div className="border-t border-gray-100 p-6">
            <a
              href={storefrontUrl}
              target="_blank"
              rel="noopener noreferrer"
              className="flex items-center justify-center gap-2 w-full py-3 rounded-lg bg-primary text-white font-medium hover:bg-primary-dark transition-colors"
            >
              <span className="material-symbols-outlined">storefront</span>
              Visitar Tienda
            </a>
          </div>
        </div>
      </main>
    </div>
  );
}
