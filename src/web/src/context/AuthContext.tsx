import type { ReactNode } from 'react';
import { createContext, useContext, useEffect, useState } from 'react';
import { apiClient } from '../services/api';
import type { LoginRequest, LoginResponse, User } from '../types/auth';

export interface AuthContextType {
  user: User | null;
  token: string | null;
  storeId: string | null;
  login: (credentials: LoginRequest) => Promise<void>;
  logout: () => void;
}

const AuthContext = createContext<AuthContextType | undefined>(undefined);

export function AuthProvider({ children }: { children: ReactNode }) {
  const [user, setUser] = useState<User | null>(null);
  const [token, setToken] = useState<string | null>(null);
  const [storeId, setStoreId] = useState<string | null>(null);

  useEffect(() => {
    try {
      const storedToken = localStorage.getItem('pos_token');
      const storedUser = localStorage.getItem('pos_user');
      if (storedToken && storedUser) {
        const parsedUser = JSON.parse(storedUser) as User;
        setToken(storedToken);
        setUser(parsedUser);
        setStoreId(parsedUser.storeId ?? null);
      }
    } catch {
      // ignore malformed localStorage data
    }
  }, []);

  const login = async (credentials: LoginRequest) => {
    const res = await apiClient.post<LoginResponse>('/auth/login', credentials);
    setToken(res.token);
    setUser(res.user);
    setStoreId(res.user.storeId ?? null);
    localStorage.setItem('pos_token', res.token);
    localStorage.setItem('pos_user', JSON.stringify(res.user));
  };

  const logout = () => {
    setToken(null);
    setUser(null);
    setStoreId(null);
    localStorage.removeItem('pos_token');
    localStorage.removeItem('pos_user');
    window.location.href = '/login';
  };

  return (
    <AuthContext.Provider value={{ user, token, storeId, login, logout }}>
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  const context = useContext(AuthContext);
  if (context === undefined) {
    throw new Error('useAuth must be used within an AuthProvider');
  }
  return context;
}
