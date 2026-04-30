import { describe, it, expect, vi, beforeEach } from 'vitest';
import { render, screen, act } from '@testing-library/react';
import userEvent from '@testing-library/user-event';
import { MemoryRouter } from 'react-router-dom';
import { Login } from './Login';

const mockLogin = vi.fn();
const mockNavigate = vi.fn();

vi.mock('react-router-dom', async () => {
  const actual = await vi.importActual('react-router-dom');
  return {
    ...actual,
    useNavigate: () => mockNavigate,
  };
});

vi.mock('../context/AuthContext', () => ({
  useAuth: () => ({
    login: mockLogin,
    user: null,
    token: null,
    logout: vi.fn(),
  }),
}));

describe('Login', () => {
  beforeEach(() => {
    vi.clearAllMocks();
  });

  const renderLogin = () => {
    return render(
      <MemoryRouter>
        <Login />
      </MemoryRouter>
    );
  };

  it('renders login form correctly', () => {
    renderLogin();
    expect(screen.getByRole('heading', { name: 'ArggonStores' })).toBeInTheDocument();
    expect(screen.getByText('Punto de Venta')).toBeInTheDocument();
    expect(screen.getByLabelText('Usuario')).toBeInTheDocument();
    expect(screen.getByLabelText('Contraseña')).toBeInTheDocument();
    expect(screen.getByRole('button', { name: /Iniciar Sesión/i })).toBeInTheDocument();
  });

  it('submits credentials and navigates on success', async () => {
    mockLogin.mockResolvedValueOnce(undefined);
    renderLogin();

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Usuario'), 'cashier1');
    await user.type(screen.getByLabelText('Contraseña'), 'Test123!');
    await user.click(screen.getByRole('button', { name: /Iniciar Sesión/i }));

    expect(mockLogin).toHaveBeenCalledWith({ username: 'cashier1', password: 'Test123!' });
    expect(mockNavigate).toHaveBeenCalledWith('/');
  });

  it('shows error message on failed login', async () => {
    mockLogin.mockRejectedValueOnce(new Error('Unauthorized'));
    renderLogin();

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Usuario'), 'cashier1');
    await user.type(screen.getByLabelText('Contraseña'), 'wrongpass');
    await user.click(screen.getByRole('button', { name: /Iniciar Sesión/i }));

    expect(mockLogin).toHaveBeenCalledWith({ username: 'cashier1', password: 'wrongpass' });
    expect(screen.getByText('Usuario o contraseña inválidos')).toBeInTheDocument();
    expect(mockNavigate).not.toHaveBeenCalled();
  });

  it('disables inputs and button while loading', async () => {
    let resolveLogin: (value: unknown) => void;
    mockLogin.mockImplementation(() => new Promise((resolve) => {
      resolveLogin = resolve as (value: unknown) => void;
    }));
    renderLogin();

    const user = userEvent.setup();
    await user.type(screen.getByLabelText('Usuario'), 'testuser');
    await user.type(screen.getByLabelText('Contraseña'), 'testpass');
    
    // Fire the click
    await user.click(screen.getByRole('button', { name: /Iniciar Sesión/i }));

    // Inputs should be disabled
    expect(screen.getByLabelText('Usuario')).toBeDisabled();
    expect(screen.getByLabelText('Contraseña')).toBeDisabled();
    expect(screen.getByRole('button', { name: /Iniciar Sesión/i })).toBeDisabled();

    // Clean up
    await act(async () => {
      resolveLogin(undefined);
    });
  });
});
