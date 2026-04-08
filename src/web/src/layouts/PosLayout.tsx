import type { ReactNode } from 'react';
import { useAuth } from '../context/AuthContext';
import { useOnlineStatus } from '../hooks/useOnlineStatus';

export interface PosLayoutProps {
  children: ReactNode;
  pendingCount?: number;
}

export function PosLayout({ children }: PosLayoutProps) {
  const { user, logout } = useAuth();
  const { isOnline } = useOnlineStatus();

  return (
    <div className="flex flex-col h-screen bg-surface overflow-hidden">
      {/* Header */}
      <header className="h-16 bg-chrome-dark flex items-center justify-between px-6 shrink-0 z-10">
        <span className="text-2xl font-extrabold text-white tracking-tight font-headline">
          ArggonStores POS
        </span>
        <nav className="hidden md:flex items-center gap-6">
          {['Dashboard', 'Inventory', 'Reports', 'Settings'].map((item) => (
            <a
              key={item}
              href="#"
              className="text-sm font-medium text-white/60 hover:text-white transition-colors"
            >
              {item}
            </a>
          ))}
        </nav>
        <div className="flex items-center gap-2">
          <button className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors" type="button">
            <span className="material-symbols-outlined text-[22px]">notifications</span>
          </button>
          <button className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors" type="button">
            <span className="material-symbols-outlined text-[22px]">wifi</span>
          </button>
          <button
            onClick={logout}
            className="p-2 rounded-full hover:bg-chrome-dark-hover text-white transition-colors"
            title="Sign out"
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
              {user?.fullName ?? user?.username ?? 'Cashier'}
            </p>
            <p className="text-xs text-on-surface-variant mt-0.5">Terminal 01</p>
          </div>

          {/* New Transaction button */}
          <div className="p-4">
            <button
              type="button"
              className="w-full bg-primary text-on-primary rounded-xl py-2.5 font-bold text-sm shadow-md hover:bg-primary-container transition-colors flex items-center justify-center gap-2"
            >
              <span className="material-symbols-outlined text-[18px]">add</span>
              New Transaction
            </button>
          </div>

          {/* Category nav */}
          <nav className="px-3 flex flex-col gap-1">
            <p className="text-xs font-semibold text-on-surface-variant uppercase tracking-widest px-2 mb-1">
              Categories
            </p>
            {[
              { icon: 'bolt', label: 'Quick Actions', active: true },
              { icon: 'eco', label: 'Produce', active: false },
              { icon: 'bakery_dining', label: 'Bakery', active: false },
              { icon: 'shopping_basket', label: 'Grocery', active: false },
            ].map(({ icon, label, active }) => (
              <button
                key={label}
                type="button"
                className={`w-full flex items-center gap-3 px-3 py-2.5 rounded-xl text-sm font-medium transition-colors duration-150 ${
                  active
                    ? 'bg-primary/10 text-primary'
                    : 'text-on-surface-variant hover:bg-surface-container'
                }`}
              >
                <span className="material-symbols-outlined text-[18px]">{icon}</span>
                {label}
              </button>
            ))}
          </nav>

          {/* Spacer */}
          <div className="flex-1" />

          {/* Clear Cart (visual only) */}
          <div className="p-4 bg-surface-container-lowest/30">
            <button
              type="button"
              className="w-full text-secondary hover:bg-secondary/10 rounded-xl py-2 text-sm font-medium transition-colors flex items-center justify-center gap-2"
            >
              <span className="material-symbols-outlined text-[18px]">delete_forever</span>
              Clear Cart
            </button>
          </div>

          {/* Online status */}
          <div className="px-5 pb-4 flex items-center gap-2">
            <span
              className={`w-2 h-2 rounded-full ${
                isOnline ? 'bg-primary animate-pulse' : 'bg-secondary'
              }`}
            />
            <span className="text-xs text-on-surface-variant font-medium">
              {isOnline ? 'ONLINE' : 'OFFLINE'}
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
