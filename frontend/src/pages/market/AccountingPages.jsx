import { useCallback, useEffect, useMemo, useState } from 'react';
import { Link, useSearchParams } from 'react-router-dom';
import http, { errorMessage } from '../../api/http';
import { useToast } from '../../context/ToastContext';
import { useConfirm } from '../../context/ConfirmContext';
import { Empty, ErrorBox, Modal, PageHeader, Spinner } from '../../components/ui';
import {
  balanceCls, balanceLabel, CARI_MOVE, CARI_TYPE, dateTime, fromLocalInput, money, PAY_METHOD, qty, toLocalInput, unitLabel
} from '../../utils';

const Lbl = ({ t, children }) => <div className="mb-3"><label className="form-label small fw-semibold">{t}</label>{children}</div>;
const round2 = (n) => Math.round((Number(n) + Number.EPSILON) * 100) / 100;

/* =====================================================================
   Ortak: fatura satır düzenleyici (Alış Yap + fatura düzenleme)
   ===================================================================== */
/** lines: [{ marketProductId, name, unit, quantity, unitPrice }] · priceOf(p): ürün eklenince önerilen birim fiyat */
export function LineEditor({ lines, setLines, priceOf, priceLabel = 'Birim fiyat', allowInactive = [] }) {
  const [q, setQ] = useState('');
  const [hits, setHits] = useState([]);
  useEffect(() => {
    if (!q.trim()) { setHits([]); return undefined; }
    const t = setTimeout(() => http.get('/panel/products', { params: { q } })
      .then((r) => setHits(r.data.filter((p) => p.isActive || allowInactive.includes(p.id)).slice(0, 12))).catch(() => {}), 200);
    return () => clearTimeout(t);
  }, [q]); // eslint-disable-line react-hooks/exhaustive-deps

  const add = (p) => {
    setLines((ls) => {
      const i = ls.findIndex((l) => l.marketProductId === p.id);
      if (i >= 0) { const c = [...ls]; c[i] = { ...c[i], quantity: +(Number(c[i].quantity) + 1).toFixed(3) }; return c; }
      return [...ls, { marketProductId: p.id, name: p.name, unit: p.unit, quantity: 1, unitPrice: priceOf(p) ?? '' }];
    });
    setQ(''); setHits([]);
  };
  // Barkod okuyucu Enter gönderir: tam barkod eşleşmesi veya tek sonuç → ekle
  const onEnter = (e) => {
    if (e.key !== 'Enter') return;
    e.preventDefault();
    const hit = hits.find((p) => p.barcode && p.barcode === q.trim()) ?? (hits.length === 1 ? hits[0] : null);
    if (hit) add(hit);
  };
  const upd = (i, k, v) => setLines((ls) => ls.map((l, j) => (j === i ? { ...l, [k]: v } : l)));
  const total = lines.reduce((s, l) => s + round2(Number(l.quantity || 0) * Number(l.unitPrice || 0)), 0);

  return (
    <>
      <div className="position-relative mb-2">
        <input className="form-control" placeholder="Ürün adı yazın veya barkod okutun (Enter)" value={q} onChange={(e) => setQ(e.target.value)} onKeyDown={onEnter} />
        {hits.length > 0 && (
          <div className="list-group position-absolute w-100 shadow-sm" style={{ zIndex: 20, maxHeight: 280, overflowY: 'auto' }}>
            {hits.map((p) => (
              <button type="button" key={p.id} className="list-group-item list-group-item-action d-flex justify-content-between" onClick={() => add(p)}>
                <span>{p.name} <small className="text-muted">{p.barcode ?? 'Barkodsuz'} · stok {qty(p.onHand, p.unit)}</small></span>
                <small className="text-muted">{unitLabel(p.unit)}</small>
              </button>))}
          </div>)}
      </div>
      {lines.length === 0 ? <div className="text-muted small border rounded p-3 text-center mb-2">Henüz ürün eklenmedi. Yukarıdan arayıp ekleyin.</div> : (
        <div className="table-responsive"><table className="table table-sm align-middle">
          <thead><tr><th>Ürün</th><th style={{ width: 120 }}>Miktar</th><th style={{ width: 140 }}>{priceLabel} (₺)</th><th className="text-end">Tutar</th><th /></tr></thead>
          <tbody>{lines.map((l, i) => (
            <tr key={`${l.marketProductId}-${i}`}>
              <td>{l.name}</td>
              <td><div className="input-group input-group-sm">
                <input type="number" min="0" step={l.unit === 'Kilogram' ? '0.001' : '1'} className="form-control" value={l.quantity} onChange={(e) => upd(i, 'quantity', e.target.value)} />
                <span className="input-group-text">{unitLabel(l.unit)}</span></div></td>
              <td><input type="number" min="0" step="0.01" className="form-control form-control-sm" value={l.unitPrice} onChange={(e) => upd(i, 'unitPrice', e.target.value)} /></td>
              <td className="text-end">{money(round2(Number(l.quantity || 0) * Number(l.unitPrice || 0)))}</td>
              <td className="text-end"><button type="button" className="btn btn-sm btn-link text-danger" onClick={() => setLines((ls) => ls.filter((_, j) => j !== i))}>✕</button></td>
            </tr>))}</tbody>
          <tfoot><tr><th colSpan={3} className="text-end">Genel toplam</th><th className="text-end fs-6">{money(total)}</th><th /></tr></tfoot>
        </table></div>)}
    </>
  );
}

/** Satırları API formatına çevirir; hatalıysa mesaj döner. */
function linesPayload(lines) {
  if (lines.length === 0) return { error: 'En az bir ürün ekleyin.' };
  for (const l of lines) {
    const qn = Number(l.quantity), pn = Number(l.unitPrice);
    if (!(qn > 0)) return { error: `"${l.name}" için miktar 0'dan büyük olmalıdır.` };
    if (l.unit !== 'Kilogram' && !Number.isInteger(qn)) return { error: `"${l.name}" adetli üründür, miktar tam sayı olmalıdır.` };
    if (l.unitPrice === '' || !(pn >= 0)) return { error: `"${l.name}" için birim fiyat girin.` };
  }
  return { items: lines.map((l) => ({ marketProductId: l.marketProductId, quantity: Number(l.quantity), unitPrice: Number(l.unitPrice) })) };
}

function PayButtons({ value, onChange, options }) {
  return (
    <div className="btn-group w-100 flex-wrap">
      {options.map((m) => (
        <button type="button" key={m} className={`btn ${value === m ? 'btn-mg' : 'btn-outline-secondary'}`} onClick={() => onChange(m)}>{PAY_METHOD[m]}</button>))}
    </div>
  );
}

/* =====================================================================
   Cari hesaplar
   ===================================================================== */
export function CariAccounts() {
  const toast = useToast();
  const [list, setList] = useState(null);
  const [q, setQ] = useState('');
  const [type, setType] = useState('');
  const [err, setErr] = useState('');
  const [form, setForm] = useState(null);   // null | {} | cari
  const [detail, setDetail] = useState(null); // cari id
  const [del, setDel] = useState(null);
  const load = useCallback(() => http.get('/panel/cari', { params: { q: q || undefined, type: type || undefined } })
    .then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e))), [q, type]);
  useEffect(() => { const t = setTimeout(load, 250); return () => clearTimeout(t); }, [load]);

  const sums = useMemo(() => (list ?? []).reduce((s, c) => ({
    receivable: s.receivable + (c.balance > 0 ? c.balance : 0), payable: s.payable + (c.balance < 0 ? -c.balance : 0)
  }), { receivable: 0, payable: 0 }), [list]);

  const remove = async () => {
    try { await http.delete(`/panel/cari/${del.id}`); toast.success('Cari silindi.'); setDel(null); load(); }
    catch (e) { toast.error(errorMessage(e)); setDel(null); }
  };

  return (
    <>
      <PageHeader title="Cari hesaplar"><button className="btn btn-mg btn-sm" onClick={() => setForm({})}>+ Yeni cari</button></PageHeader>
      <div className="row g-3 mb-3">
        <div className="col-6 col-lg-3"><div className="card stat-card"><div className="card-body"><div className="small text-muted">Toplam alacağımız</div><div className="fs-5 fw-bold text-success">{money(sums.receivable)}</div><div className="small text-muted">Carilerin bize borcu</div></div></div></div>
        <div className="col-6 col-lg-3"><div className="card stat-card"><div className="card-body"><div className="small text-muted">Toplam borcumuz</div><div className="fs-5 fw-bold text-danger">{money(sums.payable)}</div><div className="small text-muted">Carilere borcumuz</div></div></div></div>
      </div>
      <div className="d-flex gap-2 mb-3">
        <input className="form-control" placeholder="Ad, telefon veya vergi no ara..." value={q} onChange={(e) => setQ(e.target.value)} />
        <select className="form-select" style={{ maxWidth: 200 }} value={type} onChange={(e) => setType(e.target.value)}>
          <option value="">Tüm cariler</option><option value="Supplier">Tedarikçiler</option><option value="Customer">Müşteriler</option>
        </select>
      </div>
      <ErrorBox message={err} />
      {!list ? <Spinner /> : list.length === 0 ? <Empty icon="📒" title="Cari bulunamadı">"Yeni cari" ile tedarikçi veya müşteri ekleyin.</Empty> : (
        <div className="card"><div className="table-responsive"><table className="table align-middle mb-0">
          <thead><tr><th>Cari</th><th>Tür</th><th>Telefon</th><th className="text-end">Bakiye</th><th /></tr></thead>
          <tbody>{list.map((c) => (
            <tr key={c.id}>
              <td><button className="btn btn-link p-0 text-start" onClick={() => setDetail(c.id)}>{c.name}</button>{c.taxNumber && <div className="small text-muted">VKN/TC: {c.taxNumber}</div>}</td>
              <td><span className="badge text-bg-light border">{CARI_TYPE[c.type]}</span></td>
              <td>{c.phone ?? '—'}</td>
              <td className={`text-end fw-bold ${balanceCls(c.balance)}`}>{money(Math.abs(c.balance))}<div className="small fw-normal">{balanceLabel(c.balance)}</div></td>
              <td className="text-end text-nowrap">
                <button className="btn btn-sm btn-outline-success me-1" onClick={() => setDetail(c.id)}>Ekstre / İşlem</button>
                <button className="btn btn-sm btn-outline-secondary me-1" onClick={() => setForm(c)}>Düzenle</button>
                <button className="btn btn-sm btn-outline-danger" onClick={() => setDel(c)}>Sil</button></td>
            </tr>))}</tbody>
        </table></div></div>)}
      <p className="small text-muted mt-2">Bakiye = borç − alacak. <span className="text-success">Borçlu</span>: cari size borçlu · <span className="text-danger">Alacaklı</span>: siz cariye borçlusunuz.</p>

      {form && <CariFormModal cari={form.id ? form : null} onClose={() => setForm(null)} onDone={() => { setForm(null); toast.success('Cari kaydedildi.'); load(); }} />}
      {detail && <CariDetailModal id={detail} onClose={() => { setDetail(null); load(); }} />}
      {del && <Modal title="Cariyi sil" onClose={() => setDel(null)} footer={<><button className="btn btn-outline-secondary" onClick={() => setDel(null)}>Vazgeç</button><button className="btn btn-danger" onClick={remove}>Sil</button></>}>
        <p className="mb-1"><strong>{del.name}</strong> silinsin mi?</p>
        <div className="small text-muted">Bakiyesi sıfır olmayan cari silinemez. Silinen carinin geçmiş faturaları korunur.</div>
      </Modal>}
    </>
  );
}

const emptyCari = { name: '', type: 'Supplier', phone: '', email: '', taxNumber: '', taxOffice: '', address: '', note: '' };

export function CariFormModal({ cari, onClose, onDone }) {
  const [f, setF] = useState(() => (cari ? Object.fromEntries(Object.keys(emptyCari).map((k) => [k, cari[k] ?? ''])) : emptyCari));
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const set = (k) => (e) => { const v = e.target.value; setF((s) => ({ ...s, [k]: v })); };
  const save = async () => {
    if (f.name.trim().length < 2) return setErr('Cari adı en az 2 karakter olmalıdır.');
    if (f.taxNumber && !/^\d{10,11}$/.test(f.taxNumber)) return setErr('Vergi no 10, TC kimlik no 11 haneli olmalıdır.');
    setErr(''); setBusy(true);
    const body = Object.fromEntries(Object.entries(f).map(([k, v]) => [k, typeof v === 'string' && v.trim() === '' ? null : v]));
    try {
      const r = cari ? await http.put(`/panel/cari/${cari.id}`, body) : await http.post('/panel/cari', body);
      onDone(r.data);
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  return (
    <Modal title={cari ? `Düzenle: ${cari.name}` : 'Yeni cari'} onClose={onClose} footer={<button className="btn btn-mg" disabled={busy} onClick={save}>Kaydet</button>}>
      <ErrorBox message={err} />
      <Lbl t="Cari adı / ünvan *"><input className="form-control" autoFocus value={f.name} onChange={set('name')} maxLength={150} /></Lbl>
      <div className="row">
        <div className="col-sm-6"><Lbl t="Tür"><select className="form-select" value={f.type} onChange={set('type')}>
          {Object.entries(CARI_TYPE).map(([k, v]) => <option key={k} value={k}>{v}</option>)}</select></Lbl></div>
        <div className="col-sm-6"><Lbl t="Telefon"><input className="form-control" value={f.phone} onChange={set('phone')} maxLength={20} /></Lbl></div>
      </div>
      <div className="row">
        <div className="col-sm-6"><Lbl t="Vergi no / TC kimlik no"><input className="form-control" inputMode="numeric" value={f.taxNumber} onChange={set('taxNumber')} maxLength={11} /></Lbl></div>
        <div className="col-sm-6"><Lbl t="Vergi dairesi"><input className="form-control" value={f.taxOffice} onChange={set('taxOffice')} maxLength={100} /></Lbl></div>
      </div>
      <Lbl t="E-posta"><input type="email" className="form-control" value={f.email} onChange={set('email')} maxLength={200} /></Lbl>
      <Lbl t="Adres"><input className="form-control" value={f.address} onChange={set('address')} maxLength={300} /></Lbl>
      <Lbl t="Not"><input className="form-control" value={f.note} onChange={set('note')} maxLength={500} /></Lbl>
    </Modal>
  );
}

const MOVE_ACTIONS = [
  { type: 'Collection', label: '💰 Tahsilat yap', cls: 'btn-success', hint: 'Cariden para aldınız. Carinin borcu azalır (cari alacaklanır).', method: true },
  { type: 'Payment', label: '💸 Ödeme yap', cls: 'btn-outline-danger', hint: 'Cariye para ödediniz. Ona olan borcunuz azalır (cari borçlanır).', method: true },
  { type: 'Credit', label: '➕ Alacaklandır', cls: 'btn-outline-secondary', hint: 'Cariye alacak yazılır; ona olan borcunuz artar (ör. iade, fiyat farkı, açılış bakiyesi).', method: false },
  { type: 'Debit', label: '➖ Borçlandır', cls: 'btn-outline-secondary', hint: 'Cariye borç yazılır; carinin size borcu artar (ör. veresiye satış, açılış bakiyesi).', method: false }
];

function CariDetailModal({ id, onClose }) {
  const toast = useToast();
  const confirm = useConfirm();
  const [d, setD] = useState(null);
  const [err, setErr] = useState('');
  const [act, setAct] = useState(null);
  const load = useCallback(() => http.get(`/panel/cari/${id}`).then((r) => setD(r.data)).catch((e) => setErr(errorMessage(e))), [id]);
  useEffect(() => { load(); }, [load]);
  const delMove = async (m) => {
    if (!(await confirm({ title: 'Hareketi sil', message: `${CARI_MOVE[m.type]} hareketi (${money(m.debit || m.credit)}) silinsin mi?`, confirmText: 'Sil' }))) return;
    try { setD((await http.delete(`/panel/cari/${id}/movements/${m.id}`)).data); toast.success('Hareket silindi.'); }
    catch (e) { toast.error(errorMessage(e)); }
  };
  const c = d?.cari;
  return (
    <Modal size="lg" title={c ? `Cari ekstre: ${c.name}` : 'Cari ekstre'} onClose={onClose}>
      <ErrorBox message={err} />
      {!d ? <Spinner /> : (
        <>
          <div className="d-flex flex-wrap justify-content-between align-items-center gap-2 mb-3">
            <div>
              <div className="small text-muted">Bakiye</div>
              <div className={`fs-4 fw-bold ${balanceCls(c.balance)}`}>{money(Math.abs(c.balance))} <span className="fs-6">{balanceLabel(c.balance)}</span></div>
              <div className="small text-muted">Toplam borç {money(c.totalDebit)} · Toplam alacak {money(c.totalCredit)}</div>
            </div>
            <Link to={`/panel/faturalar?cariId=${c.id}`} className="btn btn-sm btn-outline-secondary" onClick={onClose}>Alış faturaları →</Link>
          </div>
          <div className="d-flex flex-wrap gap-2 mb-3">
            {MOVE_ACTIONS.map((a) => <button key={a.type} className={`btn btn-sm ${a.cls}`} onClick={() => setAct(a)}>{a.label}</button>)}
          </div>
          {d.movements.length === 0 ? <div className="text-muted small">Hareket yok.</div> : (
            <div className="table-responsive" style={{ maxHeight: 380 }}><table className="table table-sm align-middle mb-0">
              <thead><tr><th>Tarih</th><th>İşlem</th><th>Açıklama</th><th className="text-end">Borç</th><th className="text-end">Alacak</th><th className="text-end">Bakiye</th><th /></tr></thead>
              <tbody>{d.movements.map((m) => (
                <tr key={m.id}>
                  <td className="text-nowrap small">{dateTime(m.date)}</td>
                  <td>{CARI_MOVE[m.type] ?? m.type}{m.paymentMethod && <div className="small text-muted">{PAY_METHOD[m.paymentMethod]}</div>}</td>
                  <td className="small">{m.description}</td>
                  <td className="text-end">{m.debit ? money(m.debit) : ''}</td>
                  <td className="text-end">{m.credit ? money(m.credit) : ''}</td>
                  <td className={`text-end small ${balanceCls(m.balance)}`}>{money(Math.abs(m.balance))} {m.balance !== 0 && (m.balance > 0 ? '(B)' : '(A)')}</td>
                  <td>{m.canDelete && <button className="btn btn-sm btn-link text-danger p-0" title="Hareketi sil" onClick={() => delMove(m)}>✕</button>}</td>
                </tr>))}</tbody>
            </table></div>)}
          <div className="small text-muted mt-2">(B) borçlu · (A) alacaklı. Alış faturasından gelen hareketler faturadan yönetilir.</div>
        </>)}
      {act && c && <CariMovementModal cari={c} action={act} onClose={() => setAct(null)}
        onDone={(data) => { setAct(null); setD(data); toast.success(`${CARI_MOVE[act.type]} kaydedildi.`); }} />}
    </Modal>
  );
}

function CariMovementModal({ cari, action, onClose, onDone }) {
  const [amount, setAmount] = useState('');
  const [method, setMethod] = useState('Cash');
  const [date, setDate] = useState(toLocalInput());
  const [desc, setDesc] = useState('');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const save = async () => {
    if (!(Number(amount) > 0)) return setErr('Tutar 0\'dan büyük olmalıdır.');
    setErr(''); setBusy(true);
    try {
      const r = await http.post(`/panel/cari/${cari.id}/movements`, {
        type: action.type, amount: Number(amount), paymentMethod: action.method ? method : null, date: fromLocalInput(date), description: desc.trim() || null
      });
      onDone(r.data);
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  return (
    <Modal title={`${CARI_MOVE[action.type]}: ${cari.name}`} onClose={onClose} footer={<button className="btn btn-mg" disabled={busy} onClick={save}>Kaydet</button>}>
      <ErrorBox message={err} />
      <div className="alert alert-light border small">{action.hint}</div>
      <Lbl t="Tutar (₺) *"><input type="number" step="0.01" min="0.01" className="form-control" autoFocus value={amount} onChange={(e) => setAmount(e.target.value)} /></Lbl>
      {action.method && <Lbl t="Ödeme şekli"><PayButtons value={method} onChange={setMethod} options={['Cash', 'Card', 'Transfer']} /></Lbl>}
      <Lbl t="Tarih"><input type="datetime-local" className="form-control" value={date} onChange={(e) => setDate(e.target.value)} /></Lbl>
      <Lbl t="Açıklama"><input className="form-control" value={desc} onChange={(e) => setDesc(e.target.value)} maxLength={300} /></Lbl>
    </Modal>
  );
}

/* =====================================================================
   Alış Yap
   ===================================================================== */
export function PurchaseEntry() {
  const toast = useToast();
  const [caris, setCaris] = useState(null);
  const [f, setF] = useState({ cariAccountId: '', documentNo: '', invoiceDate: toLocalInput(), note: '' });
  const [lines, setLines] = useState([]);
  const [method, setMethod] = useState('OpenAccount');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const [newCari, setNewCari] = useState(false);
  const [last, setLast] = useState(null);
  const loadCaris = useCallback(() => http.get('/panel/cari', { params: { type: 'Supplier' } }).then((r) => setCaris(r.data)).catch((e) => setErr(errorMessage(e))), []);
  useEffect(() => { loadCaris(); }, [loadCaris]);
  const set = (k) => (e) => { const v = e.target.value; setF((s) => ({ ...s, [k]: v })); };

  const save = async () => {
    if (!f.cariAccountId) return setErr('Ürünlerin alındığı cariyi seçin.');
    const p = linesPayload(lines);
    if (p.error) return setErr(p.error);
    setErr(''); setBusy(true);
    try {
      const r = await http.post('/panel/purchases', {
        cariAccountId: Number(f.cariAccountId), documentNo: f.documentNo.trim() || null, invoiceDate: fromLocalInput(f.invoiceDate),
        paymentMethod: method, note: f.note.trim() || null, items: p.items
      });
      setLast(r.data); toast.success(`Alış kaydedildi (${r.data.invoiceNo}). Stoklar güncellendi.`);
      setLines([]); setF((s) => ({ ...s, documentNo: '', note: '', invoiceDate: toLocalInput() })); setMethod('OpenAccount');
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  const total = lines.reduce((s, l) => s + round2(Number(l.quantity || 0) * Number(l.unitPrice || 0)), 0);
  const cari = caris?.find((c) => String(c.id) === String(f.cariAccountId));

  return (
    <>
      <PageHeader title="Alış yap"><Link to="/panel/faturalar?kind=purchase" className="btn btn-outline-secondary btn-sm">Alış faturaları</Link></PageHeader>
      {last && <div className="alert alert-success d-flex justify-content-between align-items-center">
        <span><strong>{last.invoiceNo}</strong> kaydedildi · {last.cariName} · {money(last.totalAmount)} · {PAY_METHOD[last.paymentMethod]}</span>
        <button className="btn-close" onClick={() => setLast(null)} /></div>}
      <ErrorBox message={err} />
      <div className="row g-3">
        <div className="col-lg-8">
          <div className="card"><div className="card-body">
            <h6 className="mb-3">1. Cari ve belge</h6>
            <div className="row">
              <div className="col-md-6"><Lbl t="Cari (tedarikçi) *">
                <div className="input-group">
                  <select className="form-select" value={f.cariAccountId} onChange={set('cariAccountId')}>
                    <option value="">{caris ? 'Cari seçin' : 'Yükleniyor...'}</option>
                    {(caris ?? []).map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
                  </select>
                  <button type="button" className="btn btn-outline-secondary" title="Yeni cari" onClick={() => setNewCari(true)}>+</button>
                </div>
                {cari && <div className={`small mt-1 ${balanceCls(cari.balance)}`}>Bakiye: {money(Math.abs(cari.balance))} {balanceLabel(cari.balance)}</div>}
              </Lbl></div>
              <div className="col-md-3"><Lbl t="Belge / fatura no"><input className="form-control" value={f.documentNo} onChange={set('documentNo')} maxLength={50} /></Lbl></div>
              <div className="col-md-3"><Lbl t="Tarih"><input type="datetime-local" className="form-control" value={f.invoiceDate} onChange={set('invoiceDate')} /></Lbl></div>
            </div>
            <h6 className="mb-2 mt-2">2. Alınan ürünler</h6>
            <LineEditor lines={lines} setLines={setLines} priceOf={(p) => p.purchasePrice} priceLabel="Alış fiyatı" />
            <div className="form-text">Kaydedince ürünler stoğa eklenir ve ürün kartındaki alış fiyatı bu fiyatla güncellenir. Listede olmayan ürünü önce <Link to="/panel/urunler">Ürünler</Link> sayfasından ekleyin.</div>
          </div></div>
        </div>
        <div className="col-lg-4">
          <div className="card"><div className="card-body">
            <h6 className="mb-3">3. Ödeme</h6>
            <div className="d-flex justify-content-between fs-5 fw-bold mb-3"><span>Toplam</span><span>{money(total)}</span></div>
            <Lbl t="Ödeme şekli"><div className="d-grid gap-2">
              {['OpenAccount', 'Cash', 'Card', 'Transfer'].map((m) => (
                <button type="button" key={m} className={`btn ${method === m ? 'btn-mg' : 'btn-outline-secondary'}`} onClick={() => setMethod(m)}>{PAY_METHOD[m]}</button>))}
            </div></Lbl>
            <div className="small text-muted mb-3">{method === 'OpenAccount'
              ? 'Tutar carinin hesabına alacak olarak yazılır (cariye borçlanırsınız).'
              : 'Peşin ödendi: fatura ve ödeme cari ekstresine birlikte yazılır, bakiye değişmez.'}</div>
            <Lbl t="Not"><input className="form-control" value={f.note} onChange={set('note')} maxLength={500} /></Lbl>
            <button className="btn btn-mg w-100" disabled={busy || lines.length === 0} onClick={save}>{busy ? 'Kaydediliyor...' : 'Alışı kaydet'}</button>
          </div></div>
        </div>
      </div>
      {newCari && <CariFormModal cari={null} onClose={() => setNewCari(false)}
        onDone={(c) => { setNewCari(false); toast.success('Cari eklendi.'); loadCaris(); setF((s) => ({ ...s, cariAccountId: String(c.id) })); }} />}
    </>
  );
}

/* =====================================================================
   Faturalar
   ===================================================================== */
const KIND = { Sale: 'Satış', Purchase: 'Alış' };
const sourceLabel = (s) => ({ Pos: 'POS', Online: 'Online', Purchase: 'Alış' }[s] ?? s);

export function Invoices() {
  const toast = useToast();
  const [sp, setSp] = useSearchParams();
  const kind = sp.get('kind') ?? '';
  const cariId = sp.get('cariId') ?? '';
  const setKind = (v) => setSp((p) => { const n = new URLSearchParams(p); if (v) n.set('kind', v); else n.delete('kind'); return n; });
  const clearCari = () => setSp((p) => { const n = new URLSearchParams(p); n.delete('cariId'); return n; });
  const [from, setFrom] = useState('');
  const [to, setTo] = useState('');
  const [deleted, setDeleted] = useState(false);
  const [list, setList] = useState(null);
  const [err, setErr] = useState('');
  const [open, setOpen] = useState(null); // {kind, id}
  const load = useCallback(() => {
    setList(null);
    http.get('/panel/invoices', { params: {
      kind: kind || undefined, cariId: cariId || undefined, deleted,
      from: from ? new Date(`${from}T00:00`).toISOString() : undefined,
      to: to ? new Date(new Date(`${to}T00:00`).getTime() + 86400000).toISOString() : undefined
    } }).then((r) => setList(r.data)).catch((e) => setErr(errorMessage(e)));
  }, [kind, cariId, from, to, deleted]);
  useEffect(() => { load(); }, [load]);

  const totals = useMemo(() => (list ?? []).reduce((s, i) => ({ ...s, [i.kind]: (s[i.kind] ?? 0) + i.totalAmount }), {}), [list]);

  return (
    <>
      <PageHeader title="Faturalar"><Link to="/panel/alis" className="btn btn-mg btn-sm">+ Alış yap</Link></PageHeader>
      <ul className="nav nav-tabs mb-3">{[['', 'Tümü'], ['sale', 'Satış faturaları'], ['purchase', 'Alış faturaları']].map(([v, l]) =>
        <li key={v} className="nav-item"><button className={`nav-link ${kind === v ? 'active' : ''}`} onClick={() => setKind(v)}>{l}</button></li>)}</ul>
      <div className="row g-2 mb-3 align-items-end">
        <div className="col-6 col-md-3"><label className="form-label small mb-1">Başlangıç</label><input type="date" className="form-control" value={from} onChange={(e) => setFrom(e.target.value)} /></div>
        <div className="col-6 col-md-3"><label className="form-label small mb-1">Bitiş</label><input type="date" className="form-control" value={to} onChange={(e) => setTo(e.target.value)} /></div>
        <div className="col-md-3"><div className="form-check"><input id="inv-del" type="checkbox" className="form-check-input" checked={deleted} onChange={(e) => setDeleted(e.target.checked)} />
          <label htmlFor="inv-del" className="form-check-label">Silinen (iptal) faturalar</label></div></div>
        <div className="col-md-3 text-md-end small">
          {totals.Sale != null && <div>Satış: <strong>{money(totals.Sale)}</strong></div>}
          {totals.Purchase != null && <div>Alış: <strong>{money(totals.Purchase)}</strong></div>}
        </div>
      </div>
      {cariId && <div className="alert alert-light border py-2 small">Yalnızca seçili carinin alış faturaları gösteriliyor. <button className="btn btn-link btn-sm p-0 align-baseline" onClick={clearCari}>Filtreyi kaldır</button></div>}
      <ErrorBox message={err} />
      {!list ? <Spinner /> : list.length === 0 ? <Empty icon="🧾" title={deleted ? 'Silinen fatura yok' : 'Fatura bulunamadı'} /> : (
        <div className="card"><div className="table-responsive"><table className="table align-middle mb-0">
          <thead><tr><th>No</th><th>Tarih</th><th>Tür</th><th>Cari / kaynak</th><th>Ödeme</th><th className="text-end">Kalem</th><th className="text-end">Tutar</th><th /></tr></thead>
          <tbody>{list.map((i) => (
            <tr key={`${i.kind}-${i.id}`} className={i.deleted ? 'text-muted' : ''}>
              <td className="fw-semibold">{i.invoiceNo}</td>
              <td className="small text-nowrap">{dateTime(i.date)}</td>
              <td><span className={`badge ${i.kind === 'Sale' ? 'text-bg-success' : 'text-bg-primary'}`}>{KIND[i.kind]}</span>{i.kind === 'Sale' && <span className="small text-muted ms-1">{sourceLabel(i.source)}</span>}</td>
              <td>{i.counterParty}</td>
              <td>{PAY_METHOD[i.paymentMethod] ?? i.paymentMethod}</td>
              <td className="text-end">{i.itemCount}</td>
              <td className="text-end fw-bold">{money(i.totalAmount)}</td>
              <td className="text-end"><button className="btn btn-sm btn-outline-secondary" onClick={() => setOpen({ kind: i.kind, id: i.id })}>{i.editable ? 'Görüntüle / düzenle' : 'Görüntüle'}</button></td>
            </tr>))}</tbody>
        </table></div></div>)}
      {open && <InvoiceModal {...open} onClose={() => setOpen(null)} onChanged={(msg) => { toast.success(msg); load(); }} />}
    </>
  );
}

function InvoiceModal({ kind, id, onClose, onChanged }) {
  const toast = useToast();
  const path = `/panel/invoices/${kind === 'Sale' ? 'sale' : 'purchase'}/${id}`;
  const [inv, setInv] = useState(null);
  const [err, setErr] = useState('');
  const [edit, setEdit] = useState(false);
  const [confirmDel, setConfirmDel] = useState(false);
  const [busy, setBusy] = useState(false);
  // düzenleme durumu
  const [lines, setLines] = useState([]);
  const [h, setH] = useState({});
  const [caris, setCaris] = useState([]);

  const load = useCallback(() => http.get(path).then((r) => setInv(r.data)).catch((e) => setErr(errorMessage(e))), [path]);
  useEffect(() => { load(); }, [load]);

  const startEdit = () => {
    setErr('');
    setLines(inv.items.map((i) => ({ marketProductId: i.marketProductId, name: i.name, unit: i.unit, quantity: i.quantity, unitPrice: i.unitPrice })));
    setH({ date: toLocalInput(inv.date), paymentMethod: inv.paymentMethod, cariAccountId: inv.cariAccountId ?? '', documentNo: inv.documentNo ?? '', note: inv.note ?? '' });
    if (kind === 'Purchase') http.get('/panel/cari', { params: { type: 'Supplier' } }).then((r) => setCaris(r.data)).catch(() => {});
    setEdit(true);
  };

  const save = async () => {
    const p = linesPayload(lines);
    if (p.error) return setErr(p.error);
    if (kind === 'Purchase' && !h.cariAccountId) return setErr('Cari seçin.');
    setErr(''); setBusy(true);
    const body = kind === 'Sale'
      ? { saleDate: fromLocalInput(h.date), paymentMethod: h.paymentMethod, items: p.items }
      : { cariAccountId: Number(h.cariAccountId), documentNo: h.documentNo.trim() || null, invoiceDate: fromLocalInput(h.date), paymentMethod: h.paymentMethod, note: h.note.trim() || null, items: p.items };
    try {
      setInv((await http.put(path, body)).data); setEdit(false);
      onChanged(`${inv.invoiceNo} güncellendi. Stok farkları işlendi.`);
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };

  const remove = async () => {
    setBusy(true);
    try { await http.delete(path); onChanged(`${inv.invoiceNo} silindi. Stoklar geri alındı.`); onClose(); }
    catch (e) { setConfirmDel(false); setErr(errorMessage(e)); toast.error('Fatura silinemedi.'); } finally { setBusy(false); }
  };

  const footer = !inv ? null : edit ? (
    <><button className="btn btn-outline-secondary" onClick={() => { setEdit(false); setErr(''); }}>Vazgeç</button>
      <button className="btn btn-mg" disabled={busy} onClick={save}>{busy ? 'Kaydediliyor...' : 'Değişiklikleri kaydet'}</button></>
  ) : inv.editable ? (
    confirmDel
      ? <><span className="small me-auto">Fatura silinsin mi? Stok hareketleri geri alınır{kind === 'Purchase' ? ' ve cari hareketleri kaldırılır' : ''}.</span>
        <button className="btn btn-outline-secondary" onClick={() => setConfirmDel(false)}>Vazgeç</button>
        <button className="btn btn-danger" disabled={busy} onClick={remove}>Evet, sil</button></>
      : <><button className="btn btn-outline-danger" onClick={() => setConfirmDel(true)}>Sil</button><button className="btn btn-mg" onClick={startEdit}>Düzenle</button></>
  ) : null;

  return (
    <Modal size="lg" title={inv ? `${KIND[kind]} faturası ${inv.invoiceNo}` : 'Fatura'} onClose={onClose} footer={footer}>
      <ErrorBox message={err} />
      {!inv ? <Spinner /> : !edit ? (
        <>
          {inv.deleted && <div className="alert alert-secondary py-2 small">Bu fatura {dateTime(inv.deletedAt)} tarihinde silindi (iptal). Stok etkisi geri alındı.</div>}
          {!inv.editable && !inv.deleted && kind === 'Sale' && <div className="alert alert-light border py-2 small">Online siparişten oluşan fatura ({inv.orderNumber}) sipariş kaydına bağlı olduğu için düzenlenemez.</div>}
          <div className="row small mb-3">
            <div className="col-6"><div className="text-muted">Tarih</div>{dateTime(inv.date)}</div>
            <div className="col-6"><div className="text-muted">Ödeme</div>{PAY_METHOD[inv.paymentMethod]}</div>
            {kind === 'Purchase' && <><div className="col-6 mt-2"><div className="text-muted">Cari</div>{inv.cariName}</div>
              <div className="col-6 mt-2"><div className="text-muted">Belge no</div>{inv.documentNo ?? '—'}</div></>}
            {kind === 'Sale' && <div className="col-6 mt-2"><div className="text-muted">Kaynak</div>{sourceLabel(inv.source)} {inv.orderNumber}</div>}
            {inv.note && <div className="col-12 mt-2"><div className="text-muted">Not</div>{inv.note}</div>}
            {inv.updatedAt && <div className="col-12 mt-2 text-muted">Son düzenleme: {dateTime(inv.updatedAt)}</div>}
          </div>
          <table className="table table-sm"><thead><tr><th>Ürün</th><th className="text-end">Miktar</th><th className="text-end">Birim fiyat</th><th className="text-end">Tutar</th></tr></thead>
            <tbody>{inv.items.map((i, k) => <tr key={k}><td>{i.name}</td><td className="text-end">{qty(i.quantity, i.unit)}{i.unit !== 'Kilogram' && ' adet'}</td><td className="text-end">{money(i.unitPrice)}</td><td className="text-end">{money(i.lineTotal)}</td></tr>)}</tbody>
            <tfoot><tr><th colSpan={3} className="text-end">Toplam</th><th className="text-end">{money(inv.totalAmount)}</th></tr></tfoot></table>
        </>
      ) : (
        <>
          <div className="row">
            {kind === 'Purchase' && <div className="col-md-6"><Lbl t="Cari *"><select className="form-select" value={h.cariAccountId} onChange={(e) => setH({ ...h, cariAccountId: e.target.value })}>
              <option value="">Seçin</option>{caris.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}
              {!caris.some((c) => c.id === inv.cariAccountId) && <option value={inv.cariAccountId}>{inv.cariName}</option>}</select></Lbl></div>}
            {kind === 'Purchase' && <div className="col-md-6"><Lbl t="Belge no"><input className="form-control" value={h.documentNo} onChange={(e) => setH({ ...h, documentNo: e.target.value })} /></Lbl></div>}
            <div className="col-md-6"><Lbl t="Tarih"><input type="datetime-local" className="form-control" value={h.date} onChange={(e) => setH({ ...h, date: e.target.value })} /></Lbl></div>
          </div>
          <Lbl t="Ödeme şekli"><PayButtons value={h.paymentMethod} onChange={(m) => setH({ ...h, paymentMethod: m })}
            options={kind === 'Purchase' ? ['OpenAccount', 'Cash', 'Card', 'Transfer'] : ['Cash', 'Card', 'Transfer']} /></Lbl>
          <LineEditor lines={lines} setLines={setLines} allowInactive={inv.items.map((i) => i.marketProductId)}
            priceOf={(p) => (kind === 'Sale' ? p.salePrice : p.purchasePrice)} priceLabel={kind === 'Sale' ? 'Satış fiyatı' : 'Alış fiyatı'} />
          {kind === 'Purchase' && <Lbl t="Not"><input className="form-control" value={h.note} onChange={(e) => setH({ ...h, note: e.target.value })} /></Lbl>}
          <div className="form-text">Kaydedince eski ve yeni miktar arasındaki fark stoğa işlenir{kind === 'Purchase' ? '; cari hareketleri yeni tutara göre yeniden yazılır' : ''}. Stokta yeterli ürün yoksa (ör. alınan ürün satılmışsa) işlem reddedilir.</div>
        </>
      )}
    </Modal>
  );
}
