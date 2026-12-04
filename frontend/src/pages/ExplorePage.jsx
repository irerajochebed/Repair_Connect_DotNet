import { useEffect, useState } from 'react';
import { useNavigate, useSearchParams } from 'react-router-dom';
import { api } from '../api/apiClient';
import Layout from '../components/Layout';
import { useAuth } from '../context/AuthContext';

const DRAFT_KEY = 'repair-request-draft';

function initials(name = '') {
  return name
    .trim()
    .split(/\s+/)
    .slice(0, 2)
    .map((p) => p[0]?.toUpperCase() || '')
    .join('') || 'T';
}

export default function ExplorePage() {
  const { user, showToast } = useAuth();
  const [searchParams] = useSearchParams();
  const navigate = useNavigate();

  const [categories, setCategories] = useState([]);
  const [loading, setLoading] = useState(true);
  const [catalogError, setCatalogError] = useState(false);

  const [selectedIds, setSelectedIds] = useState([]);
  const [pickerOpen, setPickerOpen] = useState(false);
  const [serviceSearch, setServiceSearch] = useState('');

  const [title, setTitle] = useState('');
  const [description, setDescription] = useState('');
  const [serviceLocation, setServiceLocation] = useState(searchParams.get('location') || '');
  const [urgency, setUrgency] = useState('Medium');
  const [preferredDate, setPreferredDate] = useState('');
  const [preferredTime, setPreferredTime] = useState('');
  const [imageFile, setImageFile] = useState(null);

  const [technicians, setTechnicians] = useState([]);
  const [loadingTechs, setLoadingTechs] = useState(false);
  const [selectedTechId, setSelectedTechId] = useState('');

  const [submitting, setSubmitting] = useState(false);
  const [error, setError] = useState('');

  const todayIso = new Date().toISOString().split('T')[0];

  useEffect(() => {
    api
      .get('/api/categories')
      .then((data) => {
        const list = Array.isArray(data) ? data : [];
        setCategories(list);

        if (searchParams.has('resume')) {
          const draft = JSON.parse(sessionStorage.getItem(DRAFT_KEY) || '{}');
          if (Array.isArray(draft.categoryIds)) setSelectedIds(draft.categoryIds.map(Number));
          if (draft.title) setTitle(draft.title);
          if (draft.description) setDescription(draft.description);
          if (draft.serviceLocation) setServiceLocation(draft.serviceLocation);
          if (draft.urgency) setUrgency(draft.urgency);
          if (draft.preferredDate) setPreferredDate(draft.preferredDate);
          if (draft.preferredTime) setPreferredTime(draft.preferredTime);
          if (draft.selectedTechId) setSelectedTechId(String(draft.selectedTechId));
        } else {
          const catParam = Number(searchParams.get('category'));
          if (catParam && list.some((c) => c.id === catParam)) {
            setSelectedIds([catParam]);
          }
        }
      })
      .catch(() => setCatalogError(true))
      .finally(() => setLoading(false));
  }, [searchParams]);

  // Load technicians matching selected services, date, and time
  useEffect(() => {
    if (selectedIds.length === 0) {
      setTechnicians([]);
      setSelectedTechId('');
      return;
    }

    const q = new URLSearchParams();
    selectedIds.forEach((id) => q.append('categoryIds', String(id)));
    if (preferredDate) q.set('date', preferredDate);
    if (preferredTime) q.set('time', preferredTime);

    setLoadingTechs(true);
    api
      .get(`/api/technicians/available?${q}`)
      .then((list) => {
        const techs = Array.isArray(list) ? list : [];
        setTechnicians(techs);
        // Clear selection if chosen technician is no longer available or doesn't cover all selected categories
        if (selectedTechId) {
          const chosen = techs.find((t) => String(t.userId) === String(selectedTechId));
          if (!chosen || !chosen.isAvailableForSlot) {
            setSelectedTechId('');
          }
        }
      })
      .catch(() => setTechnicians([]))
      .finally(() => setLoadingTechs(false));
  }, [selectedIds, preferredDate, preferredTime]);

  const toggleCategory = (id) => {
    setSelectedIds((prev) => (prev.includes(id) ? prev.filter((x) => x !== id) : [...prev, id]));
  };

  const filteredCategories = categories.filter((c) =>
    c.name.toLowerCase().includes(serviceSearch.trim().toLowerCase())
  );

  const selectedNames = categories
    .filter((c) => selectedIds.includes(c.id))
    .map((c) => c.name)
    .join(', ');

  const handleSubmit = async (e) => {
    e.preventDefault();
    setError('');

    if (selectedIds.length === 0) {
      setPickerOpen(true);
      setError('Select at least one service.');
      return;
    }

    if (!user) {
      sessionStorage.setItem(
        DRAFT_KEY,
        JSON.stringify({
          categoryIds: selectedIds,
          title,
          description,
          serviceLocation,
          urgency,
          preferredDate,
          preferredTime,
          selectedTechId,
        })
      );
      navigate(`/account?returnUrl=${encodeURIComponent('/explore?resume=1')}`);
      return;
    }

    if (imageFile && imageFile.size > 5 * 1024 * 1024) {
      setError('Upload an image of at most 5 MB.');
      return;
    }

    setSubmitting(true);
    try {
      let result;
      if (imageFile) {
        const fd = new FormData();
        selectedIds.forEach((id) => fd.append('categoryIds', String(id)));
        fd.append('title', title.trim());
        fd.append('description', description.trim());
        fd.append('serviceLocation', serviceLocation.trim());
        fd.append('urgency', urgency);
        if (preferredDate) fd.append('preferredDate', preferredDate);
        if (preferredTime) fd.append('preferredTime', preferredTime);
        if (selectedTechId) fd.append('selectedTechnicianUserId', selectedTechId);
        fd.append('image', imageFile);
        result = await api.postForm('/api/repair-requests', fd);
      } else {
        result = await api.post('/api/repair-requests', {
          categoryIds: selectedIds,
          title: title.trim(),
          description: description.trim(),
          serviceLocation: serviceLocation.trim(),
          urgency,
          preferredDate: preferredDate || null,
          preferredTime: preferredTime || null,
          selectedTechnicianUserId: selectedTechId ? Number(selectedTechId) : null,
        });
      }
      sessionStorage.removeItem(DRAFT_KEY);
      showToast(
        selectedTechId
          ? 'Repair request submitted and technician notified to confirm availability.'
          : 'Repair request submitted.'
      );
      navigate(`/dashboard?panel=personal&submitted=${result.id}`);
    } catch (err) {
      setError(err.message);
    } finally {
      setSubmitting(false);
    }
  };

  return (
    <Layout pageSurface>
      <section className="container repair-page">
        <h1>What needs fixing?</h1>
        {!loading && (catalogError || categories.length === 0) ? (
          <p className="repair-availability">
            {catalogError
              ? 'Services unavailable. Refresh to try again.'
              : 'Services unavailable. Check back when a repair service is available.'}
          </p>
        ) : (
          <form id="repair-form" className="panel repair-panel" onSubmit={handleSubmit}>
            <div className="service-field">
              <span id="service-label">Services</span>
              <details
                id="service-picker"
                open={pickerOpen}
                onToggle={(e) => setPickerOpen(e.currentTarget.open)}
              >
                <summary className="form-select">
                  <span>{selectedNames || 'Choose services'}</span>
                </summary>
                <div className="service-options">
                  <input
                    type="search"
                    className="form-control"
                    placeholder="Search services"
                    value={serviceSearch}
                    onChange={(e) => setServiceSearch(e.target.value)}
                  />
                  <div className="service-list">
                    {filteredCategories.map((service) => (
                      <label key={service.id}>
                        <input
                          type="checkbox"
                          checked={selectedIds.includes(service.id)}
                          onChange={() => toggleCategory(service.id)}
                        />
                        <span>{service.name}</span>
                      </label>
                    ))}
                  </div>
                  {filteredCategories.length === 0 && <p className="mb-0">No matching services.</p>}
                </div>
              </details>
              <small>Each selected service creates a separate repair request.</small>
            </div>

            <label>
              Repair title
              <input
                className="form-control"
                required
                maxLength={150}
                placeholder="e.g. Fridge stopped cooling"
                value={title}
                onChange={(e) => setTitle(e.target.value)}
              />
            </label>

            <label>
              Description
              <textarea
                className="form-control"
                required
                maxLength={4000}
                rows={3}
                value={description}
                onChange={(e) => setDescription(e.target.value)}
              />
            </label>

            <label>
              Service location
              <input
                className="form-control"
                required
                maxLength={300}
                placeholder="District, sector, or street address"
                value={serviceLocation}
                onChange={(e) => setServiceLocation(e.target.value)}
              />
            </label>

            <div className="repair-pair">
              <label>
                Urgency
                <select className="form-select" value={urgency} onChange={(e) => setUrgency(e.target.value)}>
                  <option value="Low">Low</option>
                  <option value="Medium">Medium</option>
                  <option value="High">High</option>
                </select>
              </label>

              <label>
                Preferred date (optional)
                <input
                  className="form-control"
                  type="date"
                  min={todayIso}
                  value={preferredDate}
                  onChange={(e) => setPreferredDate(e.target.value)}
                />
              </label>

              <label>
                Preferred time (optional)
                <input
                  className="form-control"
                  type="time"
                  value={preferredTime}
                  onChange={(e) => setPreferredTime(e.target.value)}
                />
              </label>
            </div>

            {selectedIds.length > 0 && (
              <div className="border-top pt-3">
                <div className="d-flex justify-content-between align-items-center mb-2 flex-wrap gap-2">
                  <div>
                    <strong className="d-block" style={{ color: 'var(--navy)' }}>
                      Choose a technician ({technicians.length} found for selected service)
                    </strong>
                    <small className="text-muted">
                      Availability is checked against your chosen date and time. You can pick one technician or leave open for any match.
                    </small>
                  </div>
                  {selectedTechId && (
                    <button
                      type="button"
                      className="btn btn-quiet btn-sm"
                      onClick={() => setSelectedTechId('')}
                    >
                      Clear choice
                    </button>
                  )}
                </div>

                {loadingTechs ? (
                  <p className="text-muted small mb-0">Checking available technicians…</p>
                ) : technicians.length === 0 ? (
                  <p className="text-muted small mb-0">
                    No approved technicians are listed for this service yet. You can still submit your request and an admin or future technician can pick it up.
                  </p>
                ) : (
                  <div className="posted-grid">
                    {technicians.map((tech) => {
                      const isChosen = String(selectedTechId) === String(tech.userId);
                      const coversAllSelected = selectedIds.every((cid) =>
                        (tech.matchingCategoryIds || []).includes(cid)
                      );
                      const canChoose = tech.isAvailableForSlot && coversAllSelected;
                      return (
                        <div
                          key={tech.userId}
                          className={`posted-card ${isChosen ? 'border-primary bg-light' : ''}`}
                        >
                          <div className="d-flex align-items-center gap-2">
                            {tech.profilePhotoUrl ? (
                              <img
                                src={tech.profilePhotoUrl}
                                alt={tech.displayName}
                                className="rounded-circle border"
                                style={{ width: 48, height: 48, objectFit: 'cover', flexShrink: 0 }}
                              />
                            ) : (
                              <span
                                className="avatar"
                                style={{ width: 48, height: 48, fontSize: '0.95rem' }}
                              >
                                {initials(tech.displayName)}
                              </span>
                            )}
                            <div className="min-w-0">
                              <strong className="d-block text-truncate" style={{ color: 'var(--navy)' }}>
                                {tech.displayName}
                              </strong>
                              <small className="d-block text-primary">{tech.specialization}</small>
                            </div>
                          </div>

                          <small>Location: {tech.location}</small>
                          <small>
                            Experience: {tech.yearsOfExperience} yrs
                            {tech.averageRating !== null && ` · ★ ${tech.averageRating}/5 (${tech.reviewCount})`}
                          </small>
                          <div className="d-flex flex-wrap gap-1">
                            {(tech.approvedCategories || []).map((cat) => (
                              <span key={cat} className="badge text-bg-light border">{cat}</span>
                            ))}
                          </div>
                          <div>
                            <span className={`status-badge ${tech.isAvailableForSlot ? 'success' : 'warning'}`}>
                              {tech.availabilityNote}
                            </span>
                          </div>

                          <button
                            type="button"
                            className={`btn btn-sm mt-auto ${isChosen ? 'btn-primary' : 'btn-outline-primary'}`}
                            disabled={!canChoose}
                            onClick={() => setSelectedTechId(isChosen ? '' : String(tech.userId))}
                          >
                            {isChosen
                              ? 'Selected ✓'
                              : !coversAllSelected
                              ? 'Partial skill match'
                              : tech.isAvailableForSlot
                              ? 'Choose this technician'
                              : 'Unavailable'}
                          </button>
                        </div>
                      );
                    })}
                  </div>
                )}
              </div>
            )}

            <label>
              Photo of what needs repair <span className="optional">(optional)</span>
              <input
                className="form-control"
                type="file"
                accept=".jpg,.jpeg,.png,.webp,image/jpeg,image/png,image/webp"
                onChange={(e) => setImageFile(e.target.files?.[0] || null)}
              />
              <small className="field-hint">
                Upload a PNG, JPG, JPEG, or WEBP photo (max 5 MB) to help the technician see the issue.
              </small>
            </label>

            {error && <p className="text-danger mb-0" role="alert">{error}</p>}

            <button className="btn btn-primary" type="submit" disabled={submitting}>
              {submitting ? 'Submitting...' : user ? 'Submit repair request' : 'Sign in to submit'}
            </button>
          </form>
        )}
      </section>
    </Layout>
  );
}
