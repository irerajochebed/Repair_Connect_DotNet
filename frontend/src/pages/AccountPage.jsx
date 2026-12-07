import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import Icon from '../components/Icon';
import Layout from '../components/Layout';
import { useAuth } from '../context/AuthContext';

export default function AccountPage() {
  const { user, login, verifyTwoFactor, register } = useAuth();
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();

  const initialMode = ['access', 'register'].includes(searchParams.get('mode')) ? 'signup' : 'signin';
  const [tab, setTab] = useState(initialMode);

  const returnUrl = searchParams.get('returnUrl') || '/dashboard';
  const destination = returnUrl.startsWith('/') && !returnUrl.toLowerCase().startsWith('/account') ? returnUrl : '/dashboard';

  // Sign in state
  const [loginEmail, setLoginEmail] = useState('');
  const [loginPassword, setLoginPassword] = useState('');
  const [showLoginPwd, setShowLoginPwd] = useState(false);
  const [rememberMe, setRememberMe] = useState(false);
  const [loginError, setLoginError] = useState('');

  // Two-factor step (shown after a correct password when 2FA is on)
  const [twoFactorEmail, setTwoFactorEmail] = useState('');
  const [twoFactorCode, setTwoFactorCode] = useState('');
  const [twoFactorError, setTwoFactorError] = useState('');

  // Sign up state
  const [displayName, setDisplayName] = useState('');
  const [regEmail, setRegEmail] = useState('');
  const [regPassword, setRegPassword] = useState('');
  const [confirmPassword, setConfirmPassword] = useState('');
  const [showRegPwd, setShowRegPwd] = useState(false);
  const [showConfirmPwd, setShowConfirmPwd] = useState(false);
  const [phoneNumber, setPhoneNumber] = useState('');
  const [dateOfBirth, setDateOfBirth] = useState('');
  const [regError, setRegError] = useState('');
  const [busy, setBusy] = useState(false);

  const yesterdayIso = new Date(Date.now() - 86400000).toISOString().split('T')[0];

  useEffect(() => {
    if (user) {
      navigate(destination, { replace: true });
    }
  }, [user, destination, navigate]);

  const handleLogin = async (e) => {
    e.preventDefault();
    setLoginError('');
    setBusy(true);
    try {
      const result = await login({ email: loginEmail.trim(), password: loginPassword, rememberMe });
      if (result?.requiresTwoFactor) {
        setLoginPassword('');
        setTwoFactorCode('');
        setTwoFactorError('');
        setTwoFactorEmail(result.email || loginEmail.trim());
        return;
      }
      navigate(destination, { replace: true });
    } catch (err) {
      setLoginError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleTwoFactor = async (e) => {
    e.preventDefault();
    setTwoFactorError('');
    setBusy(true);
    try {
      await verifyTwoFactor(twoFactorCode.trim());
      navigate(destination, { replace: true });
    } catch (err) {
      if (err.status === 401) {
        // The 5-minute window ran out or there were too many wrong codes: start again.
        setTwoFactorEmail('');
        setLoginError(err.message);
      } else {
        setTwoFactorError(err.message);
      }
    } finally {
      setBusy(false);
    }
  };

  const backToSignIn = () => {
    setTwoFactorEmail('');
    setTwoFactorCode('');
    setTwoFactorError('');
  };

  const handleRegister = async (e) => {
    e.preventDefault();
    setRegError('');
    if (regPassword !== confirmPassword) {
      setRegError('Passwords must match.');
      return;
    }
    setBusy(true);
    try {
      await register({
        displayName: displayName.trim(),
        email: regEmail.trim(),
        phoneNumber: phoneNumber.trim() || null,
        dateOfBirth: dateOfBirth || null,
        password: regPassword,
      });
      navigate(destination, { replace: true });
    } catch (err) {
      setRegError(err.message);
    } finally {
      setBusy(false);
    }
  };

  return (
    <Layout>
      <section className="auth-section container">
        <div className="row align-items-center g-5">
          <div className="col-lg-6 auth-story">
            <span className="eyebrow">ONE ACCOUNT. EVERYDAY HELP.</span>
            <h1>A little less hassle.<br />A lot more sorted.</h1>
            <p>Find help for your home or put your repair skills to work. Your account brings it together.</p>
            <div className="auth-benefits">
              <div><Icon name="user" /> Your account, in one place</div>
              <div><Icon name="users" /> Clear roles and permissions</div>
              <div><Icon name="shield" /> Clear access for clients and technicians</div>
            </div>
          </div>

          <div className="col-lg-6">
            {twoFactorEmail ? (
            <div className="panel auth-card two-factor-card">
              <button className="two-factor-back" type="button" onClick={backToSignIn}>
                <span aria-hidden="true">←</span> Back to sign in
              </button>
              <div className="two-factor-heading">
                <span className="two-factor-icon"><Icon name="shield" /></span>
                <div>
                  <h2>Two-factor authentication</h2>
                  <p>
                    Enter the 6-digit code from your authenticator app for <strong>{twoFactorEmail}</strong> (or a
                    backup recovery code).
                  </p>
                </div>
              </div>
              <form onSubmit={handleTwoFactor}>
                {twoFactorError && <div className="form-error mb-3" role="alert">{twoFactorError}</div>}
                <label className="form-label" htmlFor="two-factor-code">Authenticator or recovery code</label>
                <input
                  className="form-control two-factor-input"
                  id="two-factor-code"
                  inputMode="text"
                  autoComplete="one-time-code"
                  autoFocus
                  required
                  maxLength={32}
                  placeholder="000000 or XXXXX-XXXXX"
                  value={twoFactorCode}
                  onChange={(e) => setTwoFactorCode(e.target.value)}
                />
                <button className="btn btn-primary w-100 mt-3" type="submit" disabled={busy || !twoFactorCode.trim()}>
                  {busy ? 'Verifying…' : 'Verify & sign in'}
                </button>
                <p className="form-footnote">The code changes every 30 seconds. Lost your phone? Use one of your recovery codes.</p>
              </form>
            </div>
            ) : (
            <div className="panel auth-card">
              <div className="account-tabs" role="tablist" aria-label="Account access">
                <button
                  type="button"
                  role="tab"
                  className={tab === 'signin' ? 'active' : ''}
                  aria-selected={tab === 'signin'}
                  onClick={() => { setTab('signin'); setLoginError(''); }}
                >
                  Sign in
                </button>
                <button
                  type="button"
                  role="tab"
                  className={tab === 'signup' ? 'active' : ''}
                  aria-selected={tab === 'signup'}
                  onClick={() => { setTab('signup'); setRegError(''); }}
                >
                  Sign up
                </button>
              </div>

              {tab === 'signin' ? (
                <div>
                  <h2>Good to have you back.</h2>
                  <p className="account-intro">Sign in with your existing account.</p>
                  <form onSubmit={handleLogin}>
                    {loginError && <div className="form-error mb-3" role="alert">{loginError}</div>}
                    <div className="mb-3">
                      <label className="form-label" htmlFor="login-email">Email address</label>
                      <input
                        className="form-control"
                        id="login-email"
                        type="email"
                        placeholder="Email"
                        required
                        maxLength={256}
                        value={loginEmail}
                        onChange={(e) => setLoginEmail(e.target.value)}
                      />
                    </div>
                    <div className="mb-3">
                      <label className="form-label" htmlFor="login-password">Password</label>
                      <div className="password-field">
                        <input
                          className="form-control"
                          id="login-password"
                          type={showLoginPwd ? 'text' : 'password'}
                          placeholder="Password"
                          required
                          maxLength={128}
                          value={loginPassword}
                          onChange={(e) => setLoginPassword(e.target.value)}
                        />
                        <button
                          type="button"
                          className="password-toggle"
                          onClick={() => setShowLoginPwd((s) => !s)}
                        >
                          {showLoginPwd ? 'Hide' : 'Show'}
                        </button>
                      </div>
                    </div>
                    <label className="form-check d-flex align-items-center gap-2 mb-3">
                      <input
                        className="form-check-input mt-0"
                        type="checkbox"
                        checked={rememberMe}
                        onChange={(e) => setRememberMe(e.target.checked)}
                      />
                      <span>Keep me signed in on this device</span>
                    </label>
                    <button className="btn btn-primary w-100 mt-2" type="submit" disabled={busy}>
                      {busy ? 'Signing in…' : 'Sign in'}
                    </button>
                    <p className="form-footnote">Use your own account on a trusted device.</p>
                  </form>
                  <p className="auth-switch">
                    New here?{' '}
                    <button className="text-button" type="button" onClick={() => setTab('signup')}>Sign up</button>
                  </p>
                </div>
              ) : (
                <div>
                  <h2>Create your account</h2>
                  <p className="account-intro">You can apply to become a technician after signing up.</p>
                  <form className="signup-form" onSubmit={handleRegister}>
                    {regError && <div className="form-error signup-full" role="alert">{regError}</div>}
                    <div>
                      <label className="form-label" htmlFor="register-name">Username *</label>
                      <input
                        className="form-control"
                        id="register-name"
                        required
                        maxLength={100}
                        placeholder="Username"
                        value={displayName}
                        onChange={(e) => setDisplayName(e.target.value)}
                      />
                    </div>
                    <div>
                      <label className="form-label" htmlFor="register-email">Email address *</label>
                      <input
                        className="form-control"
                        id="register-email"
                        type="email"
                        required
                        maxLength={256}
                        placeholder="Email"
                        value={regEmail}
                        onChange={(e) => setRegEmail(e.target.value)}
                      />
                    </div>
                    <div>
                      <label className="form-label" htmlFor="register-password">Password *</label>
                      <div className="password-field">
                        <input
                          className="form-control"
                          id="register-password"
                          type={showRegPwd ? 'text' : 'password'}
                          placeholder="Password"
                          required
                          minLength={8}
                          maxLength={128}
                          value={regPassword}
                          onChange={(e) => setRegPassword(e.target.value)}
                        />
                        <button type="button" className="password-toggle" onClick={() => setShowRegPwd((s) => !s)}>
                          {showRegPwd ? 'Hide' : 'Show'}
                        </button>
                      </div>
                      <div className="field-hint">At least 8 characters.</div>
                    </div>
                    <div>
                      <label className="form-label" htmlFor="confirm-password">Confirm password *</label>
                      <div className="password-field">
                        <input
                          className="form-control"
                          id="confirm-password"
                          type={showConfirmPwd ? 'text' : 'password'}
                          placeholder="Confirm password"
                          required
                          minLength={8}
                          maxLength={128}
                          value={confirmPassword}
                          onChange={(e) => setConfirmPassword(e.target.value)}
                        />
                        <button type="button" className="password-toggle" onClick={() => setShowConfirmPwd((s) => !s)}>
                          {showConfirmPwd ? 'Hide' : 'Show'}
                        </button>
                      </div>
                    </div>
                    <div>
                      <label className="form-label" htmlFor="register-phone">Phone <span className="optional">(optional)</span></label>
                      <input
                        className="form-control"
                        id="register-phone"
                        type="tel"
                        maxLength={20}
                        placeholder="Phone"
                        value={phoneNumber}
                        onChange={(e) => setPhoneNumber(e.target.value)}
                      />
                    </div>
                    <div>
                      <label className="form-label" htmlFor="register-dob">Date of birth <span className="optional">(optional)</span></label>
                      <input
                        className="form-control"
                        id="register-dob"
                        type="date"
                        max={yesterdayIso}
                        value={dateOfBirth}
                        onChange={(e) => setDateOfBirth(e.target.value)}
                      />
                    </div>
                    <button className="btn btn-primary w-100 signup-full" type="submit" disabled={busy}>
                      {busy ? 'Creating account…' : 'Create account'}
                    </button>
                  </form>
                  <div className="signup-links">
                    <button className="text-button" type="button" onClick={() => setTab('signin')}>Sign in instead</button>
                  </div>
                </div>
              )}
            </div>
            )}
          </div>
        </div>
      </section>
    </Layout>
  );
}

