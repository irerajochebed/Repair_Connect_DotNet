import { createContext, useCallback, useContext, useEffect, useState } from 'react';
import { api } from '../api/apiClient';

const AuthContext = createContext(null);

export function hasRole(user, roleName) {
  if (!user) return false;
  if (typeof user.roles === 'number') {
    const flag = { Client: 1, Technician: 2, Admin: 4 }[roleName] || 0;
    return (user.roles & flag) !== 0;
  }
  return String(user.roles || '')
    .split(',')
    .map((r) => r.trim())
    .includes(roleName);
}

export function AuthProvider({ children }) {
  const [user, setUser] = useState(null);
  const [loading, setLoading] = useState(true);
  const [toastMessage, setToastMessage] = useState('');

  const showToast = useCallback((message) => {
    setToastMessage(message);
    setTimeout(() => setToastMessage((prev) => (prev === message ? '' : prev)), 4000);
  }, []);

  const refreshUser = useCallback(async () => {
    try {
      const me = await api.get('/api/auth/me');
      setUser(me);
      return me;
    } catch {
      setUser(null);
      return null;
    } finally {
      setLoading(false);
    }
  }, []);

  useEffect(() => {
    refreshUser();
  }, [refreshUser]);

  const login = async (credentials) => {
    const loggedInUser = await api.post('/api/auth/login', credentials);
    setUser(loggedInUser);
    return loggedInUser;
  };

  const register = async (payload) => {
    const createdUser = await api.post('/api/auth/register', payload);
    setUser(createdUser);
    return createdUser;
  };

  const logout = async () => {
    await api.post('/api/auth/logout');
    setUser(null);
  };

  return (
    <AuthContext.Provider
      value={{
        user,
        loading,
        refreshUser,
        login,
        register,
        logout,
        toastMessage,
        showToast,
        clearToast: () => setToastMessage(''),
      }}
    >
      {children}
    </AuthContext.Provider>
  );
}

export function useAuth() {
  return useContext(AuthContext);
}

