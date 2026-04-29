import { type ReactNode, useEffect } from 'react';
import { Link } from 'react-router-dom';
import { PendingOrdersSidebar } from '../components/PendingOrdersSidebar';
import { useAuth } from '../context/AuthContext';
import { useOnlineStatus } from '../hooks/useOnlineStatus';

const SEARCH_INPUT_ID = 'pos-product-search';
const PAY_BUTTON_ID = 'pos-pay-now';
const CLEAR_CART_BUTTON_ID = 'pos-clear-cart';

function getEditableTarget(target: EventTarget | null) {
  if (!(target instanceof HTMLElement)) {
    return null;
  }

  const tagName = target.tagName.toLowerCase();

  if (
    tagName === 'input' ||
    tagName === 'textarea' ||
    tagName === 'select' ||
    target.isContentEditable
  ) {
    return target;
  }

  return target.closest('input, textarea, select, [contenteditable="true"]');
}

export interface PosLayoutProps {
  children: ReactNode;
  pendingCount?: number;
}

export function PosLayout({ children }: PosLayoutProps) {
  const { user, logout } = useAuth();
  const { isOnline } = useOnlineStatus();

  useEffect(() => {
    const handleKeyDown = (event: KeyboardEvent) => {
      if (!(event.ctrlKey || event.metaKey)) {
        return;
      }

      const key = event.key.toLowerCase();

      if (key === 'k') {
        event.preventDefault();
        const searchInput = document.getElementById(SEARCH_INPUT_ID);

        if (searchInput instanceof HTMLInputElement) {
          searchInput.focus();
          searchInput.select();
        }

        return;
      }

      const editableTarget = getEditableTarget(event.target);

      if (key === 'p') {
        event.preventDefault();

        if (editableTarget) {
          return;
        }

        document.getElementById(PAY_BUTTON_ID)?.click();
        return;
      }

      if (key === 'l') {
        event.preventDefault();

        if (editableTarget) {
          return;
        }

        document.getElementById(CLEAR_CART_BUTTON_ID)?.click();
      }
    };

    window.addEventListener('keydown', handleKeyDown);

    return () => window.removeEventListener('keydown', handleKeyDown);
  }, []);

  return (
    <div id="layout-pos" className="flex flex-col h-screen bg-surface overflow-hidden">
      {/* Header */}
      <header className="h-16 bg-chrome-dark flex items-center justify-between px-6 shrink-0 z-10">
        <span className="text-2xl font-extrabold text-white tracking-tight font-headline">
          ArggonStores POS
        </span>
        <div className="flex items-center gap-2">
          <button className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors" type="button">
            <span className="material-symbols-outlined text-[22px]">notifications</span>
          </button>
          <button className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors" type="button">
            <span className="material-symbols-outlined text-[22px]">wifi</span>
          </button>
          {user?.role === 'Manager' && (
            <Link
              className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors"
              title="Gestión de Inventario"
              to="/inventory"
            >
              <span className="material-symbols-outlined text-[22px]">inventory_2</span>
            </Link>
          )}
          <button
            onClick={logout}
            className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors"
            title="Cerrar Sesión"
            type="button"
          >
            <span className="material-symbols-outlined text-[22px]">account_circle</span>
          </button>
        </div>
      </header>

      {/* Body: sidebar + main */}
      <div className="flex flex-1 overflow-hidden">
        {/* Sidebar */}
        <aside className="w-64 bg-chrome-light border-r border-surface-container flex flex-col shrink-0 overflow-y-auto">
          {/* Cashier info */}
          <div className="p-5 bg-surface-container-lowest/30">
            <p className="text-sm font-semibold text-on-surface truncate">
              {user?.role === 'Manager' ? 'Gerente' : user?.role === 'Cashier' ? 'Cajero' : user?.username ?? 'Cajero'}
            </p>
            <p className="text-xs text-on-surface-variant mt-0.5">Terminal 01</p>
          </div>

          <PendingOrdersSidebar />

          {/* Online status */}
          <div className="px-5 pb-4 flex items-center gap-2">
            <span
              className={`w-2 h-2 rounded-full ${
                isOnline ? 'bg-primary animate-pulse' : 'bg-secondary'
              }`}
            />
            <span className="text-xs text-on-surface-variant font-medium">
              {isOnline ? 'EN LÍNEA' : 'SIN CONEXIÓN'}
            </span>
          </div>
        </aside>

        {/* Main content */}
        <main className="flex-1 bg-surface p-6 flex flex-col gap-6 overflow-hidden">
          {children}
        </main>
      </div>
    </div>
  );
}
