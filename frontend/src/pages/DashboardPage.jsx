import { useCallback, useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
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

  const unreadNotes = notifications.filter((n) => !n.isRead);

  return (
    <Layout workspace>
      <section className={`workspace-section ${isAdmin ? 'admin-workspace-section' : ''}`}>
        <div className={`container ${isAdmin ? 'admin-workspace-container' : 'client-workspace'}`}>
          {isAdmin ? (
            <AdminWorkspace notifications={notifications} onReloadNotifications={loadWorkspaceData} />
          ) : (
            <>
              <header className="workspace-heading">
                <h1>My workspace</h1>
                <span>{user.displayName}</span>
              </header>

              {unreadNotes.length > 0 && panel !== 'notifications' && (
                <div className="notifications-section mb-4" aria-label="Notifications">
                  {unreadNotes.slice(0, 5).map((note) => (
                    <div
                      key={note.id}
                      className="alert alert-info d-flex justify-content-between align-items-center gap-2 mb-2"
                      role="status"
                    >
                      <div>
                        <strong>{note.title}</strong>: {note.message}
                      </div>
                      <div className="d-flex align-items-center gap-2 flex-shrink-0">
                        <button
                          type="button"
                          className="btn btn-sm btn-outline-secondary py-0 px-2"
                          style={{ minHeight: 28 }}
                          onClick={async () => {
                            await api.put(`/api/notifications/${note.id}/read`);
                            await loadWorkspaceData();
                          }}
                        >
                          Dismiss
                        </button>
                      </div>
                    </div>
                  ))}
                  <div className="text-end">
                    <button
                      type="button"
                      className="text-button small"
                      onClick={() => setPanel('notifications')}
                    >
                      Manage all notifications
                    </button>
                  </div>
                </div>
              )}

              <nav className="workspace-views" aria-label="Workspace views">
                {isTech ? (
                  <>
                    <button
                      type="button"
                      className="border-0 bg-transparent"
                      style={panel === 'board' ? { backgroundColor: 'var(--navy)', color: 'white' } : undefined}
                      aria-current={panel === 'board' ? 'page' : undefined}
                      onClick={() => setPanel('board')}
                    >
                      Repair board
                    </button>
                    <button
                      type="button"
                      className="border-0 bg-transparent"
                      style={panel === 'jobs' ? { backgroundColor: 'var(--navy)', color: 'white' } : undefined}
                      aria-current={panel === 'jobs' ? 'page' : undefined}
                      onClick={() => setPanel('jobs')}
                    >
                      My jobs
                    </button>
                    <button
                      type="button"
                      className="border-0 bg-transparent"
                      style={panel === 'personal' ? { backgroundColor: 'var(--navy)', color: 'white' } : undefined}
                      aria-current={panel === 'personal' ? 'page' : undefined}
                      onClick={() => setPanel('personal')}
                    >
                      My requests
                    </button>
                  </>
                ) : (
                  <button
                    type="button"
                    className="border-0 bg-transparent"
                    style={panel === 'personal' ? { backgroundColor: 'var(--navy)', color: 'white' } : undefined}
                    aria-current={panel === 'personal' ? 'page' : undefined}
                    onClick={() => setPanel('personal')}
                  >
                    My requests
                  </button>
                )}
                <button
                  type="button"
                  className="border-0 bg-transparent"
                  style={panel === 'notifications' ? { backgroundColor: 'var(--navy)', color: 'white' } : undefined}
                  aria-current={panel === 'notifications' ? 'page' : undefined}
                  onClick={() => setPanel('notifications')}
                >
                  Notifications
                  {unreadNotes.length > 0 && (
                    <span className="badge bg-primary ms-1">{unreadNotes.length}</span>
                  )}
                </button>
              </nav>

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
            </>
          )}
        </div>
      </section>
    </Layout>
  );
}

