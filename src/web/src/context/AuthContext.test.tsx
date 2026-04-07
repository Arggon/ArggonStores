import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { AuthProvider, useAuth } from './AuthContext';
import { apiClient } from '../services/api';

vi.mock('../services/api', () => ({
  apiClient: {
    post: vi.fn(),
  },
}));

function TestComponent() {
  const { user, token, login, logout } = useAuth();
  
  return (
    <div>
      <div data-testid="token">{token || 'no-token'}</div>
      <div data-testid="user">{user?.username || 'no-user'}</div>
      <button onClick={() => login({ username: 'testuser', password: 'testpassword' })}>
        Login
      </button>
      <button onClick={() => logout()}>
        Logout
      </button>
    </div>
  );
}

describe('AuthContext', () => {
  const mockUser = { id: '1', username: 'testuser', displayName: 'Test User', role: 'cashier' };
  const mockToken = 'mock-jwt-token';
  
  beforeEach(() => {
    localStorage.clear();
    vi.clearAllMocks();
    Object.defineProperty(window, 'location', {
      value: { href: '' },
      writable: true,
    });
  });

  it('initializes with null state if no localStorage', () => {
    render(
      <AuthProvider>
        <TestComponent />
      </AuthProvider>
    );
    expect(screen.getByTestId('token').textContent).toBe('no-token');
    expect(screen.getByTestId('user').textContent).toBe('no-user');
  });

  it('restores state from localStorage on mount', () => {
    localStorage.setItem('pos_token', mockToken);
    localStorage.setItem('pos_user', JSON.stringify(mockUser));

    render(
      <AuthProvider>
        <TestComponent />
      </AuthProvider>
    );
    expect(screen.getByTestId('token').textContent).toBe(mockToken);
    expect(screen.getByTestId('user').textContent).toBe('testuser');
  });

  it('updates state and localStorage on login', async () => {
    (apiClient.post as any).mockResolvedValueOnce({
      token: mockToken,
      user: mockUser,
    });

    render(
      <AuthProvider>
        <TestComponent />
      </AuthProvider>
    );

    const user = userEvent.setup();
    await user.click(screen.getByText('Login'));

    expect(apiClient.post).toHaveBeenCalledWith('/auth/login', {
      username: 'testuser',
      password: 'testpassword',
    });

    expect(screen.getByTestId('token').textContent).toBe(mockToken);
    expect(screen.getByTestId('user').textContent).toBe('testuser');
    expect(localStorage.getItem('pos_token')).toBe(mockToken);
    expect(JSON.parse(localStorage.getItem('pos_user')!)).toEqual(mockUser);
  });

  it('clears state, localStorage, and redirects on logout', async () => {
    localStorage.setItem('pos_token', mockToken);
    localStorage.setItem('pos_user', JSON.stringify(mockUser));

    render(
      <AuthProvider>
        <TestComponent />
      </AuthProvider>
    );

    const user = userEvent.setup();
    await user.click(screen.getByText('Logout'));

    expect(localStorage.getItem('pos_token')).toBeNull();
    expect(localStorage.getItem('pos_user')).toBeNull();
    expect(window.location.href).toBe('/login');
  });

  it('throws error if useAuth is used outside AuthProvider', () => {
    // Suppress console error for this specific expected throw
    const consoleSpy = vi.spyOn(console, 'error').mockImplementation(() => {});
    
    expect(() => render(<TestComponent />)).toThrow('useAuth must be used within an AuthProvider');
    
    consoleSpy.mockRestore();
  });
});
