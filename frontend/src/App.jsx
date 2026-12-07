import { lazy, Suspense } from 'react';
import { Navigate, Route, Routes } from 'react-router-dom';
import HomePage from './pages/HomePage';

// Performance: only the home page is in the first download. The other pages (and the large admin,
// repair and 2FA components they use) are split into their own files and loaded when first opened.
// See docs/PERFORMANCE.md, "Frontend".
const AccountPage = lazy(() => import('./pages/AccountPage'));
const DashboardPage = lazy(() => import('./pages/DashboardPage'));
const ExplorePage = lazy(() => import('./pages/ExplorePage'));
const SecurityPage = lazy(() => import('./pages/SecurityPage'));

function PageLoading() {
  return (
    <div className="d-flex justify-content-center align-items-center py-5" role="status" aria-live="polite">
      <div className="spinner-border text-primary me-2" aria-hidden="true" />
      <span>Loading…</span>
    </div>
  );
}

export default function App() {
  return (
    <Suspense fallback={<PageLoading />}>
      <Routes>
        <Route path="/" element={<HomePage />} />
        <Route path="/explore" element={<ExplorePage />} />
        <Route path="/account" element={<AccountPage />} />
        <Route path="/dashboard" element={<DashboardPage />} />
        <Route path="/security" element={<SecurityPage />} />
        {/* Keep uppercase aliases working smoothly */}
        <Route path="/Explore" element={<Navigate to="/explore" replace />} />
        <Route path="/Account" element={<Navigate to="/account" replace />} />
        <Route path="/Dashboard" element={<Navigate to="/dashboard" replace />} />
        <Route path="*" element={<Navigate to="/" replace />} />
      </Routes>
    </Suspense>
  );
}
