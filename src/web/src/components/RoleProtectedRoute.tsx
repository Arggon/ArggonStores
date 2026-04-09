import type { ReactNode } from 'react';
import { Navigate } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';

interface RoleProtectedRouteProps {
  children: ReactNode;
  requiredRole: string;
  redirectTo?: string;
}

export function RoleProtectedRoute({
  children,
  requiredRole,
  redirectTo = '/',
}: RoleProtectedRouteProps) {
  const { token, user } = useAuth();
  const persistedToken =
    typeof window !== 'undefined' ? localStorage.getItem('pos_token') : null;

  if (!token && !persistedToken) {
    return <Navigate to="/login" replace />;
  }

  if (user && user.role !== requiredRole) {
    return <Navigate to={redirectTo} replace />;
  }

  return <>{children}</>;
}
