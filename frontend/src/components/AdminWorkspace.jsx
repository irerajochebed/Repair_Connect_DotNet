import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api/apiClient';
import { useAuth } from '../context/AuthContext';
import Icon from './Icon';
import Dialog from './Dialog';

const emptyUser = { displayName: '', phoneNumber: '', dateOfBirth: '', email: '', password: '' };

function parseDate(val, assumeUtc = true) {
  if (!val) return null;
  const s = String(val);
  if (/^\d{4}-\d{2}-\d{2}$/.test(s)) return new Date(`${s}T00:00:00`);
  if (assumeUtc && s.includes('T') && !/(Z|[+-]\d{2}:\d{2})$/i.test(s)) {
    return new Date(`${s}Z`);
  }
  return new Date(s);
}

function fmtDate(val) {
  const d = parseDate(val);
  return !d || Number.isNaN(d.getTime()) ? '—' : d.toLocaleDateString(undefined, { year: 'numeric', month: 'short', day: 'numeric' });
}

function fmtDateTime(val, assumeUtc = true) {
  const d = parseDate(val, assumeUtc);
  return !d || Number.isNaN(d.getTime()) ? '' : d.toLocaleString(undefined, { month: 'short', day: '2-digit', hour: '2-digit', minute: '2-digit' });
}

// "LoginFailed" -> "Login failed"
function actionLabel(action) {
  const words = String(action || '').replace(/([a-z0-9])([A-Z])/g, '$1 $2').toLowerCase();
  return words.charAt(0).toUpperCase() + words.slice(1);
}

function StatusBadge({ value }) {
  const text = String(value || '');
  const tone = ['Active', 'Approved'].includes(text) ? 'success' : text === 'Pending' ? 'warning' : 'neutral';
  return <span className={`status-badge ${tone}`}>{text}</span>;
}

export default function AdminWorkspace({ notifications, onReloadNotifications }) {
  const { user, showToast } = useAuth();
  const [activeTab, setActiveTab] = useState('dashboard');
  const [sidebarOpen, setSidebarOpen] = useState(false);

  // Metrics
  const [metrics, setMetrics] = useState(null);
  const [metricsError, setMetricsError] = useState('');

  // Users
  const [usersData, setUsersData] = useState({ items: [], totalCount: 0, pageIndex: 1, totalPages: 1, hasPreviousPage: false, hasNextPage: false });
  const [userSearch, setUserSearch] = useState('');
  const [userRole, setUserRole] = useState('');
  const [userStatus, setUserStatus] = useState('');
  const [usersPage, setUsersPage] = useState(1);
  const [usersError, setUsersError] = useState('');
  const [showCreateUser, setShowCreateUser] = useState(false);
  const [newUser, setNewUser] = useState(emptyUser);
  const [createUserError, setCreateUserError] = useState('');
  const [editingUser, setEditingUser] = useState(null);
  const [editStatus, setEditStatus] = useState('Active');
  const [editUserError, setEditUserError] = useState('');

  // Technician Applications
  const [techsData, setTechsData] = useState({ items: [], totalCount: 0, pageIndex: 1, totalPages: 1, hasPreviousPage: false, hasNextPage: false });
  const [techSearch, setTechSearch] = useState('');
  const [techStatus, setTechStatus] = useState('Pending');
  const [techsPage, setTechsPage] = useState(1);
  const [techsError, setTechsError] = useState('');
  const [reviewTech, setReviewTech] = useState(null);
  const [rejecting, setRejecting] = useState(false);
  const [rejectReason, setRejectReason] = useState('');
  const [reviewError, setReviewError] = useState('');

  // Posted Repairs & Matching
  const [repairsData, setRepairsData] = useState(null);
  const [repairSearch, setRepairSearch] = useState('');
  const [repairStatus, setRepairStatus] = useState('');
  const [repairCategory, setRepairCategory] = useState('');
  const [repairsPage, setRepairsPage] = useState(1);
  const [repairsError, setRepairsError] = useState('');
  const [categoryOptions, setCategoryOptions] = useState([]);
  const [repairDetail, setRepairDetail] = useState(null);
  const [repairDetailError, setRepairDetailError] = useState('');
  const [assignNotes, setAssignNotes] = useState({});
  const [invitedTechnicianId, setInvitedTechnicianId] = useState(null);

  // Categories
  const [catsData, setCatsData] = useState({ items: [], totalCount: 0, pageIndex: 1, totalPages: 1, hasPreviousPage: false, hasNextPage: false });
  const [catSearch, setCatSearch] = useState('');
  const [catStatus, setCatStatus] = useState('');
  const [catsPage, setCatsPage] = useState(1);
  const [catsError, setCatsError] = useState('');
  const [catModal, setCatModal] = useState(null); // { id?, name, description, isActive }
  const [catError, setCatError] = useState('');
  const [deleteCat, setDeleteCat] = useState(null);
  const [deleteCatError, setDeleteCatError] = useState('');

  // Activity log
  const [logsData, setLogsData] = useState({ items: [], totalCount: 0, pageIndex: 1, totalPages: 1, hasPreviousPage: false, hasNextPage: false });
  const [logSearch, setLogSearch] = useState('');
  const [logAction, setLogAction] = useState('');
  const [logsPage, setLogsPage] = useState(1);
  const [logsError, setLogsError] = useState('');
  const [logActions, setLogActions] = useState([]);

  const [busy, setBusy] = useState(false);
  const yesterdayIso = new Date(Date.now() - 86400000).toISOString().split('T')[0];

  const loadMetrics = useCallback(async () => {
    setMetricsError('');
    try {
      setMetrics(await api.get('/api/admin/dashboard'));
    } catch (err) {
      setMetricsError(err.message);
    }
  }, []);

  const loadUsers = useCallback(async (page = usersPage) => {
    setUsersError('');
    const q = new URLSearchParams({ page, pageSize: 10 });
    if (userSearch.trim()) q.set('search', userSearch.trim());
    if (userRole) q.set('role', userRole);
    if (userStatus) q.set('status', userStatus);
    try {
      const res = await api.get(`/api/admin/users?${q}`);
      setUsersData(res);
      setUsersPage(page);
    } catch (err) {
      setUsersError(err.message);
    }
  }, [usersPage, userSearch, userRole, userStatus]);

  const loadTechs = useCallback(async (page = techsPage) => {
    setTechsError('');
    const q = new URLSearchParams({ page, pageSize: 10, status: techStatus });
    if (techSearch.trim()) q.set('search', techSearch.trim());
    try {
      const res = await api.get(`/api/admin/technicians?${q}`);
      setTechsData(res);
      setTechsPage(page);
    } catch (err) {
      setTechsError(err.message);
    }
  }, [techsPage, techSearch, techStatus]);

  const loadRepairs = useCallback(async (page = repairsPage) => {
    setRepairsError('');
    setRepairsData(null);
    setRepairsPage(page);
    const q = new URLSearchParams({ page, pageSize: 10 });
    if (repairSearch.trim()) q.set('search', repairSearch.trim());
    if (repairStatus) q.set('status', repairStatus);
    if (repairCategory) q.set('categoryId', repairCategory);
    try {
      const res = await api.get(`/api/admin/repairs?${q}`);
      setRepairsData({ ...res, filtered: Boolean(repairSearch.trim() || repairStatus || repairCategory) });
    } catch (err) {
      let message = 'We couldn’t load the posted repairs. Please try again.';
      if (err.status === 401) message = 'Your session has expired. Sign in again to view posted repairs.';
      if (err.status === 403) message = 'You need an administrator account to view posted repairs.';
      if (err instanceof TypeError) message = 'Unable to reach RepairConnect. Check your connection and try again.';
      setRepairsError(message);
    }
  }, [repairsPage, repairSearch, repairStatus, repairCategory]);

  const loadCategories = useCallback(async (page = catsPage) => {
    setCatsError('');
    const q = new URLSearchParams({ page, pageSize: 10 });
    if (catSearch.trim()) q.set('search', catSearch.trim());
    if (catStatus !== '') q.set('isActive', catStatus);
    try {
      const res = await api.get(`/api/admin/categories?${q}`);
      setCatsData(res);
      setCatsPage(page);
    } catch (err) {
      setCatsError(err.message);
    }
  }, [catsPage, catSearch, catStatus]);

  const loadLogs = useCallback(async (page = logsPage) => {
    setLogsError('');
    const q = new URLSearchParams({ page, pageSize: 20 });
    if (logSearch.trim()) q.set('search', logSearch.trim());
    if (logAction) q.set('action', logAction);
    try {
      const [res, actions] = await Promise.all([
        api.get(`/api/admin/audit-logs?${q}`),
        api.get('/api/admin/audit-logs/actions'),
      ]);
      setLogsData(res);
      setLogActions(Array.isArray(actions) ? actions : []);
      setLogsPage(page);
    } catch (err) {
      setLogsError(err.message);
    }
  }, [logsPage, logSearch, logAction]);

  useEffect(() => {
    loadMetrics();
    api.get('/api/categories').then((c) => setCategoryOptions(Array.isArray(c) ? c : [])).catch(() => {});
  }, [loadMetrics]);

  useEffect(() => {
    if (activeTab === 'users') loadUsers(1);
    else if (activeTab === 'technicians') loadTechs(1);
    else if (activeTab === 'repairs') loadRepairs(1);
    else if (activeTab === 'categories') loadCategories(1);
    else if (activeTab === 'activity') loadLogs(1);
    else loadMetrics();
  }, [activeTab]);

  const openReviewModal = async (userId) => {
    setReviewError('');
    setRejecting(false);
    setRejectReason('');
    setReviewTech({ userId, loading: true });
    try {
      const detail = await api.get(`/api/admin/technicians/${userId}`);
      setReviewTech(current => current?.userId === userId ? detail : current);
    } catch (err) {
      setReviewTech(current => current?.userId === userId ? { userId, loadError: err.message } : current);
    }
  };

  const handleTechDecision = async (approve) => {
    if (!reviewTech) return;
    if (!approve && !rejectReason.trim()) {
      setReviewError('Please explain the rejection.');
      return;
    }
    setBusy(true);
    setReviewError('');
    try {
      if (reviewTech.pendingCategories?.length) {
        await api.put(`/api/admin/technicians/${reviewTech.userId}/category-review`, {
          categoryIds: reviewTech.pendingCategories.map((c) => c.id),
          approve,
          reason: rejectReason.trim(),
        });
      } else {
        await api.put(
          `/api/admin/technicians/${reviewTech.userId}/${approve ? 'approve' : 'reject'}`,
          approve ? undefined : { reason: rejectReason.trim() }
        );
      }
      setReviewTech(null);
      showToast(approve ? 'Technician approved.' : 'Application rejected.');
      await Promise.all([loadTechs(), loadMetrics(), onReloadNotifications()]);
    } catch (err) {
      setReviewError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const openRepairModal = async (repairId) => {
    setRepairDetailError('');
    setAssignNotes({});
    setInvitedTechnicianId(null);
    setRepairDetail({ id: repairId, loading: true });
    try {
      const detail = await api.get(`/api/admin/repairs/${repairId}`);
      setRepairDetail(current => current?.id === repairId ? detail : current);
    } catch (err) {
      setRepairDetail(current => current?.id === repairId ? { id: repairId, loadError: err.message } : current);
    }
  };

  const handleAssignTech = async (repairId, technicianUserId, preferredDate) => {
    setBusy(true);
    setRepairDetailError('');
    try {
      await api.post(`/api/admin/repairs/${repairId}/assign`, {
        technicianUserId,
        scheduledDate: preferredDate || null,
        note: assignNotes[technicianUserId]?.trim() || null,
      });
      setInvitedTechnicianId(technicianUserId);
      setAssignNotes(notes => ({ ...notes, [technicianUserId]: '' }));
      const [detail] = await Promise.all([
        api.get(`/api/admin/repairs/${repairId}`), loadRepairs(), loadMetrics(), onReloadNotifications(),
      ]);
      setRepairDetail(detail);
    } catch (err) {
      setRepairDetailError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleCreateUser = async (e) => {
    e.preventDefault();
    setCreateUserError('');
    setBusy(true);
    try {
      await api.post('/api/admin/users', {
        displayName: newUser.displayName.trim(),
        phoneNumber: newUser.phoneNumber.trim() || null,
        dateOfBirth: newUser.dateOfBirth || null,
        email: newUser.email.trim(),
        password: newUser.password,
      });
      setShowCreateUser(false);
      showToast('User account created.');
      await Promise.all([loadUsers(1), loadMetrics()]);
    } catch (err) {
      setCreateUserError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleUpdateUserStatus = async (e) => {
    e.preventDefault();
    if (!editingUser) return;
    setEditUserError('');
    setBusy(true);
    try {
      await api.put(`/api/admin/users/${editingUser.id}/status`, { status: editStatus });
      setEditingUser(null);
      showToast('Account status updated.');
      await Promise.all([loadUsers(), loadMetrics()]);
    } catch (err) {
      setEditUserError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleSaveCategory = async (e) => {
    e.preventDefault();
    setCatError('');
    setBusy(true);
    try {
      const payload = {
        name: catModal.name.trim(),
        description: catModal.description?.trim() || null,
        isActive: Boolean(catModal.isActive),
      };
      if (catModal.id) {
        await api.put(`/api/admin/categories/${catModal.id}`, payload);
        showToast('Category updated.');
      } else {
        await api.post('/api/admin/categories', payload);
        showToast('Category added.');
      }
      setCatModal(null);
      await loadCategories();
    } catch (err) {
      setCatError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleDeleteCategory = async () => {
    if (!deleteCat) return;
    setDeleteCatError('');
    setBusy(true);
    try {
      await api.delete(`/api/admin/categories/${deleteCat.id}`);
      setDeleteCat(null);
      showToast('Category deleted.');
      await loadCategories();
    } catch (err) {
      setDeleteCatError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const unreadAdminNotes = notifications.filter((n) => !n.isRead);

  const navigation = (
    <>
      <div className="admin-tabs" role="tablist">
        {[
          ['dashboard', 'home', 'Dashboard'],
          ['users', 'users', 'Users'],
          ['technicians', 'shield', 'Technician applications'],
          ['repairs', 'clock', 'Posted repairs'],
          ['categories', 'tool', 'Service categories'],
          ['activity', 'file', 'Activity log'],
        ].map(([key, icon, label]) => (
          <button
            key={key}
            type="button"
            role="tab"
            aria-selected={activeTab === key}
            className={activeTab === key ? 'active' : ''}
            onClick={() => { setActiveTab(key); setSidebarOpen(false); }}
          >
            <Icon name={icon} />
            <span>{label}</span>
          </button>
        ))}
      </div>
      <Link className="admin-home-link" to="/">
        <Icon name="home" />
        <span>Back to home</span>
      </Link>
    </>
  );

  return (
    <section id="admin-workspace" className="admin-shell" aria-label="Administration workspace">
      <aside className="offcanvas-lg admin-sidebar d-none d-lg-flex">
        <Link className="brand admin-sidebar-brand d-none d-lg-flex" to="/">
          Repair<span className="brand-accent">Connect</span>
        </Link>
        <div className="admin-sidebar-heading">
          <div>
            <span>WORKSPACE</span>
            <h2>Administration</h2>
          </div>
        </div>
        <div className="offcanvas-body">
          {navigation}
        </div>
      </aside>

      {sidebarOpen && (
        <Dialog title="Workspace menu" onClose={() => setSidebarOpen(false)}>{navigation}</Dialog>
      )}

      <div className="admin-content">
        <button className="admin-menu-trigger" type="button" onClick={() => setSidebarOpen(true)}>
          <Icon name="menu" />
          <span><small>Workspace menu</small><strong>{activeTab}</strong></span>
          <Icon name="chevron" />
        </button>

        {activeTab === 'dashboard' && (
          <div>
            <div className="workspace-heading admin-workspace-heading">
              <div>
                <span className="eyebrow">ADMINISTRATION</span>
                <h1>Hello, {user?.displayName?.split(/\s+/)[0]}.</h1>
              </div>
            </div>

            {unreadAdminNotes.length > 0 && (
              <div className="admin-notifications-section mb-4">
                <h3 className="h6 text-muted mb-2">Recent notifications</h3>
                {unreadAdminNotes.map((note) => {
                  const userMatch = (note.link || '').match(/userId=(\d+)/);
                  const repairMatch = (note.link || '').match(/repairId=(\d+)/);
                  return (
                    <div key={note.id} className="alert alert-warning d-flex justify-content-between align-items-center gap-2 mb-2">
                      <div>
                        <strong>{note.title}</strong>: {note.message}
                        {userMatch && (
                          <button
                            type="button"
                            className="btn btn-sm btn-link fw-semibold p-0 ms-2 text-decoration-none"
                            onClick={() => openReviewModal(Number(userMatch[1]))}
                          >
                            Review application
                          </button>
                        )}
                        {repairMatch && (
                          <button
                            type="button"
                            className="btn btn-sm btn-link fw-semibold p-0 ms-2 text-decoration-none"
                            onClick={() => openRepairModal(Number(repairMatch[1]))}
                          >
                            Inspect repair
                          </button>
                        )}
                      </div>
                      <div className="d-flex align-items-center gap-2 flex-shrink-0">
                        <small className="text-muted text-nowrap">{fmtDateTime(note.createdAt)}</small>
                        <button
                          type="button"
                          className="btn btn-sm btn-outline-secondary py-0 px-2"
                          style={{ minHeight: 28 }}
                          onClick={async () => { await api.put(`/api/notifications/${note.id}/read`); await onReloadNotifications(); }}
                        >
                          Dismiss
                        </button>
                      </div>
                    </div>
                  );
                })}
              </div>
            )}

            <div className="admin-metrics">
              <article className="panel admin-metric"><span>Clients</span><strong>{metrics?.totalClients ?? '—'}</strong></article>
              <article className="panel admin-metric"><span>Technicians</span><strong>{metrics?.totalTechnicians ?? '—'}</strong></article>
              <article className="panel admin-metric"><span>Awaiting review</span><strong>{metrics?.pendingTechnicians ?? '—'}</strong></article>
              <article className="panel admin-metric"><span>Open requests</span><strong>{metrics?.openRequests ?? '—'}</strong></article>
              <article className="panel admin-metric"><span>Completed jobs</span><strong>{metrics?.completedBookings ?? '—'}</strong></article>
            </div>
            {metricsError && <div className="admin-inline-error">{metricsError}</div>}
          </div>
        )}

        {activeTab === 'users' && (
          <div className="panel admin-panel">
            <div className="admin-panel-heading">
              <div><h2>User management</h2></div>
              <button className="btn btn-primary btn-sm" type="button" onClick={() => {
                setNewUser(emptyUser);
                setCreateUserError('');
                setShowCreateUser(true);
              }}>
                <Icon name="plus" /> Create user
              </button>
            </div>
            <form className="admin-filters" onSubmit={(e) => { e.preventDefault(); loadUsers(1); }}>
              <div className="admin-search">
                <label className="form-label">Search users</label>
                <input className="form-control" type="search" placeholder="Name, email or phone" value={userSearch} onChange={(e) => setUserSearch(e.target.value)} />
              </div>
              <div>
                <label className="form-label">Role</label>
                <select className="form-select" value={userRole} onChange={(e) => setUserRole(e.target.value)}>
                  <option value="">All roles</option><option value="Client">Client</option><option value="Technician">Technician</option><option value="Admin">Admin</option>
                </select>
              </div>
              <div>
                <label className="form-label">Account status</label>
                <select className="form-select" value={userStatus} onChange={(e) => setUserStatus(e.target.value)}>
                  <option value="">All statuses</option><option value="Active">Active</option><option value="Inactive">Inactive</option>
                </select>
              </div>
              <button className="btn btn-outline-primary" type="submit">Search</button>
            </form>
            {usersError && <div className="admin-inline-error admin-list-error">{usersError}</div>}
            <div className="admin-table-scroll">
              <table className="admin-table">
                <thead><tr><th>Account</th><th>Role</th><th>Status</th><th>Joined</th><th /></tr></thead>
                <tbody>
                  {usersData.items.map((u) => (
                    <tr key={u.id}>
                      <td><strong>{u.displayName}</strong><span className="admin-secondary">{u.email}</span></td>
                      <td>{String(u.roles)}</td>
                      <td><StatusBadge value={u.status} /></td>
                      <td>{fmtDate(u.createdAt)}</td>
                      <td>
                        <button type="button" className="btn btn-outline-primary btn-sm" onClick={() => { setEditingUser(u); setEditStatus(u.status); setEditUserError(''); }}>
                          Manage
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="admin-pagination">
              <span>{usersData.totalCount} total</span>
              <div>
                <button className="btn btn-quiet btn-sm" disabled={!usersData.hasPreviousPage} onClick={() => loadUsers(usersPage - 1)}>Previous</button>
                <button className="btn btn-quiet btn-sm" disabled={!usersData.hasNextPage} onClick={() => loadUsers(usersPage + 1)}>Next</button>
              </div>
            </div>
          </div>
        )}

        {activeTab === 'technicians' && (
          <div className="panel admin-panel">
            <div className="admin-panel-heading"><div><h2>Technician applications</h2></div></div>
            <form className="admin-filters admin-technician-filters" onSubmit={(e) => { e.preventDefault(); loadTechs(1); }}>
              <div className="admin-search">
                <label className="form-label">Search applications</label>
                <input className="form-control" type="search" placeholder="Name or specialization" value={techSearch} onChange={(e) => setTechSearch(e.target.value)} />
              </div>
              <div>
                <label className="form-label">Verification</label>
                <select className="form-select" value={techStatus} onChange={(e) => setTechStatus(e.target.value)}>
                  <option value="Pending">Pending</option><option value="Approved">Approved</option><option value="Rejected">Rejected</option>
                </select>
              </div>
              <button className="btn btn-outline-primary" type="submit">Search</button>
            </form>
            {techsError && <div className="admin-inline-error admin-list-error">{techsError}</div>}
            <div className="admin-table-scroll">
              <table className="admin-table">
                <thead><tr><th>Technician</th><th>Experience</th><th>Documents</th><th>Verification</th><th /></tr></thead>
                <tbody>
                  {techsData.items.map((t) => (
                    <tr key={t.userId}>
                      <td><strong>{t.displayName}</strong><span className="admin-secondary">{t.specialization}</span></td>
                      <td>{t.yearsOfExperience} years</td>
                      <td>{t.documentCount}</td>
                      <td><StatusBadge value={t.status} /></td>
                      <td>
                        <button type="button" className="btn btn-outline-primary btn-sm" onClick={() => openReviewModal(t.userId)}>
                          View application
                        </button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="admin-pagination">
              <span>{techsData.totalCount} total</span>
              <div>
                <button className="btn btn-quiet btn-sm" disabled={!techsData.hasPreviousPage} onClick={() => loadTechs(techsPage - 1)}>Previous</button>
                <button className="btn btn-quiet btn-sm" disabled={!techsData.hasNextPage} onClick={() => loadTechs(techsPage + 1)}>Next</button>
              </div>
            </div>
          </div>
        )}

        {activeTab === 'repairs' && (
          <div className="panel admin-panel">
            <div className="admin-panel-heading">
              <div>
                <h2>Posted repairs</h2>
                <p className="text-muted">Monitor client requests and match unresponded repairs with available skilled technicians.</p>
              </div>
            </div>
            <form className="admin-filters" onSubmit={(e) => { e.preventDefault(); loadRepairs(1); }}>
              <div className="admin-search">
                <label className="form-label">Search repairs</label>
                <input className="form-control" type="search" placeholder="Title, client or location" value={repairSearch} onChange={(e) => setRepairSearch(e.target.value)} />
              </div>
              <div>
                <label className="form-label">Status</label>
                <select className="form-select" value={repairStatus} onChange={(e) => setRepairStatus(e.target.value)}>
                  <option value="">All statuses</option><option value="Open">Open (awaiting response)</option><option value="Booked">Booked</option><option value="Completed">Completed</option><option value="Cancelled">Cancelled</option>
                </select>
              </div>
              <div>
                <label className="form-label">Category</label>
                <select className="form-select" value={repairCategory} onChange={(e) => setRepairCategory(e.target.value)}>
                  <option value="">All categories</option>
                  {categoryOptions.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                </select>
              </div>
              <button className="btn btn-outline-primary" type="submit">Search</button>
            </form>
            {repairsError ? (
              <div className="admin-inline-error admin-list-error" role="alert">
                <span>{repairsError}</span>
                <button className="btn btn-outline-primary btn-sm" type="button" onClick={() => loadRepairs()}>Retry</button>
              </div>
            ) : !repairsData ? (
              <p className="admin-list-state" role="status">Loading posted repairs…</p>
            ) : repairsData.totalCount === 0 ? (
              <p className="admin-list-state" role="status">{repairsData.filtered ? 'No repairs match your filters.' : 'No repairs have been posted yet.'}</p>
            ) : (
              <>
                <div className="admin-table-scroll">
                  <table className="admin-table">
                    <thead><tr><th>Repair request</th><th>Client &amp; location</th><th>Suggested date &amp; time</th><th>Lifecycle stage</th><th /></tr></thead>
                    <tbody>
                      {repairsData.items.map((r) => (
                        <tr key={r.id}>
                          <td>
                            <strong>{r.title}</strong>
                            <span className="admin-secondary">{r.categoryName} · {r.urgency} urgency{r.hasImage ? ' · Photo attached' : ''}</span>
                          </td>
                          <td><strong>{r.clientName}</strong><span className="admin-secondary">{r.serviceLocation}</span></td>
                          <td>
                            {r.preferredDate ? fmtDate(r.preferredDate) : 'Flexible'}
                            {r.preferredTime && <span className="admin-secondary">{String(r.preferredTime).slice(0, 5)}</span>}
                          </td>
                          <td>
                            <StatusBadge value={r.status} />
                            <span className="admin-secondary">
                              {r.lifecycleStage}
                              {r.assignedTechnicianName ? ` · ${r.assignedTechnicianName}` : ''}
                              {r.reviewRating ? ` · ★ ${r.reviewRating}/5` : ''}
                            </span>
                          </td>
                          <td>
                            <button type="button" className="btn btn-outline-primary btn-sm" onClick={() => openRepairModal(r.id)}>
                              View repair
                            </button>
                          </td>
                        </tr>
                      ))}
                    </tbody>
                  </table>
                </div>
                <div className="admin-pagination">
                  <span>{repairsData.totalCount} total</span>
                  <div>
                    <button className="btn btn-quiet btn-sm" disabled={!repairsData.hasPreviousPage} onClick={() => loadRepairs(repairsPage - 1)}>Previous</button>
                    <button className="btn btn-quiet btn-sm" disabled={!repairsData.hasNextPage} onClick={() => loadRepairs(repairsPage + 1)}>Next</button>
                  </div>
                </div>
              </>
            )}
          </div>
        )}

        {activeTab === 'categories' && (
          <div className="panel admin-panel">
            <div className="admin-panel-heading">
              <div><h2>Service categories</h2></div>
              <button className="btn btn-primary btn-sm" type="button" onClick={() => { setCatError(''); setCatModal({ name: '', description: '', isActive: true }); }}>
                <Icon name="plus" /> Add category
              </button>
            </div>
            <form className="admin-filters admin-technician-filters" onSubmit={(e) => { e.preventDefault(); loadCategories(1); }}>
              <div className="admin-search">
                <label className="form-label">Search categories</label>
                <input className="form-control" type="search" placeholder="Name or description" value={catSearch} onChange={(e) => setCatSearch(e.target.value)} />
              </div>
              <div>
                <label className="form-label">Status</label>
                <select className="form-select" value={catStatus} onChange={(e) => setCatStatus(e.target.value)}>
                  <option value="">All statuses</option><option value="true">Active</option><option value="false">Inactive</option>
                </select>
              </div>
              <button className="btn btn-outline-primary" type="submit">Search</button>
            </form>
            {catsError && <div className="admin-inline-error admin-list-error">{catsError}</div>}
            <div className="admin-table-scroll">
              <table className="admin-table admin-category-table">
                <thead><tr><th>Service category</th><th>Status</th><th /></tr></thead>
                <tbody>
                  {catsData.items.map((c) => (
                    <tr key={c.id}>
                      <td><strong>{c.name}</strong><span className="admin-secondary admin-category-description">{c.description || 'No description added.'}</span></td>
                      <td><StatusBadge value={c.isActive ? 'Active' : 'Inactive'} /></td>
                      <td className="admin-row-actions">
                        <button type="button" className="btn btn-outline-primary btn-sm" onClick={() => { setCatError(''); setCatModal({ ...c }); }}>Edit</button>
                        <button type="button" className="btn btn-outline-danger btn-sm" onClick={() => { setDeleteCatError(''); setDeleteCat(c); }}>Delete</button>
                      </td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="admin-pagination">
              <span>{catsData.totalCount} total</span>
              <div>
                <button className="btn btn-quiet btn-sm" disabled={!catsData.hasPreviousPage} onClick={() => loadCategories(catsPage - 1)}>Previous</button>
                <button className="btn btn-quiet btn-sm" disabled={!catsData.hasNextPage} onClick={() => loadCategories(catsPage + 1)}>Next</button>
              </div>
            </div>
          </div>
        )}

        {activeTab === 'activity' && (
          <div className="panel admin-panel">
            <div className="admin-panel-heading">
              <div>
                <h2>Activity log</h2>
                <p className="admin-secondary mb-0">Every sign-in, security change and important action, newest first.</p>
              </div>
            </div>
            <form className="admin-filters admin-technician-filters" onSubmit={(e) => { e.preventDefault(); loadLogs(1); }}>
              <div className="admin-search">
                <label className="form-label" htmlFor="log-search">Search</label>
                <input id="log-search" className="form-control" type="search" placeholder="User, email, details or IP" value={logSearch} onChange={(e) => setLogSearch(e.target.value)} />
              </div>
              <div>
                <label className="form-label" htmlFor="log-action">Action</label>
                <select id="log-action" className="form-select" value={logAction} onChange={(e) => setLogAction(e.target.value)}>
                  <option value="">All actions</option>
                  {logActions.map((a) => <option key={a} value={a}>{actionLabel(a)}</option>)}
                </select>
              </div>
              <button className="btn btn-outline-primary" type="submit">Search</button>
            </form>
            {logsError && <div className="admin-inline-error admin-list-error">{logsError}</div>}
            <div className="admin-table-scroll">
              <table className="admin-table">
                <thead><tr><th>Time</th><th>User</th><th>Action</th><th>Record</th><th>Details</th><th>IP address</th></tr></thead>
                <tbody>
                  {logsData.items.length === 0 && (
                    <tr><td colSpan={6} className="admin-secondary">No activity recorded yet.</td></tr>
                  )}
                  {logsData.items.map((l) => (
                    <tr key={l.id}>
                      <td className="text-nowrap">{fmtDateTime(l.createdAt)}</td>
                      <td>{l.userName ? <><strong>{l.userName}</strong><span className="admin-secondary">{l.userEmail}</span></> : <span className="admin-secondary">Not signed in</span>}</td>
                      <td><strong>{actionLabel(l.action)}</strong></td>
                      <td>{l.entityType ? `${l.entityType}${l.entityId ? ` #${l.entityId}` : ''}` : '—'}</td>
                      <td>{l.details || '—'}</td>
                      <td className="text-nowrap">{l.ipAddress || '—'}</td>
                    </tr>
                  ))}
                </tbody>
              </table>
            </div>
            <div className="admin-pagination">
              <span>{logsData.totalCount} total</span>
              <div>
                <button className="btn btn-quiet btn-sm" disabled={!logsData.hasPreviousPage} onClick={() => loadLogs(logsPage - 1)}>Previous</button>
                <button className="btn btn-quiet btn-sm" disabled={!logsData.hasNextPage} onClick={() => loadLogs(logsPage + 1)}>Next</button>
              </div>
            </div>
          </div>
        )}
      </div>

      {reviewTech && (
        <Dialog
          title="Review technician"
          size="wide"
          onClose={() => setReviewTech(null)}
          busy={busy}
          error={reviewTech.loadError || reviewError}
          footer={reviewTech.displayName && (rejecting ? <>
            <button className="btn btn-quiet" disabled={busy} onClick={() => { setRejecting(false); setReviewError(''); }}>Keep reviewing</button>
            <button className="btn btn-danger" type="submit" form="reject-application" disabled={busy}>Confirm rejection</button>
          </> : <>
            <button className="btn btn-outline-danger" disabled={busy} onClick={() => setRejecting(true)}>Reject</button>
            <button className="btn btn-primary" disabled={busy || (!reviewTech.pendingCategories?.length && reviewTech.status === 'Approved')} onClick={() => handleTechDecision(true)}>
              {reviewTech.pendingCategories?.length ? 'Approve requested categories' : 'Approve technician'}
            </button>
          </>)}
        >
          {reviewTech.loading && <p role="status">Loading application…</p>}
          {reviewTech.displayName && <>
            <div className="admin-profile-header">
              <div><h3>{reviewTech.displayName}</h3><p className="text-muted">{reviewTech.specialization}</p></div>
              <StatusBadge value={reviewTech.status} />
            </div>
            <dl className="profile-details mt-0 mb-3">
              <div><dt>Email</dt><dd>{reviewTech.email}</dd></div>
              <div><dt>Phone</dt><dd>{reviewTech.phoneNumber || '—'}</dd></div>
              <div><dt>Experience</dt><dd>{reviewTech.yearsOfExperience} years</dd></div>
              <div><dt>Address</dt><dd>{reviewTech.address || '—'}</dd></div>
              <div><dt>{reviewTech.status === 'Approved' ? 'Approved categories' : 'Service categories'}</dt><dd>{(reviewTech.categories || []).join(', ') || 'None yet'}</dd></div>
              {reviewTech.pendingCategories?.length > 0 && (
                <div><dt>Pending categories</dt><dd>{reviewTech.pendingCategories.map((c) => c.name).join(', ')}</dd></div>
              )}
              {reviewTech.rejectionReason && <div><dt>Reason for rejection</dt><dd>{reviewTech.rejectionReason}</dd></div>}
            </dl>
            {reviewTech.bio && <p className="admin-review-bio">{reviewTech.bio}</p>}
            {reviewTech.documents?.length > 0 && (
              <ul className="admin-document-list">
                {reviewTech.documents.map((d) => (
                  <li key={d.id}>
                    <a href={d.downloadUrl} target="_blank" rel="noreferrer">{d.fileName}</a>
                    <small>{fmtDate(d.uploadedAt)}</small>
                  </li>
                ))}
              </ul>
            )}
            {rejecting && (
              <form id="reject-application" className="admin-reject-form" onSubmit={e => { e.preventDefault(); handleTechDecision(false); }}>
                <label className="form-label" htmlFor="reject-reason">Reason for rejection *</label>
                <textarea id="reject-reason" className="form-control" rows={3} required maxLength={2000} autoFocus value={rejectReason} onChange={e => setRejectReason(e.target.value)} />
              </form>
            )}
          </>}
        </Dialog>
      )}

      {repairDetail && (
        <Dialog title="Repair details" size="repair" onClose={() => setRepairDetail(null)} busy={busy} error={repairDetail.loadError || repairDetailError}
          footer={<button className="btn btn-quiet" disabled={busy} onClick={() => setRepairDetail(null)}>Done</button>}
        >
          {repairDetail.loading && <p role="status">Loading repair…</p>}
          {repairDetail.title && <>
            <h3 className="mb-1">{repairDetail.title}</h3>
            <p className="text-muted mb-3">{repairDetail.categoryName} · {repairDetail.urgency} urgency · <strong>{repairDetail.lifecycleStage || repairDetail.status}</strong></p>
            <dl className="profile-details mt-0 mb-3">
              <div><dt>Client</dt><dd>{repairDetail.clientName} ({repairDetail.clientEmail}{repairDetail.clientPhone ? ` · ${repairDetail.clientPhone}` : ''})</dd></div>
              <div><dt>Location</dt><dd>{repairDetail.serviceLocation}</dd></div>
              <div>
                <dt>Suggested date &amp; time</dt>
                <dd>
                  {repairDetail.preferredDate ? fmtDate(repairDetail.preferredDate) : 'Flexible'}
                  {repairDetail.preferredTime ? ` at ${String(repairDetail.preferredTime).slice(0, 5)}` : ''}
                </dd>
              </div>
            </dl>
            <p className="admin-review-bio mb-3">{repairDetail.description}</p>
            {repairDetail.imageUrl && (
              <div className="mb-3">
                <h4 className="admin-section-title mt-0">Client photo</h4>
                <a href={repairDetail.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                  <img src={repairDetail.imageUrl} alt={repairDetail.title} className="repair-thumb" />
                </a>
              </div>
            )}

            {repairDetail.lifecycleTimeline?.length > 0 && (
              <details className="repair-timeline">
                <summary>Repair timeline</summary>
                <ul className="admin-document-list mb-3">
                  {repairDetail.lifecycleTimeline.map((step, i) => (
                    <li key={i}>
                      <div>
                        <span className={`status-badge me-2 ${step.isDone ? 'success' : 'neutral'}`}>
                          {step.isDone ? 'Done' : 'Pending'}
                        </span>
                        <strong>{step.title}</strong>
                        {step.details && <span className="admin-secondary">{step.details}</span>}
                      </div>
                      <small>{step.timestamp ? fmtDateTime(step.timestamp) : '—'}</small>
                    </li>
                  ))}
                </ul>
              </details>
            )}

            {repairDetail.review && (
              <div className="panel p-3 mb-3 bg-light">
                <strong>Client feedback: {'★'.repeat(repairDetail.review.rating)}{'☆'.repeat(5 - repairDetail.review.rating)} ({repairDetail.review.rating}/5)</strong>
                {repairDetail.review.comment && <p className="mb-1">{repairDetail.review.comment}</p>}
                <small className="text-muted">Submitted {fmtDateTime(repairDetail.review.createdAt)}</small>
              </div>
            )}

            <h4 className="admin-section-title">Matching technicians</h4>
            {!repairDetail.matchingTechnicians?.length && <p className="text-muted">No technicians available for this repair.</p>}
            <div className="d-grid gap-2 mt-2">
              {(repairDetail.matchingTechnicians || []).map((t) => (
                <div key={t.userId} className="panel p-3">
                  <div className="d-flex flex-wrap justify-content-between align-items-start gap-2">
                    <div className="d-flex align-items-center gap-2">
                      {t.profilePhotoUrl && (
                        <img src={t.profilePhotoUrl} alt={t.displayName} className="rounded-circle border" style={{ width: 40, height: 40, objectFit: 'cover' }} />
                      )}
                      <div>
                        <strong>{t.displayName} ({t.specialization} · {t.yearsOfExperience} yrs)</strong>
                        <span className="admin-secondary">
                          Skills: {(t.approvedCategories || []).join(', ') || 'None'} · Location: {t.address || 'Not listed'} · Active jobs: {t.activeBookingCount ?? 0}
                        </span>
                      </div>
                    </div>
                    <div className="d-flex flex-wrap gap-1 align-items-center">
                      <span className={`status-badge ${t.matchesSkill ? 'success' : 'neutral'}`}>
                        {t.matchesSkill ? `Matches ${repairDetail.categoryName}` : `Missing ${repairDetail.categoryName}`}
                      </span>
                      <span className={`status-badge ${t.isRecommended ? 'success' : 'warning'}`}>
                        {t.availabilitySummary}
                      </span>
                    </div>
                  </div>
                  {repairDetail.status === 'Open' && t.matchesSkill && !t.isCurrentlyWorking && (
                    <div className="d-flex flex-wrap gap-2 align-items-center mt-2 pt-2 border-top">
                      <input
                        type="text"
                        className="form-control form-control-sm"
                        style={{ maxWidth: 320, minHeight: 36 }}
                        maxLength={1000}
                        aria-label={`Invitation note for ${t.displayName}`}
                        placeholder="Optional note"
                        value={assignNotes[t.userId] || ''}
                        onChange={(e) => setAssignNotes({ ...assignNotes, [t.userId]: e.target.value })}
                      />
                      <button
                        type="button"
                        className="btn btn-primary btn-sm"
                        disabled={busy}
                        onClick={() => handleAssignTech(repairDetail.id, t.userId, repairDetail.preferredDate)}
                      >
                        {t.hasDeclinedThisRequest ? 'Invite again' : 'Invite technician'}
                      </button>
                    </div>
                  )}
                  {invitedTechnicianId === t.userId && (
                    <p className="text-success mt-2 mb-0" role="status">Invitation sent to {t.displayName}.</p>
                  )}
                </div>
              ))}
            </div>
          </>}
        </Dialog>
      )}

      {showCreateUser && (
        <Dialog
          title="Create user"
          onClose={() => setShowCreateUser(false)}
          busy={busy}
          error={createUserError}
          footer={<>
            <button className="btn btn-quiet" disabled={busy} onClick={() => setShowCreateUser(false)}>Cancel</button>
            <button className="btn btn-primary" type="submit" form="create-user" disabled={busy}>Create user</button>
          </>}
        >
          <form id="create-user" className="admin-create-form" onSubmit={handleCreateUser}>
            <div className="admin-full-field">
              <label className="form-label" htmlFor="new-username">Username *</label>
              <input id="new-username" className="form-control" required maxLength={100} value={newUser.displayName} onChange={e => setNewUser({ ...newUser, displayName: e.target.value })} />
            </div>
            <div>
              <label className="form-label" htmlFor="new-phone">Phone</label>
              <input id="new-phone" className="form-control" type="tel" maxLength={20} value={newUser.phoneNumber} onChange={e => setNewUser({ ...newUser, phoneNumber: e.target.value })} />
            </div>
            <div>
              <label className="form-label" htmlFor="new-dob">Date of birth</label>
              <input id="new-dob" className="form-control" type="date" max={yesterdayIso} value={newUser.dateOfBirth} onChange={e => setNewUser({ ...newUser, dateOfBirth: e.target.value })} />
            </div>
            <div className="admin-full-field">
              <label className="form-label" htmlFor="new-email">Email *</label>
              <input id="new-email" className="form-control" type="email" required maxLength={256} value={newUser.email} onChange={e => setNewUser({ ...newUser, email: e.target.value })} />
            </div>
            <div className="admin-full-field">
              <label className="form-label" htmlFor="new-password">Password *</label>
              <input id="new-password" className="form-control" type="password" autoComplete="new-password" required minLength={8} maxLength={128} value={newUser.password} onChange={e => setNewUser({ ...newUser, password: e.target.value })} />
            </div>
          </form>
        </Dialog>
      )}

      {editingUser && (
        <Dialog
          title="Manage account"
          onClose={() => setEditingUser(null)}
          busy={busy}
          error={editUserError}
          footer={<>
            <button className="btn btn-quiet" disabled={busy} onClick={() => setEditingUser(null)}>Cancel</button>
            <button className="btn btn-primary" type="submit" form="manage-account" disabled={busy}>Save status</button>
          </>}
        >
          <p><strong>{editingUser.displayName}</strong><br />{editingUser.email}</p>
          <form id="manage-account" onSubmit={handleUpdateUserStatus}>
            <label className="form-label" htmlFor="edit-status">Account status</label>
            <select id="edit-status" className="form-select" value={editStatus} onChange={e => setEditStatus(e.target.value)}>
              <option value="Active">Active</option><option value="Inactive">Inactive</option>
            </select>
          </form>
        </Dialog>
      )}

      {catModal && (
        <Dialog
          title={catModal.id ? 'Edit service category' : 'Add service category'}
          onClose={() => setCatModal(null)}
          busy={busy}
          error={catError}
          footer={<>
            <button className="btn btn-quiet" disabled={busy} onClick={() => setCatModal(null)}>Cancel</button>
            <button className="btn btn-primary" type="submit" form="service-category" disabled={busy}>{catModal.id ? 'Save changes' : 'Add category'}</button>
          </>}
        >
          <form id="service-category" className="admin-category-form" onSubmit={handleSaveCategory}>
            <div>
              <label className="form-label" htmlFor="category-name">Category name *</label>
              <input id="category-name" className="form-control" required maxLength={100} value={catModal.name} onChange={e => setCatModal({ ...catModal, name: e.target.value })} />
            </div>
            <div>
              <label className="form-label" htmlFor="category-description">Description</label>
              <textarea id="category-description" className="form-control" rows={3} maxLength={1000} value={catModal.description || ''} onChange={e => setCatModal({ ...catModal, description: e.target.value })} />
            </div>
            <label className="form-check d-flex align-items-center gap-2 mb-0">
              <input className="form-check-input mt-0" type="checkbox" checked={catModal.isActive} onChange={e => setCatModal({ ...catModal, isActive: e.target.checked })} />
              <span>Active category</span>
            </label>
          </form>
        </Dialog>
      )}

      {deleteCat && (
        <Dialog
          title="Delete service category?"
          onClose={() => setDeleteCat(null)}
          busy={busy}
          error={deleteCatError}
          footer={<>
            <button className="btn btn-quiet" disabled={busy} onClick={() => setDeleteCat(null)}>Cancel</button>
            <button className="btn btn-danger" disabled={busy} onClick={handleDeleteCategory}>Delete category</button>
          </>}
        >
          <p>Permanently delete <strong>{deleteCat.name}</strong>?</p>
        </Dialog>
      )}
    </section>
  );
}
