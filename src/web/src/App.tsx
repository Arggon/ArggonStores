import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';

import { AuthProvider, useAuth } from './context/AuthContext';
import { useSyncQueue } from './hooks/useSyncQueue';
import { PosLayout } from './layouts/PosLayout';
import { Checkout } from './pages/Checkout';
import { Login } from './pages/Login';

// Configure React Query Client
const queryClient = new QueryClient({
  defaultOptions: {
    queries: {
      retry: 1,
      refetchOnWindowFocus: false,
    },
  },
});

function ProtectedRoute({ children }: { children: React.ReactNode }) {
  const { token } = useAuth();

  const persistedToken = typeof window !== 'undefined' ? localStorage.getItem('pos_token') : null;

  if (!token && !persistedToken) {
    return <Navigate to="/login" replace />;
  }
  return <>{children}</>;
}

function PosShell() {
  const { pendingCount, enqueueAndTrySync, lastSyncError } = useSyncQueue();

  return (
    <PosLayout pendingCount={pendingCount}>
      <Checkout enqueueAndTrySync={enqueueAndTrySync} lastSyncError={lastSyncError} />
    </PosLayout>
  );
}

export default function App() {
  return (
    <QueryClientProvider client={queryClient}>
      <AuthProvider>
        <BrowserRouter>
          <Routes>
            <Route path="/login" element={<Login />} />
            
            <Route
              path="/*"
              element={
                <ProtectedRoute>
                  <PosShell />
                </ProtectedRoute>
              }
            />
          </Routes>
        </BrowserRouter>
      </AuthProvider>
    </QueryClientProvider>
  )
}
