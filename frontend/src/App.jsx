import { Navigate, Route, Routes } from 'react-router-dom';
import AccountPage from './pages/AccountPage';
import DashboardPage from './pages/DashboardPage';
import ExplorePage from './pages/ExplorePage';
import HomePage from './pages/HomePage';
import SecurityPage from './pages/SecurityPage';

export default function App() {
  return (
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
  );
}
