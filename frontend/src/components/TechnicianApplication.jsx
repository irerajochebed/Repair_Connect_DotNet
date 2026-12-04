import { useEffect, useState } from 'react';
import { api } from '../api/apiClient';
import { useAuth } from '../context/AuthContext';

export default function TechnicianApplication() {
  const { user, showToast } = useAuth();
  const [profile, setProfile] = useState(null);
  const [categories, setCategories] = useState([]);
  const [loading, setLoading] = useState(true);
  const [editing, setEditing] = useState(false);
  const [error, setError] = useState('');
  const [busy, setBusy] = useState(false);

  // Form fields
  const [specialization, setSpecialization] = useState('');
  const [selectedCatIds, setSelectedCatIds] = useState([]);
  const [catSearch, setCatSearch] = useState('');
  const [yearsOfExperience, setYearsOfExperience] = useState('0');
  const [address, setAddress] = useState('');
  const [dateOfBirth, setDateOfBirth] = useState('');
  const [bio, setBio] = useState('');
  const [docFile, setDocFile] = useState(null);
  const [photoFile, setPhotoFile] = useState(null);

  const minAgeDate = new Date();
  minAgeDate.setFullYear(minAgeDate.getFullYear() - 18);
  const maxDobIso = minAgeDate.toISOString().split('T')[0];

  const loadData = async () => {
    setLoading(true);
    setError('');
    try {
      const cats = await api.get('/api/categories');
      setCategories(Array.isArray(cats) ? cats.filter((c) => c.isActive !== false) : []);
      try {
        const app = await api.get('/api/technician-application');
        setProfile(app);
        setEditing(false);
      } catch (err) {
        if (err.status === 404) {
          setProfile(null);
          setEditing(true);
        } else {
          setError(err.message);
        }
      }
    } catch (err) {
      setError(err.message);
    } finally {
      setLoading(false);
    }
  };

  useEffect(() => {
    if (user) loadData();
  }, [user]);

  const addingCategories = profile?.status === 'Approved';

  const openEditor = () => {
    setError('');
    if (profile) {
      setSpecialization(profile.specialization || '');
      setYearsOfExperience(String(profile.yearsOfExperience ?? 0));
      setAddress(profile.address || '');
      setBio(profile.bio || '');
      if (addingCategories) {
        setSelectedCatIds([]);
      } else {
        setSelectedCatIds((profile.categories || []).map((c) => c.id));
      }
    }
    setEditing(true);
  };

  const toggleCategory = (id) => {
    setSelectedCatIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]));
  };

  const availableCategories = addingCategories
    ? categories.filter(
        (c) => !(profile?.categories || []).some((pc) => pc.id === c.id && pc.status !== 'Rejected')
      )
    : categories;

  const filteredCategories = availableCategories.filter((c) =>
    c.name.toLowerCase().includes(catSearch.trim().toLowerCase())
  );

  const handleSubmit = async (e) => {
    e.preventDefault();
    setError('');

    if (selectedCatIds.length === 0) {
      setError('Choose at least one service category.');
      return;
    }

    setBusy(true);
    try {
      let updated;
      if (addingCategories) {
        updated = await api.post('/api/technician-application/categories', { categoryIds: selectedCatIds });
      } else {
        const fd = new FormData();
        fd.append('specialization', specialization.trim());
        selectedCatIds.forEach((id) => fd.append('categoryIds', String(id)));
        fd.append('yearsOfExperience', String(Number(yearsOfExperience)));
        fd.append('bio', bio.trim());
        fd.append('address', address.trim());
        if (dateOfBirth) fd.append('dateOfBirth', dateOfBirth);
        if (docFile) fd.append('document', docFile);
        if (photoFile) fd.append('profilePhoto', photoFile);
        updated = await api.postForm('/api/technician-application', fd);
      }
      setProfile(updated);
      setEditing(false);
      setDocFile(null);
      setPhotoFile(null);
      showToast('Application submitted for review.');
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handlePhotoChange = async (file) => {
    if (!file) return;
    setBusy(true);
    setError('');
    try {
      const fd = new FormData();
      fd.append('photo', file);
      const updated = await api.postForm('/api/technician-application/photo', fd);
      setProfile(updated);
      showToast('Profile photo updated.');
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  const handleAvailabilityChange = async (nextStatus) => {
    setBusy(true);
    setError('');
    try {
      const updated = await api.put('/api/technician-application/availability', { status: nextStatus });
      setProfile(updated);
      showToast(`Availability set to ${nextStatus}.`);
    } catch (err) {
      setError(err.message);
    } finally {
      setBusy(false);
    }
  };

  if (loading) {
    return (
      <section className="panel technician-application">
        <p className="application-loading">Loading your application…</p>
      </section>
    );
  }

  return (
    <section className="panel technician-application" id="technician-application">
      <div className="application-heading">
        <h2>
          {!editing
            ? 'Technician profile & application'
            : addingCategories
            ? 'Add service categories'
            : profile
            ? 'Update application'
            : 'Become a technician'}
        </h2>
      </div>

      {error && <div className="form-error application-error" role="alert">{error}</div>}

      {!editing && profile ? (
        <details className="application-status" open>
          <summary className="application-summary">
            <span
              className={`status-badge ${
                profile.status === 'Approved' ? 'success' : profile.status === 'Pending' ? 'warning' : 'neutral'
              }`}
            >
              {profile.status === 'Approved' && profile.categories?.some((c) => c.status === 'Pending')
                ? 'Approved · New categories pending'
                : profile.status}
            </span>
            <span className="btn btn-outline-primary btn-sm">
              <span className="view-details">View details</span>
              <span className="hide-details">Hide details</span>
            </span>
          </summary>

          <p className="mt-2">
            {profile.status === 'Pending'
              ? 'Your application is awaiting administrator review. You can keep using your client account.'
              : profile.status === 'Approved'
              ? 'Your application has been approved. Clients can see your profile and choose you when booking repairs.'
              : 'Update your application and send it for review again.'}
          </p>

          <div className="d-flex flex-wrap align-items-center gap-3 my-3 p-3 border rounded bg-light">
            {profile.profilePhotoUrl ? (
              <img
                src={`${profile.profilePhotoUrl}?t=${encodeURIComponent(profile.reviewedAt || profile.userId)}`}
                alt={user?.displayName || 'Technician'}
                className="rounded-circle border"
                style={{ width: 64, height: 64, objectFit: 'cover' }}
              />
            ) : (
              <span className="avatar">
                {(user?.displayName || 'T').trim().slice(0, 2).toUpperCase()}
              </span>
            )}
            <div className="d-grid gap-1">
              <label className="form-label mb-0">Profile photo</label>
              <input
                type="file"
                className="form-control form-control-sm"
                accept=".jpg,.jpeg,.png,.webp"
                disabled={busy}
                onChange={(e) => handlePhotoChange(e.target.files?.[0])}
              />
            </div>

            {profile.status === 'Approved' && (
              <div className="ms-md-auto">
                <label className="form-label mb-1 d-block">Availability</label>
                <select
                  className="form-select form-select-sm"
                  style={{ minHeight: 38 }}
                  disabled={busy || profile.availabilityStatus === 'Busy'}
                  value={profile.availabilityStatus}
                  onChange={(e) => handleAvailabilityChange(e.target.value)}
                >
                  <option value="Available">Available</option>
                  <option value="Offline">Offline</option>
                  {profile.availabilityStatus === 'Busy' && <option value="Busy">Busy (Working)</option>}
                </select>
              </div>
            )}
          </div>

          <dl className="profile-details">
            <div><dt>Specialization</dt><dd>{profile.specialization}</dd></div>
            <div><dt>Experience</dt><dd>{profile.yearsOfExperience} years</dd></div>
            <div><dt>Location / Address</dt><dd>{profile.address || 'Not provided'}</dd></div>
            {(profile.categories || []).map((c) => (
              <div key={c.id}>
                <dt>{c.name}</dt>
                <dd>{c.status}{c.rejectionReason ? ` · ${c.rejectionReason}` : ''}</dd>
              </div>
            ))}
            {profile.bio && <div><dt>About your work</dt><dd>{profile.bio}</dd></div>}
          </dl>

          {profile.status === 'Rejected' && profile.rejectionReason && (
            <div className="application-rejection">
              <strong>What needs updating</strong>
              <p>{profile.rejectionReason}</p>
            </div>
          )}

          {profile.documents?.length > 0 && (
            <div className="application-documents">
              <h4>Supporting document</h4>
              <ul>
                {profile.documents.map((doc) => (
                  <li key={doc.id}>
                    {doc.downloadUrl ? (
                      <a href={doc.downloadUrl} target="_blank" rel="noreferrer">
                        {doc.fileName || 'Download document'}
                      </a>
                    ) : (
                      <span>{doc.fileName || 'Supporting document'}</span>
                    )}
                  </li>
                ))}
              </ul>
            </div>
          )}

          {profile.status !== 'Pending' && (
            <button className="btn btn-outline-primary mt-3" type="button" onClick={openEditor}>
              {profile.status === 'Approved' ? 'Add categories' : 'Update and resubmit'}
            </button>
          )}
        </details>
      ) : (
        <form className="application-form" onSubmit={handleSubmit}>
          {!addingCategories && (
            <div>
              <label className="form-label">Specialization *</label>
              <input
                className="form-control"
                required
                maxLength={100}
                placeholder="e.g. Plumbing"
                value={specialization}
                onChange={(e) => setSpecialization(e.target.value)}
              />
            </div>
          )}

          <div className="service-field">
            <span>Service categories *</span>
            <details className="category-picker" open={addingCategories}>
              <summary className="form-select">
                <span>
                  {availableCategories
                    .filter((c) => selectedCatIds.includes(c.id))
                    .map((c) => c.name)
                    .join(', ') || 'Choose categories'}
                </span>
              </summary>
              <div className="service-options">
                <input
                  className="form-control"
                  type="search"
                  placeholder="Search categories"
                  value={catSearch}
                  onChange={(e) => setCatSearch(e.target.value)}
                />
                <div className="service-list">
                  {filteredCategories.map((c) => (
                    <label key={c.id}>
                      <input
                        type="checkbox"
                        checked={selectedCatIds.includes(c.id)}
                        onChange={() => toggleCategory(c.id)}
                      />
                      <span>{c.name}</span>
                    </label>
                  ))}
                </div>
              </div>
            </details>
          </div>

          {!addingCategories && (
            <>
              <div>
                <label className="form-label">Years of experience *</label>
                <input
                  className="form-control"
                  type="number"
                  min={0}
                  max={60}
                  required
                  value={yearsOfExperience}
                  onChange={(e) => setYearsOfExperience(e.target.value)}
                />
              </div>

              <div>
                <label className="form-label">Location / Address *</label>
                <input
                  className="form-control"
                  required
                  maxLength={300}
                  placeholder="Your service location"
                  value={address}
                  onChange={(e) => setAddress(e.target.value)}
                />
              </div>

              <div>
                <label className="form-label">Date of birth *</label>
                <input
                  className="form-control"
                  type="date"
                  required
                  max={maxDobIso}
                  value={dateOfBirth}
                  onChange={(e) => setDateOfBirth(e.target.value)}
                />
                <div className="field-hint">You must be at least 18 years old.</div>
              </div>

              <div>
                <label className="form-label">Profile photo (optional)</label>
                <input
                  className="form-control"
                  type="file"
                  accept=".jpg,.jpeg,.png,.webp"
                  onChange={(e) => setPhotoFile(e.target.files?.[0] || null)}
                />
              </div>

              <div className="application-full">
                <label className="form-label">About your work *</label>
                <textarea
                  className="form-control"
                  required
                  rows={2}
                  maxLength={2000}
                  placeholder="Briefly describe your repair skills and experience."
                  value={bio}
                  onChange={(e) => setBio(e.target.value)}
                />
              </div>

              <div className="application-full">
                <label className="form-label">Supporting document (optional)</label>
                <input
                  className="form-control"
                  type="file"
                  accept=".pdf,.jpg,.jpeg,.png"
                  onChange={(e) => setDocFile(e.target.files?.[0] || null)}
                />
              </div>
            </>
          )}

          <div className="form-actions application-full">
            {profile && (
              <button className="btn btn-quiet" type="button" onClick={() => setEditing(false)}>
                Cancel
              </button>
            )}
            <button className="btn btn-primary" type="submit" disabled={busy || availableCategories.length === 0}>
              {busy
                ? 'Submitting…'
                : addingCategories
                ? 'Request approval'
                : profile
                ? 'Resubmit application'
                : 'Submit application'}
            </button>
          </div>
        </form>
      )}
    </section>
  );
}
