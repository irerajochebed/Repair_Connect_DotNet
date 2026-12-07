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

  // Returns the signed-in user, or { requiresTwoFactor: true, email } when a 2FA code is still needed.
  const login = async (credentials) => {
    const result = await api.post('/api/auth/login', credentials);
    if (result?.requiresTwoFactor) return result;
    setUser(result);
    return result;
  };

  const verifyTwoFactor = async (code) => {
    const loggedInUser = await api.post('/api/auth/login/2fa', { code });
    setUser(loggedInUser);
    return loggedInUser;
  };

  const register = async (payload) => {
    const createdUser = await api.post('/api/auth/register', payload);
    setUser(createdUser);
    return createdUser;
  };

  const logout = async () => {
    try {
      await api.post('/api/auth/logout');
    } finally {
      // Security: forget everything this browser tab kept for the signed-in user (for example an
      // unfinished repair-request draft), even if the network call failed, so the next person
      // using the same browser cannot see it.
      try {
        sessionStorage.clear();
      } catch {
        // Storage can be blocked by browser settings; nothing to clear then.
      }
      setUser(null);
    }
  };

  return (
    <AuthContext.Provider
      value={{
        user,
        loading,
        refreshUser,
        login,
        verifyTwoFactor,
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

