import { useCallback, useEffect, useMemo, useState } from 'react';
import { Bar, BarChart, CartesianGrid, ResponsiveContainer, Tooltip, XAxis, YAxis } from 'recharts';
import http, { errorMessage } from '../../api/http';
import { useToast } from '../../context/ToastContext';
import { Empty, ErrorBox, Modal, PageHeader, PaymentBadge, Spinner, StatusBadge } from '../../components/ui';
import { MarketImageSection, WorkingHoursSection } from './EngagementPages';
import { dateTime, money, MOVEMENT, PAY_METHOD, PAYMENT_OPTION, qty, REFUND_STATUS, unitLabel } from '../../utils';

const Lbl = ({ t, children }) => <div className="mb-3"><label className="form-label small fw-semibold">{t}</label>{children}</div>;

/* ---------------- Dashboard ---------------- */
export function Dashboard() {
  const [d, setD] = useState(null);
  const [market, setMarket] = useState(null);
  const [err, setErr] = useState('');
  const toast = useToast();
  const load = useCallback(() => {
    http.get('/panel/dashboard').then((r) => setD(r.data)).catch((e) => setErr(errorMessage(e)));
    http.get('/panel/market').then((r) => setMarket(r.data)).catch(() => {});
  }, []);
  useEffect(() => { load(); }, [load]);

  const toggle = async () => {
    try { await http.patch('/panel/market/accepting-orders', !market.isAcceptingOrders, { headers: { 'Content-Type': 'application/json' } }); toast.success('Güncellendi.'); load(); }
    catch (e) { toast.error(errorMessage(e)); }
  };
  if (err) return <ErrorBox message={err} onRetry={load} />;
  if (!d) return <Spinner />;
  const Stat = ({ label, value, sub }) => (
    <div className="col-6 col-lg-3"><div className="card stat-card"><div className="card-body"><div className="small text-muted">{label}</div><div className="fs-4 fw-bold">{value}</div>{sub && <div className="small text-muted">{sub}</div>}</div></div></div>
  );
  return (
    <>
      <PageHeader title={market ? market.name : 'Dashboard'}>
        {market && <button className={`btn btn-sm ${market.isAcceptingOrders ? 'btn-outline-danger' : 'btn-mg'}`} onClick={toggle}>
          {market.isAcceptingOrders ? 'Sipariş almayı durdur' : 'Sipariş almaya başla'}</button>}
      </PageHeader>
      <div className="row g-3 mb-4">
        <Stat label="Bugünkü ciro" value={money(d.todayRevenue)} sub={`${d.todaySaleCount} satış`} />
        <Stat label="Bugünkü sipariş" value={d.todayOrderCount} />
        <Stat label="Bekleyen sipariş" value={d.pendingOrders} />
        <Stat label="Kritik stok" value={d.criticalStockCount} />
        <Stat label="Son 30 gün ciro" value={money(d.last30DaysRevenue)}
          sub={d.last30DaysTestPaymentTotal > 0 ? `${money(d.last30DaysTestPaymentTotal)} test ödemesi hariç (gerçek tahsilat değil)` : undefined} />
        <Stat label="Yaklaşık brüt kâr (30 gün)" value={d.last30DaysApproxGrossProfit == null ? '—' : money(d.last30DaysApproxGrossProfit)}
          sub={d.last30DaysItemsMissingCost > 0 ? `${d.last30DaysItemsMissingCost} kalemde alış fiyatı yok (hesaba katılmadı)` : 'Alış fiyatı girilen ürünlerden'} />
      </div>
      <div className="row g-3">
        <div className="col-lg-7"><div className="card"><div className="card-body">
          <h6>Son 7 gün ciro</h6>
          <div style={{ height: 240 }}><ResponsiveContainer><BarChart data={d.last7Days}>
            <CartesianGrid strokeDasharray="3 3" vertical={false} /><XAxis dataKey="date" fontSize={12} /><YAxis fontSize={12} />
            <Tooltip formatter={(v) => money(v)} /><Bar dataKey="revenue" name="Ciro" fill="#1f9d55" radius={[4, 4, 0, 0]} />
          </BarChart></ResponsiveContainer></div>
        </div></div></div>
        <div className="col-lg-5"><div className="card h-100"><div className="card-body">
          <h6>En çok satanlar (30 gün)</h6>
          {d.topProducts.length === 0 ? <div className="text-muted small">Henüz satış yok.</div> : (
            <table className="table table-sm mb-0"><tbody>{d.topProducts.map((p) => <tr key={p.name}><td>{p.name}</td><td className="text-end">{qty(p.quantity)}</td><td className="text-end">{money(p.revenue)}</td></tr>)}</tbody></table>)}
        </div></div></div>
        <div className="col-12"><div className="card"><div className="card-body">
          <h6>Kritik stoktaki ürünler</h6>
          {d.criticalProducts.length === 0 ? <div className="text-muted small">Kritik stokta ürün yok.</div> : (
            <table className="table table-sm mb-0"><thead><tr><th>Ürün</th><th className="text-end">Mevcut</th><th className="text-end">Kritik seviye</th></tr></thead>
              <tbody>{d.criticalProducts.map((p) => <tr key={p.id}><td>{p.name}</td><td className="text-end text-danger fw-bold">{qty(p.available, p.unit)}</td><td className="text-end">{qty(p.criticalStockLevel, p.unit)}</td></tr>)}</tbody></table>)}
        </div></div></div>
      </div>
    </>
  );
}

/* ---------------- Ürünler (marketin kendi kataloğu) ---------------- */
export function Products() {
  const toast = useToast();
  const [items, setItems] = useState(null);
  const [cats, setCats] = useState([]);
  const [q, setQ] = useState('');
  const [status, setStatus] = useState('all');
  const [err, setErr] = useState('');
  const [form, setForm] = useState(null); // null | {} (yeni) | ürün (düzenle)
  const load = useCallback(() => http.get('/panel/products', { params: { q: q || undefined } }).then((r) => setItems(r.data)).catch((e) => setErr(errorMessage(e))), [q]);
  useEffect(() => { const t = setTimeout(load, 250); return () => clearTimeout(t); }, [load]);
  useEffect(() => { http.get('/panel/categories').then((r) => setCats(r.data)).catch(() => {}); }, []);
  const shown = (items ?? []).filter((p) => status === 'all' || (status === 'active' ? p.isActive : !p.isActive));
  return (
    <>
      <PageHeader title="Ürünlerim"><button className="btn btn-mg btn-sm" onClick={() => setForm({})}>+ Yeni ürün</button></PageHeader>
      <div className="d-flex gap-2 mb-3">
        <input className="form-control" placeholder="Ürün adı veya barkod ara..." value={q} onChange={(e) => setQ(e.target.value)} />
        <select className="form-select" style={{ maxWidth: 160 }} value={status} onChange={(e) => setStatus(e.target.value)}>
          <option value="all">Tümü</option><option value="active">Aktif</option><option value="passive">Pasif</option>
        </select>
      </div>
      <ErrorBox message={err} />
      {!items ? <Spinner /> : items.length === 0 && !q ? (
        <Empty icon="📦" title="Henüz ürün eklemediniz">"Yeni ürün" ile marketinize ürün ekleyin. Admin onayı gerekmez.</Empty>
      ) : shown.length === 0 ? <Empty icon="🔍" title="Ürün bulunamadı" /> : (
        <div className="card"><div className="table-responsive"><table className="table align-middle mb-0">
          <thead><tr><th style={{ width: 56 }} /><th>Ürün</th><th>Kategori</th><th className="text-end">Satış</th><th className="text-end">Alış</th><th className="text-end">Mevcut</th><th>Durum</th><th /></tr></thead>
          <tbody>{shown.map((p) => (
            <tr key={p.id} className={p.isActive ? '' : 'text-muted'}>
              <td>{p.imageUrl ? <img src={p.imageUrl} alt="" width={44} height={44} style={{ objectFit: 'cover', borderRadius: 6 }} /> : <div className="text-center" style={{ width: 44, fontSize: '1.4rem' }}>📦</div>}</td>
              <td>{p.name}<div className="small text-muted">{[p.brandName, p.barcode ?? 'Barkodsuz'].filter(Boolean).join(' · ')}</div></td>
              <td>{p.categoryName}</td><td className="text-end">{money(p.salePrice)}/{unitLabel(p.unit)}</td>
              <td className="text-end">{p.purchasePrice != null ? money(p.purchasePrice) : '—'}</td>
              <td className={`text-end ${p.isCritical ? 'text-danger fw-bold' : ''}`}>{qty(p.available, p.unit)}</td>
              <td>{p.isActive ? <span className="badge text-bg-light border me-1">Aktif</span> : <span className="badge text-bg-secondary me-1">Pasif</span>}
                {p.isAvailableForOnlineOrder && <span className="badge text-bg-success">Online</span>}</td>
              <td className="text-end"><button className="btn btn-sm btn-outline-secondary" onClick={() => setForm(p)}>Düzenle</button></td>
            </tr>))}</tbody>
        </table></div></div>
      )}
      {form && <ProductFormModal p={form.id ? form : null} cats={cats} onClose={() => setForm(null)}
        onDone={(msg) => { setForm(null); toast.success(msg); load(); }} />}
    </>
  );
}

const emptyProduct = { name: '', barcode: '', brandName: '', description: '', categoryId: '', unit: 'Piece', salePrice: '', purchasePrice: '',
  criticalStockLevel: 0, isAvailableForOnlineOrder: true, isActive: true, initialStock: 0 };

/** Yeni ürün (p=null) veya düzenleme. Görsel, ürün kaydedildikten sonra ayrı uç noktaya yüklenir. */
function ProductFormModal({ p, cats, onClose, onDone }) {
  const isNew = !p;
  const [f, setF] = useState(() => isNew ? emptyProduct : {
    name: p.name, barcode: p.barcode ?? '', brandName: p.brandName ?? '', description: p.description ?? '', categoryId: p.categoryId, unit: p.unit,
    salePrice: p.salePrice, purchasePrice: p.purchasePrice ?? '', criticalStockLevel: p.criticalStockLevel,
    isAvailableForOnlineOrder: p.isAvailableForOnlineOrder, isActive: p.isActive });
  const [file, setFile] = useState(null);
  const [preview, setPreview] = useState(p?.imageUrl ?? null);
  const [removeImage, setRemoveImage] = useState(false);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const set = (k) => (e) => { const v = e.target.type === 'checkbox' ? e.target.checked : e.target.value; setF((s) => ({ ...s, [k]: v })); };

  useEffect(() => () => { if (preview?.startsWith('blob:')) URL.revokeObjectURL(preview); }, [preview]);

  const pickFile = (e) => {
    const x = e.target.files?.[0];
    if (!x) return;
    if (!['image/jpeg', 'image/png', 'image/webp'].includes(x.type)) return setErr('Yalnızca JPG, PNG veya WEBP görsel yükleyebilirsiniz.');
    if (x.size > 2 * 1024 * 1024) return setErr('Görsel en fazla 2 MB olabilir.');
    setErr(''); setFile(x); setRemoveImage(false); setPreview(URL.createObjectURL(x));
  };

  const validate = () => {
    if (f.name.trim().length < 2) return 'Ürün adı en az 2 karakter olmalıdır.';
    if (f.barcode && !/^\d{8,14}$/.test(f.barcode.replace(/\s/g, ''))) return 'Barkod 8-14 haneli rakamlardan oluşmalıdır (boş bırakılabilir).';
    if (!f.categoryId) return 'Kategori seçiniz.';
    if (!(Number(f.salePrice) > 0)) return 'Satış fiyatı 0\'dan büyük olmalıdır.';
    if (f.purchasePrice !== '' && Number(f.purchasePrice) < 0) return 'Alış fiyatı negatif olamaz.';
    if (Number(f.criticalStockLevel) < 0) return 'Kritik stok seviyesi negatif olamaz.';
    if (isNew && Number(f.initialStock) < 0) return 'Başlangıç stoğu negatif olamaz.';
    if (isNew && f.unit === 'Piece' && !Number.isInteger(Number(f.initialStock))) return 'Adetli üründe başlangıç stoğu tam sayı olmalıdır.';
    return null;
  };

  const save = async () => {
    const v = validate();
    if (v) return setErr(v);
    setErr(''); setBusy(true);
    const body = {
      name: f.name.trim(), barcode: f.barcode.replace(/\s/g, '') || null, brandName: f.brandName.trim() || null, description: f.description.trim() || null,
      categoryId: Number(f.categoryId), unit: f.unit, salePrice: Number(f.salePrice), purchasePrice: f.purchasePrice === '' ? null : Number(f.purchasePrice),
      criticalStockLevel: Number(f.criticalStockLevel), isAvailableForOnlineOrder: f.isActive && f.isAvailableForOnlineOrder, isActive: f.isActive,
      ...(isNew ? { initialStock: Number(f.initialStock) } : {})
    };
    try {
      const saved = isNew ? (await http.post('/panel/products', body)).data : (await http.put(`/panel/products/${p.id}`, body)).data;
      try {
        if (file) {
          const fd = new FormData(); fd.append('file', file);
          await http.post(`/panel/products/${saved.id}/image`, fd, { headers: { 'Content-Type': 'multipart/form-data' } });
        } else if (removeImage && p?.imageUrl) {
          await http.delete(`/panel/products/${saved.id}/image`);
        }
      } catch (imgErr) {
        setBusy(false);
        return onDone(`Ürün kaydedildi ancak görsel yüklenemedi: ${errorMessage(imgErr)}`);
      }
      onDone(isNew ? 'Ürün eklendi.' : 'Ürün güncellendi.');
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };

  return (
    <Modal title={isNew ? 'Yeni ürün' : `Düzenle: ${p.name}`} onClose={onClose}
      footer={<button className="btn btn-mg" disabled={busy} onClick={save}>{busy ? 'Kaydediliyor...' : 'Kaydet'}</button>}>
      <ErrorBox message={err} />
      <Lbl t="Ürün adı *"><input className="form-control" autoFocus value={f.name} onChange={set('name')} maxLength={200} /></Lbl>
      <div className="row">
        <div className="col-sm-6"><Lbl t="Barkod (boş bırakılabilir)"><input className="form-control" inputMode="numeric" placeholder="8-14 hane" value={f.barcode} onChange={set('barcode')} maxLength={20} /></Lbl></div>
        <div className="col-sm-6"><Lbl t="Marka"><input className="form-control" value={f.brandName} onChange={set('brandName')} maxLength={100} /></Lbl></div>
      </div>
      <div className="row">
        <div className="col-sm-6"><Lbl t="Kategori *"><select className="form-select" value={f.categoryId} onChange={set('categoryId')}>
          <option value="">Seçiniz</option>{cats.map((c) => <option key={c.id} value={c.id}>{c.name}</option>)}</select></Lbl></div>
        <div className="col-sm-6"><Lbl t="Birim *"><select className="form-select" value={f.unit} onChange={set('unit')}>
          <option value="Piece">Adet</option><option value="Kilogram">Kilogram</option></select></Lbl></div>
      </div>
      <div className="row">
        <div className="col-sm-6"><Lbl t="Satış fiyatı (₺) *"><input type="number" step="0.01" min="0.01" className="form-control" value={f.salePrice} onChange={set('salePrice')} /></Lbl></div>
        <div className="col-sm-6"><Lbl t="Alış fiyatı (₺, kâr hesabı için)"><input type="number" step="0.01" min="0" className="form-control" value={f.purchasePrice} onChange={set('purchasePrice')} /></Lbl></div>
      </div>
      <div className="row">
        <div className="col-sm-6"><Lbl t="Kritik stok seviyesi"><input type="number" step={f.unit === 'Kilogram' ? '0.001' : '1'} min="0" className="form-control" value={f.criticalStockLevel} onChange={set('criticalStockLevel')} /></Lbl></div>
        {isNew && <div className="col-sm-6"><Lbl t={`Başlangıç stoğu (${unitLabel(f.unit)})`}><input type="number" step={f.unit === 'Kilogram' ? '0.001' : '1'} min="0" className="form-control" value={f.initialStock} onChange={set('initialStock')} /></Lbl></div>}
      </div>
      <Lbl t="Açıklama"><textarea className="form-control" rows={2} value={f.description} onChange={set('description')} maxLength={1000} /></Lbl>
      <Lbl t="Görsel (JPG, PNG, WEBP · en fazla 2 MB)">
        <div className="d-flex align-items-center gap-3">
          {preview && !removeImage
            ? <img src={preview} alt="" width={72} height={72} style={{ objectFit: 'cover', borderRadius: 8 }} />
            : <div className="d-flex align-items-center justify-content-center bg-light rounded" style={{ width: 72, height: 72, fontSize: '1.8rem' }}>📦</div>}
          <div>
            <input type="file" accept="image/jpeg,image/png,image/webp" className="form-control form-control-sm" onChange={pickFile} />
            {preview && !removeImage && <button type="button" className="btn btn-link btn-sm text-danger p-0 mt-1"
              onClick={() => { setFile(null); setRemoveImage(true); }}>Görseli kaldır</button>}
          </div>
        </div>
      </Lbl>
      <div className="form-check mb-1"><input id="pf-active" type="checkbox" className="form-check-input" checked={f.isActive} onChange={set('isActive')} />
        <label htmlFor="pf-active" className="form-check-label">Aktif <span className="small text-muted">(pasif ürün satılamaz; geçmiş satış ve siparişler korunur)</span></label></div>
      <div className="form-check"><input id="pf-online" type="checkbox" className="form-check-input" disabled={!f.isActive}
        checked={f.isActive && f.isAvailableForOnlineOrder} onChange={set('isAvailableForOnlineOrder')} />
        <label htmlFor="pf-online" className="form-check-label">Online siparişe açık <span className="small text-muted">(müşteriler yalnızca bu ürünleri görür)</span></label></div>
      {!isNew && <div className="form-text mt-2">Stok miktarını "Stok" sayfasından değiştirebilirsiniz.</div>}
    </Modal>
  );
}

/* ---------------- Stok ---------------- */
export function Stock() {
  const toast = useToast();
  const [items, setItems] = useState(null);
  const [q, setQ] = useState('');
  const [crit, setCrit] = useState(false);
  const [act, setAct] = useState(null); // {p, kind}
  const [moves, setMoves] = useState(null);
  const [err, setErr] = useState('');
  const load = useCallback(() => http.get('/panel/products', { params: { q: q || undefined, onlyCritical: crit } }).then((r) => setItems(r.data)).catch((e) => setErr(errorMessage(e))), [q, crit]);
  useEffect(() => { const t = setTimeout(load, 250); return () => clearTimeout(t); }, [load]);
  const loadMoves = () => http.get('/panel/stock/movements').then((r) => setMoves(r.data.items)).catch((e) => setErr(errorMessage(e)));
  return (
    <>
      <PageHeader title="Stok yönetimi"><button className="btn btn-outline-secondary btn-sm" onClick={() => (moves ? setMoves(null) : loadMoves())}>{moves ? 'Hareketleri gizle' : 'Stok hareketleri'}</button></PageHeader>
      <div className="row g-2 mb-3"><div className="col"><input className="form-control" placeholder="Ürün ara..." value={q} onChange={(e) => setQ(e.target.value)} /></div>
        <div className="col-auto d-flex align-items-center"><div className="form-check"><input id="crit" type="checkbox" className="form-check-input" checked={crit} onChange={(e) => setCrit(e.target.checked)} /><label htmlFor="crit" className="form-check-label">Yalnızca kritik</label></div></div></div>
      <ErrorBox message={err} />
      {!items ? <Spinner /> : items.length === 0 ? <Empty icon="🏷️" title="Ürün yok" /> : (
        <div className="card mb-4"><div className="table-responsive"><table className="table align-middle mb-0">
          <thead><tr><th>Ürün</th><th className="text-end">Fiziksel</th><th className="text-end">Rezerve</th><th className="text-end">Satılabilir</th><th /></tr></thead>
          <tbody>{items.map((p) => (
            <tr key={p.id}><td>{p.name}{p.isCritical && <span className="badge text-bg-danger ms-2">Kritik</span>}</td>
              <td className="text-end">{qty(p.onHand, p.unit)}</td><td className="text-end">{qty(p.reserved, p.unit)}</td><td className="text-end fw-bold">{qty(p.available, p.unit)}</td>
              <td className="text-end text-nowrap">
                <button className="btn btn-sm btn-outline-success me-1" onClick={() => setAct({ p, kind: 'in' })}>+ Giriş</button>
                <button className="btn btn-sm btn-outline-warning me-1" onClick={() => setAct({ p, kind: 'out' })}>− Çıkış</button>
                <button className="btn btn-sm btn-outline-secondary" onClick={() => setAct({ p, kind: 'adjust' })}>Sayım</button></td></tr>))}</tbody>
        </table></div></div>
      )}
      {moves && (
        <div className="card"><div className="card-body"><h6>Son stok hareketleri</h6>
          {moves.length === 0 ? <div className="text-muted small">Hareket yok.</div> : (
            <table className="table table-sm mb-0"><thead><tr><th>Tarih</th><th>Ürün</th><th>Tür</th><th className="text-end">Değişim</th><th className="text-end">Sonrası</th><th>Neden</th></tr></thead>
              <tbody>{moves.map((m) => <tr key={m.id}><td>{dateTime(m.createdAt)}</td><td>{m.productName}</td><td>{MOVEMENT[m.movementType] ?? m.movementType}</td>
                <td className={`text-end ${m.quantityChange < 0 ? 'text-danger' : 'text-success'}`}>{m.quantityChange > 0 ? '+' : ''}{m.quantityChange}</td><td className="text-end">{m.onHandAfter}</td><td>{m.reason}</td></tr>)}</tbody></table>)}
        </div></div>
      )}
      {act && <StockModal {...act} onClose={() => setAct(null)} onDone={() => { setAct(null); toast.success('Stok güncellendi.'); load(); if (moves) loadMoves(); }} />}
    </>
  );
}

function StockModal({ p, kind, onClose, onDone }) {
  const [v, setV] = useState(kind === 'adjust' ? p.onHand : '');
  const [reason, setReason] = useState('');
  const [err, setErr] = useState('');
  const title = { in: 'Stok girişi', out: 'Stok çıkışı', adjust: 'Sayım düzeltmesi' }[kind];
  const save = async () => {
    setErr('');
    try {
      if (kind === 'adjust') await http.post(`/panel/stock/${p.id}/adjust`, { targetQuantity: Number(v), reason });
      else await http.post(`/panel/stock/${p.id}/${kind}`, { quantity: Number(v), reason: reason || null });
      onDone();
    } catch (e) { setErr(errorMessage(e)); }
  };
  return (
    <Modal title={`${title}: ${p.name}`} onClose={onClose} footer={<button className="btn btn-mg" onClick={save}>Kaydet</button>}>
      <ErrorBox message={err} />
      <div className="small text-muted mb-2">Fiziksel: {qty(p.onHand, p.unit)} · Rezerve: {qty(p.reserved, p.unit)}</div>
      <Lbl t={kind === 'adjust' ? 'Sayılan gerçek miktar' : 'Miktar'}><input type="number" step={p.unit === 'Kilogram' ? '0.001' : '1'} className="form-control" autoFocus value={v} onChange={(e) => setV(e.target.value)} /></Lbl>
      <Lbl t={kind === 'adjust' ? 'Neden (zorunlu)' : 'Neden (isteğe bağlı)'}><input className="form-control" value={reason} onChange={(e) => setReason(e.target.value)} /></Lbl>
      {kind === 'out' && <div className="form-text">Rezerve edilmiş stok çıkarılamaz.</div>}
    </Modal>
  );
}

/* ---------------- POS ---------------- */
export function Pos() {
  const toast = useToast();
  const [q, setQ] = useState('');
  const [list, setList] = useState([]);
  const [lines, setLines] = useState([]);
  const [method, setMethod] = useState('Cash');
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const [sales, setSales] = useState(null);
  const loadProducts = useCallback(() => http.get('/panel/products', { params: { q: q || undefined } }).then((r) => setList(r.data.filter((p) => p.isActive))).catch(() => {}), [q]);
  useEffect(() => { const t = setTimeout(loadProducts, 200); return () => clearTimeout(t); }, [loadProducts]);
  const loadSales = () => http.get('/panel/sales').then((r) => setSales(r.data)).catch(() => {});
  useEffect(() => { loadSales(); }, []);

  const addLine = (p) => setLines((ls) => {
    const i = ls.findIndex((l) => l.id === p.id);
    if (i >= 0) { const c = [...ls]; c[i] = { ...c[i], quantity: +(c[i].quantity + (p.unit === 'Kilogram' ? 0.5 : 1)).toFixed(3) }; return c; }
    return [...ls, { id: p.id, name: p.name, unit: p.unit, price: p.salePrice, quantity: p.unit === 'Kilogram' ? 0.5 : 1 }];
  });
  // Barkod okuyucu genelde Enter gönderir: tam barkod eşleşirse doğrudan ekle
  const onEnter = (e) => {
    if (e.key !== 'Enter') return;
    const hit = list.find((p) => p.barcode && p.barcode === q.trim()) ?? (list.length === 1 ? list[0] : null);
    if (hit) { addLine(hit); setQ(''); }
  };
  const total = lines.reduce((s, l) => s + l.price * l.quantity, 0);
  const finish = async () => {
    setErr(''); setBusy(true);
    try {
      await http.post('/panel/sales', { items: lines.map((l) => ({ marketProductId: l.id, quantity: l.quantity })), paymentMethod: method });
      toast.success('Satış tamamlandı.'); setLines([]); loadSales(); loadProducts();
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  return (
    <>
      <PageHeader title="Satış (POS)" />
      <div className="row g-3">
        <div className="col-lg-7">
          <input className="form-control mb-2" autoFocus placeholder="Barkod okutun veya ürün arayın (Enter)" value={q} onChange={(e) => setQ(e.target.value)} onKeyDown={onEnter} />
          <div className="card"><div className="list-group list-group-flush" style={{ maxHeight: 460, overflowY: 'auto' }}>
            {list.length === 0 && <div className="p-3 text-muted small">Ürün bulunamadı.</div>}
            {list.map((p) => (
              <button key={p.id} disabled={p.available <= 0} className="list-group-item list-group-item-action d-flex justify-content-between" onClick={() => addLine(p)}>
                <span>{p.name} <small className="text-muted">stok: {qty(p.available, p.unit)}</small></span><strong>{money(p.salePrice)}</strong></button>))}
          </div></div>
        </div>
        <div className="col-lg-5">
          <div className="card"><div className="card-body">
            <h6>Sepet</h6>
            <ErrorBox message={err} />
            {lines.length === 0 ? <div className="text-muted small">Ürün ekleyin.</div> : (
              <table className="table table-sm align-middle"><tbody>{lines.map((l) => (
                <tr key={l.id}><td>{l.name}</td>
                  <td style={{ width: 90 }}><input type="number" min="0" step={l.unit === 'Kilogram' ? '0.1' : '1'} className="form-control form-control-sm" value={l.quantity}
                    onChange={(e) => setLines(lines.map((x) => (x.id === l.id ? { ...x, quantity: Number(e.target.value) } : x)))} /></td>
                  <td className="text-end">{money(l.price * l.quantity)}</td>
                  <td><button className="btn btn-sm btn-link text-danger" onClick={() => setLines(lines.filter((x) => x.id !== l.id))}>✕</button></td></tr>))}</tbody></table>)}
            <div className="d-flex justify-content-between fs-5 fw-bold mb-2"><span>Toplam</span><span>{money(total)}</span></div>
            <div className="btn-group w-100 mb-2">
              <button className={`btn ${method === 'Cash' ? 'btn-mg' : 'btn-outline-secondary'}`} onClick={() => setMethod('Cash')}>Nakit</button>
              <button className={`btn ${method === 'Card' ? 'btn-mg' : 'btn-outline-secondary'}`} onClick={() => setMethod('Card')}>Kart</button></div>
            <button className="btn btn-mg w-100" disabled={busy || lines.length === 0 || lines.some((l) => !(l.quantity > 0))} onClick={finish}>{busy ? 'İşleniyor...' : 'Satışı tamamla'}</button>
          </div></div>
        </div>
      </div>
      {sales && sales.length > 0 && (
        <div className="card mt-4"><div className="card-body"><h6>Son satışlar</h6>
          <table className="table table-sm mb-0"><thead><tr><th>Tarih</th><th>Kaynak</th><th>Ödeme</th><th className="text-end">Kalem</th><th className="text-end">Tutar</th></tr></thead>
            <tbody>{sales.slice(0, 15).map((s) => <tr key={s.id}><td>{dateTime(s.saleDate)}</td><td>{s.source === 'Online' ? `Online ${s.orderNumber ?? ''}` : 'POS'}</td>
              <td>{PAY_METHOD[s.paymentMethod] ?? s.paymentMethod}{s.isTestPayment && <span className="badge text-bg-dark ms-1">TEST</span>}</td><td className="text-end">{s.itemCount}</td><td className="text-end">{money(s.totalAmount)}</td></tr>)}</tbody></table>
        </div></div>
      )}
    </>
  );
}

/* ---------------- Siparişler ---------------- */
const FILTERS = [['Pending', 'Onay bekleyen'], ['Approved', 'Onaylı'], ['Preparing', 'Hazırlanan'], ['Ready', 'Hazır'], ['OutForDelivery', 'Yolda'],
  ['Delivered', 'Teslim edilen'], ['Rejected', 'Reddedilen'], ['Cancelled', 'İptal'], ['', 'Tümü']];

/** Ödemenin markete göre özeti: online ödendi mi, kapıda mı alınacak, iade durumu. */
function PaymentLine({ o }) {
  const refund = o.refundStatus && REFUND_STATUS[o.refundStatus];
  return (
    <div className="small mb-2">
      <span className="text-muted">Ödeme:</span> {PAYMENT_OPTION[o.paymentOption] ?? o.paymentOption}{' '}
      {o.paymentOption === 'Online'
        ? <PaymentBadge order={o} />
        : o.paymentStatus === 'Paid'
          ? <span className="badge text-bg-success">Tahsil edildi · {PAY_METHOD[o.paidWith] ?? o.paidWith}</span>
          : <span className="badge text-bg-warning">Teslimatta {money(o.totalAmount)} tahsil edilecek</span>}
      {refund && <span className={`badge text-bg-${refund.cls} ms-1`}>{refund.label}</span>}
    </div>
  );
}

export function PanelOrders() {
  const toast = useToast();
  const [status, setStatus] = useState('Pending');
  const [orders, setOrders] = useState(null);
  const [err, setErr] = useState('');
  const [dlg, setDlg] = useState(null); // {o, kind: reject|cancel|deliver|out-for-delivery}
  const load = useCallback(() => http.get('/panel/orders', { params: { status: status || undefined } }).then((r) => setOrders(r.data)).catch((e) => setErr(errorMessage(e))), [status]);
  useEffect(() => { setOrders(null); load(); const t = setInterval(load, 15000); return () => clearInterval(t); }, [load]);

  const act = async (o, action, body = {}) => {
    try {
      const { data } = await http.post(`/panel/orders/${o.id}/${action}`, body);
      toast.success(data.refundStatus && ['reject', 'cancel'].includes(action) ? 'Sipariş güncellendi, müşterinin online ödemesi için iade başlatıldı.' : 'Sipariş güncellendi.');
      load(); return true;
    } catch (e) { toast.error(errorMessage(e)); load(); return false; }
  };
  return (
    <>
      <PageHeader title="Siparişler" />
      <ul className="nav nav-pills mb-3 gap-1">{FILTERS.map(([v, l]) => <li key={v} className="nav-item"><button className={`nav-link py-1 ${status === v ? 'active bg-success' : ''}`} onClick={() => setStatus(v)}>{l}</button></li>)}</ul>
      <ErrorBox message={err} />
      {!orders ? <Spinner /> : orders.length === 0 ? <Empty icon="🛍️" title="Bu durumda sipariş yok" /> : orders.map((o) => {
        const pickup = o.orderType === 'Pickup';
        return (
          <div className="card mb-3" key={o.id}><div className="card-body">
            <div className="d-flex justify-content-between flex-wrap gap-2">
              <div>
                <strong>{o.orderNumber}</strong>{' '}
                <span className={`badge ${pickup ? 'text-bg-light border' : 'text-bg-info'}`}>{pickup ? '🏪 Gel-Al' : '🛵 Eve teslimat'}</span>{' '}
                <StatusBadge status={o.status} orderType={o.orderType} />
                <div className="small text-muted">{o.customerName} {o.customerPhone && `· ${o.customerPhone}`} · {dateTime(o.createdAt)}</div>
              </div>
              <div className="text-end"><div className="fw-bold fs-5">{money(o.totalAmount)}</div>
                {o.deliveryFee > 0 && <div className="small text-muted">teslimat {money(o.deliveryFee)} dahil</div>}</div>
            </div>
            <ul className="small my-2">{o.items.map((i) => <li key={i.marketProductId}>{i.name} × {qty(i.quantity, i.unit)}</li>)}</ul>
            <PaymentLine o={o} />
            {!pickup && (
              <div className="small mb-2 p-2 bg-light rounded">
                📍 {o.deliveryAddressTitle && `${o.deliveryAddressTitle}: `}<strong>{o.deliveryAddressLine}</strong>, {o.deliveryDistrict}/{o.deliveryCity} · 📞 {o.deliveryPhone}
                {o.courierName && <div>Kurye: {o.courierName}</div>}
              </div>
            )}
            {o.customerNote && <div className="small fst-italic mb-2">Not: {o.customerNote}</div>}
            {o.status === 'Pending' && o.expiresAt && <div className="small text-warning mb-2">Son onay zamanı: {dateTime(o.expiresAt)} (sonra otomatik iptal{o.paymentStatus === 'Paid' && ' + iade'})</div>}
            {o.rejectionReason && <div className="small text-danger mb-2">Red nedeni: {o.rejectionReason}</div>}
            {o.cancellationReason && <div className="small text-danger mb-2">İptal nedeni: {o.cancellationReason}</div>}
            <div className="d-flex gap-2 flex-wrap">
              {o.status === 'Pending' && <><button className="btn btn-sm btn-mg" onClick={() => act(o, 'approve')}>Onayla</button><button className="btn btn-sm btn-outline-danger" onClick={() => setDlg({ o, kind: 'reject' })}>Reddet</button></>}
              {o.status === 'Approved' && <button className="btn btn-sm btn-mg" onClick={() => act(o, 'preparing')}>Hazırlamaya başla</button>}
              {o.status === 'Preparing' && <button className="btn btn-sm btn-mg" onClick={() => act(o, 'ready')}>{pickup ? 'Teslim almaya hazır (müşteriye bildir)' : 'Hazır'}</button>}
              {o.status === 'Ready' && pickup && <button className="btn btn-sm btn-mg" onClick={() => setDlg({ o, kind: 'deliver' })}>Müşteri teslim aldı</button>}
              {o.status === 'Ready' && !pickup && <button className="btn btn-sm btn-mg" onClick={() => setDlg({ o, kind: 'out-for-delivery' })}>Kuryeye verildi (Yolda)</button>}
              {o.status === 'OutForDelivery' && <button className="btn btn-sm btn-mg" onClick={() => setDlg({ o, kind: 'deliver' })}>Teslim edildi</button>}
              {['Approved', 'Preparing', 'Ready', 'OutForDelivery'].includes(o.status) && <button className="btn btn-sm btn-outline-danger" onClick={() => setDlg({ o, kind: 'cancel' })}>İptal et</button>}
            </div>
          </div></div>
        );
      })}
      {dlg && <OrderDialog {...dlg} onClose={() => setDlg(null)} onSubmit={async (body) => { if (await act(dlg.o, dlg.kind, body)) setDlg(null); }} />}
    </>
  );
}

function OrderDialog({ o, kind, onClose, onSubmit }) {
  const [reason, setReason] = useState('');
  const [received, setReceived] = useState(false);
  const [method, setMethod] = useState(o.paymentOption === 'CardOnDelivery' ? 'Card' : 'Cash');
  const [courier, setCourier] = useState('');
  const online = o.paymentOption === 'Online';
  const paidOnline = online && o.paymentStatus === 'Paid';
  const title = { reject: 'Siparişi reddet', cancel: 'Siparişi iptal et', deliver: 'Teslimi onayla', 'out-for-delivery': 'Kuryeye teslim' }[kind];
  const ok = kind === 'deliver' ? (online || received) : kind === 'out-for-delivery' ? true : reason.trim().length >= 3;
  const body = kind === 'deliver' ? (online ? {} : { paymentReceived: true, paymentMethod: method })
    : kind === 'out-for-delivery' ? { courierName: courier.trim() || null } : { reason };
  return (
    <Modal title={`${title} — ${o.orderNumber}`} onClose={onClose} footer={<button className="btn btn-mg" disabled={!ok} onClick={() => onSubmit(body)}>Onayla</button>}>
      {kind === 'deliver' && (online ? (
        <>
          <div className="alert alert-success py-2">Ödeme online alındı ({money(o.totalAmount)}){o.isTestPayment && ' — TEST ödemesi, gerçek tahsilat değil'}. Müşteriden ayrıca ödeme alınmaz.</div>
          <div className="form-text">Teslimde stok düşer ve satış kaydı oluşur.</div>
        </>
      ) : (
        <>
          <div className="fs-5 mb-3">Tahsil edilecek tutar: <strong>{money(o.totalAmount)}</strong></div>
          <div className="small text-muted mb-2">Müşterinin seçimi: {PAYMENT_OPTION[o.paymentOption]}</div>
          <Lbl t="Alınan ödeme"><select className="form-select" value={method} onChange={(e) => setMethod(e.target.value)}><option value="Cash">Nakit</option><option value="Card">Kart (POS)</option></select></Lbl>
          <div className="form-check"><input id="rec" type="checkbox" className="form-check-input" checked={received} onChange={(e) => setReceived(e.target.checked)} /><label htmlFor="rec" className="form-check-label">Ödemeyi aldım</label></div>
          <div className="form-text mt-2">Ödeme sisteme kaydedilir; stok düşer ve satış kaydı oluşur.</div>
        </>
      ))}
      {kind === 'out-for-delivery' && (
        <>
          <div className="small mb-2">📍 {o.deliveryAddressLine}, {o.deliveryDistrict}/{o.deliveryCity} · 📞 {o.deliveryPhone}</div>
          <Lbl t="Kurye adı (isteğe bağlı, müşteri görür)"><input className="form-control" maxLength={100} value={courier} onChange={(e) => setCourier(e.target.value)} /></Lbl>
          {!online && <div className="alert alert-warning py-2 small">Kurye teslimatta {money(o.totalAmount)} tahsil etmeli ({PAYMENT_OPTION[o.paymentOption]}).</div>}
        </>
      )}
      {(kind === 'reject' || kind === 'cancel') && (
        <>
          {paidOnline && <div className="alert alert-info py-2 small">Müşteri online ödedi. Onayladığınızda {money(o.totalAmount)} otomatik olarak müşterinin kartına iade edilir ve ayrılan stok serbest kalır.</div>}
          <Lbl t="Neden (zorunlu, müşteri görür)"><textarea className="form-control" rows={3} value={reason} onChange={(e) => setReason(e.target.value)} /></Lbl>
        </>
      )}
    </Modal>
  );
}

/* ---------------- Teslimat ayarları ---------------- */
export function MarketSettings() {
  const toast = useToast();
  const [m, setM] = useState(null);
  const [f, setF] = useState(null);
  const [err, setErr] = useState('');
  const [busy, setBusy] = useState(false);
  const load = useCallback(() => http.get('/panel/market').then((r) => {
    setM(r.data);
    setF({ homeDeliveryEnabled: r.data.homeDeliveryEnabled, deliveryRadiusKm: r.data.deliveryRadiusKm, deliveryFee: r.data.deliveryFee, minDeliveryOrderAmount: r.data.minDeliveryOrderAmount, pendingOrderTimeoutMinutes: r.data.pendingOrderTimeoutMinutes });
  }).catch((e) => setErr(errorMessage(e))), []);
  useEffect(() => { load(); }, [load]);
  const save = async () => {
    setErr(''); setBusy(true);
    try {
      await http.put('/panel/market/settings', { ...f, deliveryFee: Number(f.deliveryFee || 0), minDeliveryOrderAmount: Number(f.minDeliveryOrderAmount || 0), pendingOrderTimeoutMinutes: Number(f.pendingOrderTimeoutMinutes), deliveryRadiusKm: Number(f.deliveryRadiusKm || 0) });
      toast.success('Ayarlar kaydedildi.'); load();
    } catch (e) { setErr(errorMessage(e)); } finally { setBusy(false); }
  };
  if (!f) return err ? <ErrorBox message={err} onRetry={load} /> : <Spinner />;
  const op = m.onlinePayment;
  return (
    <>
      <PageHeader title="Market ayarları" />
      <WorkingHoursSection />
      <MarketImageSection imageUrl={m.imageUrl} onChange={(u) => setM((x) => ({ ...x, imageUrl: u }))} />
      <ErrorBox message={err} />
      <div className="card mb-3" style={{ maxWidth: 640 }}><div className="card-body">
        <h6>🏪 Gel-Al</h6>
        <p className="small text-muted mb-0">Her markette açıktır. Müşteri ödemeyi uygulamadan online yapar; sipariş ödeme tamamlandıktan sonra panelinize düşer.
          Markette nakit veya POS ile ödeme alınmaz.</p>
        <div className="small mt-2">Online ödeme: {op?.onlinePaymentAvailable
          ? <span className="badge text-bg-success">Aktif ({op.provider})</span>
          : <span className="badge text-bg-danger">Yapılandırılmamış — Gel-Al ve online ödeme kullanılamaz</span>}
          {op?.testMode && <span className="badge text-bg-dark ms-1">TEST ORTAMI — gerçek tahsilat yok</span>}</div>
      </div></div>
      <div className="card mb-3" style={{ maxWidth: 640 }}><div className="card-body">
        <h6>🛵 Eve teslimat</h6>
        <div className="form-check form-switch mb-3">
          <input id="hd" type="checkbox" className="form-check-input" checked={f.homeDeliveryEnabled} onChange={(e) => setF({ ...f, homeDeliveryEnabled: e.target.checked })} />
          <label htmlFor="hd" className="form-check-label">Kendi kurye / teslimat personelim var, eve teslimat yapıyorum</label>
        </div>
        <div className="row">
          <div className="col-sm-6"><Lbl t="Teslimat ücreti (₺)"><input type="number" min="0" step="0.01" className="form-control" disabled={!f.homeDeliveryEnabled}
            value={f.deliveryFee} onChange={(e) => setF({ ...f, deliveryFee: e.target.value })} /></Lbl></div>
          <div className="col-sm-6"><Lbl t="Minimum sepet tutarı (₺)"><input type="number" min="0" step="0.01" className="form-control" disabled={!f.homeDeliveryEnabled}
            value={f.minDeliveryOrderAmount} onChange={(e) => setF({ ...f, minDeliveryOrderAmount: e.target.value })} /></Lbl></div>
        </div>
        <Lbl t="Teslimat yarıçapı (km, 0 = mesafe sınırı yok)"><input type="number" min="0" max="100" step="0.5" className="form-control" style={{ maxWidth: 160 }}
          disabled={!f.homeDeliveryEnabled} value={f.deliveryRadiusKm} onChange={(e) => setF({ ...f, deliveryRadiusKm: e.target.value })} /></Lbl>
        <div className="small text-muted mb-2">Teslimat yalnızca marketinizin ilindeki adreslere yapılır. Yarıçap, müşterinin adresindeki konum ile marketinizin kayıtlı konumu arasındaki mesafeye göre uygulanır;
          konumu olmayan adreslerde yalnızca marketinizin ilçesi kabul edilir.{!m.hasLocation && <strong className="text-danger"> Marketinizin konumu kayıtlı değil, mesafe kontrolü yapılamıyor (yalnızca ilçe kontrolü).</strong>}</div>
        <div className="small text-muted">Müşteri online, kapıda nakit veya kapıda kart (POS) seçebilir. Kapıda ödemeyi teslimde "Teslim edildi" adımında kaydedersiniz.</div>
      </div></div>
      <div className="card mb-3" style={{ maxWidth: 640 }}><div className="card-body">
        <h6>⏱️ Onay süresi</h6>
        <Lbl t="Siparişi bu süre içinde onaylamazsanız otomatik iptal edilir (dakika)"><input type="number" min="5" max="240" className="form-control" style={{ maxWidth: 160 }}
          value={f.pendingOrderTimeoutMinutes} onChange={(e) => setF({ ...f, pendingOrderTimeoutMinutes: e.target.value })} /></Lbl>
        <div className="small text-muted">Online ödenmiş sipariş otomatik iptal edilirse ödeme müşteriye iade edilir.</div>
      </div></div>
      <button className="btn btn-mg" disabled={busy} onClick={save}>{busy ? 'Kaydediliyor...' : 'Kaydet'}</button>
    </>
  );
}
