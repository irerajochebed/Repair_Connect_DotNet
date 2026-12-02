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
  const [notes, setNotes] = useState({});
  const [declineNotes, setDeclineNotes] = useState({});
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
    const matching = openRepairs.filter((r) => r.isEligible);
    const other = openRepairs.filter((r) => !r.isEligible);

    const acceptRepair = async (item) => {
      const scheduledDate = dates[item.id] ?? item.assignedScheduledDate ?? item.preferredDate ?? '';
      const note = notes[item.id] || '';
      await runAction(
        `accept-${item.id}`,
        async () => {
          await api.post(`/api/repair-requests/${item.id}/accept`, {
            scheduledDate: scheduledDate || null,
            note: note.trim() || null,
          });
          setPanel('jobs');
        },
        'Repair approved & accepted!'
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
        {pendingAssignments.length > 0 && (
          <section className="board-section panel mb-3">
            <header className="board-heading">
              <h2>Assigned to you by Admin</h2>
              <span>{pendingAssignments.length} awaiting response</span>
            </header>
            <div className="posted-grid">
              {pendingAssignments.map((item) => (
                <article key={item.id} className="posted-card border-primary">
                  <header>
                    <span>{item.categoryName}</span>
                    <small className="text-primary fw-semibold">Admin assignment · {item.urgency} urgency</small>
                  </header>
                  <h3>{item.title}</h3>
                  <p>{item.description}</p>
                  <small>Client: {item.clientName} · {item.serviceLocation}</small>
                  {item.preferredDate && <small>Client suggested date · {formatDate(item.preferredDate)}</small>}
                  {item.adminNote && <small>Admin note: {item.adminNote}</small>}
                  {item.imageUrl && (
                    <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                      <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                    </a>
                  )}
                  <form onSubmit={(e) => { e.preventDefault(); acceptRepair(item); }}>
                    <label>
                      Service date
                      <input
                        type="date"
                        className="form-control mt-1"
                        min={todayIso}
                        value={dates[item.id] ?? item.assignedScheduledDate ?? item.preferredDate ?? ''}
                        onChange={(e) => setDates({ ...dates, [item.id]: e.target.value })}
                      />
                    </label>
                    <input
                      type="text"
                      className="form-control"
                      maxLength={1000}
                      placeholder="Response note for client (optional)"
                      value={notes[item.id] || ''}
                      onChange={(e) => setNotes({ ...notes, [item.id]: e.target.value })}
                    />
                    <button className="btn btn-primary btn-sm" disabled={busyKey === `accept-${item.id}`}>
                      Approve &amp; accept
                    </button>
                  </form>
                  <details className="mt-1">
                    <summary className="small text-muted">Cannot take this assignment?</summary>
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
                {item.preferredDate && <small>Preferred date · {formatDate(item.preferredDate)}</small>}
                {item.imageUrl && (
                  <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                    <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                  </a>
                )}
                <form onSubmit={(e) => { e.preventDefault(); acceptRepair(item); }}>
                  <details>
                    <summary>Set service date &amp; message</summary>
                    <input
                      type="date"
                      className="form-control mt-1"
                      min={todayIso}
                      value={dates[item.id] ?? item.preferredDate ?? ''}
                      onChange={(e) => setDates({ ...dates, [item.id]: e.target.value })}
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
                  <button className="btn btn-primary btn-sm" disabled={busyKey === `accept-${item.id}`}>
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
                  {job.status === 'InProgress' ? 'In progress' : job.status}
                </span>
              </div>
              <p className="mb-0">
                {job.categoryName} · {job.serviceLocation} · Client: {job.clientName}
              </p>
              <p>{job.description}</p>
              {job.scheduledDate && <small>Scheduled date: {formatDate(job.scheduledDate)}</small>}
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
                  disabled={busyKey === `job-${job.repairRequestId}`}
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
              ? 'Technician matched (awaiting response)'
              : booking?.status || item.status;
          return (
            <article key={item.id} id={`request-${item.id}`} className="panel repair-panel">
              <div className="repair-section-head">
                <h3>{item.title}</h3>
                <span className="badge text-bg-light">{status}</span>
              </div>
              <small>
                {item.categoryName} · {item.serviceLocation} · {item.urgency} urgency
                {item.preferredDate ? ` · Preferred ${formatDate(item.preferredDate)}` : ''}
              </small>
              <p>{item.description}</p>
              {item.imageUrl && (
                <a href={item.imageUrl} target="_blank" rel="noreferrer" className="repair-image-link">
                  <img src={item.imageUrl} alt={item.title} className="repair-thumb" />
                </a>
              )}
              {booking ? (
                <>
                  <p>
                    Technician: <strong>{booking.technicianName}</strong>
                    {booking.scheduledDate && <span> · Scheduled {formatDate(booking.scheduledDate)}</span>}
                  </p>
                  {booking.responseNote && <small className="text-muted">Note: {booking.responseNote}</small>}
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

