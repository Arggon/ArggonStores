import { type ChangeEvent, type FormEvent, useState } from 'react';
import { Link } from 'react-router-dom';

export interface SearchBarProps {
  placeholder?: string;
  onSearch?: (query: string) => void;
  onSubmit?: (query: string) => void;
  initialValue?: string;
  showLinkToSearch?: boolean;
}

export function SearchBar({
  placeholder = 'Buscar tiendas...',
  onSearch,
  onSubmit,
  initialValue = '',
  showLinkToSearch = false,
}: SearchBarProps) {
  const [query, setQuery] = useState(initialValue);

  const handleSubmit = (e: FormEvent) => {
    e.preventDefault();
    if (onSubmit) {
      onSubmit(query);
    } else {
      onSearch?.(query);
    }
  };

  const handleChange = (e: ChangeEvent<HTMLInputElement>) => {
    setQuery(e.target.value);
    if (onSearch) {
      onSearch(e.target.value);
    }
  };

  return (
    <form id="mp-search-bar" onSubmit={handleSubmit} className="w-full">
      <div className="flex gap-2">
        <div className="relative flex-1">
          <span className="material-symbols-outlined absolute left-3 top-1/2 -translate-y-1/2 text-on-surface-variant">
            search
          </span>
          <input
            type="text"
            value={query}
            onChange={handleChange}
            placeholder={placeholder}
            className="w-full h-12 pl-10 pr-4 rounded-lg border border-gray-200 bg-white focus:outline-none focus:ring-2 focus:ring-primary focus:border-transparent transition-all"
          />
        </div>
        {showLinkToSearch ? (
          <Link
            to={`/marketplace/stores${query.trim() ? `?search=${encodeURIComponent(query.trim())}` : ''}`}
            className="h-12 px-4 rounded-lg bg-primary text-white font-medium flex items-center gap-2 hover:bg-primary-dark transition-colors"
          >
            <span className="material-symbols-outlined">grid_view</span>
            <span className="hidden sm:inline">Explorar</span>
          </Link>
        ) : (
          <button
            type="submit"
            className="h-12 px-6 rounded-lg bg-primary text-white font-medium hover:bg-primary-dark transition-colors"
          >
            Buscar
          </button>
        )}
      </div>
    </form>
  );
}
