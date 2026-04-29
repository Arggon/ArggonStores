export interface MapPlaceholderProps {
  latitude?: number;
  longitude?: number;
  address?: string;
}

export function MapPlaceholder({ latitude, longitude, address }: MapPlaceholderProps) {
  const hasCoordinates = latitude !== undefined && longitude !== undefined;

  return (
    <div id="mp-map-placeholder" className="w-full h-48 rounded-lg bg-surface-container overflow-hidden">
      {hasCoordinates ? (
        <div className="w-full h-full flex flex-col items-center justify-center bg-gray-100">
          <span className="material-symbols-outlined text-4xl text-on-surface-variant mb-2">
            map
          </span>
          <p className="text-sm text-on-surface-variant text-center px-4">
            {latitude}, {longitude}
          </p>
          {address && (
            <p className="text-xs text-on-surface-variant mt-1 text-center px-4">{address}</p>
          )}
        </div>
      ) : (
        <div className="w-full h-full flex flex-col items-center justify-center">
          <span className="material-symbols-outlined text-4xl text-on-surface-variant mb-2">
            location_off
          </span>
          <p className="text-sm text-on-surface-variant">Ubicación no disponible</p>
        </div>
      )}
    </div>
  );
}
