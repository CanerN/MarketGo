import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import http, { refreshSession, setAccessToken, setSessionLostHandler, setTokenRefreshedHandler } from '../api/http';

const AuthContext = createContext(null);
export const useAuth = () => useContext(AuthContext);

export function homePathFor(user) {
  if (!user) return '/';
  if (user.roles.includes('Admin')) return '/admin';
  if (user.roles.includes('MarketOwner')) return '/panel';
  return '/';
}

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);

  const apply = useCallback((data) => {
    setAccessToken(data.accessToken);
    setUser(data.user);
  }, []);

  useEffect(() => {
    setSessionLostHandler(() => setUser(null));
    setTokenRefreshedHandler((data) => setUser(data.user));
    // Sayfa yenilenince refresh cookie'si ile oturumu sessizce geri getir
    refreshSession()
      .then(apply)
      .catch(() => setUser(null))
      .finally(() => setLoading(false));
  }, [apply]);

  const login = async (email, password) => {
    const { data } = await http.post('/auth/login', { email, password });
    apply(data);
    return data.user;
  };
  const registerCustomer = async (payload) => {
    const { data } = await http.post('/auth/register-customer', payload);
    apply(data);
    return data.user;
  };
  const registerOwner = async (payload) => {
    const { data } = await http.post('/auth/register-owner', payload);
    apply(data);
    return data.user;
  };
  const logout = async () => {
    try { await http.post('/auth/logout'); } catch { /* yoksay */ }
    setAccessToken(null);
    setUser(null);
  };
  const reloadUser = async () => {
    const { data } = await http.get('/auth/me');
    setUser(data);
    return data;
  };

  return (
    <AuthContext.Provider value={{ user, loading, login, logout, registerCustomer, registerOwner, reloadUser, applyAuth: apply }}>
      {children}
    </AuthContext.Provider>
  );
}
