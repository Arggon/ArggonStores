import { Link } from 'react-router-dom';

export interface Store {
  id: string;
  name: string;
  subdomain: string;
  logo?: string;
  address: string;
  phone?: string;
  latitude?: number;
  longitude?: number;
  isActive: boolean;
}

export interface StoreCardProps {
  store: Store;
}

export function StoreCard({ store }: StoreCardProps) {
  return (
    <Link
      id={`mp-store-card-${store.subdomain}`}
      to={`/marketplace/stores/${store.subdomain}`}
      className="block bg-white rounded-lg shadow-sm border border-gray-200 hover:shadow-md hover:border-primary transition-all duration-200 overflow-hidden"
    >
      <div className="p-4">
        <div className="flex items-start gap-3">
          <div className="w-16 h-16 rounded-lg bg-surface-container flex items-center justify-center overflow-hidden shrink-0">
            {store.logo ? (
              <img
                src={store.logo}
                alt={store.name}
                className="w-full h-full object-cover"
              />
            ) : (
              <span className="material-symbols-outlined text-3xl text-on-surface-variant">
                store
              </span>
            )}
          </div>
          <div className="flex-1 min-w-0">
            <h3 className="font-semibold text-on-surface truncate">{store.name}</h3>
            <p className="text-sm text-on-surface-variant truncate mt-0.5">{store.address}</p>
            {store.phone && (
              <p className="text-sm text-on-surface-variant mt-1">{store.phone}</p>
            )}
          </div>
        </div>
      </div>
      <div className="px-4 py-2 bg-surface-container-lowest border-t border-gray-100">
        <span className="text-sm text-primary font-medium">Ver tienda →</span>
      </div>
    </Link>
  );
}
