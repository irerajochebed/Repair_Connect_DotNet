import { useState } from 'react';
import { Link } from 'react-router-dom';
import { api } from '../api/apiClient';
import { useAuth } from '../context/AuthContext';

function formatDate(value) {
  if (!value) return '';
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? String(value) : d.toLocaleDateString(undefined, { day: '2-digit', month: 'short', year: 'numeric' });
}

function formatDateTime(value) {
  if (!value) return '';
  const d = new Date(value);
  return Number.isNaN(d.getTime()) ? '' : d.toLocaleString(undefined, { month: 'short', day: '2-digit', hour: '2-digit', minute: '2-digit' });
}

function formatTimeOnly(value) {
  if (!value) return '';
  return String(value).slice(0, 5);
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
  const [busyKey, setBusyKey] = useState('');
  const [dates, setDates] = useState({});
  const [times, setTimes] = useState({});
  const [notes, setNotes] = useState({});
  const [declineNotes, setDeclineNotes] = useState({});
  const [reviewRating, setReviewRating] = useState({});
  const [reviewComment, setReviewComment] = useState({});
  const todayIso = new Date().toISOString().split('T')[0];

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
      <section className="panel board-section" aria-labelledby="notifications-heading">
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

    const acceptRepair = async (item) => {
      const scheduledDate = dates[item.id] ?? item.assignedScheduledDate ?? item.preferredDate ?? '';
      const scheduledTime = times[item.id] ?? (item.preferredTime ? formatTimeOnly(item.preferredTime) : '');
      const note = notes[item.id] || '';
      await runAction(
        `accept-${item.id}`,
        async () => {
          await api.post(`/api/repair-requests/${item.id}/accept`, {
            scheduledDate: scheduledDate || null,
            scheduledTime: scheduledTime || null,
            note: note.trim() || null,
          });
          setPanel('jobs');
        },
        'Availability confirmed and repair accepted!'
      );
    };

    const declineRepair = async (item) => {
      await runAction(
        `decline-${item.id}`,
        () => api.post(`/api/repair-requests/${item.id}/decline`, { note: declineNotes[item.id]?.trim() || null }),
        'Repair declined.'
      );
    };

    return (
      <>
        {isWorking && (
          <div className="alert alert-warning mb-3" role="status">
            <strong>Active job in progress:</strong> You cannot accept or take another service while currently working on a scheduled repair. Complete your current job in <button type="button" className="text-button fw-semibold" onClick={() => setPanel('jobs')}>My jobs</button> first.
          </div>
        )}

        {pendingAssignments.length > 0 && (
          <section className="board-section panel mb-3">
            <header className="board-heading">
              <h2>Awaiting your availability confirmation</h2>
              <span>{pendingAssignments.length} pending</span>
            </header>
            <div className="posted-grid">
              {pendingAssignments.map((item) => (
                <article key={item.id} className="posted-card border-primary">
                  <header>
                    <span>{item.categoryName}</span>
                    <small className="text-primary fw-semibold">Selected for you · {item.urgency} urgency</small>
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
                  <form onSubmit={(e) => { e.preventDefault(); acceptRepair(item); }}>
                    <div className="d-grid gap-1">
                      <label>
                        Confirm date
                        <input
                          type="date"
                          className="form-control mt-1"
                          min={todayIso}
                          value={dates[item.id] ?? item.assignedScheduledDate ?? item.preferredDate ?? ''}
                          onChange={(e) => setDates({ ...dates, [item.id]: e.target.value })}
                        />
                      </label>
                      <label>
                        Confirm time
                        <input
                          type="time"
                          className="form-control mt-1"
                          value={times[item.id] ?? (item.preferredTime ? formatTimeOnly(item.preferredTime) : '')}
                          onChange={(e) => setTimes({ ...times, [item.id]: e.target.value })}
                        />
                      </label>
                    </div>
                    <input
                      type="text"
                      className="form-control"
                      maxLength={1000}
                      placeholder="Response note for client (optional)"
                      value={notes[item.id] || ''}
                      onChange={(e) => setNotes({ ...notes, [item.id]: e.target.value })}
                    />
                    <button className="btn btn-primary btn-sm" disabled={isWorking || busyKey === `accept-${item.id}`}>
                      Confirm availability &amp; Accept
                    </button>
                  </form>
                  <details className="mt-1">
                    <summary className="small text-muted">Not available?</summary>
                    <div className="d-grid gap-1 mt-1">
                      <input
                        type="text"
                        className="form-control"
                        maxLength={1000}
                        placeholder="Reason for declining (optional)"
                        value={declineNotes[item.id] || ''}
                        onChange={(e) => setDeclineNotes({ ...declineNotes, [item.id]: e.target.value })}
                      />
                      <button
                        type="button"
                        className="btn btn-outline-danger btn-sm"
                        disabled={busyKey === `decline-${item.id}`}
                        onClick={() => declineRepair(item)}
                      >
                        Decline
                      </button>
                    </div>
                  </details>
                </article>
              ))}
            </div>
          </section>
        )}

        <section className="board-section panel">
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
              to accept the requests listed below.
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
                <form onSubmit={(e) => { e.preventDefault(); acceptRepair(item); }}>
                  <details>
                    <summary>Set service date, time &amp; message</summary>
                    <input
                      type="date"
                      className="form-control mt-1"
                      min={todayIso}
                      value={dates[item.id] ?? item.preferredDate ?? ''}
                      onChange={(e) => setDates({ ...dates, [item.id]: e.target.value })}
                    />
                    <input
                      type="time"
                      className="form-control mt-1"
                      value={times[item.id] ?? (item.preferredTime ? formatTimeOnly(item.preferredTime) : '')}
                      onChange={(e) => setTimes({ ...times, [item.id]: e.target.value })}
                    />
                    <input
                      type="text"
                      className="form-control mt-1"
                      maxLength={1000}
                      placeholder="Optional message to client"
                      value={notes[item.id] || ''}
                      onChange={(e) => setNotes({ ...notes, [item.id]: e.target.value })}
                    />
                  </details>
                  <button className="btn btn-primary btn-sm" disabled={isWorking || busyKey === `accept-${item.id}`}>
                    Approve &amp; accept
                  </button>
                </form>
                <details className="mt-1">
                  <summary className="small text-muted">Decline / not available</summary>
                  <div className="d-grid gap-1 mt-1">
                    <input
                      type="text"
                      className="form-control"
                      maxLength={1000}
                      placeholder="Reason (optional)"
                      value={declineNotes[item.id] || ''}
                      onChange={(e) => setDeclineNotes({ ...declineNotes, [item.id]: e.target.value })}
                    />
                    <button
                      type="button"
                      className="btn btn-outline-secondary btn-sm"
                      disabled={busyKey === `decline-${item.id}`}
                      onClick={() => declineRepair(item)}
                    >
                      Decline
                    </button>
                  </div>
                </details>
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
      <section className="panel board-section">
        <h2>My repair jobs</h2>
        {jobs.length === 0 ? (
          <p className="mb-0">You haven’t accepted a repair yet.</p>
        ) : (
          jobs.map((job) => (
            <article key={job.bookingId} className="panel repair-panel">
              <div className="repair-section-head">
                <h3>{job.title}</h3>
                <span className="badge text-bg-light">
                  {job.status === 'InProgress' ? 'In progress (Working)' : job.status}
                </span>
              </div>
              <p className="mb-0">
                {job.categoryName} · {job.serviceLocation} · Client: {job.clientName}
              </p>
              <p>{job.description}</p>
              {(job.scheduledDate || job.preferredDate) && (
                <small>
                  Scheduled: {formatDate(job.scheduledDate || job.preferredDate)}
                  {job.preferredTime ? ` at ${formatTimeOnly(job.preferredTime)}` : ''}
                </small>
              )}
              {job.startedAt && <small>Started: {formatDateTime(job.startedAt)}</small>}
              {job.completedAt && <small>Completed: {formatDateTime(job.completedAt)}</small>}
              {job.responseNote && <small>Note: {job.responseNote}</small>}
              {job.imageUrl && (
                <a href={job.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                  <img src={job.imageUrl} alt={job.title} className="repair-thumb" />
                </a>
              )}
              {job.review && (
                <div className="p-2 border rounded bg-light">
                  <strong>Client feedback: {'★'.repeat(job.review.rating)}{'☆'.repeat(5 - job.review.rating)} ({job.review.rating}/5)</strong>
                  {job.review.comment && <p className="mb-0 small">{job.review.comment}</p>}
                </div>
              )}
              {(job.status === 'Accepted' || job.status === 'InProgress') && (
                <div>
                  <button
                    type="button"
                    className="btn btn-primary"
                    disabled={
                      busyKey === `job-${job.repairRequestId}` ||
                      (job.status === 'Accepted' && hasInProgress)
                    }
                    onClick={() =>
                      runAction(
                        `job-${job.repairRequestId}`,
                        () =>
                          api.post(
                            `/api/repair-requests/${job.repairRequestId}/${job.status === 'Accepted' ? 'start' : 'complete'}`,
                            {}
                          ),
                        job.status === 'Accepted'
                          ? 'Work started. Other repair bookings are paused until you complete this job.'
                          : 'Repair marked as completed! You are available for new jobs.'
                      )
                    }
                  >
                    {job.status === 'Accepted' ? 'Start work (scheduled repair)' : 'Mark completed'}
                  </button>
                  {job.status === 'Accepted' && hasInProgress && (
                    <small className="d-block text-muted mt-1">Complete your active in-progress repair before starting this one.</small>
                  )}
                </div>
              )}
            </article>
          ))
        )}
      </section>
    );
  }

  // Default: My requests (client)
  return (
    <section className="panel client-requests repair-section">
      <div className="repair-section-head">
        <h2>My requests</h2>
        <Link className="btn btn-primary" to="/explore">Request a repair</Link>
      </div>
      {mine.length === 0 ? (
        <p className="mb-0">No repair requests yet.</p>
      ) : (
        mine.map((item) => {
          const booking = item.activeBooking;
          const status =
            booking?.status === 'InProgress'
              ? 'In progress'
              : booking?.status === 'Pending'
              ? 'Awaiting technician confirmation'
              : booking?.status || item.status;
          const isCompleted = booking?.status === 'Completed' || item.status === 'Completed';
          const rating = reviewRating[item.id] ?? 5;

          return (
            <article key={item.id} id={`request-${item.id}`} className="panel repair-panel">
              <div className="repair-section-head">
                <h3>{item.title}</h3>
                <span className="badge text-bg-light">{status}</span>
              </div>
              <small>
                {item.categoryName} · {item.serviceLocation} · {item.urgency} urgency
                {item.preferredDate ? ` · Preferred ${formatDate(item.preferredDate)}` : ''}
                {item.preferredTime ? ` at ${formatTimeOnly(item.preferredTime)}` : ''}
              </small>
              <p>{item.description}</p>
              {item.imageUrl && (
                <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                  <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                </a>
              )}
              {booking ? (
                <>
                  <div className="d-flex align-items-center gap-2">
                    {booking.technicianPhotoUrl && (
                      <img
                        src={booking.technicianPhotoUrl}
                        alt={booking.technicianName}
                        className="rounded-circle border"
                        style={{ width: 32, height: 32, objectFit: 'cover' }}
                      />
                    )}
                    <p className="mb-0">
                      Technician: <strong>{booking.technicianName}</strong>
                      {booking.scheduledDate && <span> · Scheduled {formatDateTime(booking.scheduledDate)}</span>}
                    </p>
                  </div>
                  {booking.responseNote && <small className="text-muted">Technician note: {booking.responseNote}</small>}

                  {isCompleted && (
                    booking.review ? (
                      <div className="p-2 border rounded bg-light mt-2">
                        <strong>Your feedback: {'★'.repeat(booking.review.rating)}{'☆'.repeat(5 - booking.review.rating)} ({booking.review.rating}/5)</strong>
                        {booking.review.comment && <p className="mb-0 small">{booking.review.comment}</p>}
                      </div>
                    ) : (
                      <form
                        className="border-top pt-2 mt-2"
                        onSubmit={(e) => {
                          e.preventDefault();
                          runAction(
                            `review-${item.id}`,
                            () =>
                              api.post(`/api/repair-requests/${item.id}/review`, {
                                rating: Number(rating),
                                comment: reviewComment[item.id]?.trim() || null,
                              }),
                            'Thank you for your feedback!'
                          );
                        }}
                      >
                        <strong className="small">Rate &amp; review this repair</strong>
                        <div className="d-flex flex-wrap gap-2 align-items-center">
                          <select
                            className="form-select form-select-sm"
                            style={{ width: 'auto', minHeight: 36 }}
                            value={rating}
                            onChange={(e) => setReviewRating({ ...reviewRating, [item.id]: Number(e.target.value) })}
                          >
                            <option value={5}>5 ★ Excellent</option>
                            <option value={4}>4 ★ Good</option>
                            <option value={3}>3 ★ Okay</option>
                            <option value={2}>2 ★ Poor</option>
                            <option value={1}>1 ★ Very poor</option>
                          </select>
                          <input
                            type="text"
                            className="form-control form-control-sm"
                            style={{ flex: 1, minWidth: 180, minHeight: 36 }}
                            placeholder="Share feedback about the repair service (optional)"
                            maxLength={2000}
                            value={reviewComment[item.id] || ''}
                            onChange={(e) => setReviewComment({ ...reviewComment, [item.id]: e.target.value })}
                          />
                          <button
                            type="submit"
                            className="btn btn-primary btn-sm"
                            disabled={busyKey === `review-${item.id}`}
                          >
                            Submit feedback
                          </button>
                        </div>
                      </form>
                    )
                  )}
                </>
              ) : (
                item.status === 'Open' && <p>Waiting for a technician to accept.</p>
              )}
            </article>
          );
        })
      )}
    </section>
  );
}
