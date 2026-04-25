import React, { Suspense } from 'react';
import { QueryClient, QueryClientProvider } from '@tanstack/react-query';
import { BrowserRouter, Navigate, Route, Routes } from 'react-router-dom';

import { AuthProvider, useAuth } from './context/AuthContext';
import { RoleProtectedRoute } from './components/RoleProtectedRoute';
import { useSyncQueue } from './hooks/useSyncQueue';
import { PosLayout } from './layouts/PosLayout';
import { Checkout } from './pages/Checkout';
import { Login } from './pages/Login';

const ManagerLayout = React.lazy(() =>
  import('./layouts/ManagerLayout').then((m) => ({ default: m.ManagerLayout }))
);

const Dashboard = React.lazy(() => import('./pages/Dashboard'));
const Storefront = React.lazy(() => import('./pages/Storefront'));

const Inventory = React.lazy(() =>
  import('./pages/Inventory').then((m) => ({ default: m.Inventory }))
);

const ProductSelection = React.lazy(() =>
  import('./components/admin/ProductSelection').then((m) => ({ default: m.ProductSelection }))
);

const AdminInventory = React.lazy(() =>
  import('./components/admin/InventoryManager').then((m) => ({ default: m.InventoryManager }))
);

const SalesHistory = React.lazy(() =>
  import('./pages/SalesHistory').then((m) => ({ default: m.SalesHistory }))
);

const Orders = React.lazy(() =>
  import('./pages/Orders').then((m) => ({ default: m.Orders }))
);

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
              path="/store"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <Storefront />
                </Suspense>
              }
            />

            <Route
              path="/inventory/*"
              element={
                <RoleProtectedRoute requiredRole="Manager">
                  <Suspense fallback={<div>Cargando...</div>}>
                    <ManagerLayout />
                  </Suspense>
                </RoleProtectedRoute>
              }
            >
              <Route
                index
                element={
                  <Suspense fallback={<div>Cargando...</div>}>
                    <Dashboard />
                  </Suspense>
                }
              />
              <Route
                path="products"
                element={
                  <Suspense fallback={<div>Cargando...</div>}>
                    <Inventory />
                  </Suspense>
                }
              />
              <Route
                path="sales-history"
                element={
                  <Suspense fallback={<div>Cargando...</div>}>
                    <SalesHistory />
                  </Suspense>
                }
              />
<Route
              path="orders"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <Orders />
                </Suspense>
              }
            />
          </Route>

          <Route
            path="/admin/*"
            element={
              <RoleProtectedRoute requiredRole="Manager">
                <Suspense fallback={<div>Cargando...</div>}>
                  <ManagerLayout />
                </Suspense>
              </RoleProtectedRoute>
            }
          >
            <Route
              index
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <Dashboard />
                </Suspense>
              }
            />
            <Route
              path="products"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <ProductSelection storeId="00000000-0000-0000-0000-000000000001" />
                </Suspense>
              }
            />
            <Route
              path="inventory"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <AdminInventory storeId="00000000-0000-0000-0000-000000000001" />
                </Suspense>
              }
            />
          </Route>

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
