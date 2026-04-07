import type { ReactNode } from 'react';
import { Button } from '../components/ui/Button';
import { useAuth } from '../context/AuthContext';
import { useOnlineStatus } from '../hooks/useOnlineStatus';

export interface PosLayoutProps {
  children: ReactNode;
  pendingCount?: number;
}

export function PosLayout({ children, pendingCount = 0 }: PosLayoutProps) {
  const { isOnline } = useOnlineStatus();
  const { user, logout } = useAuth();

  const cashierName = user?.fullName || user?.username || 'Cashier';

  const handleLogout = () => {
    logout();
  };

  const indicatorText = isOnline
    ? pendingCount > 0
      ? `Online (${pendingCount} pending)`
      : 'Online'
    : pendingCount > 0
      ? `Offline (${pendingCount} pending)`
      : 'Offline';

  const indicatorColor = isOnline && pendingCount === 0 ? 'bg-green-500' : 'bg-orange-500';

  return (
    <div className="min-h-screen flex flex-col bg-gray-50 text-gray-900">
      <header className="bg-slate-900 text-white shadow-md flex items-center justify-between px-6 py-4 sticky top-0 z-10">
        <div className="flex items-center gap-4">
          <h1 className="text-xl font-bold tracking-tight">ArggonStores</h1>
        </div>

        <div className="flex items-center justify-center font-medium">
          {cashierName}
        </div>

        <div className="flex items-center gap-6">
          <div className="flex items-center gap-2 text-sm font-medium" role="status">
            <span
              className={`w-3 h-3 rounded-full ${indicatorColor}`}
            />
            <span className="opacity-90">{indicatorText}</span>
          </div>
          <Button
            variant="ghost"
            className="text-white hover:bg-slate-800 active:bg-slate-700"
            onClick={handleLogout}
          >
            Logout
          </Button>
        </div>
      </header>
      
      <main className="flex-1 w-full max-w-7xl mx-auto flex flex-col p-4 md:p-6 lg:p-8 overflow-auto">
        {children}
      </main>
    </div>
  );
}
