import { useCallback, useEffect, useState } from 'react';
import { useNavigate } from 'react-router-dom';
import { QRCodeSVG } from 'qrcode.react';
import { api } from '../api/apiClient';
import Icon from '../components/Icon';
import Layout from '../components/Layout';
import { useAuth } from '../context/AuthContext';

// Lets any signed-in user turn on two-factor authentication with an authenticator app
// (Google Authenticator, Microsoft Authenticator, Authy…).
export default function SecurityPage() {
  const { user, loading, refreshUser, showToast } = useAuth();
  const navigate = useNavigate();

  const [status, setStatus] = useState(null); // { enabled, recoveryCodesLeft }
  const [setup, setSetup] = useState(null); // { sharedKey, authenticatorUri }
  const [code, setCode] = useState('');
  const [recoveryCodes, setRecoveryCodes] = useState(null);
  const [passwordAction, setPasswordAction] = useState(null); // 'disable' | 'codes'
  const [password, setPassword] = useState('');
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  useEffect(() => {
    if (!loading && !user) navigate('/account?returnUrl=/security', { replace: true });
  }, [loading, user, navigate]);

  const loadStatus = useCallback(async () => {
    try {
      setStatus(await api.get('/api/auth/2fa'));
    } catch (err) {
      setError(err.message);
    }
  }, []);

  useEffect(() => {
    if (user) loadStatus();
  }, [user, loadStatus]);

  const run = async (action) => {
    setError('');
    setBusy(true);
    try {
      await action();
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const startSetup = () => run(async () => {
    setCode('');
    setSetup(await api.post('/api/auth/2fa/setup'));
  });

  const confirmSetup = (e) => {
    e.preventDefault();
    run(async () => {
      const result = await api.post('/api/auth/2fa/enable', { code: code.trim() });
      setSetup(null);
      setCode('');
      setRecoveryCodes(result.recoveryCodes);
      await Promise.all([loadStatus(), refreshUser()]);
      showToast('Two-factor authentication is on.');
    });
  };

  const submitPassword = (e) => {
    e.preventDefault();
    run(async () => {
      if (passwordAction === 'disable') {
        await api.post('/api/auth/2fa/disable', { password });
        setRecoveryCodes(null);
        showToast('Two-factor authentication is off.');
      } else {
        const result = await api.post('/api/auth/2fa/recovery-codes', { password });
        setRecoveryCodes(result.recoveryCodes);
      }
      setPassword('');
      setPasswordAction(null);
      await Promise.all([loadStatus(), refreshUser()]);
    });
  };

  const copyCodes = async () => {
    try {
      await navigator.clipboard.writeText(recoveryCodes.join('\n'));
      showToast('Recovery codes copied.');
    } catch {
      showToast('Could not copy. Select the codes and copy them yourself.');
    }
  };

  const downloadCodes = () => {
    const text = `RepairConnect recovery codes for ${user.email}\nEach code works once.\n\n${recoveryCodes.join('\n')}\n`;
    const url = URL.createObjectURL(new Blob([text], { type: 'text/plain' }));
    const link = document.createElement('a');
    link.href = url;
    link.download = 'repairconnect-recovery-codes.txt';
    link.click();
    URL.revokeObjectURL(url);
  };

  if (loading || !user || !status) {
    return (
      <Layout>
        <div className="container py-5 text-muted">{error || 'Loading security settings…'}</div>
      </Layout>
    );
  }

  return (
    <Layout>
      <section className="container security-section">
        <div className="panel security-card">
          <div className="two-factor-heading">
            <span className="two-factor-icon"><Icon name="shield" /></span>
            <div>
              <h1>Two-factor authentication</h1>
              <p>
                Add a second step to signing in: after your password, enter a 6-digit code from an authenticator app
                such as Google Authenticator.
              </p>
            </div>
          </div>

          <div className={`security-status ${status.enabled ? 'on' : 'off'}`}>
            Status: <strong>{status.enabled ? 'On' : 'Off'}</strong>
            {status.enabled && <span> · {status.recoveryCodesLeft} recovery codes left</span>}
          </div>

          {error && <div className="form-error mb-3" role="alert">{error}</div>}

          {recoveryCodes && (
            <div className="recovery-codes">
              <h2>Save your recovery codes</h2>
              <p>
                If you lose your phone, each code lets you sign in once. They will not be shown again, so save them
                somewhere safe now.
              </p>
              <ul>
                {recoveryCodes.map((c) => <li key={c}><code>{c}</code></li>)}
              </ul>
              <div className="d-flex flex-wrap gap-2">
                <button className="btn btn-outline-primary" type="button" onClick={copyCodes}>Copy</button>
                <button className="btn btn-outline-primary" type="button" onClick={downloadCodes}>Download .txt</button>
                <button className="btn btn-primary" type="button" onClick={() => setRecoveryCodes(null)}>I saved them</button>
              </div>
            </div>
          )}

          {!status.enabled && !setup && (
            <button className="btn btn-primary" type="button" onClick={startSetup} disabled={busy}>
              {busy ? 'Preparing…' : 'Set up authenticator app'}
            </button>
          )}

          {!status.enabled && setup && (
            <div className="two-factor-setup">
              <ol>
                <li>Install Google Authenticator (or any authenticator app) on your phone.</li>
                <li>In the app, tap <strong>+</strong> and scan this QR code.</li>
                <li>Enter the 6-digit code the app shows.</li>
              </ol>
              <div className="qr-box">
                <QRCodeSVG value={setup.authenticatorUri} size={184} marginSize={2} title="Authenticator QR code" />
              </div>
              <p className="field-hint">
                Can&apos;t scan? Enter this key in the app instead: <code className="shared-key">{setup.sharedKey}</code>
              </p>
              <form onSubmit={confirmSetup} className="mt-3">
                <label className="form-label" htmlFor="setup-code">6-digit code</label>
                <input
                  className="form-control two-factor-input"
                  id="setup-code"
                  inputMode="numeric"
                  autoComplete="one-time-code"
                  pattern="[0-9 ]{6,7}"
                  maxLength={7}
                  required
                  placeholder="000000"
                  value={code}
                  onChange={(e) => setCode(e.target.value)}
                />
                <div className="d-flex gap-2 mt-3">
                  <button className="btn btn-outline-primary" type="button" onClick={() => setSetup(null)} disabled={busy}>
                    Cancel
                  </button>
                  <button className="btn btn-primary flex-grow-1" type="submit" disabled={busy}>
                    {busy ? 'Checking…' : 'Verify & turn on'}
                  </button>
                </div>
              </form>
            </div>
          )}

          {status.enabled && !passwordAction && (
            <div className="d-flex flex-wrap gap-2">
              <button className="btn btn-outline-primary" type="button" onClick={() => setPasswordAction('codes')}>
                Get new recovery codes
              </button>
              <button className="btn btn-outline-danger" type="button" onClick={() => setPasswordAction('disable')}>
                Turn off two-factor
              </button>
            </div>
          )}

          {status.enabled && passwordAction && (
            <form onSubmit={submitPassword} className="security-password">
              <p>
                {passwordAction === 'disable'
                  ? 'Enter your password to turn off two-factor authentication.'
                  : 'Enter your password to replace your recovery codes. Old codes will stop working.'}
              </p>
              <label className="form-label" htmlFor="security-password">Password</label>
              <input
                className="form-control"
                id="security-password"
                type="password"
                autoComplete="current-password"
                required
                maxLength={128}
                value={password}
                onChange={(e) => setPassword(e.target.value)}
              />
              <div className="d-flex gap-2 mt-3">
                <button
                  className="btn btn-outline-primary"
                  type="button"
                  onClick={() => { setPasswordAction(null); setPassword(''); setError(''); }}
                >
                  Cancel
                </button>
                <button
                  className={`btn flex-grow-1 ${passwordAction === 'disable' ? 'btn-danger' : 'btn-primary'}`}
                  type="submit"
                  disabled={busy}
                >
                  {passwordAction === 'disable' ? 'Turn off' : 'Create new codes'}
                </button>
              </div>
            </form>
          )}
        </div>
      </section>
    </Layout>
  );
}
