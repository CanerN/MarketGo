import { Navigate, useLocation } from 'react-router-dom';
import { useAuth } from '../context/AuthContext';
import { ORDER_STATUS, PAYMENT_STATUS, statusLabel } from '../utils';

export function Spinner({ text = 'Yükleniyor...' }) {
  return (
    <div className="text-center text-muted py-5">
      <div className="spinner-border spinner-border-sm me-2" role="status" />
      {text}
    </div>
  );
}

export function Empty({ icon = '📭', title, children }) {
  return (
    <div className="text-center text-muted py-5">
      <div style={{ fontSize: '2.5rem' }}>{icon}</div>
      <div className="fw-semibold">{title}</div>
      {children && <div className="small mt-1">{children}</div>}
    </div>
  );
}

export function ErrorBox({ message, onRetry }) {
  if (!message) return null;
  return (
    <div className="alert alert-danger d-flex justify-content-between align-items-center">
      <span>{message}</span>
      {onRetry && <button className="btn btn-sm btn-outline-danger" onClick={onRetry}>Tekrar dene</button>}
    </div>
  );
}

export function StatusBadge({ status, orderType }) {
  const s = ORDER_STATUS[status] ?? { label: status, cls: 'secondary' };
  return <span className={`badge text-bg-${s.cls}`}>{statusLabel(status, orderType)}</span>;
}

/** Ödeme durumu; test ortamı ödemeleri her zaman açıkça işaretlenir. */
export function PaymentBadge({ order }) {
  const s = PAYMENT_STATUS[order.paymentStatus] ?? { label: order.paymentStatus, cls: 'secondary' };
  return (
    <>
      <span className={`badge text-bg-${s.cls}`}>{s.label}</span>
      {order.isTestPayment && order.paymentOption === 'Online' && <TestBadge />}
    </>
  );
}

export function TestBadge() {
  return <span className="badge text-bg-dark ms-1" title="Ödeme kuruluşunun test ortamı: gerçek para çekilmez, gerçek tahsilat değildir.">TEST ÖDEMESİ</span>;
}

export function Modal({ title, onClose, children, footer, size }) {
  return (
    <div className="modal-backdrop-mg" onMouseDown={(e) => e.target === e.currentTarget && onClose()}>
      <div className={`modal-box${size === 'lg' ? ' modal-lg-mg' : ''}`}>
        <div className="d-flex justify-content-between align-items-center p-3 border-bottom">
          <h5 className="mb-0">{title}</h5>
          <button className="btn-close" aria-label="Kapat" onClick={onClose} />
        </div>
        <div className="p-3">{children}</div>
        {footer && <div className="p-3 border-top d-flex justify-content-end gap-2">{footer}</div>}
      </div>
    </div>
  );
}

export function PageHeader({ title, children }) {
  return (
    <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-3">
      <h4 className="mb-0">{title}</h4>
      <div className="d-flex gap-2 flex-wrap">{children}</div>
    </div>
  );
}

/** Yalnızca UX içindir; asıl yetkilendirme backend'dedir. */
export function RequireRole({ role, children }) {
  const { user, loading } = useAuth();
  const loc = useLocation();
  if (loading) return <Spinner />;
  if (!user) return <Navigate to="/giris" state={{ from: loc.pathname }} replace />;
  if (!user.roles.includes(role)) return <Navigate to="/" replace />;
  return children;
}
