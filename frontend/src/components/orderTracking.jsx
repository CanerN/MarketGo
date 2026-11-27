import { useCallback, useEffect, useState } from 'react';
import { Link } from 'react-router-dom';
import { Bike, ChevronRight, CreditCard, Store } from 'lucide-react';
import http from '../api/http';
import { money } from '../utils';

const ACTIVE = ['AwaitingPayment', 'Pending', 'Approved', 'Preparing', 'Ready', 'OutForDelivery'];
const PICKUP_STEPS = ['Sipariş alındı', 'Onaylandı', 'Hazırlanıyor', 'Teslim almaya hazır', 'Teslim alındı'];
const DELIVERY_STEPS = ['Sipariş alındı', 'Onaylandı', 'Hazırlanıyor', 'Yolda', 'Teslim edildi'];

/** Gel-Al ve Eve Teslimat için ayrı adımlar; "Hazır" eve teslimatta "kuryeye verilecek" ara durumudur. */
export function progressOf(o) {
  const pickup = o.orderType === 'Pickup';
  const steps = pickup ? PICKUP_STEPS : DELIVERY_STEPS;
  const idx = { AwaitingPayment: 0, Pending: 0, Approved: 1, Preparing: 2, Ready: pickup ? 3 : 2, OutForDelivery: 3, Delivered: 4 }[o.status] ?? 0;
  const label = {
    AwaitingPayment: 'Ödeme bekleniyor', Pending: 'Market onayı bekleniyor', Approved: 'Market onayladı', Preparing: 'Siparişiniz hazırlanıyor',
    Ready: pickup ? 'Teslim almaya hazır' : 'Hazır, kuryeye veriliyor', OutForDelivery: 'Kurye yolda', Delivered: pickup ? 'Teslim alındı' : 'Teslim edildi'
  }[o.status] ?? o.status;
  // Ready (eve teslimat) ara adımı yarım ilerleme olarak gösterilir
  const pct = Math.min(100, ((idx + (o.status === 'Ready' && !pickup ? 0.5 : 0)) / (steps.length - 1)) * 100);
  return { steps, idx, label, pct };
}

export function OrderProgress({ o }) {
  const { steps, idx, pct, label } = progressOf(o);
  return (
    <div className="cx-track-steps">
      <div className="cx-track-bar" role="progressbar" aria-label={`Sipariş durumu: ${label}`} aria-valuenow={Math.round(pct)} aria-valuemin={0} aria-valuemax={100}>
        <div style={{ width: `${Math.max(pct, 4)}%` }} />
      </div>
      <div className="cx-step-labels" aria-hidden="true">
        {steps.map((s, i) => <span key={s} className={i < idx ? 'done' : i === idx ? 'current' : ''}>{s}</span>)}
      </div>
    </div>
  );
}

/** Ana sayfada aktif siparişler. Aktif sipariş yoksa hiçbir şey göstermez (sahte içerik yok). */
export function ActiveOrders({ max = 2 }) {
  const [orders, setOrders] = useState(null);
  const load = useCallback(() => http.get('/shop/orders').then((r) => setOrders(r.data.filter((o) => ACTIVE.includes(o.status)))).catch(() => setOrders([])), []);
  useEffect(() => { load(); const t = setInterval(load, 30000); return () => clearInterval(t); }, [load]);
  if (!orders || orders.length === 0) return null;
  return (
    <section className="cx-section" aria-labelledby="active-orders">
      <div className="cx-section-head">
        <div><h2 id="active-orders">Aktif siparişlerin</h2><p>Durum otomatik güncellenir.</p></div>
        <Link to="/siparislerim" className="cx-link-more">Tümü <ChevronRight size={16} aria-hidden="true" /></Link>
      </div>
      <div className="row g-3 row-cols-1 row-cols-lg-2">
        {orders.slice(0, max).map((o) => {
          const p = progressOf(o);
          const pickup = o.orderType === 'Pickup';
          return (
            <div className="col" key={o.id}>
              <div className="cx-track h-100">
                <div className="d-flex align-items-center gap-3">
                  <div className="cx-track-icon">{pickup ? <Store size={20} aria-hidden="true" /> : <Bike size={20} aria-hidden="true" />}</div>
                  <div className="flex-grow-1 min-w-0" style={{ minWidth: 0 }}>
                    <div className="fw-bold text-truncate">{o.marketName}</div>
                    <div className="small text-muted">{pickup ? 'Gel-Al' : 'Eve Teslimat'} · {o.orderNumber} · {money(o.totalAmount)}</div>
                  </div>
                  <span className={`badge ${o.status === 'AwaitingPayment' ? 'text-bg-warning' : 'text-bg-success'}`}>{p.label}</span>
                </div>
                <OrderProgress o={o} />
                <div className="d-flex justify-content-end mt-2">
                  {o.status === 'AwaitingPayment'
                    ? <Link to="/siparislerim" className="btn btn-warning btn-sm"><CreditCard size={14} className="me-1" aria-hidden="true" />Ödemeyi tamamla</Link>
                    : <Link to="/siparislerim" className="btn btn-outline-secondary btn-sm">Siparişi görüntüle</Link>}
                </div>
              </div>
            </div>
          );
        })}
      </div>
    </section>
  );
}
