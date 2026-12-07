import { useEffect, useRef, useState } from 'react';
import { Link, useLocation, useNavigate } from 'react-router-dom';
import { api } from '../api/apiClient';
import { useAuth } from '../context/AuthContext';

function parseDate(value, assumeUtc = true) {
  if (!value) return null;
  const s = String(value);
  if (/^\d{4}-\d{2}-\d{2}$/.test(s)) return new Date(`${s}T00:00:00`);
  if (assumeUtc && s.includes('T') && !/(Z|[+-]\d{2}:\d{2})$/i.test(s)) {
    return new Date(`${s}Z`);
  }
  return new Date(s);
}

function formatDate(value) {
  const d = parseDate(value);
  return !d || Number.isNaN(d.getTime()) ? String(value || '') : d.toLocaleDateString(undefined, { day: '2-digit', month: 'short', year: 'numeric' });
}

function formatDateTime(value, assumeUtc = true) {
  const d = parseDate(value, assumeUtc);
  return !d || Number.isNaN(d.getTime()) ? '' : d.toLocaleString(undefined, { month: 'short', day: '2-digit', hour: '2-digit', minute: '2-digit' });
}

function formatTimeOnly(value) {
  return value ? String(value).slice(0, 5) : '';
}

function JobApplication({ item, busy, working, onApply, onDecline }) {
  const suggested = item.assignedScheduledDate || item.preferredDate;
  const [today] = useState(() => {
    const now = new Date();
    return new Date(now.getTime() - now.getTimezoneOffset() * 60000).toISOString().slice(0, 10);
  });

  if (!item.isEligible) return <small>Requires {item.categoryName} approval</small>;
  if (item.hasApplied) {
    return <small className="board-eligibility">Applied · Awaiting client selection</small>;
  }

  function apply(event) {
    event.preventDefault();
    const form = new FormData(event.currentTarget);
    onApply(item, {
      proposedDate: form.get('proposedDate') || null,
      proposedTime: form.get('proposedTime') || null,
      message: form.get('message').trim() || null,
    });
  }

  return (
    <>
      <details className="job-application">
        <summary className="btn btn-primary btn-sm">{item.isClientSelected ? 'Confirm availability' : 'Apply for job'}</summary>
        <form onSubmit={apply}>
          <label>Message to client (optional)
            <textarea name="message" className="form-control" rows={2} maxLength={1000} />
          </label>
          <label>Proposed date (optional)
            <input type="date" name="proposedDate" className="form-control" min={today}
              defaultValue={suggested >= today ? suggested : ''} />
          </label>
          <label>Time (optional)
            <input type="time" name="proposedTime" className="form-control"
              defaultValue={suggested >= today ? formatTimeOnly(item.assignedScheduledTime || item.preferredTime) : ''} />
          </label>
          <button className="btn btn-primary btn-sm" disabled={busy || working}>
            {item.isClientSelected ? 'Confirm booking' : 'Send application'}
          </button>
        </form>
      </details>
      <details>
        <summary className="small text-muted">{(item.isAdminAssignment || item.isClientSelected) ? 'Decline invitation' : 'Not available?'}</summary>
        <form onSubmit={(event) => {
          event.preventDefault();
          onDecline(item.id, new FormData(event.currentTarget).get('reason').trim());
        }}>
          <label>Reason (optional)
            <input name="reason" className="form-control" maxLength={1000} />
          </label>
          <button className="btn btn-outline-secondary btn-sm" disabled={busy}>Decline</button>
        </form>
      </details>
    </>
  );
}

function RepairApplicants({ applicants, busy, onSelect }) {
  if (!applicants.length) return <p className="mb-0">Waiting for technicians to apply.</p>;

  return (
    <section className="repair-applicants" aria-label="Technician applicants">
      <h4>Applicants ({applicants.length})</h4>
      <div className="posted-grid">
        {applicants.map((person) => (
          <article className="posted-card" key={person.technicianId}>
            <div className="applicant-heading">
              <strong>{person.name}</strong>
              <small>{person.yearsOfExperience} {person.yearsOfExperience === 1 ? 'year' : 'years'} of experience</small>
            </div>
            <span className="applicant-specialty">{person.specialization}</span>
            {person.bio && <p>{person.bio}</p>}
            {person.message && <blockquote aria-label="Application message">{person.message}</blockquote>}
            {person.proposedDate && <small>Proposed date · {formatDate(person.proposedDate)} {formatTimeOnly(person.proposedTime)}</small>}
            <button type="button" className="btn btn-primary btn-sm mt-auto align-self-start"
              disabled={busy} onClick={() => onSelect(person.technicianId)}>
              Choose technician
            </button>
          </article>
        ))}
      </div>
    </section>
  );
}

function ClientRequestRow({ item, expanded, onToggle, busy, onSelect, onReview }) {
  const row = useRef(null);
  const booking = item.activeBooking;
  const isOpen = item.status === 'Open';
  const awaitingConfirmation = booking?.isClientSelected && booking.status === 'Pending';
  const status = awaitingConfirmation ? 'Awaiting confirmation' : booking?.status === 'InProgress' ? 'In progress' : item.status;
  const rowId = `request-${item.id}`;

  useEffect(() => {
    if (expanded) {
      const { top } = row.current.getBoundingClientRect();
      if (top < 0 || top >= window.innerHeight) row.current.scrollIntoView({ block: 'start' });
    }
  }, [expanded]);

  return (
    <article id={rowId} className="client-request" ref={row} aria-labelledby={`${rowId}-title`}>
      <header className="request-summary">
        <h3 id={`${rowId}-title`}>{item.title}</h3>
        <span className="repair-status" data-status={item.status}>{status}</span>
        <button type="button" className="btn btn-sm btn-outline-primary" onClick={onToggle}
          aria-expanded={expanded} aria-controls={`${rowId}-details`} aria-describedby={`${rowId}-title`}>
          {expanded ? 'Hide details' : 'View details'}
        </button>
      </header>
      <div id={`${rowId}-details`} className="request-details" hidden={!expanded}>
        {expanded && (
          <>
            <p>{item.description}</p>
            <dl className="request-facts">
              <div><dt>Service</dt><dd>{item.categoryName}</dd></div>
              <div><dt>Location</dt><dd>{item.serviceLocation}</dd></div>
              <div><dt>Urgency</dt><dd>{item.urgency}</dd></div>
              {item.preferredDate && <div><dt>Preferred date</dt><dd>{formatDate(item.preferredDate)} {formatTimeOnly(item.preferredTime)}</dd></div>}
            </dl>
            {item.imageUrl && (
              <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
              </a>
            )}
            {isOpen && !awaitingConfirmation ? (
              <RepairApplicants applicants={item.applicants || []} busy={busy} onSelect={onSelect} />
            ) : booking && (
              <div className="request-booking">
                <h4>Your technician</h4>
                {booking.technicianPhotoUrl && <img src={booking.technicianPhotoUrl} width="32" height="32" className="rounded-circle me-2" alt="" />}
                <strong>{booking.technicianName}</strong>
                {booking.scheduledDate && <p>Scheduled for {formatDateTime(booking.scheduledDate, false)}</p>}
                {booking.responseNote && <p>{booking.responseNote}</p>}
                {booking.status === 'Completed' && (booking.review ? (
                  <div className="mt-2">
                    <strong>Your feedback · {booking.review.rating}/5</strong>
                    {booking.review.comment && <p>{booking.review.comment}</p>}
                  </div>
                ) : (
                  <form className="d-grid gap-2 mt-2" onSubmit={(event) => {
                    event.preventDefault();
                    const form = new FormData(event.currentTarget);
                    onReview({ rating: Number(form.get('rating')), comment: form.get('comment').trim() || null });
                  }}>
                    <label>Rate this repair
                      <select name="rating" className="form-select w-auto" defaultValue="5">
                        {[5, 4, 3, 2, 1].map(value => <option key={value} value={value}>{value} / 5</option>)}
                      </select>
                    </label>
                    <label>Comment (optional)<input className="form-control" name="comment" maxLength={2000} /></label>
                    <button className="btn btn-primary btn-sm justify-self-start" disabled={busy}>Submit feedback</button>
                  </form>
                ))}
              </div>
            )}
          </>
        )}
      </div>
    </article>
  );
}

export default function RepairWorkspace({
  panel,
  setPanel,
  board,
  jobs,
  mine,
  notifications,
  onReload,
}) {
  const { showToast } = useAuth();
  const location = useLocation();
  const navigate = useNavigate();
  const [busyKey, setBusyKey] = useState('');
  const runAction = async (key, fn, message) => {
    setBusyKey(key);
    try {
      await fn();
      if (message) showToast(message);
      await onReload();
    } catch (err) {
      showToast(err.message);
    } finally {
      setBusyKey('');
    }
  };

  if (panel === 'notifications') {
    const hasUnread = notifications.some((n) => !n.isRead);
    return (
      <section className="board-section" aria-labelledby="notifications-heading">
        <header className="board-heading">
          <h2 id="notifications-heading">Notifications</h2>
          {hasUnread && (
            <button
              type="button"
              className="btn btn-outline-primary btn-sm"
              disabled={busyKey === 'read-all'}
              onClick={() => runAction('read-all', () => api.put('/api/notifications/read-all'), 'All notifications marked as read.')}
            >
              Mark all as read
            </button>
          )}
        </header>

        {notifications.length === 0 ? (
          <p className="mb-0">You have no notifications yet.</p>
        ) : (
          <div className="d-grid gap-2">
            {notifications.map((note) => (
              <article key={note.id} className={`posted-card ${note.isRead ? 'bg-light' : ''}`}>
                <header>
                  <div>
                    <span className={`badge me-2 ${note.isRead ? 'text-bg-secondary' : 'text-bg-primary'}`}>
                      {note.isRead ? 'Read' : 'Unread'}
                    </span>
                    <strong>{note.title}</strong>
                  </div>
                  <small>{formatDateTime(note.createdAt)}</small>
                </header>
                <p>{note.message}</p>
                <div className="d-flex flex-wrap gap-2 align-items-center pt-2 border-top">
                  {note.link && (
                    <Link to={note.link.replace(/^\/Dashboard/i, '/dashboard')} className="btn btn-outline-primary btn-sm">
                      View
                    </Link>
                  )}
                  {!note.isRead && (
                    <button
                      type="button"
                      className="btn btn-outline-secondary btn-sm"
                      disabled={busyKey === `read-${note.id}`}
                      onClick={() => runAction(`read-${note.id}`, () => api.put(`/api/notifications/${note.id}/read`))}
                    >
                      Mark as read
                    </button>
                  )}
                  <button
                    type="button"
                    className="btn btn-outline-danger btn-sm ms-auto"
                    disabled={busyKey === `del-${note.id}`}
                    onClick={() => runAction(`del-${note.id}`, () => api.delete(`/api/notifications/${note.id}`), 'Notification deleted.')}
                  >
                    Delete
                  </button>
                </div>
              </article>
            ))}
          </div>
        )}
      </section>
    );
  }

  if (panel === 'board') {
    const pendingAssignments = board?.pendingAssignments || [];
    const openRepairs = board?.openRepairs || [];
    const isWorking = Boolean(board?.isCurrentlyWorking);
    const matching = openRepairs.filter((r) => r.isEligible);
    const other = openRepairs.filter((r) => !r.isEligible);

    const respondToJob = (item, application) => {
      if (item.isClientSelected) {
        return runAction(`confirm-${item.id}`, () => api.post(`/api/repair-requests/${item.id}/accept`, {
          scheduledDate: application.proposedDate, scheduledTime: application.proposedTime, note: application.message,
        }), 'Booking confirmed. View it in My jobs.');
      }
      return runAction(`apply-${item.id}`, () => api.post(`/api/repair-requests/${item.id}/applications`, application),
        'Application sent to the client.');
    };
    const declineJob = (id, note) => runAction(
      `decline-${id}`, () => api.post(`/api/repair-requests/${id}/decline`, { note }), 'Repair declined.'
    );

    return (
      <>
        {isWorking && (
          <div className="alert alert-warning mb-3" role="status">
            <strong>Active job in progress:</strong> You cannot accept or take another service while currently working on a scheduled repair. Complete your current job in <button type="button" className="text-button fw-semibold" onClick={() => setPanel('jobs')}>My jobs</button> first.
          </div>
        )}

        {pendingAssignments.length > 0 && (
          <section className="board-section">
            <header className="board-heading">
              <h2>Invitations</h2>
              <span>{pendingAssignments.length} invited</span>
            </header>
            <div className="posted-grid">
              {pendingAssignments.map((item) => (
                <article key={item.id} id={`request-${item.id}`} className="posted-card border-primary">
                  <header>
                    <span>{item.categoryName}</span>
                    <small className="text-primary fw-semibold">{item.isClientSelected ? 'Client invitation' : 'Admin invitation'} · {item.urgency} urgency</small>
                  </header>
                  <h3>{item.title}</h3>
                  <p>{item.description}</p>
                  <small>Client: {item.clientName} · {item.serviceLocation}</small>
                  {item.preferredDate && (
                    <small>
                      Requested slot: {formatDate(item.preferredDate)}
                      {item.preferredTime ? ` at ${formatTimeOnly(item.preferredTime)}` : ''}
                    </small>
                  )}
                  {item.adminNote && <small>Note: {item.adminNote}</small>}
                  {item.imageUrl && (
                    <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                      <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                    </a>
                  )}
                  <JobApplication item={item} busy={Boolean(busyKey)} working={isWorking} onApply={respondToJob} onDecline={declineJob} />
                </article>
              ))}
            </div>
          </section>
        )}

        <section className="board-section">
          <header className="board-heading">
            <h2>Posted repairs</h2>
            <span>
              {matching.length} matching your skills
              {other.length > 0 ? ` · ${other.length} in other categories` : ''}
            </span>
          </header>

          {openRepairs.length === 0 ? (
            <p className="mb-0">No open repairs posted by other clients yet.</p>
          ) : matching.length === 0 ? (
            <div className="alert alert-info mb-3" role="status">
              No open repairs currently match your approved categories. You can{' '}
              <button type="button" className="text-button fw-semibold" onClick={() => setPanel('technician')}>
                apply for additional categories
              </button>{' '}
              to apply for these jobs.
            </div>
          ) : null}

          <div className="posted-grid">
            {matching.map((item) => (
              <article key={item.id} className="posted-card">
                <header>
                  <span>{item.categoryName}</span>
                  <small>{item.urgency} urgency</small>
                </header>
                <h3>{item.title}</h3>
                <p>{item.description}</p>
                <small>{item.serviceLocation}</small>
                {item.preferredDate && (
                  <small>
                    Preferred: {formatDate(item.preferredDate)}
                    {item.preferredTime ? ` at ${formatTimeOnly(item.preferredTime)}` : ''}
                  </small>
                )}
                {item.imageUrl && (
                  <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                    <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                  </a>
                )}
                <JobApplication item={item} busy={Boolean(busyKey)} working={isWorking} onApply={respondToJob} onDecline={declineJob} />
              </article>
            ))}

            {other.map((item) => (
              <article key={item.id} className="posted-card">
                <header>
                  <span>{item.categoryName}</span>
                  <small>{item.urgency} urgency</small>
                </header>
                <h3>{item.title}</h3>
                <p>{item.description}</p>
                {item.preferredDate && <small>Preferred date · {formatDate(item.preferredDate)}</small>}
                {item.imageUrl && (
                  <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                    <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                  </a>
                )}
                <small className="board-eligibility">
                  Requires {item.categoryName} approval ·{' '}
                  <button type="button" className="text-button fw-semibold" onClick={() => setPanel('technician')}>
                    Request category
                  </button>
                </small>
              </article>
            ))}
          </div>
        </section>
      </>
    );
  }

  if (panel === 'jobs') {
    const hasInProgress = jobs.some((j) => j.status === 'InProgress');
    return (
      <section className="board-section">
        <header className="board-heading"><h2>My repair jobs</h2></header>
        {jobs.length === 0 ? (
          <p className="mb-0">Your jobs appear here when a client chooses you.</p>
        ) : (
          <div className="workspace-card-grid">
            {jobs.map((job) => (
              <article key={job.bookingId} className="panel repair-panel">
                <div className="repair-section-head">
                  <h3>{job.title}</h3>
                  <span className="badge text-bg-light">
                    {job.status === 'InProgress' ? 'In progress' : job.status}
                  </span>
                </div>
                <p className="mb-0">
                  {job.categoryName} · {job.serviceLocation} · Client: {job.clientName}
                </p>
                <p>{job.description}</p>
                {job.scheduledDate && <small>Scheduled for {formatDateTime(job.scheduledDate, false)}</small>}
                {job.startedAt && <small>Started · {formatDateTime(job.startedAt)}</small>}
                {job.completedAt && <small>Completed · {formatDateTime(job.completedAt)}</small>}
                {job.review && <div><strong>Client feedback · {job.review.rating}/5</strong>{job.review.comment && <p>{job.review.comment}</p>}</div>}
                {job.responseNote && <small>Note: {job.responseNote}</small>}
                {job.imageUrl && (
                  <a href={job.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                    <img src={job.imageUrl} alt={job.title} className="repair-thumb" />
                  </a>
                )}
                {(job.status === 'Accepted' || job.status === 'InProgress') && (
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={busyKey === `job-${job.repairRequestId}` || (job.status === 'Accepted' && hasInProgress)}
                    onClick={() =>
                      runAction(
                        `job-${job.repairRequestId}`,
                        () =>
                          api.post(
                            `/api/repair-requests/${job.repairRequestId}/${job.status === 'Accepted' ? 'start' : 'complete'}`,
                            {}
                          ),
                        job.status === 'Accepted' ? 'Repair started.' : 'Repair marked as completed!'
                      )
                    }
                  >
                    {job.status === 'Accepted' ? 'Start repair' : 'Mark completed'}
                  </button>
                )}
              </article>
            ))}
          </div>
        )}
      </section>
    );
  }

  // Default: My requests (client)
  return (
    <section className="client-requests">
      <div className="repair-section-head">
        <h2>My requests</h2>
        <Link className="btn btn-primary" to="/explore">Request a repair</Link>
      </div>
      {mine.length === 0 ? (
        <p className="mb-0">No repair requests yet.</p>
      ) : (
        <div className="panel client-request-list">
          {mine.map((item) => {
            const hash = `#request-${item.id}`;
            const expanded = location.hash === hash;
            return (
              <ClientRequestRow key={item.id} item={item} expanded={expanded} busy={Boolean(busyKey)}
                onToggle={() => navigate(
                  { pathname: location.pathname, search: location.search, hash: expanded ? '' : hash },
                  { replace: true, preventScrollReset: true }
                )}
                onReview={(feedback) => runAction(`review-${item.id}`,
                  () => api.post(`/api/repair-requests/${item.id}/review`, feedback), 'Feedback submitted.'
                )}
                onSelect={(id) => runAction(
                  `select-${item.id}`,
                  () => api.post(`/api/repair-requests/${item.id}/applications/${id}/select`, {}),
                  'Technician booked.'
                )} />
            );
          })}
        </div>
      )}
    </section>
  );
}
