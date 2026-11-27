import { useCallback, useEffect, useState } from 'react';
import http, { errorMessage } from '../../api/http';
import { useToast } from '../../context/ToastContext';
import { useConfirm } from '../../context/ConfirmContext';
import { Empty, ErrorBox, Modal, PageHeader, Spinner } from '../../components/ui';
import { dateTime } from '../../utils';

const Lbl = ({ t, children }) => <div className="mb-3"><label className="form-label small fw-semibold">{t}</label>{children}</div>;
const MS = { Pending: ['Beklemede', 'warning'], Approved: ['Onaylı', 'success'], Rejected: ['Reddedildi', 'danger'], Suspended: ['Askıda', 'secondary'] };

export function AdminMarkets() {
  const toast = useToast();
  const confirm = useConfirm();
  const [status, setStatus] = useState('Pending');
  const [list, setList] = useState(null);
  const [err, setErr] = useState('');
  const [rej, setRej] = useState(null);
  const [reason, setReason] = useState('');
  const load = useCallback(() => http.get('/admin/markets', { params: { status: status || undefined } }).then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e))), [status]);
  useEffect(() => { setList(null); load(); }, [load]);
  const act = async (id, a, body) => {
    try { await http.post(`/admin/markets/${id}/${a}`, body ?? {}); toast.success('Güncellendi.'); setRej(null); setReason(''); load(); }
    catch (e) { toast.error(errorMessage(e)); }
  };
  return (
    <>
      <PageHeader title="Market başvuruları" />
      <ul className="nav nav-pills mb-3 gap-1">{[['Pending', 'Bekleyen'], ['Approved', 'Onaylı'], ['Rejected', 'Reddedilen'], ['Suspended', 'Askıdaki'], ['', 'Tümü']].map(([v, l]) =>
        <li key={v} className="nav-item"><button className={`nav-link py-1 ${status === v ? 'active bg-success' : ''}`} onClick={() => setStatus(v)}>{l}</button></li>)}</ul>
      <ErrorBox message={err} />
      {!list ? <Spinner /> : list.length === 0 ? <Empty icon="🏪" title="Kayıt yok" /> : list.map((m) => (
        <div className="card mb-3" key={m.id}><div className="card-body">
          <div className="d-flex justify-content-between"><h6>{m.name}</h6><span className={`badge text-bg-${MS[m.status]?.[1]} align-self-start`}>{MS[m.status]?.[0]}</span></div>
          <div className="small">Sahibi: {m.ownerName} · {m.ownerEmail} · 📞 {m.phone}</div>
          <div className="small text-muted">{m.addressLine}, {m.district}/{m.city} · Başvuru: {dateTime(m.createdAt)}</div>
          {m.rejectionReason && <div className="small text-danger">Red nedeni: {m.rejectionReason}</div>}
          <div className="mt-2 d-flex gap-2">
            {m.status !== 'Approved' && <button className="btn btn-sm btn-mg" onClick={() => act(m.id, 'approve')}>Onayla</button>}
            {m.status === 'Pending' && <button className="btn btn-sm btn-outline-danger" onClick={() => setRej(m)}>Reddet</button>}
            {m.status === 'Approved' && <button className="btn btn-sm btn-outline-secondary" onClick={async () => (await confirm({ title: 'Marketi askıya al', message: `"${m.name}" askıya alınsın mı? Askıdaki market sipariş alamaz.`, confirmText: 'Askıya al' })) && act(m.id, 'suspend')}>Askıya al</button>}
          </div>
        </div></div>))}
      {rej && <Modal title={`Reddet: ${rej.name}`} onClose={() => setRej(null)} footer={<button className="btn btn-danger" disabled={reason.trim().length < 3} onClick={() => act(rej.id, 'reject', { reason })}>Reddet</button>}>
        <Lbl t="Red nedeni"><textarea className="form-control" rows={3} value={reason} onChange={(e) => setReason(e.target.value)} /></Lbl></Modal>}
    </>
  );
}

export function AdminCategories() {
  return (
    <>
      <PageHeader title="Kategoriler" />
      <p className="text-muted small">Kategoriler tüm marketlerde ortaktır. Her market kendi ürünlerini panelinden ekler ve bu kategorilerden birini seçer. Pasif kategori yeni ürünlerde seçilemez.</p>
      <Categories />
    </>
  );
}

function Categories() {
  const toast = useToast();
  const [list, setList] = useState(null);
  const [name, setName] = useState('');
  const [err, setErr] = useState('');
  const load = useCallback(() => http.get('/admin/categories').then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e))), []);
  useEffect(() => { load(); }, [load]);
  const add = async (e) => {
    e.preventDefault(); setErr('');
    try { await http.post('/admin/categories', { name, sortOrder: (list?.length ?? 0) + 1 }); setName(''); toast.success('Kategori eklendi.'); load(); }
    catch (x) { setErr(errorMessage(x)); }
  };
  const toggle = async (c) => { try { await http.patch(`/admin/categories/${c.id}/toggle`); load(); } catch (x) { toast.error(errorMessage(x)); } };
  return (
    <>
      <form className="d-flex gap-2 mb-3" onSubmit={add}><input className="form-control" placeholder="Yeni kategori adı" value={name} onChange={(e) => setName(e.target.value)} minLength={2} required /><button className="btn btn-mg text-nowrap">Ekle</button></form>
      <ErrorBox message={err} />
      {!list ? <Spinner /> : <div className="card"><ul className="list-group list-group-flush">{list.map((c) => (
        <li key={c.id} className="list-group-item d-flex justify-content-between align-items-center"><span className={c.isActive ? '' : 'text-muted text-decoration-line-through'}>{c.name}</span>
          <button className="btn btn-sm btn-outline-secondary" onClick={() => toggle(c)}>{c.isActive ? 'Pasifleştir' : 'Aktifleştir'}</button></li>))}</ul></div>}
    </>
  );
}

/* ---------------- İadeler ---------------- */
const RS = { Pending: ['Kuyrukta', 'warning'], Processing: ['İşleniyor', 'warning'], Succeeded: ['İade edildi', 'success'], Failed: ['Başarısız — müdahale gerekli', 'danger'] };

/** Online ödemesi alınmış ama reddedilen/iptal edilen siparişlerin iadeleri. Başarısız olanlar burada çözülür. */
export function AdminRefunds() {
  const toast = useToast();
  const confirm = useConfirm();
  const [status, setStatus] = useState('Failed');
  const [list, setList] = useState(null);
  const [err, setErr] = useState('');
  const [manual, setManual] = useState(null);
  const [note, setNote] = useState('');
  const load = useCallback(() => http.get('/admin/refunds', { params: { status: status || undefined } }).then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e))), [status]);
  useEffect(() => { setList(null); load(); }, [load]);
  const retry = async (r) => {
    if (!(await confirm({ title: 'İadeyi yeniden dene', message: 'İade ödeme kuruluşuna yeniden gönderilsin mi? Sonucu belirsiz kalmış bir iadeyse önce ödeme kuruluşu panelinden iadenin yapılmadığını kontrol edin.', confirmText: 'Yeniden dene', danger: false }))) return;
    try { await http.post(`/admin/refunds/${r.id}/retry`); toast.success('İade yeniden denendi.'); load(); }
    catch (e) { toast.error(errorMessage(e)); load(); }
  };
  const markManual = async () => {
    try { await http.post(`/admin/refunds/${manual.id}/mark-manual`, { note }); toast.success('İade elle yapıldı olarak kapatıldı.'); setManual(null); setNote(''); load(); }
    catch (e) { toast.error(errorMessage(e)); }
  };
  return (
    <>
      <PageHeader title="İadeler" />
      <p className="small text-muted">Market reddettiğinde veya sipariş iptal olduğunda online ödemeler otomatik iade edilir. Otomatik iadesi başarısız olan ya da sonucu belirsiz kalanlar burada listelenir.</p>
      <ul className="nav nav-pills mb-3 gap-1">{[['Failed', 'Müdahale gereken'], ['Pending', 'Kuyrukta'], ['Succeeded', 'Tamamlanan'], ['', 'Tümü']].map(([v, l]) =>
        <li key={v} className="nav-item"><button className={`nav-link py-1 ${status === v ? 'active bg-success' : ''}`} onClick={() => setStatus(v)}>{l}</button></li>)}</ul>
      <ErrorBox message={err} />
      {!list ? <Spinner /> : list.length === 0 ? <Empty icon="💳" title="Kayıt yok" /> : list.map((r) => (
        <div className="card mb-3" key={r.id}><div className="card-body">
          <div className="d-flex justify-content-between flex-wrap gap-2">
            <div><strong>{r.orderNumber}</strong> · {r.marketName} · {r.customerName}
              {r.isTest && <span className="badge text-bg-dark ms-1">TEST</span>}
              <div className="small text-muted">{dateTime(r.createdAt)} · {r.attempts} deneme{r.providerPaymentId && ` · iyzico ödeme no: ${r.providerPaymentId}`}</div></div>
            <div className="text-end"><span className={`badge text-bg-${RS[r.status]?.[1]}`}>{RS[r.status]?.[0]}</span>
              <div className="fw-bold">{new Intl.NumberFormat('tr-TR', { style: 'currency', currency: 'TRY' }).format(r.amount)}</div></div>
          </div>
          <div className="small mt-1">Neden: {r.reason}</div>
          {r.lastError && <div className="small text-danger">Son hata: {r.lastError}</div>}
          {r.resolutionNote && <div className="small text-muted">Not: {r.resolutionNote}</div>}
          {r.status === 'Failed' && (
            <div className="d-flex gap-2 mt-2">
              <button className="btn btn-sm btn-mg" onClick={() => retry(r)}>Yeniden dene</button>
              <button className="btn btn-sm btn-outline-secondary" onClick={() => setManual(r)}>Elle iade edildi olarak işaretle</button>
            </div>
          )}
        </div></div>))}
      {manual && (
        <Modal title={`Elle iade — ${manual.orderNumber}`} onClose={() => setManual(null)}
          footer={<button className="btn btn-mg" disabled={note.trim().length < 3} onClick={markManual}>Kaydet</button>}>
          <p className="small">İadeyi ödeme kuruluşu panelinden yaptıysanız sistemde kapatın. Müşteriye "iadeniz yapıldı" bildirimi gönderilir.</p>
          <Lbl t="Açıklama (ör. iyzico panelinden iade, tarih)"><textarea className="form-control" rows={2} value={note} onChange={(e) => setNote(e.target.value)} /></Lbl>
        </Modal>
      )}
    </>
  );
}

/* ---------------- Yorum moderasyonu ---------------- */
const AUDIT = { Created: 'Oluşturuldu', Edited: 'Düzenlendi', Deleted: 'Müşteri sildi', Restored: 'Yeniden yazıldı', Hidden: 'Gizlendi', Shown: 'Yeniden gösterildi' };
const ACTOR = { Customer: 'Müşteri', Admin: 'Yönetici', Market: 'Market', System: 'Sistem' };

/** Yönetici yorumları silemez; açık kurallara göre gizler/gösterir. Her işlem denetim geçmişine yazılır. */
export function AdminReviews() {
  const toast = useToast();
  const [filter, setFilter] = useState('');
  const [list, setList] = useState(null);
  const [rules, setRules] = useState([]);
  const [err, setErr] = useState('');
  const [hide, setHide] = useState(null);
  const [rule, setRule] = useState('');
  const [note, setNote] = useState('');
  const [history, setHistory] = useState(null);
  const load = useCallback(() => http.get('/admin/reviews', { params: { visible: filter === '' || filter === 'deleted' ? undefined : filter === 'visible', includeDeleted: filter === 'deleted' } })
    .then((r) => setList(filter === 'deleted' ? r.data.filter((x) => x.isDeleted) : r.data)).catch((e) => setErr(errorMessage(e))), [filter]);
  useEffect(() => { setList(null); load(); }, [load]);
  useEffect(() => { http.get('/admin/reviews/moderation-rules').then((r) => setRules(r.data)).catch(() => {}); }, []);
  const setVisibility = async (r, isVisible, body = {}) => {
    try { await http.patch(`/admin/reviews/${r.id}/visibility`, { isVisible, ...body }); toast.success(isVisible ? 'Yorum yeniden gösteriliyor.' : 'Yorum gizlendi.'); setHide(null); setRule(''); setNote(''); load(); }
    catch (e) { toast.error(errorMessage(e)); }
  };
  const openHistory = async (r) => {
    try { const { data } = await http.get(`/admin/reviews/${r.id}/history`); setHistory({ r, items: data }); } catch (e) { toast.error(errorMessage(e)); }
  };
  return (
    <>
      <PageHeader title="Yorum moderasyonu" />
      <div className="small text-muted mb-2">Gizleme kuralları: {rules.join(' · ')}</div>
      <ul className="nav nav-pills mb-3 gap-1">{[['', 'Tümü'], ['visible', 'Görünür'], ['hidden', 'Gizlenen'], ['deleted', 'Müşterinin sildikleri']].map(([v, l]) =>
        <li key={v} className="nav-item"><button className={`nav-link py-1 ${filter === v ? 'active bg-success' : ''}`} onClick={() => setFilter(v)}>{l}</button></li>)}</ul>
      <ErrorBox message={err} />
      {!list ? <Spinner /> : list.length === 0 ? <Empty icon="⭐" title="Yorum yok" /> : list.map((r) => (
        <div className="card mb-2" key={r.id}><div className="card-body py-2">
          <div className="d-flex justify-content-between flex-wrap gap-1">
            <span><strong style={{ color: '#f59e0b' }}>{'★'.repeat(r.rating)}{'☆'.repeat(5 - r.rating)}</strong> {r.rating}/5 · {r.marketName} · {r.customerName} · {r.orderNumber}</span>
            <span className="small text-muted">{dateTime(r.createdAt)}</span>
          </div>
          {r.comment && <div className="mt-1" style={{ whiteSpace: 'pre-wrap' }}>"{r.comment}"</div>}
          <div className="d-flex gap-2 align-items-center mt-1 flex-wrap">
            {r.isDeleted ? <span className="badge text-bg-secondary">Müşteri sildi</span>
              : r.isVisible ? <span className="badge text-bg-success">Görünür</span> : <span className="badge text-bg-danger">Gizli: {r.hiddenReason}</span>}
            {!r.isDeleted && (r.isVisible
              ? <button className="btn btn-sm btn-outline-danger" onClick={() => setHide(r)}>Gizle</button>
              : <button className="btn btn-sm btn-outline-success" onClick={() => setVisibility(r, true)}>Yeniden göster</button>)}
            <button className="btn btn-sm btn-link" onClick={() => openHistory(r)}>Geçmiş</button>
          </div>
        </div></div>))}
      {hide && (
        <Modal title="Yorumu gizle" onClose={() => setHide(null)} footer={<button className="btn btn-danger" disabled={!rule} onClick={() => setVisibility(hide, false, { rule, note: note.trim() || null })}>Gizle</button>}>
          <div className="small mb-2">"{hide.comment ?? '(metin yok)'}"</div>
          <Lbl t="Moderasyon kuralı *"><select className="form-select" value={rule} onChange={(e) => setRule(e.target.value)}>
            <option value="">Seçin</option>{rules.map((x) => <option key={x}>{x}</option>)}</select></Lbl>
          <Lbl t="Not (isteğe bağlı)"><input className="form-control" maxLength={200} value={note} onChange={(e) => setNote(e.target.value)} /></Lbl>
          <div className="form-text">Gizlenen yorum herkese açık listelerden ve ortalamadan çıkar; kayıt ve geçmişi korunur.</div>
        </Modal>
      )}
      {history && (
        <Modal title={`Denetim geçmişi — ${history.r.orderNumber}`} onClose={() => setHistory(null)}>
          {history.items.map((a, i) => (
            <div key={i} className="border-bottom py-1 small">
              <strong>{AUDIT[a.action] ?? a.action}</strong> · {ACTOR[a.actorType] ?? a.actorType} · {dateTime(a.createdAt)}
              {a.oldRating != null && <div className="text-muted">Önce: {a.oldRating}★ {a.oldComment && `"${a.oldComment}"`}</div>}
              {a.newRating != null && <div>Sonra: {a.newRating}★ {a.newComment && `"${a.newComment}"`}</div>}
              {a.note && <div>Not: {a.note}</div>}
            </div>
          ))}
        </Modal>
      )}
    </>
  );
}
