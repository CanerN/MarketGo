import { useCallback, useEffect, useState } from 'react';
import http, { errorMessage } from '../../api/http';
import { useToast } from '../../context/ToastContext';
import { useConfirm } from '../../context/ConfirmContext';
import { Empty, ErrorBox, PageHeader, Spinner } from '../../components/ui';
import { MarketStatusBadge, Stars } from '../../components/engagement';
import { dateTime } from '../../utils';

const ORDER = [1, 2, 3, 4, 5, 6, 0]; // Pazartesi → Pazar
const DEFAULT_DAY = { isClosed: false, openTime: '08:00', closeTime: '23:00' };
const isOvernight = (d) => !d.isClosed && d.openTime && d.closeTime && d.closeTime <= d.openTime;

/* ---------------- Çalışma saatleri + geçici kapanış ---------------- */
export function WorkingHoursSection() {
  const toast = useToast();
  const confirm = useConfirm();
  const [data, setData] = useState(null);
  const [days, setDays] = useState(null);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const apply = (d) => {
    setData(d);
    // Hiç kayıt yoksa düzenlemeye örnek şablonla başla (kaydedilene kadar market "her zaman açık" sayılır)
    setDays(d.days.map((x) => (d.hasSchedule ? { ...x, openTime: x.openTime ?? '08:00', closeTime: x.closeTime ?? '23:00' } : { ...x, ...DEFAULT_DAY })));
  };
  const load = useCallback(() => http.get('/panel/working-hours').then((r) => apply(r.data)).catch((e) => setErr(errorMessage(e))), []);
  useEffect(() => { load(); }, [load]);

  const set = (dow, patch) => setDays((ds) => ds.map((d) => (d.dayOfWeek === dow ? { ...d, ...patch } : d)));
  const copyMonday = () => { const m = days.find((d) => d.dayOfWeek === 1); setDays((ds) => ds.map((d) => (d.dayOfWeek === 0 ? d : { ...d, isClosed: m.isClosed, openTime: m.openTime, closeTime: m.closeTime }))); };
  const save = async () => {
    const bad = days.find((d) => !d.isClosed && (!d.openTime || !d.closeTime));
    if (bad) return setErr(`${bad.dayName} için açılış ve kapanış saati girin ya da günü kapalı işaretleyin.`);
    setErr(''); setBusy(true);
    try {
      const { data: d } = await http.put('/panel/working-hours', { days: days.map((d) => ({ dayOfWeek: d.dayOfWeek, isClosed: d.isClosed, openTime: d.isClosed ? null : d.openTime, closeTime: d.isClosed ? null : d.closeTime })) });
      apply(d); toast.success('Çalışma saatleri kaydedildi.');
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  const tempClose = async (mode) => {
    try { const { data: d } = await http.post('/panel/market/temporary-close', { mode }); apply(d); toast.success(mode === 'open' ? 'Market yeniden açıldı.' : 'Market geçici olarak kapatıldı.'); }
    catch (e) { toast.error(errorMessage(e)); }
  };

  if (!days) return <div className="card mb-3"><div className="card-body">{err ? <ErrorBox message={err} onRetry={load} /> : <Spinner />}</div></div>;
  return (
    <div className="card mb-3" style={{ maxWidth: 640 }}><div className="card-body">
      <div className="d-flex justify-content-between align-items-start flex-wrap gap-2 mb-2">
        <h6 className="mb-0">🕒 Çalışma Saatleri</h6>
        <MarketStatusBadge status={data.status} />
      </div>
      {!data.hasSchedule && <div className="alert alert-info small py-2">Henüz çalışma saati kaydetmediniz; marketiniz her saatte açık görünüyor. Aşağıdaki saatleri düzenleyip kaydedin.</div>}
      <ErrorBox message={err} />

      <div className="table-responsive"><table className="table table-sm align-middle mb-2">
        <thead><tr><th>Gün</th><th>Açık</th><th>Açılış</th><th>Kapanış</th></tr></thead>
        <tbody>{ORDER.map((dow) => { const d = days.find((x) => x.dayOfWeek === dow); return (
          <tr key={dow}>
            <td className="fw-semibold">{d.dayName}</td>
            <td><div className="form-check form-switch mb-0"><input type="checkbox" className="form-check-input" aria-label={`${d.dayName} açık`}
              checked={!d.isClosed} onChange={(e) => set(dow, { isClosed: !e.target.checked })} /></div></td>
            {d.isClosed ? <td colSpan={2} className="text-muted small">Kapalı</td> : <>
              <td><input type="time" className="form-control form-control-sm" style={{ minWidth: 100 }} value={d.openTime ?? ''} onChange={(e) => set(dow, { openTime: e.target.value })} /></td>
              <td><input type="time" className="form-control form-control-sm" style={{ minWidth: 100 }} value={d.closeTime ?? ''} onChange={(e) => set(dow, { closeTime: e.target.value })} />
                {isOvernight(d) && <div className="small text-primary">{d.closeTime === d.openTime ? '24 saat açık' : 'ertesi gün kapanır'}</div>}</td></>}
          </tr>); })}</tbody>
      </table></div>
      <div className="small text-muted mb-2">Saatler Türkiye saatidir. Kapanış açılıştan önceyse (ör. 18:00–02:00, 09:00–00:00) aralık ertesi güne taşar.</div>
      <div className="d-flex gap-2 flex-wrap">
        <button className="btn btn-mg btn-sm" disabled={busy} onClick={save}>{busy ? 'Kaydediliyor...' : 'Çalışma saatlerini kaydet'}</button>
        <button className="btn btn-outline-secondary btn-sm" onClick={copyMonday}>Pazartesiyi hafta içine/cumartesiye kopyala</button>
      </div>

      <hr />
      <h6>⏸️ Geçici kapanış</h6>
      {data.isTemporarilyClosed ? (
        <div className="alert alert-warning small py-2 d-flex justify-content-between align-items-center flex-wrap gap-2">
          <span>Marketiniz geçici olarak kapalı{data.temporarilyClosedUntil ? ` (${dateTime(data.temporarilyClosedUntil)} tarihine kadar)` : ' (siz açana kadar)'}. Yeni sipariş alınmıyor; mevcut siparişlerinizi yönetmeye devam edebilirsiniz.</span>
          <button className="btn btn-mg btn-sm" onClick={() => tempClose('open')}>Şimdi aç</button>
        </div>
      ) : (
        <div className="d-flex gap-2 flex-wrap">
          <button className="btn btn-outline-warning btn-sm" disabled={!data.hasSchedule} onClick={() => tempClose('untilNextOpening')}>Bugün kapalıyım (bir sonraki açılışa kadar)</button>
          <button className="btn btn-outline-danger btn-sm" onClick={async () => (await confirm({ title: 'Süresiz kapat', message: 'Market siz açana kadar kapalı görünsün mü? Bu sürede yeni sipariş alınmaz.', confirmText: 'Kapat' })) && tempClose('indefinite')}>Süresiz kapat</button>
        </div>
      )}
      <div className="small text-muted mt-2">Sadece sipariş almayı durdurmak için Dashboard'daki "Sipariş almayı durdur" düğmesini de kullanabilirsiniz.</div>
    </div></div>
  );
}

/* ---------------- Market görseli ---------------- */
export function MarketImageSection({ imageUrl, onChange }) {
  const toast = useToast();
  const [busy, setBusy] = useState(false);
  const pick = async (e) => {
    const f = e.target.files?.[0];
    e.target.value = '';
    if (!f) return;
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(f.type)) return toast.error('Yalnızca JPG, PNG veya WEBP yükleyebilirsiniz.');
    if (f.size > 2 * 1024 * 1024) return toast.error('Görsel en fazla 2 MB olabilir.');
    setBusy(true);
    try { const fd = new FormData(); fd.append('file', f); const { data } = await http.post('/panel/market/image', fd, { headers: { 'Content-Type': 'multipart/form-data' } }); onChange(data.imageUrl); toast.success('Market görseli güncellendi.'); }
    catch (ex) { toast.error(errorMessage(ex)); } finally { setBusy(false); }
  };
  const remove = async () => {
    try { await http.delete('/panel/market/image'); onChange(null); toast.success('Görsel kaldırıldı.'); } catch (ex) { toast.error(errorMessage(ex)); }
  };
  return (
    <div className="card mb-3" style={{ maxWidth: 640 }}><div className="card-body">
      <h6>🖼️ Market görseli</h6>
      <div className="d-flex align-items-center gap-3 flex-wrap">
        {imageUrl ? <img src={imageUrl} alt="" width={120} height={80} style={{ objectFit: 'cover', borderRadius: 8 }} />
          : <div className="bg-light rounded d-flex align-items-center justify-content-center" style={{ width: 120, height: 80, fontSize: '2rem' }}>🏪</div>}
        <div>
          <input type="file" accept="image/jpeg,image/png,image/webp" className="form-control form-control-sm" disabled={busy} onChange={pick} />
          {imageUrl && <button className="btn btn-link btn-sm text-danger p-0 mt-1" onClick={remove}>Görseli kaldır</button>}
          <div className="form-text">Müşteriler market kartında ve favorilerinde görür. JPG/PNG/WEBP, en fazla 2 MB.</div>
        </div>
      </div>
    </div></div>
  );
}

/* ---------------- Müşteri yorumları (salt okunur) ---------------- */
export function PanelReviews() {
  const [data, setData] = useState(null);
  const [page, setPage] = useState(1);
  const [err, setErr] = useState('');
  useEffect(() => { http.get('/panel/reviews', { params: { page } }).then((r) => setData(r.data)).catch((e) => setErr(errorMessage(e))); }, [page]);
  const pages = data ? Math.max(1, Math.ceil(data.total / data.pageSize)) : 1;
  return (
    <>
      <PageHeader title="⭐ Müşteri yorumları" />
      <ErrorBox message={err} />
      {!data ? <Spinner /> : (
        <>
          <div className="row g-3 mb-3">
            <div className="col-6 col-lg-3"><div className="card stat-card"><div className="card-body">
              <div className="small text-muted">Ortalama puan</div>
              <div className="fs-4 fw-bold">{data.average != null ? data.average.toLocaleString('tr-TR', { minimumFractionDigits: 1 }) : '—'} <span className="fs-6 text-muted">/ 5</span></div>
              {data.average != null && <Stars value={data.average} />}
            </div></div></div>
            <div className="col-6 col-lg-3"><div className="card stat-card"><div className="card-body">
              <div className="small text-muted">Toplam değerlendirme</div><div className="fs-4 fw-bold">{data.count}</div>
            </div></div></div>
            <div className="col-lg-6"><div className="card"><div className="card-body py-2">
              {[5, 4, 3, 2, 1].map((s) => <div key={s} className="small d-flex justify-content-between"><span>{s} ★</span><span>{data.distribution[s - 1]}</span></div>)}
            </div></div></div>
          </div>
          <div className="small text-muted mb-2">Yorumlar müşterilere aittir; silinemez veya puanı değiştirilemez. Uygunsuz içerik platform yöneticisi tarafından gizlenebilir.</div>
          {data.items.length === 0 ? <Empty icon="⭐" title="Henüz yorum yok">Teslim edilen siparişlerin müşterileri değerlendirme yapabilir.</Empty> : data.items.map((r) => (
            <div key={r.id} className={`card mb-2 ${r.isVisible ? '' : 'opacity-75'}`}><div className="card-body py-2">
              <div className="d-flex justify-content-between flex-wrap gap-1">
                <span><Stars value={r.rating} /> <strong>{r.rating}/5</strong> <span className="small text-muted">· {r.customerName} · {r.orderNumber}</span></span>
                <span className="small text-muted">{dateTime(r.createdAt)}{r.edited && ' · düzenlendi'}</span>
              </div>
              {r.comment && <div className="mt-1" style={{ whiteSpace: 'pre-wrap' }}>"{r.comment}"</div>}
              {!r.isVisible && <div className="small text-danger mt-1">Yönetici tarafından gizlendi (ortalamaya dahil değil): {r.hiddenReason}</div>}
            </div></div>
          ))}
          {pages > 1 && <div className="d-flex gap-2 align-items-center mt-2">
            <button className="btn btn-sm btn-outline-secondary" disabled={page <= 1} onClick={() => setPage(page - 1)}>‹ Önceki</button>
            <span className="small">{page} / {pages}</span>
            <button className="btn btn-sm btn-outline-secondary" disabled={page >= pages} onClick={() => setPage(page + 1)}>Sonraki ›</button>
          </div>}
        </>
      )}
    </>
  );
}
