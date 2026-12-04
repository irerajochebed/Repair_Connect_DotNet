import { useId, useLayoutEffect, useRef } from 'react';
import { createPortal } from 'react-dom';

export default function Dialog({ title, size = 'standard', busy = false, onClose, children, footer, error }) {
  const ref = useRef(null);
  const backdropPress = useRef(false);
  const titleId = useId();

  useLayoutEffect(() => {
    const dialog = ref.current;
    dialog.showModal();
    return () => {
      dialog.close();
      if (document.activeElement === document.body) {
        document.getElementById('main-content')?.focus({ preventScroll: true });
      }
    };
  }, []);

  function isBackdrop(event) {
    if (event.target !== event.currentTarget) return false;
    const { left, right, top, bottom } = event.currentTarget.getBoundingClientRect();
    return event.clientX < left || event.clientX > right || event.clientY < top || event.clientY > bottom;
  }

  function keepTabInside(event) {
    if (event.key !== 'Tab') return;
    const controls = Array.from(event.currentTarget.querySelectorAll(
      'button:enabled, a[href], input:enabled, select:enabled, textarea:enabled, summary, [tabindex="0"]'
    )).filter(element => element.getClientRects().length && element.tabIndex >= 0);
    const first = controls[0];
    const last = controls.at(-1);
    if (!first || document.activeElement === (event.shiftKey ? first : last)) {
      event.preventDefault();
      (event.shiftKey ? last : first)?.focus();
    }
  }

  return createPortal(
    <dialog
      ref={ref}
      className={`app-dialog app-dialog--${size}`}
      aria-labelledby={titleId}
      aria-busy={busy || undefined}
      onKeyDown={keepTabInside}
      onCancel={(event) => { event.preventDefault(); if (!busy) onClose(); }}
      onPointerDown={(event) => { backdropPress.current = isBackdrop(event); }}
      onClick={(event) => {
        if (!busy && backdropPress.current && isBackdrop(event)) onClose();
        backdropPress.current = false;
      }}
    >
      <header className="app-dialog-header">
        <h2 id={titleId}>{title}</h2>
        <button type="button" className="btn-close" aria-label="Close dialog" disabled={busy} onClick={onClose} />
      </header>
      <div className="app-dialog-body">{children}</div>
      {error && <p className="app-dialog-error" role="alert">{error}</p>}
      {footer && <footer className="app-dialog-footer">{footer}</footer>}
    </dialog>,
    document.body
  );
}
