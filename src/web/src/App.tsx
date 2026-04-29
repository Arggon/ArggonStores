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
const NotFound = React.lazy(() => import('./pages/NotFound'));

const Inventory = React.lazy(() =>
  import('./pages/Inventory').then((m) => ({ default: m.Inventory }))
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

const MarketplaceHomepage = React.lazy(() =>
  import('./pages/marketplace/Homepage').then((m) => ({ default: m.MarketplaceHomepage }))
);

const StoreSearch = React.lazy(() =>
  import('./pages/marketplace/StoreSearch').then((m) => ({ default: m.StoreSearch }))
);

const Storefront = React.lazy(() =>
  import('./pages/Storefront').then((m) => ({ default: m.default }))
);

const StoreDetail = React.lazy(() =>
  import('./pages/marketplace/StoreDetail').then((m) => ({ default: m.StoreDetail }))
);

const StartSelling = React.lazy(() =>
  import('./pages/marketplace/StartSelling').then((m) => ({ default: m.StartSelling }))
);

const CreateStore = React.lazy(() =>
  import('./pages/marketplace/CreateStore').then((m) => ({ default: m.CreateStore }))
);

void StoreDetail;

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
                    <Inventory />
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
              path="/marketplace"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <MarketplaceHomepage />
                </Suspense>
              }
            />
            <Route
              path="/marketplace/stores"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <StoreSearch />
                </Suspense>
              }
            />
            <Route
              path="/marketplace/stores/:subdomain"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <Storefront />
                </Suspense>
              }
            />

            <Route
              path="/marketplace/start-selling"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <StartSelling />
                </Suspense>
              }
            />

            <Route
              path="/marketplace/create-store"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <CreateStore />
                </Suspense>
              }
            />

            <Route
              path="/store"
              element={
                <Suspense fallback={<div>Cargando...</div>}>
                  <NotFound />
                </Suspense>
              }
            />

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
  );
}
