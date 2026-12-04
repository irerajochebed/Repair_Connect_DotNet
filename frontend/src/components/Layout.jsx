import { useEffect, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { hasRole, useAuth } from '../context/AuthContext';
import Icon from './Icon';

export default function Layout({ children, workspace = false, pageSurface = false }) {
  const { user, logout, toastMessage, clearToast } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();
  const [showProfile, setShowProfile] = useState(false);
  const [showPrivacy, setShowPrivacy] = useState(false);
  const [menuOpen, setMenuOpen] = useState(false);
  const [accountDropdownOpen, setAccountDropdownOpen] = useState(false);

  const isAdmin = hasRole(user, 'Admin');
  const backoffice = workspace && isAdmin;
  const surface = workspace || pageSurface;

  useEffect(() => {
    document.body.classList.toggle('backoffice-page', backoffice);
    return () => document.body.classList.remove('backoffice-page');
  }, [backoffice]);

  const handleLogout = async () => {
    setAccountDropdownOpen(false);
    setShowProfile(false);
    try {
      await logout();
      navigate('/account');
    } catch (err) {
      alert(err.message);
    }
  };

  return (
    <div className={`d-flex flex-column min-vh-100 ${backoffice ? 'backoffice-page' : workspace ? 'member-workspace-page' : ''}`}>
      <a className="skip-link" href="#main-content">Skip to content</a>

      <header className="site-header">
        <nav className={`navbar navbar-expand-lg container ${backoffice ? 'admin-navbar-container' : ''}`} aria-label="Main navigation">
          <Link className="brand" to="/">
            Repair<span className="brand-accent">Connect</span>
          </Link>

          <button
            className="navbar-toggler"
            type="button"
            onClick={() => setMenuOpen((o) => !o)}
            aria-expanded={menuOpen}
            aria-label="Toggle navigation"
          >
            <Icon name="menu" />
          </button>

          <div className={`collapse navbar-collapse ${menuOpen ? 'show' : ''}`} id="main-nav">
            <div className="navbar-nav mx-auto">
              <Link
                className={`nav-link ${location.pathname === '/' ? 'active' : ''}`}
                to="/"
                onClick={() => setMenuOpen(false)}
              >
                Home
              </Link>
              <Link
                className={`nav-link ${location.pathname === '/explore' ? 'active' : ''}`}
                to="/explore"
                onClick={() => setMenuOpen(false)}
              >
                Find help
              </Link>
              <Link
                className={`nav-link ${workspace ? 'active' : ''}`}
                to="/dashboard"
                onClick={() => setMenuOpen(false)}
              >
                My workspace
              </Link>
            </div>

            <div className="nav-actions d-flex align-items-center gap-2">
              {user ? (
                <>
                  <button
                    className="btn btn-outline-primary nav-profile-button"
                    type="button"
                    onClick={() => setShowProfile(true)}
                  >
                    <Icon name="user" /> My profile
                  </button>
                  <div className="dropdown">
                    <button
                      className="btn btn-primary dropdown-toggle"
                      type="button"
                      onClick={() => setAccountDropdownOpen((o) => !o)}
                      aria-expanded={accountDropdownOpen}
                    >
                      <Icon name="user" /> Account
                    </button>
                    {accountDropdownOpen && (
                      <ul className="dropdown-menu dropdown-menu-end show" style={{ right: 0 }}>
                        <li>
                          <Link
                            className="dropdown-item"
                            to="/dashboard"
                            onClick={() => setAccountDropdownOpen(false)}
                          >
                            My account
                          </Link>
                        </li>
                        {!isAdmin && (
                          <li>
                            <Link
                              className="dropdown-item"
                              to="/dashboard?panel=technician"
                              onClick={() => setAccountDropdownOpen(false)}
                            >
                              Technician application
                            </Link>
                          </li>
                        )}
                        <li>
                          <button className="dropdown-item" type="button" onClick={handleLogout}>
                            Sign out
                          </button>
                        </li>
                      </ul>
                    )}
                  </div>
                </>
              ) : (
                <Link
                  className={`btn ${location.pathname === '/account' ? 'btn-outline-primary' : 'btn-primary'}`}
                  to="/account"
                >
                  <Icon name="user" /> Sign in
                </Link>
              )}
            </div>
          </div>
        </nav>
      </header>

      <main id="main-content" className={surface ? 'page-surface' : undefined} tabIndex={-1}>
        {children}
      </main>

      {backoffice ? (
        <footer className="backoffice-footer">
          <span>© {new Date().getFullYear()} RepairConnect</span>
          <button type="button" onClick={() => setShowPrivacy(true)}>Privacy</button>
        </footer>
      ) : (
        <footer className="site-footer">
          <div className="container footer-main">
            <Link className="brand footer-brand" to="/">
              Repair<span className="brand-accent">Connect</span>
            </Link>
            <div className="footer-links">
              <Link to="/explore">Find help</Link>
              <Link to={user ? '/dashboard?panel=technician' : '/account?mode=register&returnUrl=/dashboard?panel=technician'}>
                For technicians
              </Link>
              <button type="button" onClick={() => setShowPrivacy(true)}>Privacy</button>
            </div>
          </div>
          <div className="container footer-bottom">
            <span>© {new Date().getFullYear()} RepairConnect</span>
          </div>
        </footer>
      )}

      {/* Profile Modal */}
      {showProfile && user && (
        <div className="modal fade show d-block" style={{ backgroundColor: 'rgba(0,0,0,0.45)' }} tabIndex={-1}>
          <div className="modal-dialog modal-dialog-centered">
            <div className="modal-content">
              <div className="modal-header">
                <h2 className="modal-title">My account</h2>
                <button className="btn-close" type="button" onClick={() => setShowProfile(false)} aria-label="Close" />
              </div>
              <div className="modal-body">
                <dl className="profile-details mt-0">
                  <div><dt>Name</dt><dd>{user.displayName}</dd></div>
                  <div><dt>Email</dt><dd>{user.email}</dd></div>
                  <div><dt>Phone</dt><dd>{user.phoneNumber || 'Not provided'}</dd></div>
                  <div><dt>Roles</dt><dd>{String(user.roles)}</dd></div>
                  <div><dt>Status</dt><dd>{user.status}</dd></div>
                </dl>
                <p className="field-hint mt-3">Contact your administrator if your account details need to change.</p>
              </div>
              <div className="modal-footer">
                <button className="btn btn-outline-primary" type="button" onClick={handleLogout}>Sign out</button>
                <button className="btn btn-primary" type="button" onClick={() => setShowProfile(false)}>Done</button>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* Privacy Modal */}
      {showPrivacy && (
        <div className="modal fade show d-block" style={{ backgroundColor: 'rgba(0,0,0,0.45)' }} tabIndex={-1}>
          <div className="modal-dialog modal-dialog-centered modal-dialog-scrollable modal-lg">
            <div className="modal-content">
              <div className="modal-header">
                <h2 className="modal-title">Your information</h2>
                <button type="button" className="btn-close" onClick={() => setShowPrivacy(false)} aria-label="Close" />
              </div>
              <div className="modal-body privacy-content">
                <h2>Your account information</h2>
                <p>RepairConnect stores account details in its database. Administrators can view account details, manage account status, and review technician applications according to their permissions.</p>
                <h2>Signing in</h2>
                <p>Passwords are stored as hashes. Signing in creates a protected session cookie that JavaScript cannot read. Sign out on shared devices.</p>
                <h2>Available services</h2>
                <p>Sign-up creates a Client account. Clients can apply to become technicians using that same account and upload a supporting document. Approval adds Technician access while keeping Client access.</p>
              </div>
            </div>
          </div>
        </div>
      )}

      {/* Toast Notification */}
      {toastMessage && (
        <div className="toast-container position-fixed bottom-0 end-0 p-3">
          <div className="toast show" role="status" aria-live="polite">
            <div className="d-flex">
              <div className="toast-body">{toastMessage}</div>
              <button type="button" className="btn-close me-2 m-auto" onClick={clearToast} aria-label="Close" />
            </div>
          </div>
        </div>
      )}
    </div>
  );
}

