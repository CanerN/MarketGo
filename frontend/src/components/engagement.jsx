import { useCallback, useEffect, useState } from 'react';
import { useLocation, useNavigate } from 'react-router-dom';
import http, { errorMessage } from '../api/http';
import { useAuth } from '../context/AuthContext';
import { useToast } from '../context/ToastContext';
import { Modal, Spinner } from './ui';
import { Heart } from 'lucide-react';
import { dateTime } from '../utils';

export const RATING_LABELS = { 1: 'Çok kötü', 2: 'Kötü', 3: 'Orta', 4: 'İyi', 5: 'Çok iyi' };
const fmtRating = (v) => Number(v).toLocaleString('tr-TR', { minimumFractionDigits: 1, maximumFractionDigits: 1 });

/* ---------- Açık / kapalı ---------- */
const STATE_CLS = { Open: 'success', Closed: 'secondary', TemporarilyClosed: 'warning', NotAcceptingOrders: 'warning', Unavailable: 'dark' };

/** Sunucuda (Türkiye saatine göre) hesaplanmış durum. */
export function MarketStatusBadge({ status, showDetail = true }) {
  if (!status) return null;
  return (
    <span className="d-inline-flex align-items-center gap-1 flex-wrap">
      <span className={`badge text-bg-${STATE_CLS[status.state] ?? 'secondary'}`}>{status.label}</span>
      {showDetail && status.detail && <span className="small text-muted">{status.detail}</span>}
    </span>
  );
}

/* ---------- Yıldızlar ---------- */
export function Stars({ value, size = '1rem' }) {
  const v = Number(value ?? 0);
  return (
    <span aria-label={`${fmtRating(v)} / 5`} style={{ fontSize: size, letterSpacing: 1, whiteSpace: 'nowrap' }}>
      {[1, 2, 3, 4, 5].map((i) => <span key={i} style={{ color: v >= i - 0.25 ? '#f59e0b' : '#d1d5db' }}>★</span>)}
    </span>
  );
}

export function RatingInline({ average, count }) {
  if (!count) return <span className="small text-muted">Henüz değerlendirme yok</span>;
  return <span className="small"><Stars value={average} /> <strong>{fmtRating(average)}</strong> <span className="text-muted">({count})</span></span>;
}

function StarInput({ value, onChange }) {
  const [hover, setHover] = useState(0);
  const shown = hover || value;
  return (
    <div>
      <div role="radiogroup" aria-label="Puan" onMouseLeave={() => setHover(0)}>
        {[1, 2, 3, 4, 5].map((i) => (
          <button key={i} type="button" role="radio" aria-checked={value === i} aria-label={`${i} yıldız – ${RATING_LABELS[i]}`}
            className="btn btn-link p-0 me-1 text-decoration-none" style={{ fontSize: '2rem', lineHeight: 1, color: shown >= i ? '#f59e0b' : '#d1d5db' }}
            onMouseEnter={() => setHover(i)} onClick={() => onChange(i)}>★</button>
        ))}
      </div>
      <div className="small text-muted" style={{ minHeight: '1.2em' }}>{shown ? `${shown} yıldız – ${RATING_LABELS[shown]}` : 'Puan seçin'}</div>
    </div>
  );
}

/* ---------- Favori kalbi ---------- */
/** Girişsizse giriş sayfasına yönlendirir. İyimser günceller, hata olursa geri alır. */
export function FavoriteButton({ marketId, isFavorite, onChange, size = 'sm' }) {
  const { user } = useAuth();
  const toast = useToast();
  const nav = useNavigate();
  const loc = useLocation();
  const [fav, setFav] = useState(!!isFavorite);
  const [busy, setBusy] = useState(false);
  useEffect(() => setFav(!!isFavorite), [isFavorite]);
  const toggle = async (e) => {
    e.preventDefault(); e.stopPropagation(); // kart linkini tetikleme
    if (!user) return nav('/giris', { state: { from: loc.pathname } });
    if (!user.roles.includes('Customer')) return toast.error('Favoriler yalnızca müşteri hesaplarında kullanılabilir.');
    const next = !fav;
    setFav(next); setBusy(true);
    try {
      if (next) await http.post('/shop/favorites', { marketId }); else await http.delete(`/shop/favorites/${marketId}`);
      toast.success(next ? 'Favorilere eklendi.' : 'Favorilerden çıkarıldı.');
      onChange?.(next);
    } catch (ex) { setFav(!next); toast.error(errorMessage(ex)); } finally { setBusy(false); }
  };
  return (
    <button type="button" disabled={busy} onClick={toggle} aria-pressed={fav} aria-label={fav ? 'Favorilerden çıkar' : 'Favorilere ekle'}
      title={fav ? 'Favorilerden çıkar' : 'Favorilere ekle'}
      className={`btn btn-${size} ${fav ? 'btn-danger' : 'btn-outline-danger'} rounded-circle d-inline-flex align-items-center justify-content-center`}
      style={{ width: size === 'sm' ? 34 : 42, height: size === 'sm' ? 34 : 42, flexShrink: 0 }}>
      <Heart size={size === 'sm' ? 16 : 20} fill={fav ? 'currentColor' : 'none'} aria-hidden="true" />
    </button>
  );
}

/* ---------- Market detay: yorumlar ---------- */
export function ReviewsSection({ marketId }) {
  const [data, setData] = useState(null);
  const [items, setItems] = useState([]);
  const [page, setPage] = useState(1);
  const [err, setErr] = useState('');
  const load = useCallback((p) => http.get(`/shop/markets/${marketId}/reviews`, { params: { page: p } })
    .then((r) => { setData(r.data); setItems((prev) => (p === 1 ? r.data.items : [...prev, ...r.data.items])); setPage(p); })
    .catch((e) => setErr(errorMessage(e))), [marketId]);
  useEffect(() => { load(1); }, [load]);
  if (err) return <div className="small text-danger">{err}</div>;
  if (!data) return <Spinner text="Yorumlar yükleniyor..." />;
  return (
    <div className="card mt-4"><div className="card-body">
      <h5>Müşteri Yorumları</h5>
      {data.count === 0 ? <div className="text-muted small">Henüz değerlendirme yok. Bu marketten teslim aldığınız siparişleri "Siparişlerim" sayfasından değerlendirebilirsiniz.</div> : (
        <>
          <div className="row g-3 align-items-center mb-3">
            <div className="col-sm-4 text-center">
              <div className="display-6 fw-bold">{fmtRating(data.average)} <span className="fs-5 text-muted">/ 5</span></div>
              <Stars value={data.average} size="1.3rem" />
              <div className="small text-muted">Toplam değerlendirme: {data.count}</div>
            </div>
            <div className="col-sm-8">
              {[5, 4, 3, 2, 1].map((s) => {
                const c = data.distribution[s - 1];
                const pct = data.count ? Math.round((c / data.count) * 100) : 0;
                return (
                  <div key={s} className="d-flex align-items-center gap-2 small mb-1">
                    <span style={{ width: 52 }}>{s} yıldız</span>
                    <div className="progress flex-grow-1" style={{ height: 8 }} role="progressbar" aria-valuenow={pct} aria-valuemin={0} aria-valuemax={100}>
                      <div className="progress-bar bg-warning" style={{ width: `${pct}%` }} />
                    </div>
                    <span className="text-muted" style={{ width: 28, textAlign: 'right' }}>{c}</span>
                  </div>
                );
              })}
            </div>
          </div>
          {items.map((r) => (
            <div key={r.id} className="border-top pt-2 mt-2">
              <div className="d-flex justify-content-between flex-wrap gap-1">
                <span><Stars value={r.rating} /> <strong className="small">{r.rating}/5</strong> <span className="small text-muted">· {r.customerName}</span></span>
                <span className="small text-muted">{dateTime(r.createdAt)}{r.edited && ' · düzenlendi'}</span>
              </div>
              {r.comment && <div className="mt-1" style={{ whiteSpace: 'pre-wrap' }}>"{r.comment}"</div>}
            </div>
          ))}
          {items.length < data.total && <button className="btn btn-outline-secondary btn-sm mt-3" onClick={() => load(page + 1)}>Daha fazla yorum</button>}
        </>
      )}
    </div></div>
  );
}

/* ---------- Değerlendirme penceresi (müşteri) ---------- */
export function ReviewModal({ order, onClose, onSaved }) {
  const existing = order.myReview;
  const toast = useToast();
  const [rating, setRating] = useState(existing?.rating ?? 0);
  const [comment, setComment] = useState(existing?.comment ?? '');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const save = async () => {
    if (!rating) return setErr('Lütfen 1-5 arasında bir puan seçin.');
    setErr(''); setBusy(true);
    try {
      const body = { rating, comment: comment.trim() || null };
      if (existing) await http.put(`/shop/reviews/${existing.id}`, body); else await http.post(`/shop/orders/${order.id}/review`, body);
      toast.success(existing ? 'Değerlendirmeniz güncellendi.' : 'Değerlendirmeniz için teşekkürler!');
      onSaved();
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  return (
    <Modal title={`${order.marketName} — ${existing ? 'Değerlendirmeyi düzenle' : 'Değerlendir'}`} onClose={onClose}
      footer={<button className="btn btn-mg" disabled={busy} onClick={save}>{busy ? 'Kaydediliyor...' : 'Kaydet'}</button>}>
      <div className="small text-muted mb-2">Sipariş {order.orderNumber}</div>
      {err && <div className="alert alert-danger py-2 small">{err}</div>}
      <StarInput value={rating} onChange={setRating} />
      <label className="form-label small fw-semibold mt-3">Yorumunuz (isteğe bağlı)</label>
      <textarea className="form-control" rows={3} maxLength={500} placeholder="Siparişiniz nasıldı? Ürünler, hız, iletişim..."
        value={comment} onChange={(e) => setComment(e.target.value)} />
      <div className="form-text text-end">{comment.length}/500</div>
      {existing && !existing.isVisible && <div className="alert alert-warning small py-2 mt-2">Bu değerlendirme yönetici tarafından gizlendi: {existing.hiddenReason}</div>}
    </Modal>
  );
}
