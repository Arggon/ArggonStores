import { render, screen } from '@testing-library/react';
import { MemoryRouter } from 'react-router-dom';

vi.mock('../context/AuthContext', () => ({
  useAuth: vi.fn(),
}));

vi.mock('../hooks/useMyStore', () => ({
  useMyStore: vi.fn(),
}));

import { useAuth } from '../context/AuthContext';
import { useMyStore } from '../hooks/useMyStore';
import { ManagerLayout } from './ManagerLayout';

const mockUseAuth = useAuth as ReturnType<typeof vi.fn>;
const mockUseMyStore = useMyStore as ReturnType<typeof vi.fn>;

describe('ManagerLayout', () => {
  beforeEach(() => {
    mockUseAuth.mockReturnValue({
      user: { id: '1', username: 'manager', fullName: 'Manager User', role: 'Manager' },
      token: 'tok',
      login: vi.fn(),
      logout: vi.fn(),
      storeId: null,
    });
    mockUseMyStore.mockReturnValue({
      data: undefined,
      isLoading: false,
      error: null,
    });
  });

  it('does not render Ver Tienda when storeId is null', () => {
    render(
      <MemoryRouter>
        <ManagerLayout />
      </MemoryRouter>
    );

    expect(screen.queryByText('Ver Tienda')).not.toBeInTheDocument();
    expect(screen.getByText('Ver POS')).toBeInTheDocument();
  });

  it('renders Ver Tienda link with correct href when storeId exists and store has subdomain', () => {
    mockUseAuth.mockReturnValue({
      user: { id: '1', username: 'manager', fullName: 'Manager User', role: 'Manager' },
      token: 'tok',
      login: vi.fn(),
      logout: vi.fn(),
      storeId: 'store-123',
    });
    mockUseMyStore.mockReturnValue({
      data: {
        id: 'store-123',
        name: 'Test Store',
        subdomain: 'test-store',
        address: '123 Main St',
        isActive: true,
      },
      isLoading: false,
      error: null,
    });

    render(
      <MemoryRouter>
        <ManagerLayout />
      </MemoryRouter>
    );

    const link = screen.getByText('Ver Tienda');
    expect(link).toBeInTheDocument();
    expect(link).toHaveAttribute('href', '/marketplace/stores/test-store');
    expect(screen.getByText('Ver POS')).toBeInTheDocument();
  });

  it('does not render Ver Tienda when storeId exists but useMyStore is loading', () => {
    mockUseAuth.mockReturnValue({
      user: { id: '1', username: 'manager', fullName: 'Manager User', role: 'Manager' },
      token: 'tok',
      login: vi.fn(),
      logout: vi.fn(),
      storeId: 'store-123',
    });
    mockUseMyStore.mockReturnValue({
      data: undefined,
      isLoading: true,
      error: null,
    });

    render(
      <MemoryRouter>
        <ManagerLayout />
      </MemoryRouter>
    );

    expect(screen.queryByText('Ver Tienda')).not.toBeInTheDocument();
    expect(screen.getByText('Ver POS')).toBeInTheDocument();
  });

  it('does not render Ver Tienda when storeId exists but useMyStore errors', () => {
    mockUseAuth.mockReturnValue({
      user: { id: '1', username: 'manager', fullName: 'Manager User', role: 'Manager' },
      token: 'tok',
      login: vi.fn(),
      logout: vi.fn(),
      storeId: 'store-123',
    });
    mockUseMyStore.mockReturnValue({
      data: undefined,
      isLoading: false,
      error: new Error('Failed to fetch store'),
    });

    render(
      <MemoryRouter>
        <ManagerLayout />
      </MemoryRouter>
    );

    expect(screen.queryByText('Ver Tienda')).not.toBeInTheDocument();
    expect(screen.getByText('Ver POS')).toBeInTheDocument();
  });

  it('always renders Ver POS regardless of store state', () => {
    render(
      <MemoryRouter>
        <ManagerLayout />
      </MemoryRouter>
    );

    expect(screen.getByText('Ver POS')).toBeInTheDocument();
  });
});
