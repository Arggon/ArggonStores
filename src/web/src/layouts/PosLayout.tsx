import { useEffect, useState } from 'react';
import type { ReactNode } from 'react';
import { Button } from '../components/ui/Button';
import { useNavigate } from 'react-router-dom';

export interface PosLayoutProps {
  children: ReactNode;
}

export function PosLayout({ children }: PosLayoutProps) {
  const [isOnline, setIsOnline] = useState(navigator.onLine);
  const [cashierName, setCashierName] = useState<string>('Cashier');
  const navigate = useNavigate();

  useEffect(() => {
    // Try to parse user from localStorage
    try {
      const userStr = localStorage.getItem('user');
      if (userStr) {
        const user = JSON.parse(userStr);
        if (user && user.name) {
          setCashierName(user.name);
        }
      }
    } catch (error) {
      console.error('Failed to parse user from localStorage', error);
    }

    const handleOnline = () => setIsOnline(true);
    const handleOffline = () => setIsOnline(false);

    window.addEventListener('online', handleOnline);
    window.addEventListener('offline', handleOffline);

    return () => {
      window.removeEventListener('online', handleOnline);
      window.removeEventListener('offline', handleOffline);
    };
  }, []);

  const handleLogout = () => {
    localStorage.removeItem('token');
    localStorage.removeItem('user');
    navigate('/login');
  };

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
          <div className="flex items-center gap-2 text-sm font-medium">
            <span
              className={`w-3 h-3 rounded-full ${
                isOnline ? 'bg-green-500' : 'bg-red-500'
              }`}
              aria-label={isOnline ? 'Online indicator' : 'Offline indicator'}
            />
            <span className="opacity-90">{isOnline ? 'Online' : 'Offline'}</span>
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
