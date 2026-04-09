import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(),
}));

import { useAuth } from '../context/AuthContext';
import { RoleProtectedRoute } from './RoleProtectedRoute';

const mockUseAuth = useAuth as ReturnType<typeof vi.fn>;

describe('RoleProtectedRoute', () => {
  beforeEach(() => {
    localStorage.clear();
  });

  it('renders children when user has required role', () => {
    mockUseAuth.mockReturnValue({
      token: 'tok',
      user: { id: '1', username: 'manager', role: 'Manager' },
      login: vi.fn(),
      logout: vi.fn(),
    });
    localStorage.setItem('pos_token', 'tok');

    render(
      <MemoryRouter>
        <RoleProtectedRoute requiredRole="Manager">
          <div>Protected Content</div>
        </RoleProtectedRoute>
      </MemoryRouter>
    );

    expect(screen.getByText('Protected Content')).toBeInTheDocument();
  });

  it('redirects Cashier away when Manager role is required', () => {
    mockUseAuth.mockReturnValue({
      token: 'tok',
      user: { id: '2', username: 'cashier', role: 'Cashier' },
      login: vi.fn(),
      logout: vi.fn(),
    });
    localStorage.setItem('pos_token', 'tok');

    render(
      <MemoryRouter>
        <RoleProtectedRoute requiredRole="Manager">
          <div>Protected Content</div>
        </RoleProtectedRoute>
      </MemoryRouter>
    );

    expect(screen.queryByText('Protected Content')).not.toBeInTheDocument();
  });

  it('redirects to /login when no token exists', () => {
    mockUseAuth.mockReturnValue({
      token: null,
      user: null,
      login: vi.fn(),
      logout: vi.fn(),
    });

    render(
      <MemoryRouter>
        <RoleProtectedRoute requiredRole="Manager">
          <div>Protected Content</div>
        </RoleProtectedRoute>
      </MemoryRouter>
    );

    expect(screen.queryByText('Protected Content')).not.toBeInTheDocument();
  });

  it('renders children when Cashier role is required and user is Cashier', () => {
    mockUseAuth.mockReturnValue({
      token: 'cashier-tok',
      user: { id: '3', username: 'cashier2', role: 'Cashier' },
      login: vi.fn(),
      logout: vi.fn(),
    });
    localStorage.setItem('pos_token', 'cashier-tok');

    render(
      <MemoryRouter>
        <RoleProtectedRoute requiredRole="Cashier">
          <div>Cashier Area</div>
        </RoleProtectedRoute>
      </MemoryRouter>
    );

    expect(screen.getByText('Cashier Area')).toBeInTheDocument();
  });

  it('uses custom redirectTo when provided', () => {
    mockUseAuth.mockReturnValue({
      token: 'tok',
      user: { id: '4', username: 'cashier3', role: 'Cashier' },
      login: vi.fn(),
      logout: vi.fn(),
    });
    localStorage.setItem('pos_token', 'tok');

    render(
      <MemoryRouter>
        <RoleProtectedRoute requiredRole="Manager" redirectTo="/dashboard">
          <div>Admin Only</div>
        </RoleProtectedRoute>
      </MemoryRouter>
    );

    expect(screen.queryByText('Admin Only')).not.toBeInTheDocument();
  });
});
