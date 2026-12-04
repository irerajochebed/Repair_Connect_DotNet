import { useCallback, useEffect, useState } from 'react';
import { Link, useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api/apiClient';
import AdminWorkspace from '../components/AdminWorkspace';
import Layout from '../components/Layout';
import RepairWorkspace from '../components/RepairWorkspace';
import TechnicianApplication from '../components/TechnicianApplication';
import { hasRole, useAuth } from '../context/AuthContext';

export default function DashboardPage() {
  const { user, loading, showToast } = useAuth();
  const [searchParams, setSearchParams] = useSearchParams();
  const navigate = useNavigate();

  const isAdmin = hasRole(user, 'Admin');
  const isTech = hasRole(user, 'Technician');

  const defaultPanel = isTech && !searchParams.has('submitted') ? 'board' : 'personal';
  const panel = searchParams.get('panel') || defaultPanel;

  const [notifications, setNotifications] = useState([]);
  const [board, setBoard] = useState(null);
  const [jobs, setJobs] = useState([]);
  const [mine, setMine] = useState([]);

  const setPanel = (nextPanel) => {
    setSearchParams({ panel: nextPanel });
  };

  useEffect(() => {
    if (!loading && !user) {
      navigate('/account?returnUrl=/dashboard', { replace: true });
    }
  }, [loading, user, navigate]);

  const loadWorkspaceData = useCallback(async () => {
    if (!user) return;
    try {
      const notes = await api.get('/api/notifications');
      setNotifications(Array.isArray(notes) ? notes : []);

      if (isAdmin) return;

      if (panel === 'board' && isTech) {
        setBoard(await api.get('/api/repair-requests/board'));
      } else if (panel === 'jobs' && isTech) {
        setJobs(await api.get('/api/repair-requests/jobs'));
      } else if (panel === 'personal') {
        setMine(await api.get('/api/repair-requests/mine'));
      }
    } catch (err) {
      showToast(err.message);
    }
  }, [user, isAdmin, isTech, panel, showToast]);

  useEffect(() => {
    loadWorkspaceData();
  }, [loadWorkspaceData]);

  if (loading || !user) {
    return (
      <Layout workspace>
        <div className="container py-5 text-muted">Loading workspace…</div>
      </Layout>
    );
  }

  if (isAdmin) {
    return (
      <Layout workspace>
        <section className="workspace-section admin-workspace-section">
          <div className="container admin-workspace-container">
            <AdminWorkspace notifications={notifications} onReloadNotifications={loadWorkspaceData} />
          </div>
        </section>
      </Layout>
    );
  }

  const unreadCount = notifications.filter((note) => !note.isRead).length;
  const views = [
    ...(isTech ? [['board', 'Repair board'], ['jobs', 'My jobs']] : []),
    ['personal', 'My requests'],
    ['notifications', 'Notifications'],
    ['technician', 'Technician application'],
  ];

  return (
    <Layout workspace>
      <div className="client-workspace">
        <aside className="workspace-sidebar">
          <header className="workspace-identity">
            <h1>My workspace</h1>
            <span>{user.displayName}</span>
          </header>
          <nav className="workspace-views" aria-label="Workspace views">
            {views.map(([key, label]) => (
              <Link key={key} to={`?panel=${key}`} aria-current={panel === key ? 'page' : undefined}>
                {label}
                {key === 'notifications' && unreadCount > 0 && (
                  <span className="workspace-unread" aria-label={`${unreadCount} unread`}>{unreadCount}</span>
                )}
              </Link>
            ))}
          </nav>
        </aside>
        <div className="workspace-content">
          {panel === 'technician' ? (
            <TechnicianApplication />
          ) : (
            <RepairWorkspace
              panel={panel}
              setPanel={setPanel}
              board={board}
              jobs={jobs}
              mine={mine}
              notifications={notifications}
              onReload={loadWorkspaceData}
            />
          )}
        </div>
      </div>
    </Layout>
  );
}
